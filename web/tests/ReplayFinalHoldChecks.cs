using Machines;

namespace SalesLive.Tests;

static partial class ActorChecks
{
    static async Task ReplayFinalHold()
    {
        const string stop = "Stop calling me.";
        foreach (int cap in new[] { 1000, 30000 })
        foreach (bool rotate in new[] { false, true })
        foreach (string mode in new[] { "discarded", "discarded-empty", "fresh-stop", "stale-stop", "quiet" })
        {
            var r = new Rig(false, earOptions: new EarOptions { MaxTurnMs = cap });
            try
            {
                var old = await Until(r.Opened, _ => true);
                r.Frames(35, true);
                r.Frames(15, false);
                await Acknowledged(old);
                if (mode is "discarded" or "discarded-empty" or "fresh-stop")
                {
                    old.Heard(EarEventKind.Final, stop);
                    await Until(r.Ear, c => c.Kind == EarCommandKind.Caption && c.Flag && c.Text == stop);
                }

                if (rotate) old.GoAway();
                else
                {
                    old.Heard(EarEventKind.Closed);
                    await old.Retired.Task.WaitAsync(TimeSpan.FromSeconds(5));
                    Interlocked.Exchange(ref r.Time.Ms, 250);
                    r.Actor.Post(LiveInput.Played(0));
                }
                var fresh = await Until(r.Opened, _ => true);
                await Acknowledged(fresh);
                if (rotate) await old.Retired.Task.WaitAsync(TimeSpan.FromSeconds(5));
                if (mode == "stale-stop") old.Heard(EarEventKind.Final, stop);
                if (mode == "discarded-empty") fresh.Heard(EarEventKind.Final, "");
                if (mode == "fresh-stop")
                {
                    fresh.Heard(EarEventKind.Final, stop);
                    await Until(r.Ear, c => c.Kind == EarCommandKind.Caption && c.Flag && c.Text == stop);
                }

                r.Frames(20, false);
                var turn = (await Until(r.Ear, c => c.Kind == EarCommandKind.Turn)).Turn!;
                Interlocked.Exchange(ref r.Time.Ms, 4200);
                r.Actor.Post(LiveInput.Closed(LineSignal.LineDropped));
                var result = await r.Run.WaitAsync(TimeSpan.FromSeconds(5));
                var emitted = (await Until(r.Live, o => o.Kind == OutputKind.Ended)).Outcome!;
                var runtime = r.Call.Runtime.Outcome();
                bool stopped = mode == "fresh-stop";
                bool discarded = mode is "discarded" or "discarded-empty";
                bool callback = !stopped && !discarded;
                var expected = stopped ? DialerAnswer.StopCalling : callback ? DialerAnswer.CallBack : DialerAnswer.NoCallBack;
                bool Match(CallOutcome c) => c.Answer == expected && c.StopRequested == stopped && c.CallBack == callback;
                Check.True($"A.R2 replay final cap={cap} rotate={rotate} {mode}",
                    Match(result.Call) && Match(emitted.Call) && Match(runtime) &&
                    emitted.ReviewHold == result.ReviewHold && (stopped || result.ReviewHold == discarded) &&
                    (stopped || result.HoldReasons.Contains("unconsumed_speech") == discarded) &&
                    (stopped ? turn.Text == stop : turn.Text == null),
                    $"{turn.Outcome} returned={result.Call.Answer} emitted={emitted.Call.Answer} runtime={runtime.Answer} hold={result.ReviewHold}");

                async Task Acknowledged(Session source)
                {
                    await Until(source.Sent, c => c.Kind == EarCommandKind.StreamEnd);
                    source.Heard(EarEventKind.Interim, ".");
                    await Until(r.Ear, c => c.Kind == EarCommandKind.Caption && c.Text == ".");
                }
            }
            finally { await r.Finish(); }
        }
    }
}
