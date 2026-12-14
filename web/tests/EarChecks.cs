using SalesScenario;
using SalesVoice;

namespace SalesLive.Tests;

sealed class EarRig
{
    public readonly TurnManager Ear;
    public readonly List<EarCommand> Log = new();
    public long Now;
    uint seq, sample;
    public int FrameMs = 20;

    public EarRig(EarOptions? options = null, bool ready = true)
    {
        Ear = new TurnManager(options ?? new EarOptions(), new ExtractorMind());
        Take(Ear.Start(0));
        if (ready) Take(Ear.Heard(new EarEvent(1, EarEventKind.Ready), 0));
    }

    public IReadOnlyList<EarCommand> Take(IReadOnlyList<EarCommand> cmds)
    {
        Log.AddRange(cmds);
        return cmds;
    }

    static byte[] Tone(int samples, int amplitude)
    {
        var pcm = new byte[samples * 2];
        for (int i = 0; i < samples; i++)
        {
            short s = (short)Math.Clamp(amplitude * Math.Sin(2 * Math.PI * 300 * i / 16000.0), short.MinValue, short.MaxValue);
            pcm[2 * i] = (byte)s;
            pcm[2 * i + 1] = (byte)(s >> 8);
        }
        return pcm;
    }

    public void Frames(int count, bool voiced, int amplitude = 3000, bool skip = false)
    {
        for (int i = 0; i < count; i++)
        {
            if (skip && i == 0) seq++;
            var f = new AudioFrame(++seq, sample, voiced, voiced ? Tone(320, amplitude) : new byte[640]);
            sample += 320;
            Now += FrameMs;
            Take(Ear.Frame(f, Now));
            Wake();
        }
    }

    public void Wake()
    {
        while (Ear.NextWakeMs is long at && at <= Now) Take(Ear.Tick(at));
    }

    public void Wait(long ms)
    {
        long until = Now + ms;
        while (Ear.NextWakeMs is long at && at <= until)
        {
            Now = Math.Max(Now, at);
            Take(Ear.Tick(at));
        }
        Now = until;
    }

    public void Event(EarEventKind kind, string? text = null, int session = 1, int code = 0, long ms = 0, bool fatal = false, long token = 0) =>
        Take(Ear.Heard(new EarEvent(session, kind, text, code, ms, fatal, token), Now));

    public IEnumerable<EarCommand> Of(EarCommandKind kind) => Log.Where(c => c.Kind == kind);

    public List<MindReading> Turns => Log.Where(c => c.Kind == EarCommandKind.Call && c.Input!.Kind == InputKind.Commit).Select(c => c.Input!.Reading!).ToList();

    public string LastTurn
    {
        get
        {
            var t = Log.LastOrDefault(c => c.Kind == EarCommandKind.Turn)?.Turn;
            return t == null ? "none" : $"{t.Outcome} q={t.Quality} [{string.Join(",", t.Reasons)}] \"{t.Text}\"";
        }
    }

    public int AudioFrames(int session) => Log.Where(c => c.Kind == EarCommandKind.Audio && c.Session == session).Sum(c => c.Pcm!.Length) / 640;
}

static class EarChecks
{
    public static void Run()
    {
        Endpointing();
        Pauses();
        LateFinal();
        Noise();
        SameSocketLateFinal();
        DeferredEndpoint();
        HeldSpeechChecks.Run();
        QuietWhileReconnecting();
        TurnBoundaryChecks.Run();
        BargeIn();
        Echo();
        Loss();
        Retries();
        Rotation();
        RotationMissingFinal();
        RotationLoss();
        Unsolicited();
        Quality();
        Uplink();
    }

    static void QuietWhileReconnecting()
    {
        var options = new EarOptions();
        var r = new EarRig(options);
        r.Event(EarEventKind.Closed);
        r.Frames(1600, false);
        r.Event(EarEventKind.Ready, session: 2);
        r.Frames(options.GroupFrames, true);
        int expected = options.PrerollMs / options.FrameMs + options.GroupFrames;
        var audio = r.Of(EarCommandKind.Audio).Where(c => c.Session == 2).SelectMany(c => c.Pcm!).ToArray();
        int quietBytes = (expected - options.GroupFrames) * options.FrameBytes;
        Check.True("E.15 reconnect sends only recent quiet preroll and keeps the new voice",
            audio.Length == expected * options.FrameBytes && audio.Take(quietBytes).All(b => b == 0) &&
            audio.Skip(quietBytes).Any(b => b != 0), $"frames={audio.Length / options.FrameBytes}, expected={expected}");
    }

