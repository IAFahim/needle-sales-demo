using SalesVoice;

namespace SalesLive.Tests;

static class TurnBoundaryChecks
{
    public static void Run()
    {
        foreach (int offset in new[] { -1, 0, 1 })
        {
            var options = new EarOptions();
            var r = new EarRig(options);
            r.Frames(8, true);
            r.Frames(35, false);
            r.Event(EarEventKind.Ready, session: 2);
            r.Now += options.LateFinalMs + offset;
            r.Event(EarEventKind.Final, "Stop calling me.", session: 1);
            Check.True($"E.13 old Stop at deadline {offset:+0;-0;0} ms without Tick",
                r.Turns.Count == (offset < 0 ? 2 : 1) && !r.Turns[0].HasWords &&
                (offset >= 0 || r.Turns[1].Decision.Event == VoiceEvent.Stop), r.LastTurn);
        }

        var echo = new EarRig();
        echo.Take(echo.Ear.Playback(new PlayingPrompt(1, "Disclosures.segment:1:0", true, "This call is recorded."), echo.Now));
        echo.Frames(20, true);
        echo.Take(echo.Ear.Playback(new PlayingPrompt(2, "Disclosures.segment:2:0", true, "Have a good day."), echo.Now));
        echo.Event(EarEventKind.Interim, "good day");
        Check.True("E.14a a prompt starting mid-turn does not confirm a barge-in", !echo.Of(EarCommandKind.Call).Any());
        echo.Frames(20, true);
        echo.Take(echo.Ear.Playback(null, echo.Now));
        echo.Frames(15, false);
        echo.Event(EarEventKind.Final, "Have a good day.");
        echo.Frames(20, false);
        Check.True("E.14b the mid-turn prompt remains echo even after playback ends",
            echo.Turns.Count == 1 && !echo.Turns[0].HasWords && echo.Turns[0].Decision.Reason == "echo", echo.LastTurn);
    }
}
