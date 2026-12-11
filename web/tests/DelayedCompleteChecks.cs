using Machines;

namespace SalesLive.Tests;

static partial class ActorChecks
{
    public static async Task DelayedComplete()
    {
        foreach (int at in new[] { 1499, 1500 })
        {
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var r = new Rig(false, async c =>
            {
                if (c.Turn?.Outcome != "no_words") return;
                entered.TrySetResult();
                await release.Task;
            });
            try
            {
                var old = await Until(r.Opened, _ => true);
                r.Frames(8, true);
                r.Frames(15, false);
                await Until(old.Sent, c => c.Kind == EarCommandKind.StreamEnd);
                r.Frames(20, false);
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                Interlocked.Exchange(ref r.Time.Ms, at);
                r.Actor.Complete();
                Interlocked.Exchange(ref r.Time.Ms, 1501);
                release.SetResult();
                var result = await r.Run.WaitAsync(TimeSpan.FromSeconds(5));
                var emitted = (await Until(r.Live, o => o.Kind == OutputKind.Ended)).Outcome!;
                bool hold = at < 1500;
                bool Expected(CallOutcome call) => call.CallBack == !hold && !call.StopRequested &&
                    call.Answer == (hold ? DialerAnswer.NoCallBack : DialerAnswer.CallBack);
                bool Matches(LiveOutcome o) => Expected(o.Call) && o.ReviewHold == hold &&
                    o.HoldReasons.Count(s => s == "unconsumed_speech") == (hold ? 1 : 0);
                Check.True($"A.V5 Complete at {at} ms before a delayed drain",
                    Matches(result) && Matches(emitted) && Expected(r.Call.Runtime.Outcome()),
                    result.Call.Answer + " hold=" + result.ReviewHold);
            }
            finally
            {
                release.TrySetResult();
                await r.Finish();
            }
        }
    }
}