    static void Endpointing()
    {
        var r = new EarRig();
        r.Frames(10, false);
        r.Frames(50, true);
        r.Frames(14, false);
        Check.That("E.1a no stream end before 300 ms of quiet", r.Of(EarCommandKind.StreamEnd).Count().ToString(), "0");
        r.Frames(1, false);
        Check.That("E.1b stream end at 300 ms of quiet", r.Of(EarCommandKind.StreamEnd).Count() + " at " + r.Now, "1 at 1500");
        Check.That("E.1c every frame up to it went to Gemini first", r.AudioFrames(1).ToString(), "75");
        r.Frames(5, false);
        r.Event(EarEventKind.Final, "Yes, that works.");
        Check.That("E.1d the final alone does not commit before 700 ms", r.Turns.Count.ToString(), "0");
        r.Frames(15, false);
        Check.That("E.1e commit at 700 ms of quiet", r.Turns.Count + " at " + r.Now, "1 at 1900");
        Check.That("E.1f with the words", r.LastTurn, "heard q=1 [] \"Yes, that works.\"");
        Check.True("E.1g the caller was marked talking first", r.Log.FindIndex(c => c.Kind == EarCommandKind.Call && c.Input!.Kind == InputKind.StartsTalking) <
            r.Log.FindIndex(c => c.Kind == EarCommandKind.Call && c.Input!.Kind == InputKind.Commit));
    }

    static void Pauses()
    {
        var r = new EarRig();
        r.Frames(40, true);
        r.Frames(20, false);
        r.Event(EarEventKind.Final, "I'd like");
        r.Frames(5, true);
        int held = r.AudioFrames(1);
        r.Frames(30, true);
        Check.That("E.2a a pause under 700 ms does not end the turn", r.Turns.Count.ToString(), "0");
        r.Frames(15, false);
        Check.That("E.2b second stream end", r.Of(EarCommandKind.StreamEnd).Count().ToString(), "2");
        r.Event(EarEventKind.Final, "another time.");
        r.Frames(20, false);
        Check.That("E.2c the two parts are one turn", r.LastTurn, "heard q=1 [] \"I'd like another time.\"");
        Check.True("E.2d audio after the final went on to Gemini", r.AudioFrames(1) > held, r.AudioFrames(1) + " vs " + held);

        var h = new EarRig();
        h.Frames(40, true);
        h.Frames(15, false);
        int before = h.AudioFrames(1);
        h.Frames(10, true);
        Check.That("E.2e audio is held while a final is awaited", (h.AudioFrames(1) - before).ToString(), "0");
        h.Event(EarEventKind.Final, "Hello.");
        Check.That("E.2f and released when it comes", (h.AudioFrames(1) - before).ToString(), "10");
    }

    static void LateFinal()
    {
        var r = new EarRig();
        r.Frames(40, true);
        r.Event(EarEventKind.Interim, "can you");
        r.Frames(15, false);
        r.Wait(1499);
        Check.That("E.3a not late before 1.5 s", r.Turns.Count.ToString(), "0");
        r.Wait(1);
        Check.That("E.3b a final 1.5 s late makes the turn unclear", r.Turns.Count + " " + r.Turns[0].Decision.Reason + " words=" + r.Turns[0].HasWords, "1 late_final words=True");
        Check.True("E.3c and retires the session", r.Of(EarCommandKind.Close).Any(c => c.Session == 1) && r.Of(EarCommandKind.Open).Any(c => c.Session == 2));
        r.Event(EarEventKind.Final, "can you call me later", session: 1);
        Check.That("E.3d the old session's late words are dropped", r.Turns.Count.ToString(), "1");
        r.Event(EarEventKind.Ready, session: 2);
        r.Frames(40, true);
        r.Frames(15, false);
        Check.True("E.3e the next turn goes to the new session", r.Of(EarCommandKind.StreamEnd).Last().Session == 2);
    }

