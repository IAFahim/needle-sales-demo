// How one stage hands the call to the next. One machine per stage; this is all the glue.
namespace Machines
{
    public static class Stages
    {
        // After Pickup ends: start Closing, or return false when no Closing is needed
        // (a person is on the line and the opening comes next, or the caller already hung up).
        public static bool ClosingAfterPickup(PickupSm p, out ClosingSm c)
        {
            c = new ClosingSm();
            c.vars.callBack = p.vars.callBack;
            switch (p.stateId)
            {
                case PickupSm.StateId.STOPCALLING: c.vars.stopAsked = true; break;
                case PickupSm.StateId.LEFTMESSAGE:
                case PickupSm.StateId.CALLBACKLATER:
                case PickupSm.StateId.DONOTCALLBACK: c.vars.justHangUp = true; break;
                default: return false; // READYFOROPENING, CALLERHUNGUP, or still running
            }
            c.Start();
            return true;
        }
    }
}
