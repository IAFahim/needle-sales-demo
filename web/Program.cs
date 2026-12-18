using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using SalesVoice;

await SolarApp.Build(args).RunAsync();

public static class SolarApp
{
    const string CookieName = "__Host-soler";
    const int WavLimit = 16 * 1024 * 1024;
    static readonly TimeSpan Lifetime = TimeSpan.FromHours(2);

    public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        configure?.Invoke(builder);
        builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
        var config = builder.Configuration;
        var secretFile = config["SOLER_PASSWORD_FILE"] ?? throw new InvalidOperationException("Set SOLER_PASSWORD_FILE.");
        var secret = File.ReadAllText(secretFile).TrimEnd('\r', '\n');
        if (string.IsNullOrWhiteSpace(secret)) throw new InvalidOperationException("The password file is empty.");
        var expected = PasswordDigest(secret);
        bool qwen = config["SOLER_BRAIN"] == "qwen";
        var needle = qwen ? null : config["SOLER_NEEDLE"] ?? throw new InvalidOperationException("Set SOLER_NEEDLE.");
        var whistle = string.IsNullOrWhiteSpace(config["SOLER_WHISTLE"]) ? null : config["SOLER_WHISTLE"];
        var publicOrigin = config["SOLER_ORIGIN"] ?? "https://soler.iafahim.tech";
        var port = config.GetValue("SOLER_PORT", 8874);
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Listen(IPAddress.Loopback, port);
            options.Limits.MaxRequestBodySize = WavLimit;
            options.AddServerHeader = false;
        });
        builder.Services.AddSingleton<Sessions>();
        builder.Services.AddSingleton(_ => new VoiceReader(needle, whistle, config["SOLER_ASR_URL"]));
        builder.Services.AddSingleton(_ => new LocalLlm(config["SOLER_LLM_URL"], config["SOLER_LLM_MODEL"], config["SOLER_LLM_KEY"]));
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddFixedWindowLimiter("login", limiter =>
            {
                limiter.PermitLimit = 12;
                limiter.Window = TimeSpan.FromMinutes(1);
                limiter.QueueLimit = 0;
            });
        });

        var app = builder.Build();
        var sessions = app.Services.GetRequiredService<Sessions>();
        var reader = app.Services.GetRequiredService<VoiceReader>();
        var llm = app.Services.GetRequiredService<LocalLlm>();
        if (qwen && !llm.Configured) throw new InvalidOperationException("Qwen needs SOLER_LLM_URL and SOLER_LLM_MODEL.");

        app.Use(async (context, next) =>
        {
            var response = context.Response.Headers;
            response.CacheControl = "no-store";
            response.XContentTypeOptions = "nosniff";
            response.XFrameOptions = "DENY";
            response["Referrer-Policy"] = "no-referrer";
            response["Content-Security-Policy"] = "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; form-action 'self'; frame-ancestors 'none'; base-uri 'none'";

            if (HttpMethods.IsPost(context.Request.Method))
            {
                var origin = context.Request.Headers.Origin.ToString();
                if (origin != publicOrigin && origin != $"http://127.0.0.1:{port}" && origin != $"http://localhost:{port}")
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }
            }
            await next(context);
        });
        app.UseRateLimiter();

        Session? Current(HttpContext context) => sessions.Find(context.Request.Cookies[CookieName]);
        IResult Page(string name) => Results.File(Path.Combine(app.Environment.WebRootPath, name), "text/html; charset=utf-8");

        app.MapGet("/", (HttpContext context) => Page(Current(context) is null ? "login.html" : "index.html"));
        app.MapGet("/site.css", () => Results.File(Path.Combine(app.Environment.WebRootPath, "site.css"), "text/css; charset=utf-8"));
        app.MapGet("/login.js", () => Results.File(Path.Combine(app.Environment.WebRootPath, "login.js"), "text/javascript; charset=utf-8"));
        app.MapGet("/app.js", (HttpContext context) => Current(context) is null
            ? Results.Unauthorized() : Results.File(Path.Combine(app.Environment.WebRootPath, "app.js"), "text/javascript; charset=utf-8"));

        app.MapPost("/login", async (HttpContext context) =>
        {
            if (!context.Request.HasJsonContentType() || context.Request.ContentLength is not (> 0 and <= 1024))
                return Results.BadRequest();
            var login = await ReadJson<Login>(context.Request);
            if (login?.Password is null || !CryptographicOperations.FixedTimeEquals(PasswordDigest(login.Password), expected))
                return Results.Unauthorized();
            if (sessions.Create(context.Request.Cookies[CookieName]) is not { } token)
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            context.Response.Cookies.Append(CookieName, token, CookieSettings(Lifetime));
            return Results.NoContent();
        }).RequireRateLimiting("login");

        app.MapPost("/logout", (HttpContext context) =>
        {
            sessions.Remove(context.Request.Cookies[CookieName]);
            context.Response.Cookies.Delete(CookieName, CookieSettings(null));
            return Results.NoContent();
        });
        app.MapGet("/api/session", (HttpContext context) => Current(context) is { } session
            ? Results.Ok(session.Snapshot(reader.HasAudio, llm.Configured)) : Results.Unauthorized());
        app.MapPost("/api/reset", (HttpContext context, bool? statesmith) =>
        {
            if (Current(context) is not { } session) return Results.Unauthorized();
            if (statesmith == false && !reader.Qwen)
                return Results.BadRequest(new { error = "Qwen4 needs to be configured for direct calls." });
            return session.Reset(reader.HasAudio, llm.Configured, statesmith);
        });
        app.MapPost("/api/chat", async (HttpContext context) =>
        {
            if (Current(context) is not { } session) return Results.Unauthorized();
            if (context.Request.ContentLength is not (> 0 and <= 8192) || !context.Request.HasJsonContentType())
                return Results.BadRequest(new { error = "Send a short text reply." });
            var input = await ReadJson<ChatInput>(context.Request);
            if (input?.Text?.Trim() is not { Length: > 0 and <= Boundary.MaxChars } text)
                return Results.BadRequest(new { error = "Enter between 1 and 512 characters." });
            return await session.Send(input.Revision, text, null, reader, llm, context.RequestAborted,
                input.Cascade ? (input.Cohere ? "cascade-cohere" : "cascade") : null);
        });
        app.MapPost("/api/wav", async (HttpContext context, long revision, string? recognizer) =>
        {
            if (Current(context) is not { } session) return Results.Unauthorized();
            if (!reader.HasAudio || context.Request.ContentLength is not (>= 44 and <= WavLimit) || context.Request.ContentType != "audio/wav")
                return Results.BadRequest(new { error = "Choose a WAV utterance under 16 MiB." });
            string path = Path.GetTempFileName();
            try
            {
                await using (var stream = File.OpenWrite(path))
                    await context.Request.Body.CopyToAsync(stream, context.RequestAborted);
                return await session.Send(revision, null, WavInput.Read(path), reader, llm, context.RequestAborted, recognizer);
            }
            catch (Exception e) when (e is InvalidDataException or ArgumentException or NotSupportedException)
            {
                return Results.BadRequest(new { error = "Choose a supported WAV utterance, up to 30 seconds." });
            }
            finally { File.Delete(path); }
        });

        return app;
    }

    static byte[] PasswordDigest(string password) => SHA256.HashData(Encoding.UTF8.GetBytes(password));
    static async Task<T?> ReadJson<T>(HttpRequest request)
    {
        try { return await request.ReadFromJsonAsync<T>(); }
        catch (JsonException) { return default; }
    }
    static CookieOptions CookieSettings(TimeSpan? maxAge) =>
        new() { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/", MaxAge = maxAge };
    sealed record Login(string? Password);
    sealed record ChatInput(long Revision, string? Text, bool Cascade = false, bool Cohere = false);

    sealed class Sessions
    {
        readonly Dictionary<string, Session> pool = new(StringComparer.Ordinal);
        readonly object gate = new();

        public string? Create(string? previous)
        {
            lock (gate)
            {
                if (previous is not null) pool.Remove(previous);
                foreach (var expired in pool.Where(pair => pair.Value.Expires <= DateTimeOffset.UtcNow).ToArray())
                    pool.Remove(expired.Key);
                if (pool.Count >= 64) return null;
                var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
                pool.Add(token, new Session(DateTimeOffset.UtcNow + Lifetime));
                return token;
            }
        }

        public Session? Find(string? token)
        {
            if (token is null) return null;
            lock (gate)
            {
                if (!pool.TryGetValue(token, out var session)) return null;
                if (session.Expires > DateTimeOffset.UtcNow) return session;
                pool.Remove(token);
                return null;
            }
        }

        public void Remove(string? token)
        {
            if (token is null) return;
            lock (gate) pool.Remove(token);
        }
    }
}