    static void Noise()
    {
        var r = new EarRig();
        r.Frames(8, true);
        r.Frames(35, false);
        Check.That("E.4a noise with no words commits as silence at 700 ms", r.Turns.Count + " " + r.Turns[0].HasWords + " " + r.LastTurn, "1 False no_words q=0 [] \"\"");
        r.Wait(3000);
        Check.That("E.4b closes the old session after the Stop-only window", string.Join(",", r.Of(EarCommandKind.Close).Select(c => c.Session)), "1");
        r.Event(EarEventKind.Final, "");
        Check.That("E.4c an empty late final changes nothing", r.Turns.Count.ToString(), "1");
    }

    static void SameSocketLateFinal()
    {
        const string delayed = "Call me tomorrow.";
        const string genuine = "Hello.";

        static EarRig StartB()
        {
            var r = new EarRig();
            r.Frames(8, true);
            r.Frames(35, false);
            Check.True("E.X A committed silent with its old session draining for Stop",
                r.Turns.Count == 1 && !r.Turns[0].HasWords &&
                r.Of(EarCommandKind.StreamEnd).Single().Session == 1 && !r.Of(EarCommandKind.Close).Any());
            r.Event(EarEventKind.Ready, session: 2);
            r.Frames(30, true);
            r.Frames(15, false);
            Check.That("E.X B is awaiting its own final", r.Turns.Count + " commits, ends " +
                string.Join(",", r.Of(EarCommandKind.StreamEnd).Select(c => c.Session)), "1 commits, ends 1,2");
            return r;
        }

        var r = StartB();
        r.Event(EarEventKind.StreamEndSent, session: 2, token: r.Of(EarCommandKind.StreamEnd).Last().Token);
        r.Event(EarEventKind.Final, delayed);
        Check.True("E.X A's delayed text must not appear in B's caption",
            !r.Of(EarCommandKind.Caption).Any(c => c.Text == delayed));
        r.Frames(20, false);
        Check.True("E.X A's delayed text must not commit as B",
            r.Turns.Count == 2 && !r.Turns[1].HasWords, r.LastTurn);

        var b = StartB();
        b.Event(EarEventKind.Final, genuine, session: 2);
        b.Frames(20, false);
        Check.That("E.X genuine B remains accepted once", b.Turns.Count + " " + b.LastTurn, "2 heard q=1 [] \"Hello.\"");

        var both = StartB();
        both.Event(EarEventKind.Final, delayed);
        both.Event(EarEventKind.Final, genuine, session: 2);
        both.Frames(20, false);
        Check.That("E.X delayed A must not glue to genuine B", both.Turns.Count + " " + both.LastTurn, "2 heard q=1 [] \"Hello.\"");

        var stop = StartB();
        stop.Event(EarEventKind.Final, delayed);
        Check.That("E.X late ordinary A while B waits is not committed", stop.Turns.Count.ToString(), "1");
        stop.Event(EarEventKind.Final, "Stop calling me.");
        Check.That("E.X late direct Stop while B waits is not lost",
            stop.Turns.Count + " " + stop.Turns.Last().Decision.Event, "2 Stop");
        stop.Event(EarEventKind.Final, "Stop calling me.");
        Check.That("E.X direct Stop on the retired session is emitted once", stop.Turns.Count.ToString(), "2");
    }

    static void DeferredEndpoint()
    {
        var r = new EarRig();
        r.Frames(8, true);
        r.Frames(35, false);
        r.Frames(30, true);
        r.Frames(35, false);
        r.Event(EarEventKind.Ready, session: 2);
        r.Wait(420);
        Check.That("E.X a queued endpoint cannot start the final window", r.Turns.Count.ToString(), "1");
        r.Event(EarEventKind.StreamEndSent, session: 2, token: r.Of(EarCommandKind.StreamEnd).Last().Token);
        r.Wait(399);
        Check.That("E.X deferred endpoint leaves its full response window", r.Turns.Count.ToString(), "1");
        r.Event(EarEventKind.Final, "Hello.", session: 2);
        Check.That("E.X genuine B can arrive after a slow ordered send", r.LastTurn, "heard q=1 [] \"Hello.\"");

        var empty = new EarRig();
        empty.Frames(8, true);
        empty.Frames(35, false);
        empty.Frames(30, true);
        empty.Frames(35, false);
        empty.Event(EarEventKind.Ready, session: 2);
        empty.Event(EarEventKind.StreamEndSent, session: 2, token: empty.Of(EarCommandKind.StreamEnd).Last().Token);
        empty.Wait(400);
        Check.That("E.X missing deferred final commits silence without another frame", empty.LastTurn, "no_words q=0 [] \"\"");

        var blocked = new EarRig();
        blocked.Frames(8, true);
        blocked.Frames(35, false);
        blocked.Event(EarEventKind.Ready, session: 2);
        blocked.Frames(30, true);
        blocked.Frames(15, false);
        blocked.Event(EarEventKind.StreamEndSent, session: 2, token: blocked.Of(EarCommandKind.StreamEnd).Last().Token - 1);
        blocked.Wait(1499);
        Check.That("E.X a stale send receipt cannot start the final timer", blocked.Turns.Count.ToString(), "1");
        blocked.Wait(1);
        Check.True("E.X a missing endpoint write retires the socket without accepting words",
            blocked.Turns.Count == 2 && blocked.Turns.Last().Decision.Reason == "ear_lost" &&
            blocked.Of(EarCommandKind.Close).Any(c => c.Session == 2));
    }

