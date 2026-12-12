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
        await UnvoicedFrameQueuedAtEnd();
        await WatchdogWhileMicStreamsSilence();
    }

    static async Task ReplayHistory(string mode)
    {
        var r = new Rig(false, earOptions: new EarOptions { MaxTurnMs = 1000 });
        try
        {
            var lane = await Until(r.Opened, _ => true);
            int voiced = mode == "quiet" ? 50 : 51;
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
                r.Frames(20, false);
                await Until(r.Ear, c => c.Turn?.Outcome == "no_words");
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
            bool hold = mode is not ("live" or "quiet");
            bool stop = mode == "stop";
            bool Safe(CallOutcome o) => o.StopRequested == stop && o.CallBack == !hold &&
                o.Answer == (stop ? DialerAnswer.StopCalling : hold ? DialerAnswer.NoCallBack : DialerAnswer.CallBack);
            bool Matches(LiveOutcome o) => Safe(o.Call) && o.ReviewHold == hold &&
                o.HoldReasons.Count(s => s == "unconsumed_speech") == (hold ? 1 : 0);
            Check.True("A.V8 voiced tail missing from replay blocks follow-up: " + mode,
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
