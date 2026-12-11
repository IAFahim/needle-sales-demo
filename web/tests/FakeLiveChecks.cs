using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SalesScenario;

namespace SalesLive.Tests;

sealed class FakeLiveServer : IAsyncDisposable
{
    readonly WebApplication app;
    readonly Channel<WebSocket> peers = Channel.CreateUnbounded<WebSocket>();
    readonly TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);

    FakeLiveServer(int status)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Configuration.Sources.Clear();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(o => o.Listen(IPAddress.Loopback, 0));
        app = builder.Build();
        app.UseWebSockets();
        app.Run(async context =>
        {
            if (context.Request.Headers.ContainsKey("x-goog-api-key") || context.Request.QueryString.HasValue)
            {
                context.Response.StatusCode = StatusCodes.Status409Conflict;
                return;
            }
            if (status != 0 || !context.WebSockets.IsWebSocketRequest)
            {
                context.Response.StatusCode = status == 0 ? StatusCodes.Status400BadRequest : status;
                return;
            }
            using var ws = await context.WebSockets.AcceptWebSocketAsync();
            await peers.Writer.WriteAsync(ws);
            await done.Task;
        });
    }

    public static async Task<FakeLiveServer> Start(int status = 0)
    {
        var server = new FakeLiveServer(status);
        await server.app.StartAsync();
        return server;
    }

    public Uri Endpoint => new UriBuilder(app.Services.GetRequiredService<IServer>().Features
        .Get<IServerAddressesFeature>()!.Addresses.Single()) { Scheme = "ws" }.Uri;

    public ValueTask<WebSocket> Accept(CancellationToken ct) => peers.Reader.ReadAsync(ct);

    public async ValueTask DisposeAsync()
    {
        done.TrySetResult();
        await app.StopAsync();
        await app.DisposeAsync();
    }
}

sealed class FakeLiveLink : IAsyncDisposable
{
    readonly Channel<EarEvent> inbox = Channel.CreateUnbounded<EarEvent>();
    readonly CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));
    readonly GeminiLiveClient client;
    readonly Task pump;
    WebSocket socket = null!;

    public FakeLiveLink(FakeLiveServer server, int generation, int rate)
    {
        client = new GeminiLiveClient(server.Endpoint, generation, rate, e => inbox.Writer.TryWrite(e), () => null);
        pump = client.RunAsync(timeout.Token);
    }

    public long ActivityReports => client.ActivityReports;
    public long CompletedGenerations => client.CompletedGenerations;
    public Task Send(EarCommand c) => client.SendAsync(c, timeout.Token);
    public ValueTask<EarEvent> Next() => inbox.Reader.ReadAsync(timeout.Token);

    public async Task<JsonElement> Read()
    {
        var buffer = new byte[4096];
        using var msg = new MemoryStream();
        WebSocketReceiveResult part;
        do
        {
            part = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
            if (part.MessageType != WebSocketMessageType.Text || msg.Length + part.Count > 65536)
                throw new InvalidDataException("Expected a bounded text message.");
            msg.Write(buffer, 0, part.Count);
        } while (!part.EndOfMessage);
        using var json = JsonDocument.Parse(msg.ToArray());
        return json.RootElement.Clone();
    }

    public async Task Write(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        int cut = bytes.Length / 2;
        await socket.SendAsync(bytes.AsMemory(0, cut), WebSocketMessageType.Text, false, timeout.Token);
        await socket.SendAsync(bytes.AsMemory(cut), WebSocketMessageType.Text, true, timeout.Token);
    }

    public async Task Ready(FakeLiveServer server, EarRig r, int session)
    {
        socket = await server.Accept(timeout.Token);
        var setup = (await Read()).GetProperty("setup");
        Check.True("W.setup transcription model with English TEXT output", setup.GetProperty("model").GetString() == "models/gemini-transcribe-live-1"
            && setup.GetProperty("generationConfig").GetProperty("responseModalities").EnumerateArray().Select(x => x.GetString()).SequenceEqual(["TEXT"])
            && setup.GetProperty("inputAudioTranscription").GetProperty("languageCodes").EnumerateArray().Select(x => x.GetString()).SequenceEqual(["en-US"]));
        await Write("""{"setupComplete":{}}""");
        await Hear(r, EarEventKind.Ready, session);
    }

    public Task Close(int code) => socket.CloseOutputAsync((WebSocketCloseStatus)code, "", timeout.Token);

    public async Task<EarEvent> Hear(EarRig r, EarEventKind kind, int session)
    {
        var e = await Next();
        Check.That("W.event from the expected session", $"{e.Kind}:{e.Session}", $"{kind}:{session}");
        r.Take(r.Ear.Heard(e, r.Now));
        return e;
    }

    public async ValueTask DisposeAsync()
    {
        await timeout.CancelAsync();
        client.Dispose();
        try { await pump.WaitAsync(TimeSpan.FromSeconds(2)); }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested) { }
        finally { timeout.Dispose(); }
    }
}

