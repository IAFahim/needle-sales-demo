using System;
using System.Linq;
using static Machines.MachineRound2Checks;

namespace Machines
{
    // Round 3 (Dec 11): what the odd-call simulator found. Holds, fetching the homeowner, wrong numbers,
    // dropped lines and "call me later" during the opening, and "hold on" at the closing question.
    public static class OddCallChecks
    {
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

        static string Parts(CallRuntime rt) =>
            string.Join(",", rt.Trace.Where(x => x.Kind == StepKind.Play && x.What.Contains("Disclosures.segment")).Select(x => x.What.Split(':')[2]));

        static string Ticks(int n) => string.Join(" ", Enumerable.Repeat("SILENCE_TICK", n));
        static string[] E(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        public static void Run(Action<string, string, string> check)
        {
            check("K7a 'hold on' during a part: the part stops and the machine waits", Ds("", "HOLD_ASKED"), "ONHOLD seg=0 barge=0");
            check("K7b back from the hold: the same part plays again from its start", Ds("", E("SEGMENT_DONE HOLD_ASKED CALLER_BACK")), "PLAYINGSEGMENT seg=1 barge=0");
            check("K7c nobody comes back in eight 15 s ticks: the call ends as caller away", Ds("", E("HOLD_ASKED " + Ticks(8))), "CALLERAWAY seg=0 barge=0");
            check("K7d back on the last tick: the opening goes on", Ds("", E("HOLD_ASKED " + Ticks(7) + " CALLER_BACK")), "PLAYINGSEGMENT seg=0 barge=0");
            check("K7e someone fetches the homeowner after three parts: the notice starts again from part 0 for them", Ds("", E("SEGMENT_DONE SEGMENT_DONE SEGMENT_DONE LEAD_FETCHING LEAD_CONFIRMED")), "PLAYINGSEGMENT seg=0 barge=0");
            check("K7f the homeowner never comes: caller away", Ds("", E("LEAD_FETCHING " + Ticks(8))), "CALLERAWAY seg=0 barge=0");
            check("K7g wrong number in the opening", Ds("", "WRONG_NUMBER"), "WRONGPERSON seg=0 barge=0");
            check("K7h 'call me later' in the opening", Ds("", "OTHER_TIME"), "CALLLATER seg=0 barge=0");
            check("K7i 'he's not home' in the opening", Ds("", "LEAD_UNAVAILABLE"), "LEADAWAY seg=0 barge=0");
            check("K7j someone upset or grieving in the opening", Ds("", "DISTRESS"), "UPSET seg=0 barge=0");
            check("K7k the line drops in the opening", Ds("", "LINE_DROPPED"), "LINEDROPPED seg=0 barge=0");
            check("K7l a stop while on hold still stops", Ds("", E("HOLD_ASKED STOP")), "STOPREQUESTED seg=0 barge=0");

            check("K7m replay: wrong number during the opening: never call back", Ended(Call("-", "s:PersonSpeaks r s:WrongNumber drain")), "DoNotCallBack Closing.AGENTHUNGUP");
            check("K7n replay: line drops during the opening: call back", Ended(Call("-", "s:PersonSpeaks r l:LineDropped")), "CallBack Disclosures.LINEDROPPED");
            check("K7o replay: 'call me later' during the opening: a callback time is asked", Call("-", "s:PersonSpeaks r s:OtherTime").Where, "Closing.CONFIRMINGCALLBACK");
            check("K7p replay: a hold during the opening plays no part until they are back, then the same part again",
                Parts(Call("-", "s:PersonSpeaks r s:HoldAsked a:40000 s:Back")), "0,1,1");
            check("K7q replay: background talk during a hold does not stop the hold clock",
                Ended(Call("-", "s:PersonSpeaks s:HoldAsked noisy")), "CallBack Closing.AGENTHUNGUP");
            check("K7r replay: the homeowner fetched, then the whole notice plays for them before the pitch",
                Call("-", "s:PersonSpeaks r r s:LeadFetching a:20000 s:LeadConfirmed r r r r r r").Where, "UnbuiltMiddle.Waiting");
            check("K7s replay: the line drops in the pitch: call back", Ended(Call("-", "s:PersonSpeaks r r r r r r l:LineDropped")), "CallBack UnbuiltMiddle.LineDropped");
            check("K7t replay: 'call me later' in the pitch: a callback time is asked", Call("-", "s:PersonSpeaks r r r r r r s:OtherTime").Where, "Closing.CONFIRMINGCALLBACK");

            check("K8a 'hold on' at the read-back: the agent waits", Cs("appointmentBooked", "SPEECH_DONE", "HOLD_ASKED"), "CALLERHOLDING cb=True appt=False cbk=False stop=False xfer=False human=False tent=True wait=15000");
            check("K8b back from the hold: the read-back is asked again, not counted twice", Cs("appointmentBooked", "SPEECH_DONE", "HOLD_ASKED", "CALLER_BACK"), "CONFIRMINGAPPOINTMENT cb=True appt=False cbk=False stop=False xfer=False human=False tent=True wait=0");
            check("K8c a yes on hold asks the read-back again (red team r10), then a yes confirms", Cs("appointmentBooked", "SPEECH_DONE", "HOLD_ASKED", "CALLEE_YES", "SPEECH_DONE", "CALLEE_YES"), "THANKINGFORBOOKING cb=False appt=True cbk=False stop=False xfer=False human=False wait=0");
            check("K8d nobody comes back in two minutes: hang up, the visit stays unconfirmed with its confirm call", Cs("appointmentBooked", E("SPEECH_DONE HOLD_ASKED " + Ticks(8))), "HANGINGUP cb=True appt=False cbk=False stop=False xfer=False human=False tent=True wait=1000");
            check("K8e 'not interested' on hold at a callback question: a polite close", Cs("callbackAsked", "SPEECH_DONE", "HOLD_ASKED", "NOT_INTERESTED"), "POLITECLOSE cb=False appt=False cbk=False stop=False xfer=False human=False wait=0");
            check("K8f replay: a 40 s hold at the read-back, then a yes: confirmed",
                Ended(Call("middle=ReachedBooking", "s:PersonSpeaks r r r r r r n r s:HoldAsked a:40000 s:Back r s:Yes drain")), "ScriptedAppointmentConfirmed Closing.AGENTHUNGUP");
        }
    }
}
