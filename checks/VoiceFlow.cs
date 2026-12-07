using SalesVoice;

namespace Machines
{
    public enum VoiceDisposition { None, Clarify, ManualReview, Stopped, Declined, Cancelled }

    public sealed class VoiceFlow
    {
        readonly CallFlow flow;
        public CallStage Stage => flow.Stage;
        public long PlaybackToken => flow.PlaybackToken;
        public int SegmentIndex => flow.SegmentIndex;
        public bool PreambleComplete => flow.PreambleComplete;
        public bool StopRequested => flow.StopRequested;
        public bool ReviewHold { get; private set; }
        public bool CallBack => !ReviewHold && flow.CallBack && Disposition is not
            (VoiceDisposition.ManualReview or VoiceDisposition.Declined or VoiceDisposition.Cancelled or VoiceDisposition.Stopped);
        public PickupSm.StateId PickupState => flow.PickupState;
        public ClosingSm.StateId ClosingState => flow.ClosingState;
        public bool RelayMode => flow.RelayMode;
        public int SegmentCount => flow.SegmentCount;
        public OfflineSalesPath Path { get; private set; }
        public VoiceDisposition Disposition { get; private set; }

        bool clarifyAsked;
        CallStage observedStage;

        public VoiceFlow(bool admtRequired = false, bool inbound = false, bool voicemailAllowed = false)
        {
            flow = new CallFlow(admtRequired, inbound, voicemailAllowed);
            observedStage = flow.Stage;
        }

        public void PickupEvent(PickupSm.EventId signal)
        {
            if (signal == PickupSm.EventId.STOP) { Hear(VoiceEvent.Stop); return; }
            if (signal == PickupSm.EventId.HANGUP) { HangUp(); return; }
            flow.PickupEvent(signal);
        }

        public void ClosingEvent(ClosingSm.EventId signal)
        {
            if (signal == ClosingSm.EventId.STOP) { Hear(VoiceEvent.Stop); return; }
            if (signal == ClosingSm.EventId.HANGUP) { HangUp(); return; }
            flow.ClosingEvent(signal);
        }

        public void CallerDone() => flow.CallerDone();
        public void BargeIn() => flow.BargeIn();

        public void HangUp()
        {
            flow.HangUp();
            Path?.HangUp();
        }

        public void PlaybackDone(long playbackToken)
        {
            flow.PlaybackDone(playbackToken);
            if (flow.Stage == CallStage.ConsentBoundary && flow.PreambleComplete && Path == null)
                Path = new OfflineSalesPath(disclosuresDelivered: true);
        }

        public void Hear(VoiceDecision decision) => Hear(decision.Event, decision.RequiresSafetyReview);

        public void Hear(VoiceEvent signal) => Hear(signal, false);

        internal void ReviewUrgentInquiry()
        {
            if (StopRequested) return;
            ReviewHold = true;
            if (flow.Stage != CallStage.Ended) End(VoiceDisposition.ManualReview, OfflineSalesPath.Signal.Human);
        }

        void Hear(VoiceEvent signal, bool requiresSafetyReview)
        {
            if (signal == VoiceEvent.Unclear && !StopRequested) ReviewHold = true;
            if (requiresSafetyReview) signal = VoiceEvent.Human;
            if (signal == VoiceEvent.Pending) return;
            if (signal == VoiceEvent.Cancel && flow.Stage is CallStage.Closing or CallStage.Ended && !StopRequested)
            {
                ReviewHold = true;
                return;
            }
            if (signal == VoiceEvent.Stop)
            {
                flow.Stop();
                Path?.Hear(Path.Prompt, OfflineSalesPath.Signal.Stop, final: true);
                Disposition = VoiceDisposition.Stopped;
                return;
            }

            if (Disposition == VoiceDisposition.Stopped ||
                Disposition == VoiceDisposition.Cancelled ||
                Disposition == VoiceDisposition.Declined ||
                Disposition == VoiceDisposition.ManualReview ||
                flow.Stage == CallStage.Ended || flow.Stage == CallStage.Closing)
                return;

            if (observedStage != flow.Stage)
            {
                observedStage = flow.Stage;
                clarifyAsked = false;
                Disposition = VoiceDisposition.None;
            }

            switch (signal)
            {
                case VoiceEvent.Acknowledge: return;
                case VoiceEvent.Decline:
                    End(VoiceDisposition.Declined, OfflineSalesPath.Signal.Decline);
                    return;
                case VoiceEvent.Cancel:
                    End(VoiceDisposition.Cancelled, OfflineSalesPath.Signal.Cancel);
                    return;
                case VoiceEvent.Human:
                case VoiceEvent.IdentityQuestion:
                case VoiceEvent.DncPolicy:
                case VoiceEvent.ServiceIssue:
                case VoiceEvent.Sensitive:
                case VoiceEvent.Unlawful:
                    End(VoiceDisposition.ManualReview, OfflineSalesPath.Signal.Human);
                    return;
                case VoiceEvent.Repeat:
                case VoiceEvent.Unclear:
                default:
                    if (clarifyAsked) End(VoiceDisposition.ManualReview, OfflineSalesPath.Signal.Human);
                    else
                    {
                        clarifyAsked = true;
                        Disposition = VoiceDisposition.Clarify;
                        if (flow.Stage == CallStage.Disclosures) flow.BargeIn();
                    }
                    return;
            }
        }

        void End(VoiceDisposition disposition, OfflineSalesPath.Signal signal)
        {
            flow.HangUp();
            Path?.Hear(Path.Prompt, signal, final: true);
            Disposition = disposition;
        }
    }
}