    static void BargeIn()
    {
        var r = new EarRig();
        r.Take(r.Ear.Playback(new PlayingPrompt(5, "Disclosures.segment:1:0", true, "This call is from the solar team."), r.Now));
        r.Frames(20, true);
        Check.That("E.5a talking over a prompt is not passed on before words", r.Of(EarCommandKind.Call).Count().ToString(), "0");
        r.Event(EarEventKind.Interim, "solar team");
        Check.That("E.5b an echo of the prompt does not confirm it", r.Of(EarCommandKind.Call).Count().ToString(), "0");
        r.Event(EarEventKind.Interim, "wait who");
        Check.That("E.5c new words confirm the barge-in", r.Of(EarCommandKind.Call).Count() + " " + r.Of(EarCommandKind.Call).First().Input!.Kind, "1 StartsTalking");

        var n = new EarRig();
        n.Take(n.Ear.Playback(new PlayingPrompt(9, "Disclosures.segment:2:0", true, "We are calling about solar."), n.Now));
        n.Frames(30, true);
        n.Wait(20 + 1300 - 600 - 1);
        Check.That("E.5d no resume before 1.3 s", n.Of(EarCommandKind.Resume).Count().ToString(), "0");
        n.Wait(1);
        Check.That("E.5e no words in 1.3 s: the page resumes the prompt", string.Join(",", n.Of(EarCommandKind.Resume).Select(c => c.Token)), "9");
        n.Frames(35, false);
        Check.That("E.5f and the machine never hears of it", string.Join(",", n.Of(EarCommandKind.Call).Select(c => c.Input!.Kind)), "Commit");
        Check.That("E.5g the turn is silence", n.Turns[0].HasWords.ToString(), "False");

        var s = new EarRig();
        s.Take(s.Ear.Playback(new PlayingPrompt(3, "Closing.ACKNOWLEDGINGSTOP:0:0:0:0:0", false, "Sorry to bother you."), s.Now));
        s.Frames(30, true);
        s.Wait(2000);
        Check.That("E.5h a stop line is never resumed or faded", s.Of(EarCommandKind.Resume).Count().ToString(), "0");
    }

    static void Echo()
    {
        var r = new EarRig();
        r.Take(r.Ear.Playback(new PlayingPrompt(4, "Closing.POLITECLOSE:0:0:0:0:0", true, "Thanks for your time. Have a good day."), r.Now));
        r.Frames(40, true);
        r.Frames(15, false);
        r.Event(EarEventKind.Final, "Have a good day.");
        r.Frames(20, false);
        Check.That("E.6a a final that repeats the prompt is echo", r.LastTurn + " words=" + r.Turns[0].HasWords, "echo q=0 [echo] \"Have a good day.\" words=False");

        var s = new EarRig();
        s.Take(s.Ear.Playback(new PlayingPrompt(4, "Closing.POLITECLOSE:0:0:0:0:0", true, "Please stop me if you have questions. Thanks for calling me."), s.Now));
        s.Frames(40, true);
        s.Frames(15, false);
        s.Event(EarEventKind.Final, "Stop calling me.");
        s.Frames(20, false);
        Check.That("E.6b a stop is never dropped as echo", s.Turns[0].Decision.Event.ToString(), "Stop");
    }

