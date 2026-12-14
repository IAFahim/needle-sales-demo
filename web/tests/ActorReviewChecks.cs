using Machines;

namespace SalesLive.Tests;

static partial class ActorChecks
{
    public static async Task Review()
    {
        foreach (string end in new[] { "stopBeforeEnd", "lineDrop", "hangUp", "outage" }) await EndInsideStopWindow(end);
        foreach (string mode in new[] { "exact", "quiet", "voice", "stop" }) await ReconnectLoss(mode);
        foreach (string mode in new[] { "exact", "quiet" }) await ReconnectLoss(mode, activeStop: true);
        foreach (string mode in new[] { "live", "quiet", "lost", "twice", "stop", "early" }) await ReplayHistory(mode);
        foreach (int voiced in new[] { 35, 50, 51 })
        {
            await ReplayHistory("activeStop", voiced, "Stop calling me.");
            await ReplayHistory("activeYes", voiced, "Yes, that works.");
            await ReplayHistory("activeCall", voiced, "Call me tomorrow.");
            await ReplayHistory("activeUnclear", voiced, "If I say stop calling me, what happens?");
        }
        await ReplayHistory("activeSlow", 50, "Stop calling me.");
        await ReplayHistory("activeHeld", 50, "Stop calling me.");
        foreach (string mode in new[] { "before", "splice", "late", "two", "parts", "fresh" }) await ReplayEndpoint(mode);
        await UnvoicedFrameQueuedAtEnd();
        await WatchdogWhileMicStreamsSilence();
    }

    static async Task ReplayEndpoint(string mode)
    {
        var r = new Rig(false, earOptions: new EarOptions { MaxTurnMs = 1000 });
        try
        {
            var lane = await Until(r.Opened, _ => true);
            r.Frames(50, true);
            await DrainAudio();
            lane.Heard(EarEventKind.Closed);
            await lane.Retired.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Interlocked.Exchange(ref r.Time.Ms, 250);
            r.Actor.Post(LiveInput.Played(0));
            lane = await Until(r.Opened, _ => true);
            await DrainAudio();
            const string direct = "Stop calling me.";
            const string prefix = "Please take", suffix = "me off your list.";
            if (mode == "before") lane.Heard(EarEventKind.Final, direct);
            if (mode == "splice") lane.Heard(EarEventKind.Final, prefix);
            await Endpoint();
            if (mode is "before" or "late" or "fresh") lane.Heard(EarEventKind.Final, "");
            if (mode is "two" or "parts") lane.Heard(EarEventKind.Final, prefix);
            if (mode is "two" or "fresh")
            {
                r.Frames(5, true);
                await Endpoint();
            }
            if (mode is "late" or "fresh") lane.Heard(EarEventKind.Final, direct);
            if (mode is "splice" or "two" or "parts") lane.Heard(EarEventKind.Final, suffix);
            r.Frames(20, false);
            var turn = (await Until(r.Ear, c => c.Kind == EarCommandKind.Turn)).Turn!;
            Interlocked.Exchange(ref r.Time.Ms, 2300);
            r.Actor.Post(LiveInput.Closed(LineSignal.LineDropped));
            var result = await r.Run.WaitAsync(TimeSpan.FromSeconds(5));
            var emitted = (await Until(r.Live, o => o.Kind == OutputKind.Ended)).Outcome!;
            bool stop = mode == "fresh";
            bool Safe(CallOutcome o) => !o.CallBack && o.StopRequested == stop &&
                o.Answer == (stop ? DialerAnswer.StopCalling : DialerAnswer.NoCallBack);
            Check.True("A.V10 capped Stop requires one acknowledged final: " + mode,
                turn.Outcome == (stop ? "stop" : "turn_too_long_to_replay") &&
                Safe(result.Call) && Safe(emitted.Call) && Safe(r.Call.Runtime.Outcome()) &&
                !result.ReviewHold && !emitted.ReviewHold, result.Call.Answer + " " + turn.Outcome);

            async Task DrainAudio()
            {
                for (int i = 0; i < 10; i++) await Until(lane.Sent, c => c.Kind == EarCommandKind.Audio);
            }

            async Task Endpoint()
            {
                r.Frames(15, false);
                await Until(lane.Sent, c => c.Kind == EarCommandKind.StreamEnd);
                lane.Heard(EarEventKind.Interim, ".");
                await Until(r.Ear, c => c.Kind == EarCommandKind.Caption && c.Text == ".");
            }
        }
        finally { await r.Finish(); }
    }

