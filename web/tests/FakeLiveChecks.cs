using System.Net;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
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

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "sending")]
    static extern ref SemaphoreSlim SendGate(GeminiLiveClient client);

    public SemaphoreSlim Writer => SendGate(client);

    public FakeLiveLink(FakeLiveServer server, int generation, int rate, TimeProvider? clock = null)
    {
        client = new GeminiLiveClient(server.Endpoint, generation, rate, e => inbox.Writer.TryWrite(e), () => null);
        pump = clock == null ? client.RunAsync(timeout.Token) : client.RunAsync(timeout.Token, clock);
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

    public async Task Write(string json, WebSocketMessageType type = WebSocketMessageType.Text)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        int cut = bytes.Length / 2;
        await socket.SendAsync(bytes.AsMemory(0, cut), type, false, timeout.Token);
        await socket.SendAsync(bytes.AsMemory(cut), type, true, timeout.Token);
    }

    public async Task Setup(FakeLiveServer server)
    {
        socket = await server.Accept(timeout.Token);
        var setup = (await Read()).GetProperty("setup");
        Check.True("W.setup transcription model with English TEXT output", setup.GetProperty("model").GetString() == "models/gemini-transcribe-live-1"
            && setup.GetProperty("generationConfig").GetProperty("responseModalities").EnumerateArray().Select(x => x.GetString()).SequenceEqual(["TEXT"])
            && setup.GetProperty("inputAudioTranscription").GetProperty("languageCodes").EnumerateArray().Select(x => x.GetString()).SequenceEqual(["en-US"]));
    }

    public async Task Ready(FakeLiveServer server, EarRig r, int session)
    {
        await Setup(server);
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
        foreach (var rate in new[] { 8000, 16000 }) await Wire(Slow(rate));
        await Wire(MissingAndGlued());
        await Wire(RotatedReplay());
        foreach (var code in new[] { 1008, 1011 }) await Wire(Closed(code));
        await Wire(GoAway());
        await Wire(UnwrittenEndpointCannotAcknowledge());
        await Wire(SetupTimeout());
        await Wire(CloseDuringSend());
        await Wire(CloseWithHeldWriter());
        foreach (var code in new[] { 400, 401, 403 }) await Wire(Refused(code));
    }

    static async Task Wire(Task check, [CallerArgumentExpression(nameof(check))] string name = "")
    {
        try { await check; }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
        {
            Check.True($"W.{name} completed before timeout", false, ex.GetType().Name);
        }
    }

    static async Task CloseWithHeldWriter()
    {
        var pair = new ConcurrentExclusiveSchedulerPair();
        try
        {
            await Task.Factory.StartNew(CloseOnly, CancellationToken.None, TaskCreationOptions.None,
                pair.ExclusiveScheduler).Unwrap();
        }
        finally { pair.Complete(); }
    }

    static async Task CloseOnly()
    {
        var r = new EarRig(ready: false);
        var clock = new DeadlineClock();
        await using var server = await FakeLiveServer.Start();
        await using var link = new FakeLiveLink(server, 1, 16000, clock);
        await link.Ready(server, r, 1);
        if (!await link.Writer.WaitAsync(TimeSpan.FromSeconds(3))) throw new TimeoutException();
        try
        {
            await link.Close(1011);
            await clock.Closing.Task.WaitAsync(TimeSpan.FromSeconds(3));
        }
        finally { link.Writer.Release(); }

        Check.True("W.peer close alone queued for the writer", link.Writer.CurrentCount == 0);
        var e = await link.Hear(r, EarEventKind.Closed, 1);
        Check.True("W.peer close returned the writer", e.Code == 1011 && !e.Fatal && link.Writer.CurrentCount == 1);
    }

    sealed class DeadlineClock : TimeProvider, ITimer
    {
        Action? fire;
        public TimeSpan Due { get; private set; }
        public readonly TaskCompletionSource Closing = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            fire = () => callback(state);
            Change(dueTime, period);
            return this;
        }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            Due = dueTime;
            if (dueTime == TimeSpan.FromSeconds(1)) Closing.TrySetResult();
            return true;
        }

        public void Expire()
        {
            if (Due != Timeout.InfiniteTimeSpan) fire?.Invoke();
        }

        public void Dispose() => fire = null;
        public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
    }

    static async Task SetupTimeout()
    {
        var r = new EarRig(ready: false);
        var clock = new DeadlineClock();
        await using var server = await FakeLiveServer.Start();
        await using var link = new FakeLiveLink(server, 1, 16000, clock);
        await link.Setup(server);
        Check.True("W.no setup response keeps the twenty-second deadline armed", clock.Due == TimeSpan.FromSeconds(20));
        clock.Expire();
        var e = await link.Hear(r, EarEventKind.Closed, 1);
        r.Wait(500);
        Check.True("W.missing setup retries without a spurious Ready", !e.Fatal && e.Code == 1006
            && r.Of(EarCommandKind.Open).Select(c => c.Session).SequenceEqual([1, 2]));
    }

    static async Task CloseDuringSend()
    {
        var r = new EarRig(ready: false);
        var clock = new DeadlineClock();
        await using var server = await FakeLiveServer.Start();
        await using var link = new FakeLiveLink(server, 1, 16000, clock);
        await link.Ready(server, r, 1);
        await link.Write("""{"serverContent":{"interimInputTranscription":{"text":"Café"}}}""", WebSocketMessageType.Binary);
        var interim = await link.Hear(r, EarEventKind.Interim, 1);
        Check.True("W.fragmented binary UTF-8 gives an intact caption after setup", interim.Text == "Café" && r.Turns.Count == 0);
        Check.True("W.setup deadline is disarmed after Ready", clock.Due == Timeout.InfiniteTimeSpan);
        clock.Expire();

        Task write;
        if (!await link.Writer.WaitAsync(TimeSpan.FromSeconds(3))) throw new TimeoutException();
        try
        {
            write = link.Send(new(EarCommandKind.StreamEnd, 1));
            await link.Close(1011);
            await clock.Closing.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Check.True("W.pending endpoint stays behind the writer during peer close", !write.IsCompleted);
        }
        finally { link.Writer.Release(); }

        bool refused = false;
        try { await write; }
        catch (WebSocketException) { refused = true; }
        var e = await link.Hear(r, EarEventKind.Closed, 1);
        Check.True("W.close wins without acknowledging an unwritten endpoint", refused && e.Code == 1011 && !e.Fatal);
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
