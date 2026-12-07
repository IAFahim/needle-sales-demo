namespace Machines
{
    public static class Stages
    {
        public static bool ClosingAfterPickup(PickupSm p, out ClosingSm c, bool transferAvailable = false)
        {
            c = new ClosingSm();
            c.vars.callBack = p.vars.callBack;
            c.vars.relayMode = p.vars.relayMode;
            switch (p.stateId)
            {
                case PickupSm.StateId.STOPCALLING: c.vars.stopAsked = true; break;
                case PickupSm.StateId.NOTINTERESTED: c.vars.notInterested = true; break;
                case PickupSm.StateId.HUMANASKED: c.vars.humanAsked = true; c.vars.transferAvailable = transferAvailable; break;
                case PickupSm.StateId.LEFTMESSAGE:
                case PickupSm.StateId.CALLBACKLATER:
                case PickupSm.StateId.DONOTCALLBACK: c.vars.justHangUp = true; break;
                default: return false;
            }
            c.Start();
            return true;
        }
    }
}
