using System;
using System.Linq;
using S = Machines.CallerSignal;

namespace Machines
{
    public static class MachineRound2Checks
    {
        static bool SetFlag(ref object vars, Type type, string name, string value)
        {
            var field = type.GetField(name.Trim());
            if (field == null) return false;
            field.SetValue(vars, value == null ? (object)true : int.Parse(value));
            return true;
        }

        static string Missing(string what) => "missing " + what;

        public static string Pk(string setup, params string[] events)
        {
            var m = new PickupSm();
            object v = m.vars;
            foreach (var w in setup.Split(',', StringSplitOptions.RemoveEmptyEntries))
                if (!SetFlag(ref v, typeof(PickupSm.Vars), w, null)) return Missing(w);
            m.vars = (PickupSm.Vars)v;
            m.Start();
            foreach (var e in events)
            {
                if (!Enum.TryParse<PickupSm.EventId>(e, out var id)) return Missing(e);
                m.DispatchEvent(id);
            }
            return m.stateId.ToString();
        }

        public static string Ds(string setup, params string[] events)
        {
            var m = new DisclosuresPlayingSm();
            object v = m.vars;
            foreach (var w in setup.Split(',', StringSplitOptions.RemoveEmptyEntries))
                if (!SetFlag(ref v, typeof(DisclosuresPlayingSm.Vars), w, null)) return Missing(w);
            m.vars = (DisclosuresPlayingSm.Vars)v;
            m.Start();
            foreach (var e in events)
            {
                if (!Enum.TryParse<DisclosuresPlayingSm.EventId>(e, out var id)) return Missing(e);
                m.DispatchEvent(id);
            }
            return m.stateId + " seg=" + m.vars.segmentIndex + " barge=" + m.vars.bargeInCount;
        }

        public static string Cs(string setup, params string[] events)
        {
            var m = new ClosingSm();
            object v = m.vars;
            foreach (var w in setup.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = w.Split('=');
                if (!SetFlag(ref v, typeof(ClosingSm.Vars), kv[0], kv.Length > 1 ? kv[1] : null)) return Missing(kv[0]);
            }
            m.vars = (ClosingSm.Vars)v;
            m.Start();
            foreach (var e in events)
            {
                if (!Enum.TryParse<ClosingSm.EventId>(e, out var id)) return Missing(e);
                m.DispatchEvent(id);
            }
            return ClosingGapChecks.Show(m) + " wait=" + m.vars.waitMs;
        }

        public static string Plays(CallRuntime rt) =>
            string.Join(",", rt.Trace.Where(s => s.Kind == StepKind.Play).Select(s => s.What.Substring(s.What.IndexOf(':') + 1).Split(':')[0]));

        static string Cut(CallRuntime rt) =>
            string.Join(",", rt.Trace.Where(s => s.Kind == StepKind.StopPlayback).Select(s => s.What.Substring(s.What.IndexOf(':') + 1).Split(':')[0]));

        static CallRuntime Call(string setup, string ops)
        {
            var rt = new CallRuntime(CallRuntimeChecks.ParseSetup(setup));
            CallRuntimeChecks.Ops(rt, ops);
            return rt;
        }

        static string Ended(CallRuntime rt)
        {
            var problem = CallRuntimeChecks.Broken(rt, rt.Stage == RuntimeStage.Ended);
            return problem ?? rt.Outcome().Answer + " " + rt.Outcome().End;
        }

        const string Parts = "r r r r r r";