    static async Task ReplayHistory(string mode, int voiced = 51, string? final = null)
    {
        var r = new Rig(false, earOptions: new EarOptions { MaxTurnMs = 1000 });
        try
        {
            var lane = await Until(r.Opened, _ => true);
            if (mode == "quiet") voiced = 50;
            r.Frames(voiced, true);
            r.Frames(15, false);
            var original = await Capture();
            bool valid = original.Length == (voiced + 15) * 640;
            for (int i = 1; i <= (mode == "live" ? 0 : mode == "twice" ? 2 : 1); i++)
            {
                lane.Heard(EarEventKind.Closed);
                await lane.Retired.Task.WaitAsync(TimeSpan.FromSeconds(5));
                if (mode == "early") break;
                Interlocked.Exchange(ref r.Time.Ms, 250 * i);
                r.Actor.Post(LiveInput.Played(0));
                lane = await Until(r.Opened, _ => true);
                var replay = await Capture();
                valid &= replay.AsSpan().SequenceEqual(original.AsSpan(0, 50 * 640));
            }
            if (mode != "early")
            {
                if (mode == "activeHeld")
                {
                    lane.Heard(EarEventKind.Interim, "test");
                    r.Frames(51, false);
                }
                if (final != null)
                {
                    lane.Heard(EarEventKind.Final, final);
                    await Until(r.Ear, c => c.Kind == EarCommandKind.Caption && c.Flag && c.Text == final);
                }
                if (mode == "activeSlow") Interlocked.Exchange(ref r.Time.Ms, 810);
                r.Frames(20, false);
                var turn = (await Until(r.Ear, c => c.Kind == EarCommandKind.Turn)).Turn!;
                valid &= final == null ? turn.Outcome == "no_words" :
                    turn.Reasons.Contains("turn_too_long_to_replay") &&
                    turn.Outcome == (mode == "activeStop" ? "stop" : "turn_too_long_to_replay");
                if (mode == "stop")
                {
                    lane.Heard(EarEventKind.Final, "Stop calling me.");
                    await Until(r.Live, o => o.Kind == OutputKind.Heard && o.Text == "Stop stop");
                }
            }
            Interlocked.Exchange(ref r.Time.Ms, mode == "early" ? 100 : 2300);
            r.Actor.Post(LiveInput.Closed(LineSignal.LineDropped));
            var result = await r.Run.WaitAsync(TimeSpan.FromSeconds(5));
            var emitted = (await Until(r.Live, o => o.Kind == OutputKind.Ended)).Outcome!;
            bool hold = mode != "live" && voiced > 50;
            bool stop = mode is "stop" or "activeStop";
            bool callback = !hold && final == null;
            bool Safe(CallOutcome o) => o.StopRequested == stop && o.CallBack == callback &&
                o.Answer == (stop ? DialerAnswer.StopCalling : callback ? DialerAnswer.CallBack : DialerAnswer.NoCallBack);
            bool Matches(LiveOutcome o) => Safe(o.Call) && o.ReviewHold == hold &&
                o.HoldReasons.Count(s => s == "unconsumed_speech") == (hold ? 1 : 0);
            string name = final == null ? "A.V8 voiced tail missing from replay blocks follow-up: " + mode :
                $"A.V9 capped replay accepts only a direct Stop: {mode} voiced={voiced}";
            Check.True(name,
                valid && Matches(result) && Matches(emitted) && Safe(r.Call.Runtime.Outcome()), result.Call.Answer + " hold=" + result.ReviewHold);

            async Task<byte[]> Capture()
            {
                using var audio = new MemoryStream();
                while (true)
                {
                    var c = await Until(lane.Sent, _ => true);
                    if (c.Kind == EarCommandKind.StreamEnd) break;
                    audio.Write(c.Pcm!);
                }
                lane.Heard(EarEventKind.Interim, ".");
                await Until(r.Ear, c => c.Kind == EarCommandKind.Caption && c.Text == ".");
                return audio.ToArray();
            }
        }
        finally { await r.Finish(); }
    }

