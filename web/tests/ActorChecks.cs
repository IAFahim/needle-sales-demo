using System.Threading.Channels;
using Machines;
using SalesScenario;

namespace SalesLive.Tests;

static class ActorChecks
{
    sealed class Clock : TimeProvider
    {
        public long Ms;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Interlocked.Read(ref Ms);
    }

    sealed class Session(int id, Action<EarEvent> emit) : ILiveEarSession
    {
        public readonly Channel<EarCommand> Sent = Channel.CreateUnbounded<EarCommand>();
        public TaskCompletionSource? Hold;
        public bool Disposed;
        public readonly TaskCompletionSource Retired = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Heard(EarEventKind kind, string? words = null) => emit(new(id, kind, words));
        public Task RunAsync(CancellationToken cancel)
        {
            Heard(EarEventKind.Ready);
            return Task.Delay(Timeout.Infinite, cancel);
        }
        public async Task SendAsync(EarCommand c, CancellationToken cancel)
        {
            Sent.Writer.TryWrite(c);
            if (Hold != null) await Hold.Task.WaitAsync(cancel);
        }
        public void Dispose()
        {
            Disposed = true;
            Retired.TrySetResult();
        }
    }

    sealed class Rig
    {
        public readonly Clock Time = new();
        public readonly VoiceCallActor Actor;
        public readonly Channel<EarCommand> Ear = Channel.CreateUnbounded<EarCommand>();
        public readonly Channel<LiveOutput> Live = Channel.CreateUnbounded<LiveOutput>();
        public Session Wire = null!;
        public readonly Channel<Session> Opened = Channel.CreateUnbounded<Session>();
        public readonly Task<LiveOutcome> Run;
        uint seq, sample;

        public Rig(bool inbound)
        {
            Actor = new(new LiveCall(new CallSetup { Inbound = inbound }, new FakePrompts()),
                new TurnManager(new EarOptions(), new ExtractorMind()), Time, (id, emit) =>
                {
                    Wire = new(id, emit);
                    Opened.Writer.TryWrite(Wire);
                    return Wire;
                },
                o => Live.Writer.WriteAsync(o), c => Ear.Writer.WriteAsync(c));
            Run = Actor.RunAsync(CancellationToken.None);
        }

        public void Frames(int count, bool voiced)
        {
            var pcm = new byte[640];
            if (voiced) for (int i = 1; i < pcm.Length; i += 2) pcm[i] = 8;
            for (int i = 0; i < count; i++)
            {
                if (voiced) pcm[0] = (byte)seq;
                if (!Actor.Post(new AudioFrame(++seq, sample, voiced, pcm))) throw new InvalidOperationException("frame refused");
                sample += 320;
            }
        }

        public async Task<EarTurn> Speak(string words)
        {
            Frames(15, true);
            Wire.Heard(EarEventKind.Interim, words);
            Frames(15, false);
            await Until(Wire.Sent, c => c.Kind == EarCommandKind.StreamEnd);
            Wire.Heard(EarEventKind.Final, words);
            Frames(20, false);
            return (await Until(Ear, c => c.Kind == EarCommandKind.Turn)).Turn!;
        }

        public async Task Finish()
        {
            Actor.Complete();
            await Run.WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    static async Task<T> Until<T>(Channel<T> ch, Func<T, bool> match)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (true)
        {
            var x = await ch.Reader.ReadAsync(limit.Token);
            if (match(x)) return x;
        }
    }

    public static async Task Run()
    {
        var r = new Rig(true);
        try
        {
            var greeting = await Until(r.Live, o => o.Kind == OutputKind.Play);
            Check.That("A.E1 play carries catalog words, not the prompt id", greeting.Text ?? "", "Welcome to this call");
            r.Actor.Post(LiveInput.Played(greeting.Token + 100));
            var echo = await r.Speak("Welcome");
            Check.That("A.E2 stale receipt keeps the playing words in the echo filter", echo.Outcome, "echo");
            r.Actor.Post(LiveInput.Played(greeting.Token));
            var clear = await r.Speak("Welcome");
            Check.True("A.E3 matching receipt clears the prompt before the next turn", clear.Quality == 1 && !clear.Reasons.Contains("echo"), clear.Outcome);
            r.Wire.Heard(EarEventKind.Final, "Stop calling me.");
            var stop = await Until(r.Live, o => o.Kind == OutputKind.Heard && o.Text == "Stop stop");
            Check.True("A.E4 an unsolicited stop reaches the same call", stop.Kind == OutputKind.Heard);
        }
        finally { await r.Finish(); }
        Check.True("A.E5 the session is disposed and late receipts are refused", r.Wire.Disposed && !r.Actor.Post(LiveInput.Played(1)));

        var slow = new Rig(false);
        try
        {
            slow.Wire.Hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
            slow.Frames(5, true);
            await Until(slow.Wire.Sent, c => c.Kind == EarCommandKind.Audio);
            Interlocked.Exchange(ref slow.Time.Ms, 600);
            var late = await Until(slow.Ear, c => c.Kind == EarCommandKind.Slow);
            Check.True("A.Q1 a blocked sender reports age without another mic frame", late.Flag);
            slow.Wire.Heard(EarEventKind.Interim, "hello");
            await Until(slow.Ear, c => c.Kind == EarCommandKind.Caption && c.Text == "hello");
            Check.True("A.Q2 a pending send does not block the actor or the reader", !slow.Wire.Hold.Task.IsCompleted);
            slow.Wire.Hold.SetResult();
            var recovered = await Until(slow.Ear, c => c.Kind == EarCommandKind.Slow);
            Check.True("A.Q3 draining the sender clears the slow flag", !recovered.Flag);
            slow.Frames(15, false);
            await Until(slow.Wire.Sent, c => c.Kind == EarCommandKind.StreamEnd);
            slow.Wire.Heard(EarEventKind.Final, "hello");
            slow.Frames(20, false);
            var turn = (await Until(slow.Ear, c => c.Kind == EarCommandKind.Turn)).Turn!;
            Check.That("A.Q4 an aged sender invalidates this turn", turn.Outcome, "slow_uplink");
        }
        finally { await slow.Finish(); }

        var replay = new Rig(false);
        try
        {
            var first = await Until(replay.Opened, _ => true);
            using var original = new MemoryStream();
            for (int i = 0; i < 290; i++)
            {
                replay.Frames(5, true);
                var audio = await Until(first.Sent, c => c.Kind == EarCommandKind.Audio);
                original.Write(audio.Pcm!);
            }
            replay.Frames(15, false);
            for (int i = 0; i < 3; i++)
                original.Write((await Until(first.Sent, c => c.Kind == EarCommandKind.Audio)).Pcm!);
            await Until(first.Sent, c => c.Kind == EarCommandKind.StreamEnd);
            first.Heard(EarEventKind.Closed);
            await first.Retired.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Interlocked.Exchange(ref replay.Time.Ms, 250);
            var next = await Until(replay.Opened, _ => true);
            using var received = new MemoryStream();
            while (true)
            {
                var c = await Until(next.Sent, _ => true);
                if (c.Kind == EarCommandKind.StreamEnd) break;
                received.Write(c.Pcm!);
            }
            Check.True("A.R1 a 29 s turn replays in full before its endpoint", original.Length == 1465 * 640 &&
                received.ToArray().AsSpan().SequenceEqual(original.ToArray()) && !replay.Run.IsCompleted);
        }
        finally { await replay.Finish(); }
    }
}
