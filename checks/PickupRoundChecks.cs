using System;
using P = Machines.PickupSm.EventId;

namespace Machines
{
    public static class PickupRoundChecks
    {
        static string Run(bool inbound, bool voicemail, params P[] events)
        {
            var m = new PickupSm();
            m.vars.inbound = inbound;
            m.vars.voicemailAllowed = voicemail;
            m.Start();
            foreach (var e in events) m.DispatchEvent(e);
            return m.stateId + " cb=" + m.vars.callBack + " pu=" + m.vars.pickedUpDuringMessage + " left=" + m.vars.messageLeft;
        }

        public static void Run(Action<string, string, string> check)
        {
            check("R6.1 picked up during the message, 'hello? hello?', then the machine's beep: no message over them",
                Run(false, true, P.MACHINE_GREETING, P.BEEP, P.HELLO_REPEATED, P.BEEP, P.MESSAGE_DONE),
                "ONEWAYAUDIO cb=False pu=True left=False");
            check("R6.1b the same, then they hear the agent: the opening",
                Run(false, true, P.MACHINE_GREETING, P.BEEP, P.HELLO_REPEATED, P.BEEP, P.AGENT_HEARD),
                "READYFOROPENING cb=False pu=True left=False");
            check("R6.1c a bare beep first, picked up, then a beep: no message over them",
                Run(false, true, P.BEEP, P.HELLO_REPEATED, P.BEEP, P.MESSAGE_DONE),
                "ONEWAYAUDIO cb=False pu=True left=False");
            check("R6.1d never heard: still a call back, not a message",
                Run(false, true, P.MACHINE_GREETING, P.BEEP, P.HELLO_REPEATED, P.BEEP, P.HELLO_REPEATED, P.HELLO_REPEATED),
                "CALLBACKLATER cb=True pu=True left=False");
            check("R6.1e a 'hello? hello?' greeting before the beep still gets a message (R3.7)",
                Run(false, true, P.MACHINE_GREETING, P.HELLO_REPEATED, P.BEEP, P.MESSAGE_DONE),
                "LEFTMESSAGE cb=False pu=True left=True");
            check("R6.1f a sole trader's voicemail beep after 'hello? hello?' still gets a message (R4.3)",
                Run(false, true, P.BUSINESS_GREETING, P.HELLO_REPEATED, P.BEEP, P.MESSAGE_DONE),
                "LEFTMESSAGE cb=False pu=False left=True");
        }
    }
}