    static void Loss()
    {
        var r = new EarRig();
        r.Frames(5, false);
        r.Frames(40, true);
        r.Frames(15, false);
        r.Event(EarEventKind.Interim, "call me");
        r.Event(EarEventKind.Closed, code: 1011, session: 1);
        r.Wait(249);
        Check.That("E.7a no reopen before 250 ms", r.Of(EarCommandKind.Open).Count().ToString(), "1");
        r.Wait(1);
        Check.That("E.7b reopen at 250 ms", string.Join(",", r.Of(EarCommandKind.Open).Select(c => c.Session)), "1,2");
        r.Event(EarEventKind.Ready, session: 2);
        Check.That("E.7c the whole turn is replayed with its preroll", r.AudioFrames(2).ToString(), (5 + 40 + 15).ToString());
        Check.That("E.7d then the stream end", r.Of(EarCommandKind.StreamEnd).Last().Session.ToString(), "2");
        r.Event(EarEventKind.Final, "Call me tomorrow.", session: 2);
        r.Frames(20, false);
        Check.That("E.7e the replayed turn commits", r.LastTurn, "heard q=1 [] \"Call me tomorrow.\"");

        var x = new EarRig();
        x.Frames(40, true);
        x.Event(EarEventKind.Interim, "so what");
        x.Frames(15, false);
        x.Event(EarEventKind.Closed, code: 1011, session: 1);
        x.Frames(15, false);
        x.Event(EarEventKind.Ready, session: 2);
        x.Frames(84, false);
        x.Wait(19);
        Check.That("E.7f no verdict before 2 s", x.Turns.Count.ToString(), "0");
        x.Wait(1);
        Check.That("E.7g no final 2 s after the loss: the turn is unclear", x.Turns.Count + " " + x.Turns[0].Decision.Reason, "1 ear_lost");
        Check.That("E.7h the failed replay generation is retired", string.Join(",", x.Of(EarCommandKind.Close).Select(c => c.Session)), "2");
        x.Event(EarEventKind.Ready, session: 3);
        x.Frames(50, true);
        x.Frames(15, false);
        x.Event(EarEventKind.Final, "Yes, book that.", session: 2);
        x.Event(EarEventKind.Final, "Stop calling me.", session: 3);
        x.Frames(20, false);
        Check.That("E.7i the failed replay cannot contaminate the fresh Stop",
            string.Join(",", x.Turns.Select(t => t.Decision.Event)), "Unclear,Stop");
    }

    static void Retries()
    {
        var r = new EarRig();
        r.Event(EarEventKind.Closed, code: 1011, session: 1);
        r.Wait(250);
        r.Event(EarEventKind.Closed, code: 503, session: 2);
        r.Wait(500);
        r.Event(EarEventKind.Closed, code: 503, session: 3);
        r.Wait(1000);
        Check.That("E.8a retries after 250, 500 and 1000 ms", string.Join(",", r.Of(EarCommandKind.Open).Select(c => c.Session)), "1,2,3,4");
        r.Event(EarEventKind.Closed, code: 503, session: 4);
        Check.That("E.8b after the last retry the call hears of the outage", r.Of(EarCommandKind.Call).Last().Input!.Kind.ToString(), "Outage");
        Check.True("E.8c and the ear stops", r.Ear.Dead && r.Ear.NextWakeMs == null);

        var f = new EarRig();
        f.Event(EarEventKind.Closed, code: 401, session: 1, fatal: true);
        Check.That("E.8d a key or setup error is not retried", f.Of(EarCommandKind.Open).Count() + " " + f.Of(EarCommandKind.Call).Last().Input!.Kind, "1 Outage");

        var ok = new EarRig();
        ok.Event(EarEventKind.Closed, code: 1011, session: 1);
        ok.Wait(250);
        ok.Event(EarEventKind.Ready, session: 2);
        ok.Event(EarEventKind.Closed, code: 1011, session: 2);
        ok.Wait(250);
        Check.That("E.8e a good reconnect resets the retry count", string.Join(",", ok.Of(EarCommandKind.Open).Select(c => c.Session)), "1,2,3");
    }

