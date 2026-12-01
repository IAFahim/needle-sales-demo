// Hand-written glue for the split Pickup. Not generated; the simulators can't show it.
// It runs one small machine at a time, passes the call on when that machine ends
// in a To... or PassUp state, and lets CallFlowSm say what runs next.
using System;
using System.Collections.Generic;

namespace Machines
{
    public enum Ev
    {
        AGENT_HEARD, BEEP, BOT_DETECTED, BUSINESS_GREETING, CALLER_DONE, GOODBYE_DONE,
        HANGUP, HELLO_REPEATED, LEAD_CONFIRMED, LEAD_FETCHING, LEAD_UNAVAILABLE,
        MACHINE_GREETING, MESSAGE_DONE, NOT_IN_SERVICE, PERSON_SPEAKS, PICKUP_TIMEOUT,
        RELAY_OPERATOR, SCREENER_DECLINED, SCREENER_PROMPT, SILENCE_TICK,
        SPEECH_AT_PICKUP, STOP, UNREACHABLE, WRONG_NUMBER,
    }

    public class PickupCall
    {
        public CallFlowSm flow = new CallFlowSm();
        public AnswerSm answer = new AnswerSm();
        public VoicemailSm voicemail = new VoicemailSm();
        public ScreenerSm screener = new ScreenerSm();
        public GatekeeperSm gatekeeper = new GatekeeperSm();
        public readonly Vars vars;
        public PickupCall() { vars = new Vars(this); }

        // An end state like TOONEWAYAUDIO or READYFOROPENING maps to the CallFlowSm event TO_ONE_WAY_AUDIO or READY_FOR_OPENING.
        static readonly Dictionary<string, CallFlowSm.EventId> handOffs = new Dictionary<string, CallFlowSm.EventId>();
        static PickupCall()
        {
            foreach (CallFlowSm.EventId e in Enum.GetValues(typeof(CallFlowSm.EventId)))
                handOffs[e.ToString().Replace("_", "")] = e;
        }

        public void Start() { flow.Start(); StartActive(); }  // Answer never ends on start

        public void DispatchEvent(Ev e)
        {
            string after;
            switch (flow.stateId)
            {
                case CallFlowSm.StateId.ANSWER: if (Enum.TryParse(e.ToString(), out AnswerSm.EventId a)) answer.DispatchEvent(a); after = answer.stateId.ToString(); break;
                case CallFlowSm.StateId.VOICEMAIL: if (Enum.TryParse(e.ToString(), out VoicemailSm.EventId v)) voicemail.DispatchEvent(v); after = voicemail.stateId.ToString(); break;
                case CallFlowSm.StateId.SCREENER: if (Enum.TryParse(e.ToString(), out ScreenerSm.EventId s)) screener.DispatchEvent(s); after = screener.stateId.ToString(); break;
                case CallFlowSm.StateId.GATEKEEPER: if (Enum.TryParse(e.ToString(), out GatekeeperSm.EventId g)) gatekeeper.DispatchEvent(g); after = gatekeeper.stateId.ToString(); break;
                default: return; // the call has ended
            }
            if (after == "PASSUP") Flow(Enum.Parse<CallFlowSm.EventId>(e.ToString()));
            else if (handOffs.TryGetValue(after, out var h)) Flow(h);
        }

        // A machine can end the moment it starts (Voicemail when voicemail isn't allowed), so keep passing on.
        void Flow(CallFlowSm.EventId e)
        {
            flow.DispatchEvent(e);
            StartActive();
            if (handOffs.TryGetValue(stateId, out var next) && stateId != flow.stateId.ToString()) Flow(next);
        }

        // Start (or restart) the machine CallFlowSm now points at, at the place it chose.
        void StartActive()
        {
            int at = flow.vars.startAt;
            switch (flow.stateId)
            {
                case CallFlowSm.StateId.ANSWER:
                    answer.vars.startAt = at; answer.vars.askedForLead = gatekeeper.vars.askedForLead; answer.Start(); break;
                case CallFlowSm.StateId.VOICEMAIL:
                    voicemail.vars.startAt = at; voicemail.Start(); break;
                case CallFlowSm.StateId.SCREENER:
                    screener.Start(); break;
                case CallFlowSm.StateId.GATEKEEPER:
                    gatekeeper.vars.startAt = at; gatekeeper.Start(); break;
            }
        }

        // The state a person would see: the running small machine's, or the end.
        public string stateId => flow.stateId switch
        {
            CallFlowSm.StateId.ANSWER => answer.stateId.ToString(),
            CallFlowSm.StateId.VOICEMAIL => voicemail.stateId.ToString(),
            CallFlowSm.StateId.SCREENER => screener.stateId.ToString(),
            CallFlowSm.StateId.GATEKEEPER => gatekeeper.stateId.ToString(),
            _ => flow.stateId.ToString(),
        };
        public override string ToString() => stateId;

        // One place to read and set the variables that now live in five machines.
        public class Vars
        {
            readonly PickupCall c;
            public Vars(PickupCall c) { this.c = c; }
            public bool inbound { get => c.answer.vars.inbound; set => c.answer.vars.inbound = value; }
            public bool voicemailAllowed { get => c.voicemail.vars.voicemailAllowed; set => c.voicemail.vars.voicemailAllowed = value; }
            public bool relayMode => c.answer.vars.relayMode;
            public bool pickedUpDuringMessage => c.voicemail.vars.pickedUpDuringMessage;
            public int messageRestarts => c.voicemail.vars.messageRestarts;
            public int screenerBeeps => c.screener.vars.screenerBeeps;
            public int leadWaits => c.gatekeeper.vars.leadWaits;
            public bool callBack => c.flow.vars.callBack;
            public bool numberDead => c.flow.vars.numberDead;
        }
    }
}
