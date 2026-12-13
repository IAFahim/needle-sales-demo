using System.Threading.Channels;
using Machines;
using SalesScenario;

namespace SalesLive.Tests;

static partial class ActorChecks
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
        public void GoAway() => emit(new(id, EarEventKind.GoAway, Ms: 1000));
        public void FatalClose() => emit(new(id, EarEventKind.Closed, Fatal: true));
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
        public readonly LiveCall Call;
        public readonly Channel<EarCommand> Ear = Channel.CreateUnbounded<EarCommand>();
        public readonly Channel<LiveOutput> Live = Channel.CreateUnbounded<LiveOutput>();
        public Session Wire = null!;
        public readonly Channel<Session> Opened = Channel.CreateUnbounded<Session>();
        public readonly Task<LiveOutcome> Run;
        uint seq, sample;

        public Rig(bool inbound, Func<EarCommand, ValueTask>? tap = null, Func<LiveOutput, ValueTask>? liveTap = null, EarOptions? earOptions = null)
        {
            Call = new LiveCall(new CallSetup { Inbound = inbound }, new FakePrompts());
            Actor = new(Call,
                new TurnManager(earOptions ?? new(), new ExtractorMind()), Time, (id, emit) =>
                {
                    Wire = new(id, emit);
                    Opened.Writer.TryWrite(Wire);
                    return Wire;
                },
                async o =>
                {
                    if (liveTap != null) await liveTap(o);
                    await Live.Writer.WriteAsync(o);
                }, async c =>
                {
                    if (tap != null) await tap(c);
                    await Ear.Writer.WriteAsync(c);
                });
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

        await ReplayFinalHold();
        await HeldSpeechLost();
        await QueuedStop(true);
        await QueuedStop(false);
        foreach (string mode in new[] { "queued", "unknown", "latched", "complete", "where", "ended", "outage" }) await Overload(mode);
        await SenderLimit(false);
        await SenderLimit(true);
        foreach (string kind in new[] { "final", "interim", "audio", "receipt" }) await PendingAtEnd(kind);
        foreach (string kind in new[] { "idle", "quiet", "voiced", "held" }) await TerminalHoldProbe(kind);
        foreach (string kind in new[] { "idle", "quiet", "voiced", "held", "during", "duringQuiet", "duringInterim", "duringFinal", "duringEmpty", "latched", "latchedOnly", "watchdogVoiced", "watchdogQuiet", "watchdogVoicedAtEnd", "watchdogQuietAtEnd" })
            await TerminalHoldProbe(kind, true);
    }

    static async Task TerminalHoldProbe(string kind, bool outage = false)
    {
        bool stopped = kind is "latched" or "latchedOnly";
        bool held = kind is "voiced" or "held" or "during" or "latched" or "watchdogVoiced" or "duringInterim" or "duringFinal" or "watchdogVoicedAtEnd";
        var r = new Rig(false);
        try
        {
            var lane = await Until(r.Opened, _ => true);
            if (stopped)
            {
                lane.Heard(EarEventKind.Final, "Stop calling me.");
                await Until(r.Live, o => o.Kind == OutputKind.Heard && o.Text == "Stop stop");
            }
            if (kind is "quiet" or "voiced" or "held" or "watchdogQuiet" or "watchdogVoiced")
            {
                if (kind is "quiet" or "watchdogQuiet")
                {
                    r.Frames(15, false);
                    int bytes = 0;
                    await Until(lane.Sent, c => c.Kind == EarCommandKind.Audio && (bytes += c.Pcm!.Length) == 15 * 640);
                }
                else
                {
                    r.Frames(30, true);
                    if (kind == "held")
                    {
                        r.Frames(15, false);
                        await Until(lane.Sent, c => c.Kind == EarCommandKind.StreamEnd);
                        r.Frames(20, true);
                    }
                    lane.Heard(EarEventKind.Interim, "pending sample");
                    await Until(r.Ear, c => c.Kind == EarCommandKind.Caption && c.Text == "pending sample");
                }
            }
            if (outage)
            {
                lane.FatalClose();
                var bye = await Until(r.Live, o => o.Kind == OutputKind.Play && o.Prompt == LiveCall.OutageLine);
                if (kind is "during" or "duringQuiet" or "latched") r.Frames(15, kind != "duringQuiet");
                if (kind is "duringInterim" or "duringFinal" or "duringEmpty")
                    lane.Heard(kind == "duringInterim" ? EarEventKind.Interim : EarEventKind.Final, kind == "duringEmpty" ? " " : "pending sample");
                if (kind is "watchdogQuiet" or "watchdogVoiced" or "watchdogVoicedAtEnd" or "watchdogQuietAtEnd")
                {
                    Interlocked.Exchange(ref r.Time.Ms, 5000);
                    if (kind is "watchdogVoicedAtEnd" or "watchdogQuietAtEnd") r.Frames(1, kind == "watchdogVoicedAtEnd");
                    else if (!r.Actor.Post(LiveInput.Played(-1))) throw new InvalidOperationException("watchdog tick refused");
                }
                else if (!r.Actor.Post(LiveInput.Played(bye.Token))) throw new InvalidOperationException("outage receipt refused");
            }
            else if (!r.Actor.Post(LiveInput.Closed(LineSignal.LineDropped)))
                throw new InvalidOperationException("line drop refused");
            var outcome = await r.Run.WaitAsync(TimeSpan.FromSeconds(5));
            var ended = (await Until(r.Live, o => o.Kind == OutputKind.Ended)).Outcome!;
            var runtime = r.Call.Runtime.Outcome();
            var answer = stopped ? DialerAnswer.StopCalling : held ? DialerAnswer.NoCallBack : DialerAnswer.CallBack;
            bool Matches(CallOutcome o) => o.Answer == answer && o.CallBack == (!held && !stopped) && o.StopRequested == stopped;
            Check.True("A.P terminal after actor consumption: " + (outage ? "outage " : "") + kind,
                Matches(ended.Call) && Matches(outcome.Call) && Matches(runtime) && ended.Outage == outage && outcome.Outage == outage &&
                ended.ReviewHold == held && outcome.ReviewHold == held &&
                ended.HoldReasons.Count(r => r == "unconsumed_speech") == (held ? 1 : 0) &&
                outcome.HoldReasons.Count(r => r == "unconsumed_speech") == (held ? 1 : 0));
        }
        finally { await r.Finish(); }
    }

    static async Task PendingAtEnd(string kind)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var r = new Rig(false, liveTap: async o =>
        {
            if (o.Kind != OutputKind.Where || o.Text != "Ended") return;
            entered.TrySetResult();
            await release.Task;
        });
        try
        {
            var lane = await Until(r.Opened, _ => true);
            r.Actor.Post(LiveInput.Closed(LineSignal.LineDropped));
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            if (kind == "audio") r.Frames(1, true);
            else if (kind == "receipt") r.Actor.Post(LiveInput.Played(-1));
            else lane.Heard(kind == "final" ? EarEventKind.Final : EarEventKind.Interim, "Stop calling me.");
            release.SetResult();
            var outcome = await r.Run.WaitAsync(TimeSpan.FromSeconds(5));
            var ended = await Until(r.Live, o => o.Kind == OutputKind.Ended);
            bool held = kind != "receipt";
            bool Safe(LiveOutcome o) => o.ReviewHold == held && !o.Call.StopRequested && o.Call.CallBack != held &&
                o.Call.Answer == (held ? DialerAnswer.NoCallBack : DialerAnswer.CallBack) &&
                o.HoldReasons.Contains("unconsumed_speech") == held;
            Check.True("A.P.unconsumed at terminal: " + kind, Safe(outcome) && Safe(ended.Outcome!) &&
                r.Call.Runtime.Outcome().CallBack != held);
        }
        finally
        {
            release.TrySetResult();
            await r.Finish();
        }
    }

    static async Task SenderLimit(bool draining)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var r = new Rig(false, async c =>
        {
            if (c.Kind != EarCommandKind.Caption || c.Text != "meter") return;
            entered.TrySetResult();
            await release.Task;
        }, earOptions: new EarOptions { GroupFrames = 1, MaxTurnMs = 1000 });
        try
        {
            var lane = await Until(r.Opened, _ => true);
            lane.Hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
            r.Frames(1, true);
            await Until(lane.Sent, c => c.Kind == EarCommandKind.Audio);
            r.Frames(244, true);
            lane.Heard(EarEventKind.Interim, "meter");
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            r.Frames(12, true);
            if (draining) r.Actor.Complete();
            release.SetResult();
            var outcome = await r.Run.WaitAsync(TimeSpan.FromSeconds(5));
            var ended = await Until(r.Live, o => o.Kind == OutputKind.Ended);
            bool Held(LiveOutcome o) => !o.Call.StopRequested && !o.Call.CallBack && o.Call.Answer == DialerAnswer.NoCallBack &&
                o.ReviewHold && o.HoldReasons.SequenceEqual(new[] { "actor_overflow" });
            Check.True("A.O.sender cap, including while draining " + draining,
                Held(outcome) && Held(ended.Outcome!) && !r.Call.Runtime.Outcome().CallBack);
        }
        finally
        {
            release.TrySetResult();
            await r.Finish();
        }
    }

    static async Task Overload(string mode)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var r = new Rig(false, async c =>
        {
            if (mode is "where" or "ended" or "outage" || c.Turn is not { Outcome: "dropped" }) return;
            entered.TrySetResult();
            await release.Task;
        }, async o =>
        {
            if (!(mode == "where" && o.Kind == OutputKind.Where && o.Text == "Ended" ||
                  mode == "ended" && o.Kind == OutputKind.Ended ||
                  mode == "outage" && o.Kind == OutputKind.Play && o.Prompt == LiveCall.OutageLine)) return;
            entered.TrySetResult();
            await release.Task;
        });
        try
        {
            var lane = await Until(r.Opened, _ => true);
            if (mode == "latched")
            {
                lane.Heard(EarEventKind.Final, "Stop calling me.");
                await Until(r.Live, o => o.Kind == OutputKind.Heard && o.Text == "Stop stop");
            }
            if (mode is "where" or "ended") r.Actor.Post(LiveInput.Closed(LineSignal.LineDropped));
            else if (mode == "outage") lane.FatalClose();
            else lane.Heard(EarEventKind.Final, "Ordinary.");
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            if (mode == "queued") lane.Heard(EarEventKind.Final, "Stop calling me.");
            if (mode == "complete") r.Actor.Complete();
            int accepted = 0;
            while (accepted < 258 && r.Actor.Post(LiveInput.Played(-1))) accepted++;
            release.SetResult();
            var outcome = await r.Run.WaitAsync(TimeSpan.FromSeconds(5));
            var emitted = new List<LiveOutcome>();
            while (r.Live.Reader.TryRead(out var output))
                if (output.Kind == OutputKind.Ended) emitted.Add(output.Outcome!);
            bool held = mode is not ("complete" or "ended");
            bool recorded = mode == "latched";
            bool Safe(CallOutcome o) => o.StopRequested == recorded && o.Answer ==
                (recorded ? DialerAnswer.StopCalling : held ? DialerAnswer.NoCallBack : DialerAnswer.CallBack) &&
                o.CallBack == !held && !o.AppointmentConfirmed && !o.AppointmentTentative && !o.CallbackConfirmed && !o.HumanCallback;
            bool Matches(LiveOutcome o) => Safe(o.Call) && o.ReviewHold == held &&
                o.HoldReasons.Count(reason => reason == "actor_overflow") == (held ? 1 : 0);
            Check.That("A.O." + mode + " exact admission cutoff", accepted.ToString(),
                (mode is "complete" or "ended" ? 0 : mode == "queued" ? 255 : 256).ToString());
            Check.True("A.O." + mode + " native, returned and emitted decisions agree",
                Safe(r.Call.Runtime.Outcome()) && Matches(outcome) && emitted.Count == 1 && Matches(emitted[0]),
                outcome.Call + " held=" + outcome.ReviewHold + " ended=" + emitted.Count);
        }
        finally
        {
            release.TrySetResult();
            await r.Finish();
        }
    }

    static async Task HeldSpeechLost()
    {
        var r = new Rig(true);
        try
        {
            var first = await Until(r.Opened, _ => true);
            await Until(r.Live, o => o.Kind == OutputKind.Play);
            r.Frames(30, true);
            r.Frames(15, false);
            await Until(first.Sent, c => c.Kind == EarCommandKind.StreamEnd);
            r.Frames(50, true);
            r.Frames(25, false);
            first.Heard(EarEventKind.Interim, "Welcome");
            await Until(r.Ear, c => c.Kind == EarCommandKind.Caption && c.Text == "Welcome");
            Interlocked.Exchange(ref r.Time.Ms, 1501);
            r.Actor.Post(LiveInput.Played(-1));
            var second = await Until(r.Opened, _ => true);
            await Until(second.Sent, c => c.Kind == EarCommandKind.StreamEnd);
            second.Heard(EarEventKind.Closed);
            var outcome = await r.Run.WaitAsync(TimeSpan.FromSeconds(5));
            var emitted = (await Until(r.Live, o => o.Kind == OutputKind.Ended)).Outcome!;
            static bool Held(LiveOutcome o) => o.ReviewHold && o.HoldReasons.Contains("held_speech_lost") &&
                !o.Call.StopRequested && !o.Call.CallBack && !o.Call.CallbackConfirmed && !o.Call.HumanCallback &&
                !o.Call.AppointmentConfirmed && !o.Call.AppointmentTentative && !o.Call.ScriptedBooking;
            Check.True("A.H a failed held-speech replay blocks follow-up in both the emitted and returned outcomes",
                Held(outcome) && Held(emitted) && !r.Call.Runtime.Outcome().CallBack);
        }
        finally { await r.Finish(); }
    }

    static async Task QueuedStop(bool beforeDeadline)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var r = new Rig(false, async c =>
        {
            if (c.Kind != EarCommandKind.Caption || c.Text != "Hello.") return;
            entered.TrySetResult();
            await release.Task;
        });
        try
        {
            var a = await Until(r.Opened, _ => true);
            r.Frames(8, true);
            r.Frames(15, false);
            await Until(a.Sent, c => c.Kind == EarCommandKind.StreamEnd);
            r.Frames(20, false);
            var silent = (await Until(r.Ear, c => c.Kind == EarCommandKind.Turn)).Turn!;
            Check.True("A.S1 unresolved A commits silent", silent is { Session: 1, Outcome: "no_words" });
            var b = await Until(r.Opened, _ => true);
            Interlocked.Exchange(ref r.Time.Ms, 1498);
            r.Frames(8, true);
            b.Heard(EarEventKind.Interim, "Hello.");
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Interlocked.Exchange(ref r.Time.Ms, beforeDeadline ? 1499 : 1500);
            a.Heard(EarEventKind.Final, "Call me tomorrow.");
            a.Heard(EarEventKind.Final, "Stop calling me.");
            a.Heard(EarEventKind.Final, "Stop calling me.");
            Interlocked.Exchange(ref r.Time.Ms, 1502);
            release.SetResult();
            r.Frames(15, false);
            await Until(b.Sent, c => c.Kind == EarCommandKind.StreamEnd);
            b.Heard(EarEventKind.Final, "Hello.");
            r.Frames(20, false);
            var seen = new List<EarCommand>();
            var next = await Until(r.Ear, c =>
            {
                seen.Add(c);
                return c.Kind == EarCommandKind.Turn && c.Turn!.Session == 2;
            });
            Check.True("A.S2 old words cannot appear in B", next.Turn!.Text == "Hello." &&
                seen.All(c => c.Text != "Call me tomorrow."));
            Check.That("A.S3 Stop eligibility uses admission time, not dequeue time",
                seen.Count(c => c.Turn is { Session: 1, Outcome: "stop" }).ToString(), beforeDeadline ? "1" : "0");
        }
        finally
        {
            release.TrySetResult();
            await r.Finish();
        }
    }
}
