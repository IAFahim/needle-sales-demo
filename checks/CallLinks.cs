namespace Machines
{
    public enum MiddleOutcome { RanCourse, ReachedBooking, Declined, CallbackAsked, HumanAsked }

    public sealed class UnbuiltMiddleStub
    {
        public enum State { Waiting, RanCourse, ReachedBooking, Declined, CallbackAsked, HumanAsked, StopAsked, NotInterested, CallerHungUp, LineDropped }

        public State Current { get; private set; } = State.Waiting;
        public int Reschedules { get; }
        public bool CallBack { get; }
        public bool RelayMode { get; }
        public bool Ended => Current != State.Waiting;

        public UnbuiltMiddleStub(int reschedules, bool callBack, bool relayMode = false)
        {
            Reschedules = reschedules;
            CallBack = callBack;
            RelayMode = relayMode;
        }

        public void Stop() => Leave(State.StopAsked);
        public void PersonAsked() => Leave(State.HumanAsked);
        public void NotInterested() => Leave(State.NotInterested);
        public void HangUp() => Leave(State.CallerHungUp);
        public void Dropped() => Leave(State.LineDropped);
        public void CallLater() => Leave(State.CallbackAsked);

        public void Scripted(MiddleOutcome outcome)
        {
            switch (outcome)
            {
                case MiddleOutcome.ReachedBooking: Leave(State.ReachedBooking); break;
                case MiddleOutcome.Declined: Leave(State.Declined); break;
                case MiddleOutcome.CallbackAsked: Leave(State.CallbackAsked); break;
                case MiddleOutcome.HumanAsked: Leave(State.HumanAsked); break;
                default: Leave(State.RanCourse); break;
            }
        }

        void Leave(State to)
        {
            if (Current == State.Waiting) Current = to;
        }
    }

    public static class CallLinks
    {
        public static bool DisclosuresAfterPickup(PickupSm p, bool admtRequired, out DisclosuresPlayingSm d)
        {
            d = new DisclosuresPlayingSm();
            if (p.stateId != PickupSm.StateId.READYFOROPENING) return false;
            d.vars.admtRequired = admtRequired;
            d.vars.relayMode = p.vars.relayMode;
            d.Start();
            return true;
        }

        public static bool ClosingAfterDisclosures(DisclosuresPlayingSm d, bool callBack, bool transferAvailable, out ClosingSm c)
        {
            c = new ClosingSm();
            c.vars.callBack = callBack;
            c.vars.relayMode = d.vars.relayMode;
            switch (d.stateId)
            {
                case DisclosuresPlayingSm.StateId.STOPREQUESTED: c.vars.stopAsked = true; break;
                // talked over three times: a polite goodbye rather than hanging up mid-sentence
                case DisclosuresPlayingSm.StateId.COULDNOTFINISH: break;
                case DisclosuresPlayingSm.StateId.NOTINTERESTED: c.vars.notInterested = true; break;
                case DisclosuresPlayingSm.StateId.HUMANASKED: c.vars.humanAsked = true; c.vars.transferAvailable = transferAvailable; break;
                case DisclosuresPlayingSm.StateId.CALLLATER: c.vars.callbackAsked = true; break;
                case DisclosuresPlayingSm.StateId.WRONGPERSON:
                case DisclosuresPlayingSm.StateId.UPSET: c.vars.notInterested = true; break;
                // the lead isn't there but someone is: close politely to them and try the lead again later
                case DisclosuresPlayingSm.StateId.LEADAWAY: c.vars.callBack = true; break;
                case DisclosuresPlayingSm.StateId.CALLERAWAY: c.vars.justHangUp = true; c.vars.callBack = true; break;
                default: return false;
            }
            c.Start();
            return true;
        }

        public static bool MiddleAfterDisclosures(DisclosuresPlayingSm d, bool callBack, out UnbuiltMiddleStub m)
        {
            m = null;
            if (d.stateId != DisclosuresPlayingSm.StateId.COMPLETE) return false;
            m = new UnbuiltMiddleStub(0, callBack, d.vars.relayMode);
            return true;
        }

        public static bool ClosingAfterMiddle(UnbuiltMiddleStub m, bool transferAvailable, out ClosingSm c)
        {
            c = new ClosingSm();
            c.vars.callBack = m.CallBack;
            c.vars.reschedules = m.Reschedules;
            c.vars.transferAvailable = transferAvailable;
            c.vars.relayMode = m.RelayMode;
            switch (m.Current)
            {
                case UnbuiltMiddleStub.State.StopAsked: c.vars.stopAsked = true; break;
                case UnbuiltMiddleStub.State.ReachedBooking: c.vars.appointmentBooked = true; break;
                case UnbuiltMiddleStub.State.CallbackAsked: c.vars.callbackAsked = true; break;
                case UnbuiltMiddleStub.State.HumanAsked: c.vars.humanAsked = true; break;
                case UnbuiltMiddleStub.State.Declined:
                case UnbuiltMiddleStub.State.NotInterested: c.vars.notInterested = true; break;
                case UnbuiltMiddleStub.State.RanCourse: break;
                default: return false;
            }
            c.Start();
            return true;
        }

        public static bool MiddleAfterClosing(ClosingSm c, out UnbuiltMiddleStub m)
        {
            m = null;
            if (c.stateId != ClosingSm.StateId.BACKTOBOOKING) return false;
            m = new UnbuiltMiddleStub(c.vars.reschedules, c.vars.callBack, c.vars.relayMode);
            return true;
        }
    }
}
