using SalesLive.Tests;

var only = args.Length > 0 ? args[0] : null;
var suites = new (string Name, Func<Task> Run)[]
{
    ("mind", () => { MindChecks.Run(); return Task.CompletedTask; }),
    ("loop", () => { LoopChecks.Run(); return Task.CompletedTask; }),
    ("ear", () => { EarChecks.Run(); return Task.CompletedTask; }),
    ("wire", FakeLiveChecks.Run),
    ("actor", ActorChecks.Run),
    ("review", ActorChecks.Review),
    ("review-edges", ActorChecks.ReviewEdges),
    ("review-complete", ActorChecks.DelayedComplete),
    ("review-deadline", ActorChecks.DeadlineAndReconnect),
    ("clock", LoopChecks.RealClock),
};
foreach (var (name, run) in suites)
    if (only == null || only == name) await run();
Console.WriteLine($"{Check.Passed} passed, {Check.Failed} failed");
return Check.Failed == 0 ? 0 : 1;
