using System.Threading;
using P = Machines.PickupSm.EventId;
using D = Machines.DisclosuresPlayingSm.EventId;
using C = Machines.ClosingSm.EventId;

namespace Machines
{
    public enum CallStage { Pickup, Disclosures, ConsentBoundary, Closing, BookingBoundary, Ended }

    public sealed class CallFlow
    {
        static long nextPlayback;
        readonly bool admt;
        PickupSm pickup;
        DisclosuresPlayingSm disclosures;
        ClosingSm closing;
        bool closingStarted, stopped;

        public CallStage Stage { get; private set; }
        public long PlaybackToken { get; private set; }
        public int SegmentIndex => disclosures.vars.segmentIndex;
        public int SegmentCount => disclosures.vars.segmentCount;
        public bool PreambleComplete => disclosures.vars.preambleComplete;
        public bool RelayMode => pickup.vars.relayMode;
        public bool StopRequested => stopped || closing.vars.stopRequested;
        public bool CallBack => !StopRequested && (closingStarted ? closing.vars.callBack : pickup.vars.callBack);
        public PickupSm.StateId PickupState => pickup.stateId;
        public ClosingSm.StateId ClosingState => closing.stateId;

        public CallFlow(bool admtRequired = false, bool inbound = false, bool voicemailAllowed = false)
        {
            admt = admtRequired;
            pickup.vars.inbound = inbound;
            pickup.vars.voicemailAllowed = voicemailAllowed;
            pickup.Start();
        }

        public void PickupEvent(P e)
        {
            if (Stage != CallStage.Pickup || (uint)e >= PickupSm.EventIdCount) return;
            if (e == P.STOP) { Stop(); return; }
            if (e == P.HANGUP) { HangUp(); return; }
            pickup.DispatchEvent(e);
            if (pickup.stateId == PickupSm.StateId.READYFOROPENING)
            {
                Stage = CallStage.Disclosures;
                disclosures.vars.admtRequired = admt;
                disclosures.Start();
                NextPlayback();
            }
            else if (Stages.ClosingAfterPickup(pickup, out closing))
            {
                closingStarted = true;
                Stage = CallStage.Closing;
            }
        }

        public void PlaybackDone(long token)
        {
            if (Stage != CallStage.Disclosures || token == 0 || token != PlaybackToken) return;
            PlaybackToken = 0;
            disclosures.DispatchEvent(D.SEGMENT_DONE);
            if (disclosures.stateId == DisclosuresPlayingSm.StateId.COMPLETE)
                Stage = CallStage.ConsentBoundary;
            else NextPlayback();
        }

        public void BargeIn()
        {
            if (Stage != CallStage.Disclosures || PlaybackToken == 0) return;
            PlaybackToken = 0;
            disclosures.DispatchEvent(D.BARGE_IN);
        }

        public void CallerDone()
        {
            if (Stage != CallStage.Disclosures || disclosures.stateId != DisclosuresPlayingSm.StateId.CALLERTALKING) return;
            disclosures.DispatchEvent(D.CALLER_DONE);
            if (disclosures.stateId == DisclosuresPlayingSm.StateId.COULDNOTFINISH) BeginClose(false);
            else NextPlayback();
        }

        public void Stop()
        {
            if (stopped) return;
            stopped = true;
            PlaybackToken = 0;
            if (Stage == CallStage.Ended) return;
            if (Stage == CallStage.Closing) { ClosingEvent(C.STOP); return; }
            if (Stage == CallStage.Pickup) pickup.DispatchEvent(P.STOP);
            if (Stage == CallStage.Disclosures) disclosures.DispatchEvent(D.STOP);
            BeginClose(true);
        }

        public void HangUp()
        {
            if (Stage == CallStage.Ended) return;
            PlaybackToken = 0;
            if (Stage == CallStage.Pickup) pickup.DispatchEvent(P.HANGUP);
            if (Stage == CallStage.Disclosures) disclosures.DispatchEvent(D.HANGUP);
            if (Stage == CallStage.Closing) closing.DispatchEvent(C.HANGUP);
            Stage = CallStage.Ended;
        }

        public void ClosingEvent(C e)
        {
            if (Stage != CallStage.Closing || (uint)e >= ClosingSm.EventIdCount) return;
            if (e == C.STOP) stopped = true;
            closing.DispatchEvent(e);
            switch (closing.stateId)
            {
                case ClosingSm.StateId.BACKTOBOOKING: Stage = CallStage.BookingBoundary; break;
                case ClosingSm.StateId.AGENTHUNGUP:
                case ClosingSm.StateId.CALLERHUNGUP:
                case ClosingSm.StateId.LINEDROPPED:
                case ClosingSm.StateId.TRANSFERRED: Stage = CallStage.Ended; break;
            }
        }

        void NextPlayback() => PlaybackToken = Interlocked.Increment(ref nextPlayback);

        void BeginClose(bool stop)
        {
            closing = new ClosingSm();
            closing.vars.stopAsked = stop;
            closing.vars.justHangUp = !stop;
            closing.Start();
            closingStarted = true;
            Stage = CallStage.Closing;
        }
    }
}
