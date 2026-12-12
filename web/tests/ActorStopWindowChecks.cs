using Machines;

namespace SalesLive.Tests;

static partial class ActorChecks
{
    public static async Task ReviewEdges()
    {
        foreach (int offset in new[] { -1, 0, 1 })
            foreach (string end in new[] { "line", "complete", "oldClosed", "oldThenOutage", "watchdog", "watchdogSpeech" })
                await EndAtStopDeadline(end, offset);
    }

    static async Task EndAtStopDeadline(string end, int offset)
    {
        bool watchdog = end is "watchdog" or "watchdogSpeech";
        int at = watchdog ? new FakePrompts().LengthMs("Pickup.greeting") + LiveCall.WatchdogSlackMs : 1500 + offset;
        var r = new Rig(watchdog, earOptions: new EarOptions { LateFinalMs = at - offset });
        try
        {
            var old = await Until(r.Opened, _ => true);
            r.Frames(8, true);
            r.Frames(15, false);
            await Until(old.Sent, c => c.Kind == EarCommandKind.StreamEnd);
            r.Frames(20, false);
            await Until(r.Ear, c => c.Kind == EarCommandKind.Turn && c.Turn!.Outcome == "no_words");
            var replacement = await Until(r.Opened, _ => true);
            if (end is "oldClosed" or "oldThenOutage")
            {
                Interlocked.Exchange(ref r.Time.Ms, 1498);
                old.Heard(EarEventKind.Closed);
                old.Heard(EarEventKind.Final, "Stop calling me.");
            }
            Interlocked.Exchange(ref r.Time.Ms, at);
            if (end == "complete") r.Actor.Complete();
            else if (watchdog) r.Frames(1, end == "watchdogSpeech");
            else if (end == "oldThenOutage")
            {
                replacement.FatalClose();
                var bye = await Until(r.Live, o => o.Kind == OutputKind.Play && o.Prompt == LiveCall.OutageLine);
                r.Actor.Post(LiveInput.Played(bye.Token));
            }
            else r.Actor.Post(LiveInput.Closed(LineSignal.LineDropped));

            var result = await r.Run.WaitAsync(TimeSpan.FromSeconds(5));
            var emitted = (await Until(r.Live, o => o.Kind == OutputKind.Ended)).Outcome!;
            bool hold = offset < 0 || end == "watchdogSpeech";
            bool Expected(CallOutcome call) => call.CallBack == !hold && !call.StopRequested &&
                call.Answer == (hold ? DialerAnswer.NoCallBack : DialerAnswer.CallBack);
            bool Matches(LiveOutcome o) => Expected(o.Call) && o.ReviewHold == hold && o.Watchdog == watchdog &&
                o.Outage == (end == "oldThenOutage") && o.HoldReasons.Count(s => s == "unconsumed_speech") == (hold ? 1 : 0);
            Check.True($"A.V4 Stop window deadline {offset:+0;-0;0} ms: {end}",
                Matches(result) && Matches(emitted) && Expected(r.Call.Runtime.Outcome()),
                result.Call.Answer + " hold=" + result.ReviewHold + " watchdog=" + result.Watchdog);
        }
        finally { await r.Finish(); }
    }
}