    static void Rotation()
    {
        var o = new EarOptions();
        var r = new EarRig(o);
        r.Frames(25, false);
        r.Wait(o.RotateFromMs - r.Now - 1);
        Check.That("E.9a no new session before 8:30", r.Of(EarCommandKind.Open).Count().ToString(), "1");
        r.Wait(1);
        Check.That("E.9b at 8:30 of quiet a second session opens", string.Join(",", r.Of(EarCommandKind.Open).Select(c => c.Session)), "1,2");
        int toOne = r.AudioFrames(1);
        r.Frames(10, false);
        Check.That("E.9c audio stays on the old session until the new one is ready", (r.AudioFrames(1) - toOne) + " " + r.AudioFrames(2), "10 0");
        r.Event(EarEventKind.Ready, session: 2);
        Check.That("E.9d then the old one closes", string.Join(",", r.Of(EarCommandKind.Close).Select(c => c.Session)), "1");
        r.Frames(10, false);
        Check.That("E.9e and audio moves to the new one", r.AudioFrames(2).ToString(), "10");
        r.Event(EarEventKind.Final, "late words", session: 1);
        Check.That("E.9f words from the old session are dropped", r.Of(EarCommandKind.Turn).Count().ToString(), "0");

        var busy = new EarRig(o);
        busy.Frames(5, false);
        busy.Wait(o.RotateFromMs - busy.Now - 2000);
        long talkUntil = o.RotateByMs + 500;
        while (busy.Now < talkUntil)
        {
            busy.Frames(50, true);
            busy.Frames(10, false);
            busy.Event(EarEventKind.Final, "words", session: busy.Ear.Session);
            busy.Frames(5, true);
        }
        Check.True("E.9g a caller who never pauses still gets a new session by 9:30",
            busy.Of(EarCommandKind.Open).Any(c => c.Session == 2) && busy.Log.FindIndex(c => c.Kind == EarCommandKind.Open && c.Session == 2) >= 0,
            string.Join(",", busy.Of(EarCommandKind.Open).Select(c => c.Session)));

        var g = new EarRig(o);
        g.Frames(5, false);
        g.Event(EarEventKind.GoAway, ms: 30000);
        g.Wait(28999);
        Check.That("E.9h goAway moves the deadline to a second before the end", g.Of(EarCommandKind.Open).Count().ToString(), "1");
        g.Wait(1);
        Check.That("E.9i and the new session opens then", g.Of(EarCommandKind.Open).Count().ToString(), "2");
    }

    static void RotationMissingFinal()
    {
        var r = new EarRig();
        r.Frames(50, true);
        r.Event(EarEventKind.Interim, "Call me tomorrow.");
        r.Frames(15, false);
        r.Event(EarEventKind.GoAway, ms: 1000);
        r.Wake();
        r.Event(EarEventKind.Ready, session: 2);
        Check.That("E.9j forced rotation ends the replayed stream", r.Of(EarCommandKind.StreamEnd).Last().Session.ToString(), "2");
        r.Event(EarEventKind.Final, "Call me tomorrow. Yes, book that.", session: 1);
        r.Frames(74, false);
        r.Wait(19);
        Check.That("E.9k old final is fenced and replay still has time", r.Turns.Count.ToString(), "0");
        r.Wait(1);
        Check.That("E.9l missing replay final fences the new socket and commits unclear",
            r.LastTurn + " close=" + string.Join(",", r.Of(EarCommandKind.Close).Select(c => c.Session)),
            "late_final q=0 [late_final] \"\" close=1,2");
        r.Event(EarEventKind.Ready, session: 3);
        r.Event(EarEventKind.Final, "Call me tomorrow. Yes, book that.", session: 2);
        r.Frames(50, true);
        r.Frames(15, false);
        r.Event(EarEventKind.Final, "Stop calling me.", session: 3);
        r.Frames(20, false);
        Check.That("E.9m only fresh speech gets through after the timeout",
            string.Join(",", r.Turns.Select(t => t.Decision.Event)), "Unclear,Stop");
    }