static class FakeLiveChecks
{
    public static async Task Run()
    {
        foreach (var rate in new[] { 8000, 16000 }) await Slow(rate);
        await MissingAndGlued();
        await RotatedReplay();
        foreach (var code in new[] { 1008, 1011 }) await Closed(code);
        await GoAway();
        await UnwrittenEndpointCannotAcknowledge();
        foreach (var code in new[] { 400, 401, 403 }) await Refused(code);
    }

    static async Task UnwrittenEndpointCannotAcknowledge()
    {
        await using var server = await FakeLiveServer.Start();
        using var client = new GeminiLiveClient(server.Endpoint, 1, 16000, _ => { }, () => null);
        bool rejected = false;
        try { await client.SendAsync(new(EarCommandKind.StreamEnd, 1), CancellationToken.None); }
        catch (WebSocketException) { rejected = true; }
        Check.True("W.an endpoint on an unopened socket cannot acknowledge a write", rejected);
    }

    static bool ToWire(EarCommand c) => c.Kind is EarCommandKind.Audio or EarCommandKind.StreamEnd;

    static async Task Slow(int rate)
    {
        var options = new EarOptions { Rate = rate };
        var r = new EarRig(options, ready: false);
        await using var server = await FakeLiveServer.Start();
        await using var link = new FakeLiveLink(server, 1, rate);
        await link.Ready(server, r, 1);
        var frames = new List<byte[]>();
        for (uint i = 0; i < 28; i++)
        {
            var pcm = new byte[options.FrameBytes];
            if (i < 13) for (int j = 0; j < pcm.Length; j += 2) { pcm[j] = (byte)i; pcm[j + 1] = 4; }
            frames.Add(pcm);
            r.Now += 20;
            foreach (var c in r.Take(r.Ear.Frame(new(i, i * (uint)(rate / 50), i < 13, pcm), r.Now)).Where(ToWire)) await link.Send(c);
            if (i != 12) continue;
            await link.Write("""{"serverContent":{"generationComplete":true}}""");
            await link.Write("""{"voiceActivity":{"voiceActivityType":"ACTIVITY_START"}}""");
            await link.Write("""{"serverContent":{"interimInputTranscription":{"text":"Hello"}}}""");
            var interim = await link.Hear(r, EarEventKind.Interim, 1);
            Check.True("W.voice activity and generation complete are read without committing a turn", link.ActivityReports == 1 && link.CompletedGenerations == 1);
            Check.That("W.interim is only a caption", $"{interim.Text}:{r.Turns.Count}", "Hello:0");
        }
        var received = new List<byte>();
        var chunks = new List<int>();
        while (true)
        {
            var input = (await link.Read()).GetProperty("realtimeInput");
            if (input.TryGetProperty("audioStreamEnd", out var end) && end.ValueKind == JsonValueKind.True) break;
            var audio = input.GetProperty("audio");
            Check.That("W.pcm sample rate", audio.GetProperty("mimeType").GetString() ?? "", $"audio/pcm;rate={rate}");
            var bytes = audio.GetProperty("data").GetBytesFromBase64();
            chunks.Add(bytes.Length / options.FrameBytes);
            received.AddRange(bytes);
        }
        Check.True("W.wire PCM, including the partial packet, precedes stream end", chunks.SequenceEqual([5,5,5,5,5,3])
            && received.SequenceEqual(frames.SelectMany(f => f)));
        for (uint i = 28; i < 48; i++)
        {
            r.Now += 20;
            r.Take(r.Ear.Frame(new(i, i * (uint)(rate / 50), false, new byte[options.FrameBytes]), r.Now));
        }
        Check.True("W.slow final holds audio and does not commit", r.Turns.Count == 0
            && r.Log.SkipWhile(c => c.Kind != EarCommandKind.StreamEnd).Skip(1).All(c => !ToWire(c)));
        await link.Write("""{"serverContent":{"inputTranscription":{"text":"Hello."}}}""");
        await link.Hear(r, EarEventKind.Final, 1);
        Check.That("W.slow final commits once with intact text", r.Turns.Count + " " + r.LastTurn, "1 heard q=1 [] \"Hello.\"");
    }

    static async Task MissingAndGlued()
    {
        var r = new EarRig(ready: false);
        await using var server = await FakeLiveServer.Start();
        await using var old = new FakeLiveLink(server, 1, 16000);
        await old.Ready(server, r, 1);
        r.Frames(40, true);
        await old.Write("""{"serverContent":{"interimInputTranscription":{"text":"wait"}}}""");
        await old.Hear(r, EarEventKind.Interim, 1);
        r.Frames(15, false);
        await EndedStream(old, r, 1);
        r.Wait(1499);
        Check.That("W.missing final not guessed early", r.Turns.Count.ToString(), "0");
        r.Wait(1);
        Check.True("W.missing final retires only that generation", r.Turns.Single().Decision.Reason == "late_final"
            && r.Of(EarCommandKind.Close).Single().Session == 1 && r.Of(EarCommandKind.Open).Last().Session == 2);
        await using var fresh = new FakeLiveLink(server, 2, 16000);
        await fresh.Ready(server, r, 2);
        await old.Write("""{"serverContent":{"inputTranscription":{"text":"wait yes stop calling me"}}}""");
        await old.Hear(r, EarEventKind.Final, 1);
        Check.That("W.glued old final cannot enter the new call state", r.Turns.Count.ToString(), "1");
        await fresh.Write("""{"serverContent":{"inputTranscription":{"text":"Stop calling me."}}}""");
        await fresh.Hear(r, EarEventKind.Final, 2);
        Check.That("W.stop on the replacement remains actionable", r.Turns.Count + " " + r.Turns.Last().Decision.Event, "2 Stop");
    }

