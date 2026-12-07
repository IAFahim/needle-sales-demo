using System;
using P = Machines.PickupSm.EventId;
using C = Machines.ClosingSm.EventId;

namespace Machines
{
    public static class CallFlowChecks
    {
        static CallFlow Open(bool admt = false)
        {
            var f = new CallFlow(admt);
            f.PickupEvent(P.PERSON_SPEAKS);
            return f;
        }

        static void Advance(CallFlow f, int count)
        {
            for (int i = 0; i < count; ++i) f.PlaybackDone(f.PlaybackToken);
        }

        public static void Run(Action<string,string,string> check)
        {
            void Assert(string name, bool ok) => check("Flow." + name, ok.ToString(), "True");
            foreach (bool admt in new[] { false, true })
            {
                int parts = admt ? 7 : 6;
                for (int i = 0; i < parts; ++i)
                {
                    var f = Open(admt);
                    Advance(f, i);
                    long original = f.PlaybackToken;
                    f.BargeIn();
                    f.BargeIn();
                    f.PlaybackDone(original);
                    bool waiting = f.SegmentIndex == i && f.PlaybackToken == 0 && !f.PreambleComplete;
                    f.CallerDone();
                    long replay = f.PlaybackToken;
                    f.CallerDone();
                    f.PlaybackDone(original);
                    f.PlaybackDone(0);
                    bool unchanged = f.SegmentIndex == i && replay != 0 && replay != original && f.PlaybackToken == replay;
                    f.PlaybackDone(replay);
                    f.PlaybackDone(replay);
                    bool single = f.SegmentIndex == i + 1 && f.PreambleComplete == (i + 1 == parts);
                    Advance(f, parts - i - 1);
                    Assert($"replay {i}/{parts}", waiting && unchanged && single && f.Stage == CallStage.ConsentBoundary
                        && f.PlaybackToken == 0 && f.PreambleComplete && !f.StopRequested && !f.CallBack);
                    foreach (bool talking in new[] { false, true })
                    {
                        var end = Open(admt);
                        Advance(end, i);
                        var stale = end.PlaybackToken;
                        if (talking) end.BargeIn();
                        end.Stop();
                        end.PlaybackDone(stale);
                        end.CallerDone();
                        bool suppressed = end.Stage == CallStage.Closing && end.ClosingState == ClosingSm.StateId.ACKNOWLEDGINGSTOP;
                        end.HangUp();
                        end.Stop();
                        end.PlaybackDone(stale);
                        Assert($"stop {i}/{parts} talking={talking}", suppressed && end.Stage == CallStage.Ended
                            && end.StopRequested && !end.CallBack && !end.PreambleComplete && end.PlaybackToken == 0);
                        end = Open(admt);
                        Advance(end, i);
                        stale = end.PlaybackToken;
                        if (talking) end.BargeIn();
                        end.HangUp();
                        end.PlaybackDone(stale);
                        end.CallerDone();
                        Assert($"hangup {i}/{parts} talking={talking}", end.Stage == CallStage.Ended
                            && !end.StopRequested && !end.CallBack && !end.PreambleComplete && end.PlaybackToken == 0);
                    }
                }
            }
            var a = Open();
            var b = Open();
            b.PlaybackDone(a.PlaybackToken);
            Assert("other session cannot acknowledge", b.SegmentIndex == 0 && b.PlaybackToken != a.PlaybackToken);
            for (int i = 0; i < 3; ++i) { b.BargeIn(); b.CallerDone(); }
            Assert("interruption budget ends without continuing", b.Stage == CallStage.Closing
                && b.ClosingState == ClosingSm.StateId.HANGINGUP && !b.CallBack && !b.PreambleComplete && b.PlaybackToken == 0);
            b.ClosingEvent(C.CALL_ENDED);
            Assert("aborted session ends", b.Stage == CallStage.Ended && !b.CallBack && !b.StopRequested);
            Advance(a, 6);
            a.PickupEvent(P.PERSON_SPEAKS);
            a.ClosingEvent(C.CALLEE_YES);
            a.PlaybackDone(0);
            Assert("completion is not consent", a.Stage == CallStage.ConsentBoundary && !a.CallBack);
            a.Stop();
            Assert("stop at boundary", a.StopRequested && a.ClosingState == ClosingSm.StateId.ACKNOWLEDGINGSTOP && !a.CallBack);
            var terminal = new CallFlow();
            terminal.PickupEvent(P.RELAY_OPERATOR);
            bool relay = terminal.Stage == CallStage.Pickup && terminal.RelayMode;
            terminal.PickupEvent(P.PERSON_SPEAKS);
            Assert("relay survives handoff", relay && terminal.Stage == CallStage.Disclosures && terminal.RelayMode);
            terminal = new CallFlow();
            terminal.PickupEvent(P.HANGUP);
            terminal.PickupEvent(P.PERSON_SPEAKS);
            Assert("closed pickup cannot reopen", terminal.Stage == CallStage.Ended && terminal.PlaybackToken == 0);
            terminal = new CallFlow();
            terminal.PickupEvent(P.STOP);
            Assert("pickup opt out acknowledged", terminal.Stage == CallStage.Closing && terminal.StopRequested && !terminal.CallBack);
            terminal = new CallFlow();
            for (int i = 0; i < 3; ++i) terminal.PickupEvent(P.SILENCE_TICK);
            bool cb = terminal.CallBack && terminal.ClosingState == ClosingSm.StateId.HANGINGUP;
            terminal.ClosingEvent(C.CALL_ENDED);
            Assert("existing callback retained after closing", cb && terminal.Stage == CallStage.Ended && terminal.CallBack);
            terminal.Stop();
            Assert("late opt out suppresses callback without reopening", terminal.Stage == CallStage.Ended && terminal.StopRequested && !terminal.CallBack);
        }
    }
}