    static async Task ReconnectLoss(string mode, bool activeStop = false)
    {
        var r = new Rig(false, earOptions: new EarOptions { MaxTurnMs = activeStop ? 1400 : 1000 });
        try
        {
            var old = await Until(r.Opened, _ => true);
            old.Heard(EarEventKind.Closed);
            await old.Retired.Task.WaitAsync(TimeSpan.FromSeconds(5));
            if (mode == "quiet") r.Frames(1, false);
            r.Frames(activeStop ? 30 : 10, true);
            r.Frames(mode is "exact" or "quiet" ? 40 : 41, false);
            Interlocked.Exchange(ref r.Time.Ms, 250);
            r.Actor.Post(LiveInput.Played(0));
            var next = await Until(r.Opened, _ => true);
            await Until(next.Sent, c => c.Kind == EarCommandKind.StreamEnd);
            if (activeStop)
            {
                next.Heard(EarEventKind.Final, "Stop calling me.");
                var turn = (await Until(r.Ear, c => c.Kind == EarCommandKind.Turn)).Turn!;
                Check.That("A.V7 reconnect preserves usable Stop: " + mode, turn.Outcome, "heard");
            }
            else
            {
                next.Heard(EarEventKind.Interim, ".");
                await Until(r.Ear, c => c.Kind == EarCommandKind.Caption && c.Text == ".");
                Interlocked.Exchange(ref r.Time.Ms, 700);
                r.Actor.Post(LiveInput.Played(0));
                await Until(r.Ear, c => c.Turn?.Outcome == "no_words");
                if (mode == "stop")
                {
                    next.Heard(EarEventKind.Final, "Stop calling me.");
                    await Until(r.Live, o => o.Kind == OutputKind.Heard && o.Text == "Stop stop");
                }
            }
            Interlocked.Exchange(ref r.Time.Ms, 2300);
            r.Actor.Post(LiveInput.Closed(LineSignal.LineDropped));
            var result = await r.Run.WaitAsync(TimeSpan.FromSeconds(5));
            var emitted = (await Until(r.Live, o => o.Kind == OutputKind.Ended)).Outcome!;
            bool lost = mode is "voice" or "stop";
            bool stop = activeStop || mode == "stop";
            bool Safe(CallOutcome o) => o.StopRequested == stop && o.CallBack == (!lost && !stop) &&
                o.Answer == (stop ? DialerAnswer.StopCalling : lost ? DialerAnswer.NoCallBack : DialerAnswer.CallBack);
            bool Matches(LiveOutcome o) => Safe(o.Call) && o.ReviewHold == lost &&
                o.HoldReasons.Count(s => s == "unconsumed_speech") == (lost ? 1 : 0);
            Check.True((activeStop ? "A.V7 active Stop wins: " : "A.V7 lost reconnect speech blocks follow-up: ") + mode,
                Matches(result) && Matches(emitted) && Safe(r.Call.Runtime.Outcome()), result.Call.Answer + " hold=" + result.ReviewHold);
        }
        finally { await r.Finish(); }
    }

    static async Task EndInsideStopWindow(string end)
    {
        var r = new Rig(false);
        try
        {
            var oldLane = await Until(r.Opened, _ => true);
            r.Frames(8, true);
            r.Frames(15, false);
            await Until(oldLane.Sent, c => c.Kind == EarCommandKind.StreamEnd);
            r.Frames(20, false);
            await Until(r.Ear, c => c.Kind == EarCommandKind.Turn && c.Turn!.Outcome == "no_words");
            var replacement = await Until(r.Opened, _ => true);
            if (end == "stopBeforeEnd")
            {
                oldLane.Heard(EarEventKind.Final, "Stop calling me.");
                await Until(r.Live, o => o.Kind == OutputKind.Heard && o.Text == "Stop stop");
            }
            if (end == "outage")
            {
                replacement.FatalClose();
                var goodbye = await Until(r.Live, o => o.Kind == OutputKind.Play && o.Prompt == LiveCall.OutageLine);
                r.Actor.Post(LiveInput.Played(goodbye.Token));
            }
            else r.Actor.Post(LiveInput.Closed(end == "hangUp" ? LineSignal.CallerHungUp : LineSignal.LineDropped));
            var outcome = await r.Run.WaitAsync(TimeSpan.FromSeconds(5));
            bool safe = end == "stopBeforeEnd"
                ? outcome.Call.Answer == DialerAnswer.StopCalling
                : !outcome.Call.CallBack && outcome.ReviewHold && outcome.HoldReasons.Contains("unconsumed_speech");
            Check.True("A.V1 a call ending inside the old socket's Stop window cannot authorize follow-up: " + end, safe,
                outcome.Call.Answer + " hold=" + outcome.ReviewHold);
        }
        finally { await r.Finish(); }
    }

    static async Task UnvoicedFrameQueuedAtEnd()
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
            await Until(r.Opened, _ => true);
            r.Actor.Post(LiveInput.Closed(LineSignal.LineDropped));
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            r.Frames(1, false);
            release.SetResult();
            var outcome = await r.Run.WaitAsync(TimeSpan.FromSeconds(5));
            Check.True("A.V2 an unvoiced frame queued at a normal end keeps CallBack", outcome.Call.CallBack && !outcome.ReviewHold,
                outcome.Call.Answer + " " + string.Join(",", outcome.HoldReasons));
        }
        finally
        {
            release.TrySetResult();
            await r.Finish();
        }
    }

    static async Task WatchdogWhileMicStreamsSilence()
    {
        var r = new Rig(true);
        try
        {
            await Until(r.Live, o => o.Kind == OutputKind.Play);
            Interlocked.Exchange(ref r.Time.Ms, 5000);
            r.Frames(1, false);
            var outcome = await r.Run.WaitAsync(TimeSpan.FromSeconds(5));
            Check.True("A.V3 a watchdog end while the mic streams silence keeps CallBack", outcome.Watchdog && outcome.Call.CallBack && !outcome.ReviewHold,
                outcome.Call.Answer + " " + string.Join(",", outcome.HoldReasons));
        }
        finally { await r.Finish(); }
    }
}
