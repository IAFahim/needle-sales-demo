using System;
using SalesVoice;
using P = Machines.PickupSm.EventId;

namespace Machines
{
    public static class VoiceFlowChecks
    {
        public static void Run(Action<string, string, string> check)
        {
            void Test(string name, bool condition) =>
                check("VF " + name, condition ? "true" : "false", "true");

            var active = new VoiceFlow(admtRequired: true);
            active.PickupEvent(P.PERSON_SPEAKS);
            for (int i = 0; i < 7; i++)
            {
                active.Hear(VoiceEvent.Acknowledge);
                Test("backchannel grants no delivery " + i, active.SegmentIndex == i);
                active.PlaybackDone(active.PlaybackToken);
            }
            Test("all delivered segments unlock identity only",
                active.Path?.Current == OfflineSalesPath.Stage.Identity);
            active.Hear(VoiceEvent.Acknowledge);
            Test("model label grants no identity", active.Path.Current == OfflineSalesPath.Stage.Identity);
            active.Hear(VoiceEvent.Cancel);
            active.Hear(VoiceEvent.Acknowledge);
            Test("cancel is terminal", active.Disposition == VoiceDisposition.Cancelled &&
                active.Path.Current == OfflineSalesPath.Stage.Cancelled);
            active.Hear(VoiceEvent.Stop);
            Test("late stop still suppresses callback", active.StopRequested && !active.CallBack);

            var uncertain = new VoiceFlow();
            uncertain.PickupEvent(P.PERSON_SPEAKS);
            long stale = uncertain.PlaybackToken;
            uncertain.Hear(VoiceEvent.Pending);
            Test("partial keeps playback receipt", uncertain.PlaybackToken == stale);
            uncertain.Hear(VoiceEvent.Unclear);
            uncertain.PlaybackDone(stale);
            Test("clarification invalidates interrupted receipt",
                uncertain.Disposition == VoiceDisposition.Clarify && uncertain.SegmentIndex == 0);
            uncertain.CallerDone();
            uncertain.Hear(VoiceEvent.Unclear);
            uncertain.PlaybackDone(uncertain.PlaybackToken);
            Test("second unknown reaches safe review, not identity",
                uncertain.Stage == CallStage.Ended && uncertain.Path == null &&
                uncertain.Disposition == VoiceDisposition.ManualReview);

            var disconnected = new VoiceFlow();
            disconnected.PickupEvent(P.PERSON_SPEAKS);
            while (disconnected.PlaybackToken != 0) disconnected.PlaybackDone(disconnected.PlaybackToken);
            var prompt = disconnected.Path.Prompt;
            disconnected.HangUp();
            disconnected.Path.Identity(prompt, OfflineSalesPath.IdentityResult.IndependentlyVerified);
            Test("disconnect invalidates trusted evidence from a previous prompt",
                disconnected.Stage == CallStage.Ended && disconnected.Path.Current == OfflineSalesPath.Stage.NoSale);

            var possibleOptOut = new VoiceFlow();
            possibleOptOut.PickupEvent(P.PERSON_SPEAKS);
            long interrupted = possibleOptOut.PlaybackToken;
            possibleOptOut.Hear(new VoiceDecision(VoiceEvent.Unclear, "confirm_target"));
            possibleOptOut.PlaybackDone(interrupted);
            Test("unresolved opt-out goes to review without advancing or labelling DNC",
                possibleOptOut.Stage == CallStage.Ended && possibleOptOut.Path == null &&
                !possibleOptOut.StopRequested && possibleOptOut.Disposition == VoiceDisposition.ManualReview);

            var reviewHold = new VoiceFlow();
            reviewHold.Hear(new VoiceDecision(VoiceEvent.Unclear, "asr_quality"));
            reviewHold.HangUp();
            Test("unresolved finalized voice holds any callback without claiming opt-out",
                reviewHold.ReviewHold && !reviewHold.CallBack && !reviewHold.StopRequested);
            var quietTimeout = new VoiceFlow();
            for (int i = 0; i < 3; i++) quietTimeout.PickupEvent(P.SILENCE_TICK);
            Test("trusted silent transport timeout is not a model review hold",
                quietTimeout.CallBack && !quietTimeout.ReviewHold && !quietTimeout.StopRequested);

            var closingCancel = new VoiceFlow();
            for (int i = 0; i < 3; i++) closingCancel.PickupEvent(P.SILENCE_TICK);
            closingCancel.Hear(VoiceEvent.Cancel);
            Test("late cancellation blocks pending callback without claiming external cancellation",
                closingCancel.Stage == CallStage.Closing && closingCancel.ReviewHold &&
                !closingCancel.CallBack && !closingCancel.StopRequested);
            var endedCancel = new VoiceFlow();
            for (int i = 0; i < 3; i++) endedCancel.PickupEvent(P.SILENCE_TICK);
            endedCancel.HangUp();
            endedCancel.Hear(VoiceEvent.Cancel);
            Test("cancellation after hangup cannot reopen call or allow callback",
                endedCancel.Stage == CallStage.Ended && endedCancel.ReviewHold && !endedCancel.CallBack);

            Fuzz(Test);
        }

        static void Fuzz(Action<string, bool> test)
        {
            const int count = 2048;
            var rng = new Random(730123);
            var signals = new[] { VoiceEvent.Pending, VoiceEvent.Acknowledge, VoiceEvent.Unclear,
                VoiceEvent.Repeat, VoiceEvent.Stop, VoiceEvent.Cancel, VoiceEvent.Decline, VoiceEvent.Human };
            bool invariant = true;
            for (int n = 0; n < count && invariant; n++)
            {
                var session = new VoiceFlow(admtRequired: n % 2 == 0);
                session.PickupEvent(P.PERSON_SPEAKS);
                long oldToken = 0;
                bool optedOut = false;
                for (int t = 0; t < 22 && invariant; t++)
                {
                    switch (rng.Next(9))
                    {
                        case 0: oldToken = session.PlaybackToken; session.PlaybackDone(oldToken); break;
                        case 1: session.PlaybackDone(oldToken); break;
                        case 2: session.CallerDone(); break;
                        case 3: session.BargeIn(); break;
                        default:
                            var signal = signals[rng.Next(signals.Length)];
                            optedOut |= signal == VoiceEvent.Stop;
                            session.Hear(signal);
                            break;
                    }

                    invariant &= !optedOut || (session.StopRequested && !session.CallBack);
                    invariant &= session.Path == null || session.PreambleComplete;
                    invariant &= session.Path?.Current != OfflineSalesPath.Stage.SimulatedRequest;
                }
            }
            test(count + " seeded multi-turn playback and voice interleavings", invariant);
        }
    }
}
