#nullable enable
using System.Globalization;
using System.Net.WebSockets;
using System.Text.Json;

namespace SalesLive;

public sealed class GeminiLiveClient : ILiveEarSession
{
    const int MaxMessageBytes = 256 * 1024;
    static readonly byte[] Setup = JsonSerializer.SerializeToUtf8Bytes(new
    {
        setup = new
        {
            model = "models/gemini-transcribe-live-1",
            generationConfig = new { responseModalities = new[] { "TEXT" } },
            inputAudioTranscription = new { languageCodes = new[] { "en-US" } }
        }
    });
    static readonly byte[] End = JsonSerializer.SerializeToUtf8Bytes(new { realtimeInput = new { audioStreamEnd = true } });
    readonly ClientWebSocket socket = new();
    readonly SemaphoreSlim sending = new(1, 1);
    readonly Uri endpoint;
    readonly int session;
    readonly string mime;
    readonly Action<EarEvent> emit;
    readonly Func<string?> key;
    int disposed, started;
    bool ready;
    long activityReports, completedGenerations;

    public GeminiLiveClient(Uri endpoint, int session, int rate, Action<EarEvent> emit, Func<string?>? keyProvider = null)
    {
        if (!endpoint.IsAbsoluteUri || endpoint.UserInfo.Length != 0 || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 ||
            !(endpoint.Scheme == "wss" || endpoint.Scheme == "ws" && endpoint.IsLoopback && keyProvider != null))
            throw new ArgumentException("A secure server endpoint or an explicit loopback test endpoint is required.", nameof(endpoint));
        mime = rate switch
        {
            8000 => "audio/pcm;rate=8000",
            16000 => "audio/pcm;rate=16000",
            _ => throw new ArgumentOutOfRangeException(nameof(rate))
        };
        this.endpoint = endpoint;
        this.session = session;
        this.emit = emit;
        key = keyProvider ?? ReadKey;
        socket.Options.CollectHttpResponseDetails = true;
    }

    public long ActivityReports => Interlocked.Read(ref activityReports);
    public long CompletedGenerations => Interlocked.Read(ref completedGenerations);

    public Task RunAsync(CancellationToken token) => RunAsync(token, TimeProvider.System);

