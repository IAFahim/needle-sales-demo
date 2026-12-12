namespace Machines
{
    public enum MiddleOutcome { RanCourse, ReachedBooking, Declined, CallbackAsked, HumanAsked }

    public sealed class UnbuiltMiddleStub
    {
        public enum State { Waiting, RanCourse, ReachedBooking, Declined, CallbackAsked, HumanAsked, StopAsked, NotInterested, CallerHungUp }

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
        // ---- Pickup -> Opening -> Qualify -> (middle) -> Closing: the linked call since the role-play fixes.
        public static bool OpeningAfterPickup(PickupSm p, out OpeningSm o)
        {
            o = new OpeningSm();
            if (p.stateId != PickupSm.StateId.READYFOROPENING) return false;
            o.vars.relayMode = p.vars.relayMode;
            o.Start();
            return true;
        }

        public static bool QualifyAfterOpening(OpeningSm o, out QualifySm q)
        {
            q = new QualifySm();
            if (o.stateId != OpeningSm.StateId.OPENINGDONE) return false;
            q.vars.relayMode = o.vars.relayMode;
            q.Start();
            return true;
        }

        public static bool MiddleAfterQualify(QualifySm q, bool callBack, out UnbuiltMiddleStub m)
        {
            m = null;
            if (q.stateId != QualifySm.StateId.QUALIFIED) return false;
            m = new UnbuiltMiddleStub(0, callBack, q.vars.relayMode);
            return true;
        }

        // A caller who is not suitable (renter, another utility, credit, bill, behind on bills) gets the not-interested close: polite, no call back.
        // Wrong person and still unclear get the plain polite close and keep the call back. No answer just hangs up.
        public static bool ClosingAfterOpening(OpeningSm o, bool transferAvailable, out ClosingSm c)
        {
            c = new ClosingSm();
            c.vars.callBack = o.vars.callBack;
            c.vars.relayMode = o.vars.relayMode;
            switch (o.stateId)
            {
                case OpeningSm.StateId.STOPREQUESTED: c.vars.stopAsked = true; break;
                case OpeningSm.StateId.NOTINTERESTED:
                case OpeningSm.StateId.NOTHOMEOWNER:
                case OpeningSm.StateId.NOUTILITY:
                case OpeningSm.StateId.CREDITTOOLOW:
                case OpeningSm.StateId.BILLTOOLOW:
                case OpeningSm.StateId.BILLSBEHIND: c.vars.notInterested = true; break;
                case OpeningSm.StateId.HUMANASKED: c.vars.humanAsked = true; c.vars.transferAvailable = transferAvailable; break;
                case OpeningSm.StateId.NOANSWER: c.vars.justHangUp = true; break;
                case OpeningSm.StateId.WRONGPERSON:
                case OpeningSm.StateId.CALLBACKLATER:
                case OpeningSm.StateId.COULDNOTCONFIRM: break;
                default: return false;
            }
            c.Start();
            return true;
        }

        public static bool ClosingAfterQualify(QualifySm q, bool transferAvailable, out ClosingSm c)
        {
            c = new ClosingSm();
            c.vars.callBack = q.vars.callBack;
            c.vars.relayMode = q.vars.relayMode;
            switch (q.stateId)
            {
                case QualifySm.StateId.STOPREQUESTED: c.vars.stopAsked = true; break;
                case QualifySm.StateId.NOTINTERESTED:
                case QualifySm.StateId.NOTHINGTOOFFER:
                case QualifySm.StateId.NOTHOMEOWNER:
                case QualifySm.StateId.NOUTILITY:
                case QualifySm.StateId.CREDITTOOLOW:
                case QualifySm.StateId.BILLTOOLOW:
                case QualifySm.StateId.BILLSBEHIND: c.vars.notInterested = true; break;
                case QualifySm.StateId.HUMANASKED: c.vars.humanAsked = true; c.vars.transferAvailable = transferAvailable; break;
                case QualifySm.StateId.NOANSWER: c.vars.justHangUp = true; break;
                case QualifySm.StateId.COULDNOTCONFIRM:
                case QualifySm.StateId.CALLBACKLATER: break;
                default: return false;
            }
            c.Start();
            return true;
        }

        // ---- Unused since the role-play fixes: the linked call no longer plays the disclosures (see docs/handoff/09-open-items.md).
        // Kept, with their checks, until CallFlow and CallRuntime move to Opening as well.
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
                case DisclosuresPlayingSm.StateId.COULDNOTFINISH: c.vars.justHangUp = true; break;
                case DisclosuresPlayingSm.StateId.NOTINTERESTED: c.vars.notInterested = true; break;
                case DisclosuresPlayingSm.StateId.HUMANASKED: c.vars.humanAsked = true; c.vars.transferAvailable = transferAvailable; break;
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
