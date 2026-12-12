using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using CE = Machines.ClosingSm.EventId;

namespace Machines
{
    public static class ClosingGapChecks
    {
        public static ClosingSm Begin(string why)
        {
            var m = new ClosingSm();
            object v = m.vars;
            foreach (var w in why.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = w.Split('=');
                typeof(ClosingSm.Vars).GetField(kv[0].Trim()).SetValue(v, kv.Length > 1 ? (object)int.Parse(kv[1]) : true);
            }
            m.vars = (ClosingSm.Vars)v;
            m.Start();
            return m;
        }

        public static string Show(ClosingSm m)
        {
            var x = m.vars;
            return $"{m.stateId} cb={x.callBack} appt={x.appointmentConfirmed} cbk={x.callbackConfirmed} stop={x.stopRequested} xfer={x.transferred} human={x.humanCallback}"
                + (x.appointmentTentative ? " tent=True" : "") + (x.cancelTransfer ? " cancelXfer=True" : "");
        }

        public static string Cl(string why, params CE[] events)
        {
            var m = Begin(why);
            foreach (var e in events) m.DispatchEvent(e);
            return Show(m);
        }

        public static void Run(Action<string, string, string> check, int depth = 8)
        {
            check("C.G1a agreed specialist callback, then a second hold declined: the specialist still calls",
                Cl("humanAsked,transferAvailable", CE.TRANSFER_FAILED, CE.SPEECH_DONE, CE.CALLEE_YES, CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.CALLEE_NO, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=True appt=False cbk=True stop=False xfer=False human=True cancelXfer=True");
            check("C.G1b agreed specialist callback, then a second offer declined: the specialist still calls",
                Cl("humanAsked", CE.SPEECH_DONE, CE.CALLEE_YES, CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.SPEECH_DONE, CE.CALLEE_NO, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=True appt=False cbk=True stop=False xfer=False human=True");
            check("C.G1c agreed specialist callback, then 'not interested' on a second hold: the specialist still calls",
                Cl("humanAsked,transferAvailable", CE.TRANSFER_FAILED, CE.SPEECH_DONE, CE.CALLEE_YES, CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.NOT_INTERESTED, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=True appt=False cbk=True stop=False xfer=False human=True cancelXfer=True");
            check("C.G1d their own agreed callback, then a hold declined: still the agent's",
                Cl("callbackAsked,transferAvailable", CE.SPEECH_DONE, CE.CALLEE_YES, CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.CALLEE_NO, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=True appt=False cbk=True stop=False xfer=False human=False cancelXfer=True");
            check("C.G1e agreed specialist callback, then 'no' in the goodbye: cancelled",
                Cl("humanAsked", CE.SPEECH_DONE, CE.CALLEE_YES, CE.SPEECH_DONE, CE.CALLEE_NO),
                "POLITECLOSE cb=False appt=False cbk=False stop=False xfer=False human=False");
            check("C.G1f agreed specialist callback, second hold declined, then 'another time': the specialist call moves",
                Cl("humanAsked", CE.SPEECH_DONE, CE.CALLEE_YES, CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.SPEECH_DONE, CE.CALLEE_NO, CE.SPEECH_DONE, CE.OTHER_TIME, CE.SPEECH_DONE, CE.CALLEE_YES, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=True appt=False cbk=True stop=False xfer=False human=True");

            check("C.G2a their agreed callback, 'bye' to the specialist offer, then 'nah, don't bother': their callback stays",
                Cl("callbackAsked", CE.SPEECH_DONE, CE.CALLEE_YES, CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.SPEECH_DONE, CE.BYE, CE.SPEECH_DONE, CE.CALLEE_NO, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=True appt=False cbk=True stop=False xfer=False human=False");
            check("C.G2b their unanswered callback, 'bye' to the specialist offer, then 'nah': their callback stays",
                Cl("callbackAsked", CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.SPEECH_DONE, CE.BYE, CE.SPEECH_DONE, CE.CALLEE_NO, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=True appt=False cbk=False stop=False xfer=False human=False");
            check("C.G2c their agreed callback, 'bye' on hold, then 'nah': their callback stays",
                Cl("callbackAsked,transferAvailable", CE.SPEECH_DONE, CE.CALLEE_YES, CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.BYE, CE.SPEECH_DONE, CE.CALLEE_NO, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=True appt=False cbk=True stop=False xfer=False human=False cancelXfer=True");
            check("C.G2d the kept unanswered callback: a 'yes' then agrees its time",
                Cl("callbackAsked", CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.SPEECH_DONE, CE.BYE, CE.SPEECH_DONE, CE.CALLEE_NO, CE.SPEECH_DONE, CE.CALLEE_YES),
                "WAITINGFORBYE cb=True appt=False cbk=True stop=False xfer=False human=False");
            check("C.G2e no callback of their own: 'bye' to the offer, then 'nah' leaves nothing",
                Cl("humanAsked", CE.SPEECH_DONE, CE.BYE, CE.SPEECH_DONE, CE.CALLEE_NO, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=False appt=False cbk=False stop=False xfer=False human=False");
            check("C.G2f agreed the specialist callback, then 'nah' in the goodbye: cancelled, their merged callback with it",
                Cl("callbackAsked", CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.SPEECH_DONE, CE.CALLEE_YES, CE.SPEECH_DONE, CE.CALLEE_NO, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=False appt=False cbk=False stop=False xfer=False human=False");

            check("C.G3a their unanswered callback, then 'not interested' to the person they asked for: no call",
                Cl("callbackAsked", CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.SPEECH_DONE, CE.NOT_INTERESTED, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=False appt=False cbk=False stop=False xfer=False human=False");
            check("C.G3b the same on hold: no call",
                Cl("callbackAsked,transferAvailable", CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.NOT_INTERESTED, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=False appt=False cbk=False stop=False xfer=False human=False cancelXfer=True");
            check("C.G3c then a stray 'yes' does not bring it back",
                Cl("callbackAsked", CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.SPEECH_DONE, CE.NOT_INTERESTED, CE.SPEECH_DONE, CE.CALLEE_YES),
                "WAITINGFORBYE cb=False appt=False cbk=False stop=False xfer=False human=False");
            check("C.G3d their agreed callback, then 'not interested' to the person: their callback stays",
                Cl("callbackAsked", CE.SPEECH_DONE, CE.CALLEE_YES, CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.SPEECH_DONE, CE.NOT_INTERESTED, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=True appt=False cbk=True stop=False xfer=False human=False");
            check("C.G3e a plain 'no' to the person still keeps their unanswered callback",
                Cl("callbackAsked", CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.SPEECH_DONE, CE.CALLEE_NO, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=True appt=False cbk=False stop=False xfer=False human=False");

            check("C.N1a agreed specialist callback, a second offer, 'bye', then 'nah': the specialist still calls",
                Cl("humanAsked", CE.SPEECH_DONE, CE.CALLEE_YES, CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.SPEECH_DONE, CE.BYE, CE.SPEECH_DONE, CE.CALLEE_NO, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=True appt=False cbk=True stop=False xfer=False human=True");
            check("C.N1b agreed specialist callback, a second hold, 'bye' on hold, then 'nah': the specialist still calls",
                Cl("humanAsked,transferAvailable", CE.TRANSFER_FAILED, CE.SPEECH_DONE, CE.CALLEE_YES, CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.BYE, CE.SPEECH_DONE, CE.CALLEE_NO, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=True appt=False cbk=True stop=False xfer=False human=True cancelXfer=True");
            check("C.N2a confirmed visit, 'bye' to the specialist offer, then 'not interested': the visit stays, unconfirmed",
                Cl("appointmentBooked", CE.CALLEE_YES, CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.SPEECH_DONE, CE.BYE, CE.SPEECH_DONE, CE.NOT_INTERESTED, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=True appt=False cbk=False stop=False xfer=False human=False tent=True");
            check("C.N2b their agreed callback, 'bye' on hold, then 'not interested': their callback stays",
                Cl("callbackAsked,transferAvailable", CE.SPEECH_DONE, CE.CALLEE_YES, CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.BYE, CE.SPEECH_DONE, CE.NOT_INTERESTED, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=True appt=False cbk=True stop=False xfer=False human=False cancelXfer=True");
            check("C.N2c agreed specialist callback, a second offer, 'bye', then 'not interested': the specialist still calls",
                Cl("humanAsked", CE.SPEECH_DONE, CE.CALLEE_YES, CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.SPEECH_DONE, CE.BYE, CE.SPEECH_DONE, CE.NOT_INTERESTED, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=True appt=False cbk=True stop=False xfer=False human=True");
            check("C.N2d visit, person declined, 'can someone call me later?', 'bye', then 'not interested': the visit stays, unconfirmed",
                Cl("appointmentBooked", CE.HUMAN_ASKED, CE.CALLEE_NO, CE.OTHER_TIME, CE.SPEECH_DONE, CE.BYE, CE.SPEECH_DONE, CE.NOT_INTERESTED, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=True appt=False cbk=False stop=False xfer=False human=False tent=True");
            check("C.N2e their unanswered callback, 'bye' to the offer, then 'not interested': no call, as at the offer",
                Cl("callbackAsked", CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.SPEECH_DONE, CE.BYE, CE.SPEECH_DONE, CE.NOT_INTERESTED, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=False appt=False cbk=False stop=False xfer=False human=False");
            check("C.N2f no offer open: 'not interested' in the goodbye still cancels a confirmed visit",
                Cl("appointmentBooked", CE.CALLEE_YES, CE.SPEECH_DONE, CE.NOT_INTERESTED, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=False appt=False cbk=False stop=False xfer=False human=False");
            check("C.N3a their callback joined into an agreed specialist callback, moved, then 'no' to the new time: no call",
                Cl("callbackAsked", CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.SPEECH_DONE, CE.CALLEE_YES, CE.SPEECH_DONE, CE.OTHER_TIME, CE.SPEECH_DONE, CE.CALLEE_NO, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=False appt=False cbk=False stop=False xfer=False human=False");
            check("C.N3b the same after a failed hold: no call",
                Cl("callbackAsked,transferAvailable", CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.TRANSFER_FAILED, CE.SPEECH_DONE, CE.CALLEE_YES, CE.SPEECH_DONE, CE.OTHER_TIME, CE.SPEECH_DONE, CE.CALLEE_NO, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=False appt=False cbk=False stop=False xfer=False human=False cancelXfer=True");

            check("C.M1a their agreed callback, the hold declined, then 'another time': their own callback moves, no specialist",
                Cl("callbackAsked,transferAvailable", CE.SPEECH_DONE, CE.CALLEE_YES, CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.CALLEE_NO, CE.SPEECH_DONE, CE.OTHER_TIME, CE.SPEECH_DONE, CE.CALLEE_YES, CE.SPEECH_DONE, CE.BYE, CE.CALL_ENDED),
                "AGENTHUNGUP cb=True appt=False cbk=True stop=False xfer=False human=False cancelXfer=True");
            check("C.M1b the same after 'not interested' on hold",
                Cl("callbackAsked,transferAvailable", CE.SPEECH_DONE, CE.CALLEE_YES, CE.SPEECH_DONE, CE.HUMAN_ASKED, CE.NOT_INTERESTED, CE.SPEECH_DONE, CE.OTHER_TIME),
                "CONFIRMINGCALLBACK cb=True appt=False cbk=False stop=False xfer=False human=False cancelXfer=True");
            check("C.M1c no callback of their own: 'another time' after the declined hold is still a specialist callback (C.Z1e)",
                Cl("transferAvailable", CE.HUMAN_ASKED, CE.CALLEE_NO, CE.SPEECH_DONE, CE.OTHER_TIME),
                "CONFIRMINGCALLBACK cb=True appt=False cbk=False stop=False xfer=False human=True cancelXfer=True");

            Search(check, depth);
        }

        struct Trail
        {
            public bool specialistAgreed;
            public bool optedOut;
            public bool offerPending;
            public bool declinedPerson;
        }

        static bool Holding(ClosingSm.StateId s) => s == ClosingSm.StateId.ONHOLD || s == ClosingSm.StateId.STILLCONNECTING;

        static bool IsEnd(ClosingSm.StateId s) =>
            s == ClosingSm.StateId.AGENTHUNGUP || s == ClosingSm.StateId.CALLERHUNGUP || s == ClosingSm.StateId.LINEDROPPED
            || s == ClosingSm.StateId.TRANSFERRED || s == ClosingSm.StateId.BACKTOBOOKING;

        static bool AnswersCallback(ClosingSm m)
        {
            var s = m.stateId;
            if (s == ClosingSm.StateId.CONFIRMINGCALLBACK) return true;
            // "hold on" at the callback question: what they say on hold answers that question
            if (s == ClosingSm.StateId.CALLERHOLDING && m.vars.lastAsked == 2) return true;
            bool goodbye = s == ClosingSm.StateId.THANKINGFORBOOKING || s == ClosingSm.StateId.POLITECLOSE || s == ClosingSm.StateId.ACKNOWLEDGINGSTOP
                || s == ClosingSm.StateId.ANSWERINGLASTQUESTION || s == ClosingSm.StateId.FINALGOODBYE || s == ClosingSm.StateId.LATEYESCALLBACK || s == ClosingSm.StateId.WAITINGFORBYE
                || s == ClosingSm.StateId.GOODBYEHOLD || s == ClosingSm.StateId.STILLHERE || s == ClosingSm.StateId.LISTENINGAGAIN;
            return goodbye && m.vars.lastAsked == 2;
        }

        static Trail Follow(Trail t, ClosingSm before, CE e, ClosingSm after)
        {
            var p = before.vars;
            var n = after.vars;
            if (!n.callbackConfirmed) t.specialistAgreed = false;
            else if (!p.callbackConfirmed || (e == CE.CALLEE_YES && AnswersCallback(before))) t.specialistAgreed = n.humanCallback;
            if (e == CE.NOT_INTERESTED) t.optedOut = true;
            if (e == CE.HUMAN_ASKED || e == CE.OTHER_TIME) t.optedOut = false;
            if ((n.callbackConfirmed && !p.callbackConfirmed) || (n.appointmentConfirmed && !p.appointmentConfirmed)) t.optedOut = false;
            if (e == CE.STOP || e == CE.TRANSFER_CONNECTED) t.offerPending = false;
            if (e == CE.CALLEE_YES && AnswersCallback(before)) t.offerPending = false;
            if ((e == CE.CALLEE_NO || e == CE.NOT_INTERESTED) && t.offerPending && (AnswersCallback(before) || Holding(before.stateId))) { t.offerPending = false; t.declinedPerson = true; }
            if (e == CE.HUMAN_ASKED || e == CE.STOP) t.declinedPerson = false;
            if ((Holding(after.stateId) || after.stateId == ClosingSm.StateId.CONFIRMINGCALLBACK) && n.humanAsked && n.humanCallback) t.offerPending = true;
            return t;
        }

        static string Step(ClosingSm before, Trail t, CE e, ClosingSm after)
        {
            var p = before.vars;
            var n = after.vars;
            if (e == CE.CALLEE_NO && p.callbackConfirmed && !n.callbackConfirmed && p.humanCallback && !t.specialistAgreed)
                return "a no to the specialist offer dropped the callback they agreed";
            if (e == CE.CALLEE_NO && t.offerPending && p.callbackConfirmed && !n.callbackConfirmed)
                return "a no to the offer of a person dropped the callback agreed before it";
            bool visitBefore = p.appointmentConfirmed || p.appointmentTentative;
            bool visitAfter = n.appointmentConfirmed || n.appointmentTentative;
            if (e == CE.NOT_INTERESTED && t.offerPending && before.stateId != ClosingSm.StateId.HANGINGUP
                && ((p.callbackConfirmed && !n.callbackConfirmed) || (visitBefore && !visitAfter)))
                return "'not interested' to the offer of a person dropped what was agreed before it";
            if (t.declinedPerson && e != CE.HUMAN_ASKED && !p.humanCallback && n.humanCallback && p.callbackConfirmed && !t.specialistAgreed)
                return "their callback with the agent went to the specialist they turned down";
            if (e == CE.CALLEE_NO && AnswersCallback(before) && !t.offerPending && p.lastAsked == 2 && n.callBack && !n.appointmentTentative && !n.callbackConfirmed)
                return "a no to the only callback still calls back";
            return null;
        }

        static string Broken(ClosingSm m, Trail t)
        {
            var x = m.vars;
            if (t.specialistAgreed && x.callbackConfirmed && !x.humanCallback && !x.transferred)
                return "an agreed specialist callback became the agent's";
            var s = m.stateId;
            if (!(IsEnd(s) || s == ClosingSm.StateId.HANGINGUP) || s == ClosingSm.StateId.TRANSFERRED || s == ClosingSm.StateId.BACKTOBOOKING) return null;
            if (x.callBack && t.optedOut && !x.appointmentTentative && !x.callbackConfirmed)
                return "called back after 'not interested' with nothing agreed or booked";
            return null;
        }

        static string Key(ClosingSm m, Trail t, bool held) =>
            Convert.ToBase64String(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref m, 1)))
            + (t.specialistAgreed ? "s" : "-") + (t.optedOut ? "o" : "-") + (t.offerPending ? "p" : "-") + (t.declinedPerson ? "d" : "-") + (held ? "h" : "-");

        static void Search(Action<string, string, string> check, int depth)
        {
            string[] reasons = { "", "stopAsked", "justHangUp", "appointmentBooked", "appointmentBooked,reschedules=1", "callbackAsked", "humanAsked", "callbackAsked,humanAsked", "appointmentBooked,humanAsked", "notInterested" };
            string[] extras = { "", ",transferAvailable", ",callBack", ",transferAvailable,callBack", ",relayMode" };
            var events = (CE[])Enum.GetValues(typeof(CE));
            long sequences = 0;
            string fail = null;
            foreach (var reason in reasons)
            {
                foreach (var extra in extras)
                {
                    if (fail != null) break;
                    var why = reason + extra;
                    var steps = new List<(int prev, CE e)>();
                    var queue = new Queue<(ClosingSm m, Trail t, bool held, int depth, int at)>();
                    var seen = new HashSet<string>();
                    var m0 = Begin(why);
                    var t0 = new Trail();
                    if (m0.vars.notInterested) t0.optedOut = true;
                    if (m0.vars.humanAsked && (Holding(m0.stateId) || m0.stateId == ClosingSm.StateId.CONFIRMINGCALLBACK)) t0.offerPending = true;
                    seen.Add(Key(m0, t0, false));
                    queue.Enqueue((m0, t0, false, 0, -1));
                    while (queue.Count > 0 && fail == null)
                    {
                        var (m, t, held, dd, at) = queue.Dequeue();
                        sequences++;
                        if (IsEnd(m.stateId) || dd >= depth) continue;
                        foreach (var e in events)
                        {
                            if (e == CE.SILENCE_TICK && m.vars.waitMs <= 0) continue;
                            if (e == CE.SPEECH_DONE && m.vars.waitMs != 0) continue;
                            if ((e == CE.TRANSFER_CONNECTED || e == CE.TRANSFER_FAILED) && !held) continue;
                            var n = m;
                            n.DispatchEvent(e);
                            var nt = Follow(t, m, e, n);
                            var problem = Step(m, t, e, n) ?? Broken(n, nt);
                            if (problem != null)
                            {
                                var path = new List<CE>();
                                for (int i = at; i >= 0; i = steps[i].prev) path.Insert(0, steps[i].e);
                                path.Add(e);
                                fail = $"{problem}: [{why.TrimStart(',')}] {string.Join(" ", path)} => {Show(n)} lastAsked={n.vars.lastAsked}";
                                break;
                            }
                            bool h = held || n.stateId == ClosingSm.StateId.ONHOLD || n.stateId == ClosingSm.StateId.STILLCONNECTING;
                            if (!seen.Add(Key(n, nt, h))) continue;
                            steps.Add((at, e));
                            queue.Enqueue((n, nt, h, dd + 1, steps.Count - 1));
                        }
                    }
                }
            }
            var ok = $"no agreement broken in {sequences} sequences";
            check($"C.X2 every event order to depth {depth} from {reasons.Length * extras.Length} hand-offs, tracking what was agreed", fail ?? ok, ok);
        }
    }
}