    public async Task RunAsync(CancellationToken token, TimeProvider clock)
    {
        if (Interlocked.Exchange(ref started, 1) != 0) throw new InvalidOperationException("Session already started.");
        int code = 1006;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20), clock);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        using var http = new HttpMessageInvoker(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = !endpoint.IsLoopback });
        try
        {
            string? secret;
            try { secret = key(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { code = 401; return; }
            if (!string.IsNullOrWhiteSpace(secret))
            {
                if (secret.Any(c => c < '!' || c > '~')) { code = 401; return; }
                socket.Options.SetRequestHeader("x-goog-api-key", secret);
            }
            else if (!endpoint.IsLoopback) { code = 401; return; }

            await socket.ConnectAsync(endpoint, http, timeout.Token);
            await socket.SendAsync(Setup.AsMemory(), WebSocketMessageType.Text, true, timeout.Token);
            byte[] buffer = new byte[8192];
            using var message = new MemoryStream();
            while (true)
            {
                var part = await socket.ReceiveAsync(buffer.AsMemory(), timeout.Token);
                if (part.MessageType == WebSocketMessageType.Close)
                {
                    code = (int?)socket.CloseStatus ?? 1005;
                    deadline.CancelAfter(TimeSpan.FromSeconds(1));
                    await sending.WaitAsync(timeout.Token);
                    try { await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, timeout.Token); }
                    finally { sending.Release(); }
                    return;
                }
                if (message.Length + part.Count > MaxMessageBytes) { code = 1009; return; }
                message.Write(buffer, 0, part.Count);
                if (!part.EndOfMessage) continue;
                using var json = JsonDocument.Parse(message.GetBuffer().AsMemory(0, (int)message.Length));
                bool wasReady = ready;
                int? terminal = Read(json.RootElement);
                if (terminal.HasValue) { code = terminal.Value; return; }
                if (!wasReady && ready) deadline.CancelAfter(Timeout.InfiniteTimeSpan);
                message.SetLength(0);
            }
        }
        catch (Exception ex) when (ex is WebSocketException or HttpRequestException or IOException or OperationCanceledException or ObjectDisposedException)
        {
            int httpCode = (int)socket.HttpStatusCode;
            if (httpCode >= 300) code = httpCode;
        }
        catch (JsonException) { code = 1007; }
        finally
        {
            try
            {
                if (!token.IsCancellationRequested && Volatile.Read(ref disposed) == 0)
                    emit(new(session, EarEventKind.Closed, Code: code, Fatal: code is 400 or 401 or 403));
            }
            finally { Dispose(); }
        }
    }

    public async Task SendAsync(EarCommand command, CancellationToken token)
    {
        if (command.Session != session) throw new ArgumentException("Wrong session.", nameof(command));
        byte[] packet = command.Kind switch
        {
            EarCommandKind.Audio when command.Pcm != null => JsonSerializer.SerializeToUtf8Bytes(new
            {
                realtimeInput = new { audio = new { mimeType = mime, data = command.Pcm } }
            }),
            EarCommandKind.StreamEnd => End,
            _ => throw new ArgumentException("Expected audio or end.", nameof(command))
        };
        await sending.WaitAsync(token);
        try
        {
            if (socket.State != WebSocketState.Open) throw new WebSocketException(WebSocketError.InvalidState);
            await socket.SendAsync(packet.AsMemory(), WebSocketMessageType.Text, true, token);
        }
        catch (Exception ex) when (ex is WebSocketException or IOException or InvalidOperationException)
        {
            if (Volatile.Read(ref disposed) == 0 && socket.State != WebSocketState.CloseReceived) socket.Abort();
            throw;
        }
        finally { sending.Release(); }
    }

    int? Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return 1007;
        if (Object(root, "error", out var error))
            return error.TryGetProperty("code", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int c) ? c : 1006;
        if (!ready)
        {
            if (!Object(root, "setupComplete", out _)) return 1002;
            ready = true;
            emit(new(session, EarEventKind.Ready));
        }
        if (Object(root, "goAway", out var away))
            emit(new(session, EarEventKind.GoAway, Ms: Duration(away)));
        if (root.TryGetProperty("voiceActivity", out _)) Interlocked.Increment(ref activityReports);
        if (!Object(root, "serverContent", out var content)) return null;
        if (content.TryGetProperty("voiceActivity", out _)) Interlocked.Increment(ref activityReports);
        if (content.TryGetProperty("generationComplete", out var done) && done.ValueKind == JsonValueKind.True)
            Interlocked.Increment(ref completedGenerations);
        Words(content, "interimInputTranscription", EarEventKind.Interim);
        Words(content, "inputTranscription", EarEventKind.Final);
        return null;
    }

    static bool Object(JsonElement parent, string name, out JsonElement part) =>
        parent.TryGetProperty(name, out part) && part.ValueKind == JsonValueKind.Object;

    void Words(JsonElement content, string name, EarEventKind kind)
    {
        if (Object(content, name, out var part) && part.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String &&
            text.GetString() is { } words && !string.IsNullOrWhiteSpace(words)) emit(new(session, kind, words));
    }

    static long Duration(JsonElement away)
    {
        if (!away.TryGetProperty("timeLeft", out var raw) || raw.ValueKind != JsonValueKind.String || raw.GetString() is not { } s ||
            !s.EndsWith('s') || !decimal.TryParse(s.AsSpan(0, s.Length - 1), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds))
            return 0;
        return (long)(Math.Min(seconds, 600m) * 1000);
    }

    static string? ReadKey()
    {
        const string name = "GEMINI_API_KEY";
        var env = Environment.GetEnvironmentVariable(name);
        if (!string.IsNullOrWhiteSpace(env)) return env.Trim();
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (home.Length == 0) return null;
        var path = Path.Combine(home, ".config", "needle-voice", "keys.env");
        if (!File.Exists(path)) return null;
        foreach (var line in File.ReadLines(path))
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith(name + "=", StringComparison.Ordinal))
                return trimmed[(name.Length + 1)..].Trim().Trim('"', '\'');
        }
        return null;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 0) socket.Dispose();
    }
}