    static async Task EndedStream(FakeLiveLink link, EarRig r, int session)
    {
        foreach (var c in r.Log.Where(c => ToWire(c) && c.Session == session)) await link.Send(c);
        while (!(await link.Read()).GetProperty("realtimeInput").TryGetProperty("audioStreamEnd", out _)) { }
    }

    static async Task RotatedReplay()
    {
        var r = new EarRig(ready: false);
        await using var server = await FakeLiveServer.Start();
        await using var first = new FakeLiveLink(server, 1, 16000);
        await first.Ready(server, r, 1);
        r.Frames(50, true);
        await first.Write("""{"serverContent":{"interimInputTranscription":{"text":"Call me tomorrow."}}}""");
        await first.Hear(r, EarEventKind.Interim, 1);
        r.Frames(15, false);
        await EndedStream(first, r, 1);
        await first.Write("""{"goAway":{"timeLeft":"1s"}}""");
        await first.Hear(r, EarEventKind.GoAway, 1);
        r.Wake();
        Check.That("W.goAway opens replay during an unfinished turn", r.Of(EarCommandKind.Open).Last().Session.ToString(), "2");
        await using var second = new FakeLiveLink(server, 2, 16000);
        await second.Ready(server, r, 2);
        await EndedStream(second, r, 2);
        await first.Write("""{"serverContent":{"inputTranscription":{"text":"Call me tomorrow. Yes, book that."}}}""");
        await first.Hear(r, EarEventKind.Final, 1);
        r.Frames(20, false);
        r.Wait(1099);
        Check.That("W.old socket cannot commit during forced replay", r.Turns.Count.ToString(), "0");
        r.Wait(1);
        Check.True("W.missing forced-replay final expires and fences both sockets", r.Turns.Single().Decision.Reason == "late_final"
            && r.Of(EarCommandKind.Close).Select(c => c.Session).SequenceEqual([1, 2]) && r.Of(EarCommandKind.Open).Last().Session == 3);
        await using var third = new FakeLiveLink(server, 3, 16000);
        await third.Ready(server, r, 3);
        await second.Write("""{"serverContent":{"inputTranscription":{"text":"Tomorrow yes stop calling me"}}}""");
        await second.Hear(r, EarEventKind.Final, 2);
        await third.Write("""{"serverContent":{"inputTranscription":{"text":"Stop calling me."}}}""");
        await third.Hear(r, EarEventKind.Final, 3);
        Check.That("W.only the fresh stop after forced replay reaches the call", string.Join(",", r.Turns.Select(t => t.Decision.Event)), "Unclear,Stop");
    }

    static async Task Closed(int code)
    {
        var r = new EarRig(ready: false);
        await using var server = await FakeLiveServer.Start();
        await using var link = new FakeLiveLink(server, 1, 16000);
        await link.Ready(server, r, 1);
        await link.Close(code);
        var e = await link.Hear(r, EarEventKind.Closed, 1);
        r.Wait(249);
        Check.True($"W.{code} is reported and waits for retry", e.Code == code && !e.Fatal && r.Of(EarCommandKind.Open).Count() == 1);
        r.Wait(1);
        Check.That($"W.{code} retries once", r.Of(EarCommandKind.Open).Last().Session.ToString(), "2");
    }

    static async Task GoAway()
    {
        var r = new EarRig(ready: false);
        await using var server = await FakeLiveServer.Start();
        await using var link = new FakeLiveLink(server, 1, 16000);
        await link.Ready(server, r, 1);
        await link.Write("""{"goAway":{"timeLeft":"2.5s"}}""");
        var e = await link.Hear(r, EarEventKind.GoAway, 1);
        r.Wait(1499);
        Check.True("W.goAway reads fractional seconds without early rotation", e.Ms == 2500 && r.Of(EarCommandKind.Open).Count() == 1);
        r.Wait(1);
        Check.That("W.goAway starts rotation one second before expiry", r.Of(EarCommandKind.Open).Last().Session.ToString(), "2");
    }

    static async Task Refused(int code)
    {
        var r = new EarRig(ready: false);
        await using var server = await FakeLiveServer.Start(code);
        await using var link = new FakeLiveLink(server, 1, 16000);
        var e = await link.Hear(r, EarEventKind.Closed, 1);
        Check.True($"W.HTTP {code} is fatal without a retry", e.Code == code && e.Fatal && r.Ear.Dead && r.Ear.NextWakeMs == null);
    }
}