    static void RotationLoss()
    {
        foreach (var readyFirst in new[] { true, false })
        {
            var r = new EarRig();
            r.Frames(50, true);
            r.Frames(15, false);
            r.Event(EarEventKind.GoAway);
            r.Wake();
            if (readyFirst) r.Event(EarEventKind.Ready, session: 2);
            r.Event(EarEventKind.Closed, session: 1, code: 1011);
            r.Wait(250);
            if (!readyFirst) r.Event(EarEventKind.Ready, session: 2);
            Check.That($"E.9n one replacement with ready first={readyFirst}",
                string.Join(",", r.Of(EarCommandKind.Open).Select(c => c.Session)), "1,2");
            Check.That($"E.9o replacement replays with ready first={readyFirst}",
                r.Of(EarCommandKind.StreamEnd).Last().Session.ToString(), "2");
            r.Event(EarEventKind.Final, "Yes, book that.", session: 1);
            r.Event(EarEventKind.Final, "Stop calling me.", session: 2);
            r.Frames(20, false);
            Check.That($"E.9p only the replacement final commits with ready first={readyFirst}",
                string.Join(",", r.Turns.Select(t => t.Decision.Event)), "Stop");
        }

        var pending = new EarRig();
        pending.Frames(50, true);
        pending.Event(EarEventKind.Interim, "Some words.");
        pending.Frames(15, false);
        pending.Event(EarEventKind.GoAway);
        pending.Wake();
        pending.Frames(75, false);
        Check.That("E.9q timed-out current generation adopts its pending replacement",
            string.Join(",", pending.Of(EarCommandKind.Open).Select(c => c.Session)), "1,2");
        pending.Event(EarEventKind.Ready, session: 2);
        pending.Frames(50, true);
        pending.Frames(15, false);
        pending.Event(EarEventKind.Final, "Stop calling me.", session: 2);
        pending.Frames(20, false);
        Check.That("E.9r the adopted replacement accepts the next turn",
            string.Join(",", pending.Turns.Select(t => t.Decision.Event)), "Unclear,Stop");
    }

    static void Unsolicited()
    {
        var r = new EarRig();
        r.Frames(20, false);
        r.Event(EarEventKind.Final, "Stop calling me.");
        Check.That("E.10a a stop that local VAD missed still counts", r.Turns.Count + " " + r.Turns[0].Decision.Event, "1 Stop");
        r.Event(EarEventKind.Final, "Okay, sounds good.");
        Check.That("E.10b other unsolicited words are dropped", r.Turns.Count + " " + r.LastTurn, "1 dropped q=1 [unsolicited] \"Okay, sounds good.\"");
    }

    static void Quality()
    {
        var r = new EarRig();
        r.Frames(20, true);
        r.Frames(20, true, skip: true);
        r.Frames(15, false);
        r.Event(EarEventKind.Final, "Yes, that works.");
        r.Frames(20, false);
        Check.That("E.11a a gap in the audio lowers the quality", r.LastTurn, "heard q=0.3 [audio_gap] \"Yes, that works.\"");
        Check.That("E.11b so a yes is not trusted", r.Turns[0].Decision.Reason, "asr_quality");

        var q = new EarRig();
        q.Frames(40, true, amplitude: 50);
        q.Frames(15, false);
        q.Event(EarEventKind.Final, "Yes.");
        q.Frames(20, false);
        Check.That("E.11c too quiet", q.LastTurn, "heard q=0.3 [too_quiet] \"Yes.\"");

        var c = new EarRig();
        c.Frames(40, true, amplitude: 40000);
        c.Frames(15, false);
        c.Event(EarEventKind.Final, "Yes.");
        c.Frames(20, false);
        Check.That("E.11d clipping", c.LastTurn, "heard q=0.3 [clipping] \"Yes.\"");

        var f = new EarRig();
        f.Frames(10, true);
        f.Frames(15, false);
        f.Event(EarEventKind.Final, "one two three four five six seven eight nine ten eleven twelve");
        f.Frames(20, false);
        Check.That("E.11e words too fast for the audio", f.LastTurn, "heard q=0.3 [too_fast] \"one two three four five six seven eight nine ten eleven twelve\"");
    }

    static void Uplink()
    {
        var r = new EarRig();
        r.Frames(10, false);
        r.Frames(20, true);
        r.Now += 300;
        r.Frames(1, true);
        Check.That("E.12a audio arriving 300 ms late shows a slow connection", string.Join(",", r.Of(EarCommandKind.Slow).Select(c => c.Flag)), "True");
        r.Now += 300;
        r.Frames(10, true);
        r.Frames(15, false);
        r.Event(EarEventKind.Final, "Yes.");
        r.Frames(20, false);
        Check.That("E.12b over 500 ms late, the turn is not used", r.Turns[0].Decision.Reason, "slow_uplink");
        r.Event(EarEventKind.QueueAge, ms: 0);
        Check.That("E.12c the uplink baseline stays at its fastest", r.Of(EarCommandKind.Slow).Last().Flag.ToString(), "True");
    }
}