        public static void Run(Action<string, string, string> check)
        {
            check("K1a a question during the stop acknowledgement does not cut it off",
                Cs("stopAsked", "QUESTION"), "ACKNOWLEDGINGSTOP cb=False appt=False cbk=False stop=True xfer=False human=False wait=0");
            check("K1b a 'bye' during the stop acknowledgement does not cut it off",
                Cs("stopAsked", "BYE"), "ACKNOWLEDGINGSTOP cb=False appt=False cbk=False stop=True xfer=False human=False wait=0");
            check("K1c after the acknowledgement, a question gets the after-stop line, not the last-question answer",
                Cs("stopAsked", "SPEECH_DONE", "QUESTION"), "ANSWERINGAFTERSTOP cb=False appt=False cbk=False stop=True xfer=False human=False wait=0");
            check("K1d a second question never reaches the final goodbye that names a visit",
                Cs("stopAsked", "SPEECH_DONE", "QUESTION", "QUESTION", "BYE", "STOP"), "ANSWERINGAFTERSTOP cb=False appt=False cbk=False stop=True xfer=False human=False wait=0");
            check("K1e the after-stop line ends the call",
                Cs("stopAsked", "SPEECH_DONE", "QUESTION", "SPEECH_DONE"), "HANGINGUP cb=False appt=False cbk=False stop=True xfer=False human=False wait=1000");
            check("K1f a stop in the goodbye after a booked visit: a question gets the after-stop line",
                Cs("appointmentBooked", "SPEECH_DONE", "CALLEE_YES", "SPEECH_DONE", "STOP", "SPEECH_DONE", "QUESTION"), "ANSWERINGAFTERSTOP cb=False appt=False cbk=False stop=True xfer=False human=False wait=0");
            check("K1g the stop line still lets a hang-up end the call",
                Cs("stopAsked", "QUESTION", "HANGUP"), "CALLERHUNGUP cb=False appt=False cbk=False stop=True xfer=False human=False wait=0");

            var rt = Call("-", "s:PersonSpeaks s:Stop s:Question s:Question drain");
            check("K1h replay: two questions during the acknowledgement: it plays in full, then one after-stop line",
                Plays(rt) + " cut=" + Cut(rt) + " " + Ended(rt), "Disclosures.segment,Closing.ACKNOWLEDGINGSTOP,Closing.ANSWERINGAFTERSTOP cut=Disclosures.segment StopCalling Closing.AGENTHUNGUP");
            rt = Call("-", "s:PersonSpeaks s:Stop r s:Question s:Question drain");
            check("K1i replay: questions after the acknowledgement get one after-stop line, then the hang-up",
                Plays(rt) + " cut=" + Cut(rt) + " " + Ended(rt), "Disclosures.segment,Closing.ACKNOWLEDGINGSTOP,Closing.ANSWERINGAFTERSTOP cut=Disclosures.segment StopCalling Closing.AGENTHUNGUP");
            rt = Call("middle=ReachedBooking", "s:PersonSpeaks " + Parts + " n r s:Yes s:Stop s:Bye s:Question r s:Question drain");
            check("K1j replay: a stop after a confirmed visit, then bye and questions: only stop lines, played in full",
                Plays(rt) + " cut=" + Cut(rt) + " " + Ended(rt), "Disclosures.segment,Disclosures.segment,Disclosures.segment,Disclosures.segment,Disclosures.segment,Disclosures.segment,Closing.CONFIRMINGAPPOINTMENT,Closing.THANKINGFORBOOKING,Closing.ACKNOWLEDGINGSTOP,Closing.ANSWERINGAFTERSTOP cut=Closing.THANKINGFORBOOKING StopCalling Closing.AGENTHUNGUP");

            check("K6a a question during the stop acknowledgement is answered by the after-stop line once it ends",
                Cs("stopAsked", "QUESTION", "SPEECH_DONE"), "ANSWERINGAFTERSTOP cb=False appt=False cbk=False stop=True xfer=False human=False wait=0");
            check("K6b with no question, the acknowledgement still waits for the bye",
                Cs("stopAsked", "SPEECH_DONE"), "WAITINGFORBYE cb=False appt=False cbk=False stop=True xfer=False human=False wait=2000");
            rt = Call("-", "s:Stop s:Question r drain");
            check("K6c replay: 'who is this?' over the acknowledgement at pickup gets the after-stop line, both in full",
                Plays(rt) + " cut=" + Cut(rt) + " " + Ended(rt), "Closing.ACKNOWLEDGINGSTOP,Closing.ANSWERINGAFTERSTOP cut= StopCalling Closing.AGENTHUNGUP");

            check("K2a 'a real person?' during a disclosure part ends the disclosures there",
                Ds("", "SEGMENT_DONE", "SEGMENT_DONE", "HUMAN_ASKED"), "HUMANASKED seg=2 barge=0");
            check("K2b 'not interested' during a disclosure part ends the disclosures there",
                Ds("", "SEGMENT_DONE", "NOT_INTERESTED"), "NOTINTERESTED seg=1 barge=0");
            check("K2c 'not interested' while the caller talks over a part",
                Ds("", "BARGE_IN", "NOT_INTERESTED"), "NOTINTERESTED seg=0 barge=1");
            check("K2d a talk-over timeout: the machine resumes the part, as after the caller finishes",
                Ds("", "SEGMENT_DONE", "BARGE_IN", "TALK_TIMEOUT"), "PLAYINGSEGMENT seg=1 barge=1");
            check("K2e an endless talker still runs out the interruption budget",
                Ds("", "BARGE_IN", "TALK_TIMEOUT", "BARGE_IN", "TALK_TIMEOUT", "BARGE_IN", "TALK_TIMEOUT", "BARGE_IN", "TALK_TIMEOUT", "BARGE_IN", "TALK_TIMEOUT"), "COULDNOTFINISH seg=0 barge=5");

            rt = Call("xfer", "s:PersonSpeaks r r s:HumanAsked");
            check("K2f replay: a person asked for during the disclosures, transfer line free: on hold",
                rt.Where + " leg=" + rt.TransferLeg, "Closing.ONHOLD leg=1");
            rt = Call("-", "s:PersonSpeaks r r s:HumanAsked");
            check("K2g replay: a person asked for during the disclosures, nobody free: a specialist callback is offered",
                rt.Where + " human=" + rt.ClosingVars.humanCallback, "Closing.CONFIRMINGCALLBACK human=True");
            rt = Call("-", "s:PersonSpeaks r s:NotInterested drain");
            check("K2h replay: 'not interested' during the disclosures closes politely, no callback, no pitch",
                Plays(rt) + " " + Ended(rt), "Disclosures.segment,Disclosures.segment,Closing.POLITECLOSE NoCallBack Closing.AGENTHUNGUP");
            rt = Call("-", "s:PersonSpeaks r s:StartsTalking a:30000");
            check("K2i replay: 30 s of talk over a part: the machine is told it timed out, never that the caller finished",
                string.Join(",", rt.Trace.Where(x => x.Kind == StepKind.Dispatch && x.Stage == RuntimeStage.Disclosures && x.What != "D.SEGMENT_DONE").Select(x => x.What)) + " " + rt.Where,
                "D.BARGE_IN,D.TALK_TIMEOUT Disclosures.PLAYINGSEGMENT");

            check("K3a 'not interested' as they answer ends Pickup with no callback",
                Pk("", "NOT_INTERESTED"), "NOTINTERESTED");
            check("K3b 'can I talk to a real person?' as they answer ends Pickup",
                Pk("", "HUMAN_ASKED"), "HUMANASKED");
            check("K3c 'not interested' from the gatekeeper while the lead is fetched",
                Pk("", "BUSINESS_GREETING", "LEAD_FETCHING", "NOT_INTERESTED"), "NOTINTERESTED");
            check("K3d 'not interested' from someone who picks up during the voicemail message",
                Pk("voicemailAllowed", "MACHINE_GREETING", "BEEP", "NOT_INTERESTED"), "NOTINTERESTED");
            check("K3e the goodbye to a bot is not cut by a stray label",
                Pk("", "BOT_DETECTED", "NOT_INTERESTED", "HUMAN_ASKED"), "BOTANSWERS");
            check("K3f the lead is out: 'not interested' drops the callback, 'a real person' keeps the goodbye",
                Pk("", "LEAD_UNAVAILABLE", "HUMAN_ASKED") + " " + Pk("", "LEAD_UNAVAILABLE", "NOT_INTERESTED"), "LEADAWAY NOTINTERESTED");
            rt = Call("-", "s:NotInterested drain");
            check("K3g replay: 'not interested' at pickup: no disclosures, a polite close, no callback",
                Plays(rt) + " " + Ended(rt), "Closing.POLITECLOSE NoCallBack Closing.AGENTHUNGUP");
            rt = Call("xfer", "s:HumanAsked");
            check("K3h replay: a person asked for at pickup, transfer line free: on hold",
                rt.Where + " leg=" + rt.TransferLeg, "Closing.ONHOLD leg=1");
            rt = Call("-", "s:HumanAsked");
            check("K3i replay: a person asked for at pickup, nobody free: a specialist callback is offered",
                rt.Where + " human=" + rt.ClosingVars.humanCallback, "Closing.CONFIRMINGCALLBACK human=True");

            check("K4a relay: the answer wait gets two extra waits before 'are you still there?'",
                Cs("appointmentBooked,relayMode", "SPEECH_DONE", "SILENCE_TICK", "SILENCE_TICK") + " | " + Cs("appointmentBooked,relayMode", "SPEECH_DONE", "SILENCE_TICK", "SILENCE_TICK", "SILENCE_TICK"),
                "CONFIRMINGAPPOINTMENT cb=True appt=False cbk=False stop=False xfer=False human=False tent=True wait=4500 | CONFIRMINGAPPOINTMENT cb=True appt=False cbk=False stop=False xfer=False human=False tent=True wait=0");
            check("K4b relay: the extra waits start again for each answer wait",
                Cs("appointmentBooked,relayMode", "SPEECH_DONE", "SILENCE_TICK", "SILENCE_TICK", "SILENCE_TICK", "SPEECH_DONE", "SILENCE_TICK", "SILENCE_TICK"),
                "CONFIRMINGAPPOINTMENT cb=True appt=False cbk=False stop=False xfer=False human=False tent=True wait=4500");
            check("K4c relay: the bye wait gets two extra waits before the hang-up",
                Cs("relayMode", "SPEECH_DONE", "SILENCE_TICK", "SILENCE_TICK") + " | " + Cs("relayMode", "SPEECH_DONE", "SILENCE_TICK", "SILENCE_TICK", "SILENCE_TICK"),
                "WAITINGFORBYE cb=False appt=False cbk=False stop=False xfer=False human=False wait=2000 | HANGINGUP cb=False appt=False cbk=False stop=False xfer=False human=False wait=1000");
            check("K4d no relay: waits unchanged",
                Cs("appointmentBooked", "SPEECH_DONE", "SILENCE_TICK") + " | " + Cs("", "SPEECH_DONE", "SILENCE_TICK"),
                "CONFIRMINGAPPOINTMENT cb=True appt=False cbk=False stop=False xfer=False human=False tent=True wait=0 | HANGINGUP cb=False appt=False cbk=False stop=False xfer=False human=False wait=1000");
            check("K4e relay: the disclosures give a relay talker two extra talk-over waits",
                Ds("relayMode", "BARGE_IN", "TALK_TIMEOUT", "TALK_TIMEOUT") + " | " + Ds("relayMode", "BARGE_IN", "TALK_TIMEOUT", "TALK_TIMEOUT", "TALK_TIMEOUT"),
                "CALLERTALKING seg=0 barge=1 | PLAYINGSEGMENT seg=0 barge=1");

            rt = Call("middle=ReachedBooking", "s:RelayOperator s:PersonSpeaks " + Parts + " n r a:4500");
            string at45 = rt.PromptKey ?? "-";
            CallRuntimeChecks.Ops(rt, "a:9000");
            check("K4f replay: a relay call reaches Closing with the longer answer wait",
                at45 + " | " + (rt.PromptKey ?? "-") + " asks=" + rt.ClosingVars.stillThereAsks, "- | 4:Closing.CONFIRMINGAPPOINTMENT:1:0:1:0:0 asks=1");
            rt = Call("-", "s:RelayOperator s:PersonSpeaks r s:StartsTalking a:60000");
            check("K4g replay: a relay call reaches the disclosures: 60 s of relayed talk is still listened to",
                rt.Where, "Disclosures.CALLERTALKING");
            rt = Call("middle=ReachedBooking,middle=ReachedBooking", "s:RelayOperator s:PersonSpeaks " + Parts + " n r s:OtherTime n r a:4500");
            check("K4h replay: relay mode survives a move back to booking",
                rt.Where + " asks=" + rt.ClosingVars.stillThereAsks, "Closing.CONFIRMINGAPPOINTMENT asks=0");
            rt = Call("-", "s:RelayOperator s:Stop r a:2000");
            check("K4i replay: relay mode reaches Closing straight from Pickup",
                rt.Where, "Closing.WAITINGFORBYE");

            check("K5a a booking handed over with a person asked for: the person is offered, the visit kept unconfirmed",
                Cs("appointmentBooked,humanAsked"), "CONFIRMINGCALLBACK cb=True appt=False cbk=False stop=False xfer=False human=True tent=True wait=0");
            check("K5b the same with a transfer line: on hold, the visit kept unconfirmed",
                Cs("appointmentBooked,humanAsked,transferAvailable"), "ONHOLD cb=True appt=False cbk=False stop=False xfer=False human=True tent=True wait=20000");
            check("K5c declining the person keeps the visit with its confirm call",
                Cs("appointmentBooked,humanAsked", "SPEECH_DONE", "CALLEE_NO", "SPEECH_DONE", "BYE", "CALL_ENDED"), "AGENTHUNGUP cb=True appt=False cbk=False stop=False xfer=False human=False tent=True wait=1000");
            check("K5d the transfer connects: the rep has the call",
                Cs("appointmentBooked,humanAsked,transferAvailable", "TRANSFER_CONNECTED"), "TRANSFERRED cb=False appt=False cbk=False stop=False xfer=True human=False tent=True wait=20000");
        }
    }
}
