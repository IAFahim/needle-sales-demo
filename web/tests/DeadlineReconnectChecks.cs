namespace SalesLive.Tests;

static partial class ActorChecks
{
    public static async Task DeadlineAndReconnect()
    {
        foreach (int nextInputLateMs in new[] { 5, 20 }) await WatchdogEndJudgedAtItsDeadline(nextInputLateMs);
        TurnOpenedDuringReconnectReplaysWithinTurnCap();
    }

    static async Task WatchdogEndJudgedAtItsDeadline(int nextInputLateMs)
    {
        int watchdogAt = new FakePrompts().LengthMs("Pickup.greeting") + LiveCall.WatchdogSlackMs;
        int stopWindowEndsAt = watchdogAt + 10;
        var r = new Rig(true, earOptions: new EarOptions { LateFinalMs = stopWindowEndsAt });
        try
        {
            var old = await Until(r.Opened, _ => true);
            r.Frames(8, true);
            r.Frames(15, false);
            await Until(old.Sent, c => c.Kind == EarCommandKind.StreamEnd);
            r.Frames(20, false);
            await Until(r.Ear, c => c.Kind == EarCommandKind.Turn && c.Turn!.Outcome == "no_words");
            await Until(r.Opened, _ => true);
            Interlocked.Exchange(ref r.Time.Ms, watchdogAt + nextInputLateMs);
            r.Frames(1, false);
            var outcome = await r.Run.WaitAsync(TimeSpan.FromSeconds(5));
            Check.True($"A.V6 a watchdog end inside the Stop window holds when the next input comes {nextInputLateMs} ms after the watchdog",
                outcome.Watchdog && !outcome.Call.CallBack && outcome.ReviewHold && outcome.HoldReasons.Contains("unconsumed_speech"),
                outcome.Call.Answer + " hold=" + outcome.ReviewHold);
        }
        finally { await r.Finish(); }
    }

    static void TurnOpenedDuringReconnectReplaysWithinTurnCap()
    {
        var options = new EarOptions();
        var r = new EarRig(options);
        r.Event(EarEventKind.Closed);
        r.Frames(10, true);
        r.Frames(1600, false);
        r.Event(EarEventKind.Ready, session: 2);
        int turnCapFrames = options.MaxTurnMs / options.FrameMs;
        Check.True("E.16 a turn opened during a reconnect replays no more than the turn cap",
            r.AudioFrames(2) <= turnCapFrames, $"replayed={r.AudioFrames(2)} cap={turnCapFrames}");
    }
}
