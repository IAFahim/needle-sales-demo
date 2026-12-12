using System;
using System.Collections.Generic;
using System.Linq;
using S = Machines.CallerSignal;

namespace Machines
{
    public sealed class SplitMix
    {
        ulong state;
        public SplitMix(ulong seed) { state = seed; }

        public int Next(int bound)
        {
            state += 0x9E3779B97F4A7C15UL;
            ulong z = state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            z ^= z >> 31;
            return (int)(z % (ulong)bound);
        }
    }

    public static class CallRuntimeChecks
    {
        static readonly S[] PickupSignals =
        {
            S.PersonSpeaks, S.SpeechAtPickup, S.HelloRepeated, S.AgentHeard, S.MachineGreeting, S.Beep, S.ScreenerPrompt,
            S.ScreenerDeclined, S.BotDetected, S.BusinessGreeting, S.RelayOperator, S.LeadConfirmed, S.LeadFetching,
            S.LeadUnavailable, S.WrongNumber, S.NotInterested, S.HumanAsked
        };

        static readonly S[] ClosingSignals =
        {
            S.PersonSpeaks, S.Yes, S.No, S.OtherTime, S.Question, S.Bye, S.NotInterested, S.HumanAsked
        };

        static readonly S[] AllSignals = (S[])Enum.GetValues(typeof(S));

        public static bool IsStopLine(string key) =>
            key != null && (key.Contains("Closing.ACKNOWLEDGINGSTOP") || key.Contains("Closing.ANSWERINGAFTERSTOP"));

        public static string Broken(CallRuntime rt, bool finished)
        {
            if (rt.Effects.Count != 0) return "an external effect was recorded";
            var t = rt.Trace;
            int stopAt = -1, lastBreak = -1, armedIndex = -1, armedWait = 0, closingWait = 0;
            long armedAt = 0;
            bool closed = false, talking = false, playing = false;
            var legs = new Dictionary<long, long>();
            for (int i = 0; i < t.Count; i++)
            {
                var s = t[i];
                bool open = s.Stage != RuntimeStage.Ended;
                switch (s.Kind)
                {
                    case StepKind.Signal:
                        bool ignored = i + 1 < t.Count && t[i + 1].Kind == StepKind.Dropped && t[i + 1].What == s.What;
                        if (s.What == "Stop" && open && stopAt < 0) stopAt = i;
                        if (!ignored && open && !closed)
                        {
                            lastBreak = i;
                            if (s.What == "StartsTalking") talking = true;
                            if (s.What == "StopsTalking") talking = false;
                        }
                        break;
                    case StepKind.Line:
                        if (open && (s.What == "CallerHungUp" || s.What == "LineDropped" || s.What == "CallEnded")) { closed = true; talking = false; }
                        break;
                    case StepKind.TurnCut:
                        talking = false; lastBreak = i;
                        break;
                    case StepKind.HangUpSent:
                        closed = true; talking = false;
                        break;
                    case StepKind.Play:
                        if (closed) return $"a prompt after the line closed: {s}";
                        if (stopAt >= 0 && !IsStopLine(s.What)) return $"a prompt after a stop: {s}";
                        playing = true; lastBreak = i;
                        break;
                    case StepKind.Receipt:
                        if (s.Stage == RuntimeStage.Closing && s.Wait != 0) return $"SPEECH_DONE while waitMs={s.Wait}: {s}";
                        if (s.Stage == RuntimeStage.Disclosures && talking) return $"a disclosure part counted while the caller talked: {s}";
                        playing = false; lastBreak = i;
                        break;
                    case StepKind.StopPlayback:
                        if (IsStopLine(s.What) && !closed) return $"the stop line was cut off: {s}";
                        playing = false; lastBreak = i;
                        break;
                    case StepKind.Refused:
                        return $"a stage asked to speak on a closed line: {s}";
                    case StepKind.StageStart:
                        closingWait = s.Stage == RuntimeStage.Closing ? s.Wait : 0;
                        lastBreak = i;
                        break;
                    case StepKind.WaitChanged:
                        closingWait = s.Wait; lastBreak = i;
                        break;
                    case StepKind.Armed:
                        if (s.What == "off") armedIndex = -1;
                        else { armedIndex = i; armedWait = s.Wait; armedAt = s.Id; }
                        break;
                    case StepKind.Tick:
                        // A Disclosures tick is a hold or lead-wait tick: it runs on the clock, so background talk does not restart it.
                        bool held = s.Stage == RuntimeStage.Disclosures;
                        if (armedIndex < 0 || (!held && armedIndex < lastBreak)) return $"a tick from a stale or missing timer: {s}";
                        if (s.Wait != armedWait || s.At - armedAt != armedWait) return $"a tick after the wrong wait: {s} armed {armedWait} at {armedAt}";
                        if (s.Stage == RuntimeStage.Closing && (closingWait <= 0 || closingWait != s.Wait)) return $"a tick for a stale waitMs {s.Wait}, current {closingWait}: {s}";
                        if (s.Stage == RuntimeStage.Pickup && s.Wait != CallRuntime.PickupSilenceMs) return $"a pickup tick after {s.Wait} ms: {s}";
                        if (playing || (talking && !held)) return $"a tick while someone talks: {s}";
                        if (i + 1 < t.Count && t[i + 1].Kind == StepKind.Dropped) return $"the runtime dropped its own tick: {s}";
                        lastBreak = i; armedIndex = -1;
                        break;
                    case StepKind.StartTransfer:
                        legs[s.Id] = s.At;
                        break;
                    case StepKind.PullTransfer:
                    case StepKind.BridgeTransfer:
                        if (!legs.TryGetValue(s.Id, out var started)) return $"an unknown transfer leg ended: {s}";
                        legs.Remove(s.Id);
                        if (s.At - started > CallRuntime.TransferCapMs) return $"a transfer leg rang {s.At - started} ms: {s}";
                        break;
                }
            }
            if (rt.TransferLeg != 0 && !(rt.Stage == RuntimeStage.Closing && (rt.ClosingState == ClosingSm.StateId.ONHOLD || rt.ClosingState == ClosingSm.StateId.STILLCONNECTING)))
                return "a transfer leg still ringing outside the hold: " + rt.Where;
            if (t.Count(x => x.Kind == StepKind.StageStart && x.Stage == RuntimeStage.UnbuiltMiddle) > 2) return "the booking stage was re-entered more often than Closing allows moves";
            if (rt.LineClosed && rt.Stage != RuntimeStage.Ended) return "a stage still running on a closed line: " + rt.Where;
            foreach (var leg in legs) if (rt.Now - leg.Value > CallRuntime.TransferCapMs) return $"transfer leg {leg.Key} still ringing after {rt.Now - leg.Value} ms";
            if (!finished) return null;
            if (rt.Stage != RuntimeStage.Ended) return "the call did not end: " + rt.Where;
            if (legs.Count != 0 || rt.PlaybackToken != 0 || rt.TransferLeg != 0 || rt.NextDeadline != long.MaxValue) return "something still running after the end";
            var o = rt.Outcome();
            if (rt.StopHeard && !o.StopRequested) return "a stop was heard but the dialer is not told: " + o;
            if (o.StopRequested && (o.CallBack || o.AppointmentConfirmed || o.AppointmentTentative || o.CallbackConfirmed || o.HumanCallback)) return "a stop with something still on: " + o;
            if (o.Transferred && (o.CallBack || o.CallbackConfirmed || o.HumanCallback)) return "transferred with a callback: " + o;
            if (o.AppointmentConfirmed && o.AppointmentTentative) return "a visit both confirmed and unconfirmed: " + o;
            if (o.Transferred != rt.TransferWasBridged) return "transferred without a bridged leg, or the reverse: " + o;
            if (rt.PickupRelay && t.Any(x => x.Kind == StepKind.StageStart && x.Stage == RuntimeStage.Disclosures) && !rt.DisclosuresRelay) return "relay mode lost before the disclosures";
            if (rt.PickupRelay && t.Any(x => x.Kind == StepKind.StageStart && x.Stage == RuntimeStage.Closing) && !rt.ClosingVars.relayMode) return "relay mode lost before Closing";
            return null;
        }

        static CallSetup RandomSetup(SplitMix r, int mode)
        {
            var outcomes = (MiddleOutcome[])Enum.GetValues(typeof(MiddleOutcome));
            var middle = new MiddleOutcome[1 + r.Next(3)];
            for (int i = 0; i < middle.Length; i++)
                middle[i] = mode == 1 ? MiddleOutcome.HumanAsked : mode == 2 ? MiddleOutcome.ReachedBooking : outcomes[r.Next(outcomes.Length)];
            return new CallSetup
            {
                Inbound = r.Next(5) == 0,
                VoicemailAllowed = r.Next(2) == 0,
                AdmtRequired = r.Next(2) == 0,
                TransferAvailable = mode == 1 || r.Next(3) != 0,
                Middle = middle,
                MiddleMs = 500 + r.Next(30000),
            };
        }

        static readonly S[] HoldSignals = { S.PersonSpeaks, S.Question, S.HumanAsked, S.StartsTalking, S.StopsTalking };

        static S PickSignal(SplitMix r, CallRuntime rt, int mode)
        {
            if (r.Next(50) == 0) return S.Stop;
            if (mode == 1 && rt.Stage == RuntimeStage.Closing && r.Next(10) != 0) return HoldSignals[r.Next(HoldSignals.Length)];
            if (r.Next(8) == 0) return AllSignals[r.Next(AllSignals.Length)];
            if (rt.Stage == RuntimeStage.Pickup) return PickupSignals[r.Next(PickupSignals.Length)];
            if (rt.Stage == RuntimeStage.Disclosures) return r.Next(10) == 0 ? (r.Next(2) == 0 ? S.HumanAsked : S.NotInterested) : r.Next(2) == 0 ? S.StartsTalking : S.StopsTalking;
            return ClosingSignals[r.Next(ClosingSignals.Length)];
        }

        public static void RandomStep(SplitMix r, CallRuntime rt, int chatty, int mode)
        {
            if (r.Next(100) < chatty)
            {
                if (r.Next(4) == 0) rt.Hear(r.Next(2) == 0 ? S.StartsTalking : S.StopsTalking);
                else rt.Hear(PickSignal(r, rt, mode));
                return;
            }
            int k = r.Next(100);
            if (k < 30) rt.AdvanceToNext();
            else if (k < 40) rt.Advance(r.Next(25000));
            else if (k < 75) rt.PlaybackFinished(rt.PlaybackToken);
            else if (k < 80) rt.PlaybackFinished(Math.Max(1, rt.PlaybackToken - 1 - r.Next(3)));
            else if (k < 82)
            {
                var lines = (LineSignal[])Enum.GetValues(typeof(LineSignal));
                rt.Line(lines[r.Next(lines.Length)]);
            }
            else if (k < 95)
            {
                if (r.Next(3) == 0) rt.TransferConnected(rt.TransferLeg); else rt.TransferFailed(rt.TransferLeg);
            }
            else
            {
                long stale = Math.Max(1, rt.TransferLeg == 0 ? 1 + r.Next(3) : rt.TransferLeg - 1);
                if (r.Next(2) == 0) rt.TransferConnected(stale); else rt.TransferFailed(stale);
            }
        }

        public static string RunSeed(int seed, int steps, out CallRuntime rt)
        {
            var r = new SplitMix((ulong)seed * 7919UL + 17UL);
            int mode = seed % 4;
            rt = new CallRuntime(RandomSetup(r, mode));
            if (mode == 1 || mode == 2 || (mode == 0 && r.Next(2) == 0)) rt.Hear(S.PersonSpeaks);
            int chatty = mode == 3 ? 30 + 10 * r.Next(4) : 5 + 15 * r.Next(4);
            int afterEnd = 0;
            for (int i = 0; i < steps && afterEnd < 3; i++)
            {
                if (rt.Stage == RuntimeStage.Ended) afterEnd++;
                RandomStep(r, rt, chatty, mode);
                var problem = Broken(rt, false);
                if (problem != null) return problem;
            }
            if (seed % 2 == 0)
            {
                Apply(rt, "noisy");
                if (rt.Stage != RuntimeStage.Ended) return "the call never ended under endless background noise: " + rt.Where;
            }
            else if (!rt.DrainQuietly()) return "the call never ended with nobody talking: " + rt.Where;
            if (rt.Now > 30 * 60 * 1000) return "the call ran over 30 minutes of virtual time";
            return Broken(rt, true);
        }

        public static CallSetup ParseSetup(string text)
        {
            var setup = new CallSetup();
            var middle = new List<MiddleOutcome>();
            foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('=');
                switch (kv[0])
                {
                    case "inbound": setup.Inbound = true; break;
                    case "vm": setup.VoicemailAllowed = true; break;
                    case "admt": setup.AdmtRequired = true; break;
                    case "xfer": setup.TransferAvailable = true; break;
                    case "middleMs": setup.MiddleMs = int.Parse(kv[1]); break;
                    case "middle": middle.Add(Enum.Parse<MiddleOutcome>(kv[1])); break;
                    case "-": break;
                    default: throw new FormatException("unknown setup " + part);
                }
            }
            if (middle.Count > 0) setup.Middle = middle.ToArray();
            return setup;
        }

        public static void Apply(CallRuntime rt, string op)
        {
            var kv = op.Split(':');
            switch (kv[0])
            {
                case "s": rt.Hear(Enum.Parse<S>(kv[1])); break;
                case "l": rt.Line(Enum.Parse<LineSignal>(kv[1])); break;
                case "r": rt.PlaybackFinished(kv.Length > 1 ? long.Parse(kv[1]) : rt.PlaybackToken); break;
                case "rs": rt.PlaybackFinished(Math.Max(1, rt.PlaybackToken - 1)); break;
                case "a": rt.Advance(long.Parse(kv[1])); break;
                case "n": rt.AdvanceToNext(); break;
                case "tc": rt.TransferConnected(kv.Length > 1 ? long.Parse(kv[1]) : rt.TransferLeg); break;
                case "tf": rt.TransferFailed(kv.Length > 1 ? long.Parse(kv[1]) : rt.TransferLeg); break;
                case "drain": rt.DrainQuietly(); break;
                case "noisy":
                    for (int i = 0; i < 400 && rt.Stage != RuntimeStage.Ended; i++)
                    {
                        if (!rt.CallerTalking && !rt.LineClosed) rt.Hear(S.StartsTalking);
                        if (rt.Stage == RuntimeStage.Ended) break;
                        if (rt.PlaybackToken != 0) rt.PlaybackFinished(rt.PlaybackToken);
                        else if (!rt.AdvanceToNext()) break;
                    }
                    break;
                default: throw new FormatException("unknown op " + op);
            }
        }

        public static void Ops(CallRuntime rt, string ops)
        {
            foreach (var op in ops.Split(' ', StringSplitOptions.RemoveEmptyEntries)) Apply(rt, op);
        }

        public static int Replay(string setupText, string ops, bool showTrace)
        {
            var rt = new CallRuntime(ParseSetup(setupText));
            foreach (var op in ops.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                Apply(rt, op);
                Console.WriteLine($"{op,-22} t={rt.Now,7} {rt.Where} prompt={rt.PromptKey ?? "-"} token={rt.PlaybackToken} leg={rt.TransferLeg} talking={rt.CallerTalking}");
            }
            if (showTrace) foreach (var step in rt.Trace) Console.WriteLine("  " + step);
            Console.WriteLine("transport: " + string.Join(" | ", rt.Transport));
            Console.WriteLine("outcome: " + rt.Outcome());
            var problem = Broken(rt, rt.Stage == RuntimeStage.Ended);
            Console.WriteLine("invariants: " + (problem ?? "none broken"));
            return problem == null ? 0 : 2;
        }

        static CallRuntime Answered(CallSetup setup = null)
        {
            var rt = new CallRuntime(setup ?? new CallSetup());
            rt.Hear(S.PersonSpeaks);
            return rt;
        }

        static void PlayDisclosures(CallRuntime rt)
        {
            for (int i = 0; i < 8 && rt.Stage == RuntimeStage.Disclosures; i++) rt.PlaybackFinished(rt.PlaybackToken);
        }

        static CallRuntime InClosing(CallSetup setup)
        {
            var rt = Answered(setup);
            PlayDisclosures(rt);
            rt.AdvanceToNext();
            return rt;
        }

        static string Plays(CallRuntime rt) => string.Join(",", rt.Trace.Where(s => s.Kind == StepKind.Play).Select(s => s.What.Substring(s.What.IndexOf(':') + 1).Split(':')[0]));

        static string Legs(CallRuntime rt) => string.Join(",", rt.Trace.Where(s => s.Kind == StepKind.PullTransfer || s.Kind == StepKind.BridgeTransfer).Select(s => $"{s.Kind}@{s.At}:{s.Wait}ms"));

        public static void Run(Action<string, string, string> check, int seeds = 50000, int steps = 80, bool showTime = false)
        {
            var answers = new SortedDictionary<string, int>(StringComparer.Ordinal);
            void Call(string name, CallRuntime rt, string want)
            {
                bool ended = rt.Stage == RuntimeStage.Ended || rt.DrainQuietly();
                var problem = Broken(rt, true);
                var o = rt.Outcome();
                var key = o.Answer.ToString();
                answers[key] = answers.TryGetValue(key, out var n) ? n + 1 : 1;
                check("RT." + name, problem ?? (ended ? o.ToString() : "not ended " + rt.Where), want);
            }

            var rt = Answered();
            Call("S1 person answers, middle runs its course, polite close", rt,
                "NoCallBack end=Closing.AGENTHUNGUP by=agent cb=False stop=False appt=False tent=False cbk=False human=False xfer=False msg=False scripted=False effects=0");
            check("RT.S1b prompts in order", Plays(rt), "Disclosures.segment,Disclosures.segment,Disclosures.segment,Disclosures.segment,Disclosures.segment,Disclosures.segment,Closing.POLITECLOSE");
            check("RT.S1c the whole call in virtual time", rt.Now.ToString(), (60000 + 2000 + 1000).ToString());

            rt = InClosing(new CallSetup { Middle = new[] { MiddleOutcome.ReachedBooking } });
            check("RT.S2a booking reached: read-back asked", rt.Where, "Closing.CONFIRMINGAPPOINTMENT");
            rt.PlaybackFinished(rt.PlaybackToken);
            rt.Hear(S.Yes);
            Call("S2 scripted booking confirmed: no effect, marked scripted", rt,
                "ScriptedAppointmentConfirmed end=Closing.AGENTHUNGUP by=agent cb=False stop=False appt=True tent=False cbk=False human=False xfer=False msg=False scripted=True effects=0");

            rt = new CallRuntime(new CallSetup { VoicemailAllowed = true });
            rt.Hear(S.MachineGreeting);
            rt.Hear(S.Beep);
            check("RT.S3a voicemail: the message plays", rt.PromptKey ?? "none", "1:Pickup.message:0");
            rt.PlaybackFinished(rt.PlaybackToken);
            check("RT.S3b message left: hang-up sent", rt.Where + " " + string.Join("|", rt.Transport), "Closing.HANGINGUP 0 play 1 1:Pickup.message:0|0 hang up");
            Call("S3 voicemail, message left", rt,
                "NoCallBack end=Closing.AGENTHUNGUP by=agent cb=False stop=False appt=False tent=False cbk=False human=False xfer=False msg=True scripted=False effects=0");

            rt = new CallRuntime(new CallSetup());
            rt.Hear(S.MachineGreeting);
            Call("S4 voicemail not allowed", rt,
                "CallBack end=Closing.AGENTHUNGUP by=agent cb=True stop=False appt=False tent=False cbk=False human=False xfer=False msg=False scripted=False effects=0");

            rt = new CallRuntime(new CallSetup());
            rt.Advance(2000);
            check("RT.S5a two seconds of silence: hello", rt.PromptKey ?? "none", "1:Pickup.hello:1");
            rt.PlaybackFinished(rt.PlaybackToken);
            rt.Advance(1999);
            check("RT.S5b no second hello before two quiet seconds", rt.PromptKey ?? "none", "1:Pickup.hello:1");
            rt.Line(LineSignal.CallerHungUp);
            Call("S5 silence, hello, then they hang up", rt,
                "CallBack end=Pickup.CALLERHUNGUP by=caller cb=True stop=False appt=False tent=False cbk=False human=False xfer=False msg=False scripted=False effects=0");

            rt = new CallRuntime(new CallSetup());
            Call("S6 silence all the way", rt,
                "CallBack end=Closing.AGENTHUNGUP by=agent cb=True stop=False appt=False tent=False cbk=False human=False xfer=False msg=False scripted=False effects=0");
            check("RT.S6b two hellos then give up", Plays(rt), "Pickup.hello,Pickup.hello");

            rt = Answered();
            rt.PlaybackFinished(rt.PlaybackToken);
            rt.PlaybackFinished(rt.PlaybackToken);
            rt.Hear(S.Stop);
            check("RT.S7a stop mid-disclosures: acknowledged", rt.Where, "Closing.ACKNOWLEDGINGSTOP");
            Call("S7 stop mid-disclosures", rt,
                "StopCalling end=Closing.AGENTHUNGUP by=agent cb=False stop=True appt=False tent=False cbk=False human=False xfer=False msg=False scripted=False effects=0");
            check("RT.S7b nothing but the acknowledgement after the stop", Plays(rt), "Disclosures.segment,Disclosures.segment,Disclosures.segment,Closing.ACKNOWLEDGINGSTOP");

            rt = InClosing(new CallSetup { Middle = new[] { MiddleOutcome.HumanAsked }, TransferAvailable = true });
            long legStart = rt.Now;
            check("RT.S8a person asked: on hold, leg ringing", rt.Where + " leg=" + rt.TransferLeg, "Closing.ONHOLD leg=1");
            rt.Advance(5000);
            rt.Hear(S.No);
            check("RT.S8b no to holding: leg pulled back", Legs(rt), $"PullTransfer@{legStart + 5000}:5000ms");
            Call("S8 transfer then cancel", rt,
                "NoCallBack end=Closing.AGENTHUNGUP by=agent cb=False stop=False appt=False tent=False cbk=False human=False xfer=False msg=False scripted=False effects=0");

            rt = InClosing(new CallSetup { Middle = new[] { MiddleOutcome.HumanAsked }, TransferAvailable = true });
            legStart = rt.Now;
            rt.Advance(15000);
            rt.Hear(S.PersonSpeaks);
            rt.Advance(1500);
            rt.PlaybackFinished(rt.PlaybackToken);
            check("RT.S9a hello on hold restarts the hold wait", rt.Where + " wait=" + rt.ClosingVars.waitMs, "Closing.ONHOLD wait=20000");
            rt.Advance(3499);
            check("RT.S9b still ringing just before 20 s", rt.Where + " leg=" + rt.TransferLeg, "Closing.ONHOLD leg=1");
            rt.Advance(1);
            check("RT.S9c the leg is cut at exactly 20 s", rt.Where + " " + Legs(rt), $"Closing.CONFIRMINGCALLBACK PullTransfer@{legStart + 20000}:20000ms");
            rt.TransferConnected(1);
            check("RT.S9d a connect after the cut is stale", rt.Where, "Closing.CONFIRMINGCALLBACK");
            Call("S9 transfer times out at 20 s, specialist callback", rt,
                "CallBack end=Closing.AGENTHUNGUP by=agent cb=True stop=False appt=False tent=False cbk=False human=True xfer=False msg=False scripted=False effects=0");

            rt = InClosing(new CallSetup { Middle = new[] { MiddleOutcome.HumanAsked }, TransferAvailable = true });
            rt.Advance(8000);
            rt.TransferConnected(rt.TransferLeg);
            Call("S10 transfer connects", rt,
                "Transferred end=Closing.TRANSFERRED by=transfer cb=False stop=False appt=False tent=False cbk=False human=False xfer=True msg=False scripted=False effects=0");

            rt = InClosing(new CallSetup { Middle = new[] { MiddleOutcome.ReachedBooking } });
            rt.PlaybackFinished(rt.PlaybackToken);
            rt.Hear(S.OtherTime);
            check("RT.S11a another time: back to the booking stub with the move counted", rt.Where, "UnbuiltMiddle.Waiting");
            rt.AdvanceToNext();
            rt.PlaybackFinished(rt.PlaybackToken);
            rt.Hear(S.OtherTime);
            check("RT.S11b second move becomes a callback", rt.Where + " reschedules=" + rt.ClosingVars.reschedules, "Closing.CONFIRMINGCALLBACK reschedules=1");
            rt.PlaybackFinished(rt.PlaybackToken);
            rt.Hear(S.Yes);
            Call("S11 two moves then a callback", rt,
                "CallBack end=Closing.AGENTHUNGUP by=agent cb=True stop=False appt=False tent=False cbk=True human=False xfer=False msg=False scripted=True effects=0");

            rt = Answered();
            long first = rt.PlaybackToken;
            rt.Hear(S.StartsTalking);
            rt.PlaybackFinished(first);
            check("RT.S12a barge-in: the old receipt is stale", rt.Where + " seg=" + rt.SegmentIndex, "Disclosures.CALLERTALKING seg=0");
            rt.Hear(S.StopsTalking);
            check("RT.S12b the same part plays again with a new receipt", rt.Where + " seg=" + rt.SegmentIndex + " new=" + (rt.PlaybackToken != first && rt.PlaybackToken != 0), "Disclosures.PLAYINGSEGMENT seg=0 new=True");
            Call("S12 barge-in and replay", rt,
                "NoCallBack end=Closing.AGENTHUNGUP by=agent cb=False stop=False appt=False tent=False cbk=False human=False xfer=False msg=False scripted=False effects=0");

            rt = InClosing(new CallSetup { Middle = new[] { MiddleOutcome.ReachedBooking } });
            rt.PlaybackFinished(rt.PlaybackToken);
            rt.Advance(3000);
            rt.Hear(S.StartsTalking);
            rt.Advance(10000);
            check("RT.S13a no tick while they talk", rt.Where + " asks=" + rt.ClosingVars.stillThereAsks, "Closing.CONFIRMINGAPPOINTMENT asks=0");
            rt.Hear(S.StopsTalking);
            rt.Advance(4499);
            check("RT.S13b the 4.5 s wait restarts when they stop", rt.ClosingVars.stillThereAsks.ToString(), "0");
            rt.Advance(1);
            check("RT.S13c still there? after 4.5 s of quiet", rt.ClosingVars.stillThereAsks + " " + rt.PromptKey, "1 4:Closing.CONFIRMINGAPPOINTMENT:1:0:1:0:0");
            Call("S13 quiet timer follows waitMs and the caller", rt,
                "ScriptedAppointmentTentative end=Closing.AGENTHUNGUP by=agent cb=True stop=False appt=False tent=True cbk=False human=False xfer=False msg=False scripted=True effects=0");

            rt = Answered();
            PlayDisclosures(rt);
            rt.AdvanceToNext();
            rt.Hear(S.Bye);
            rt.DrainQuietly();
            rt.Hear(S.Stop);
            Call("S14 a stop label after the call ended still stops", rt,
                "StopCalling end=Closing.AGENTHUNGUP by=agent cb=False stop=True appt=False tent=False cbk=False human=False xfer=False msg=False scripted=False effects=0");

            rt = new CallRuntime(new CallSetup { Inbound = true });
            rt.Hear(S.BusinessGreeting);
            rt.Hear(S.LeadUnavailable);
            check("RT.S15a lead away: goodbye playing", rt.PromptKey ?? "none", "1:Pickup.goodbye");
            rt.PlaybackFinished(rt.PlaybackToken);
            Call("S15 the lead is out", rt,
                "CallBack end=Closing.AGENTHUNGUP by=agent cb=True stop=False appt=False tent=False cbk=False human=False xfer=False msg=False scripted=False effects=0");

            rt = new CallRuntime(new CallSetup());
            rt.Line(LineSignal.NotInService);
            Call("S16 dead number", rt,
                "DoNotCallBack end=Closing.AGENTHUNGUP by=agent cb=False stop=False appt=False tent=False cbk=False human=False xfer=False msg=False scripted=False effects=0");

            rt = InClosing(new CallSetup());
            rt.PlaybackFinished(rt.PlaybackToken);
            rt.Hear(S.StartsTalking);
            Apply(rt, "noisy");
            check("RT.B1a endless noise while waiting for the bye still ends the call", Broken(rt, true) ?? rt.Outcome().End + " at " + rt.Now, "Closing.AGENTHUNGUP at " + (60000 + CallRuntime.MaxTurnMs + 2000 + 1000));

            rt = Answered();
            rt.Hear(S.StartsTalking);
            Apply(rt, "noisy");
            check("RT.B1b endless noise during the disclosures still ends the call", Broken(rt, true) ?? rt.Outcome().End, "Closing.AGENTHUNGUP");

            rt = new CallRuntime(new CallSetup());
            rt.Hear(S.StartsTalking);
            rt.Hear(S.PersonSpeaks);
            check("RT.B2a caller already talking when the disclosures start: no part plays over them", rt.Where + " plays=" + rt.Trace.Count(x => x.Kind == StepKind.Play), "Disclosures.CALLERTALKING plays=0");
            rt.Hear(S.StopsTalking);
            check("RT.B2b the first part plays once they stop", rt.Where + " " + rt.PromptKey, "Disclosures.PLAYINGSEGMENT 2:Disclosures.segment:0:1");

            rt = InClosing(new CallSetup { Middle = new[] { MiddleOutcome.ReachedBooking } });
            rt.PlaybackFinished(rt.PlaybackToken);
            rt.Hear(S.Yes);
            rt.DrainQuietly();
            check("RT.B3 a booking the stub scripted is never reported as a real one", rt.Outcome().Answer.ToString(), "ScriptedAppointmentConfirmed");

            rt = Answered();
            Ops(rt, "s:StartsTalking a:30000 r s:StartsTalking");
            check("RT.C1 after a cut-off noisy turn, a real barge-in still stops the part", rt.Where + " seg=" + rt.SegmentIndex, "Disclosures.CALLERTALKING seg=1");
            Apply(rt, "noisy");
            check("RT.C1b endless noise in the disclosures ends through the interruption budget", Broken(rt, true) ?? rt.Outcome().End + " " + rt.Outcome().Answer, "Closing.AGENTHUNGUP NoCallBack");

            check("RT1.R1 red team r01: talked over three times, the agent says goodbye instead of hanging up mid-sentence",
                rt.Trace.Any(x => x.Kind == StepKind.Play && x.What.Contains("Closing.POLITECLOSE")) ? "polite close" : "silent hang-up", "polite close");

            rt = new CallRuntime(new CallSetup());
            Ops(rt, "s:BotDetected s:StartsTalking s:ScreenerPrompt a:15000 s:SpeechAtPickup a:15000");
            check("RT.C2 a cut-off turn never tells Pickup the caller finished", rt.Trace.Count(x => x.Kind == StepKind.Dispatch && x.What == "P.CALLER_DONE").ToString(), "0");

            var places = new List<(string name, Func<CallRuntime> reach)>
            {
                ("Pickup.SILENTPICKUP", () => new CallRuntime(new CallSetup())),
                ("Pickup.AGENTSAYSHELLO", () => { var r = new CallRuntime(new CallSetup()); r.Advance(2000); return r; }),
                ("Pickup.INBOUNDCALL", () => new CallRuntime(new CallSetup { Inbound = true })),
                ("Pickup.ALREADYTALKING", () => { var r = new CallRuntime(new CallSetup()); r.Hear(S.SpeechAtPickup); return r; }),
                ("Pickup.RELAYORCAPTIONS", () => { var r = new CallRuntime(new CallSetup()); r.Hear(S.RelayOperator); return r; }),
                ("Pickup.ONEWAYAUDIO", () => { var r = new CallRuntime(new CallSetup()); r.Hear(S.HelloRepeated); return r; }),
                ("Pickup.ASKINGFORLEAD", () => { var r = new CallRuntime(new CallSetup()); r.Hear(S.BusinessGreeting); return r; }),
                ("Pickup.HOLDINGFORLEAD", () => { var r = new CallRuntime(new CallSetup()); r.Hear(S.LeadFetching); return r; }),
                ("Pickup.WAITINGFORBEEP", () => { var r = new CallRuntime(new CallSetup { VoicemailAllowed = true }); r.Hear(S.MachineGreeting); return r; }),
                ("Pickup.LEAVINGMESSAGE", () => { var r = new CallRuntime(new CallSetup { VoicemailAllowed = true }); r.Hear(S.Beep); return r; }),
                ("Pickup.SCREENINGASSISTANT", () => { var r = new CallRuntime(new CallSetup()); r.Hear(S.ScreenerPrompt); return r; }),
                ("Pickup.BOTANSWERS", () => { var r = new CallRuntime(new CallSetup()); r.Hear(S.BotDetected); return r; }),
                ("Pickup.LEADAWAY", () => { var r = new CallRuntime(new CallSetup()); r.Hear(S.LeadUnavailable); return r; }),
                ("Disclosures.PLAYINGSEGMENT", () => Answered()),
                ("Disclosures.CALLERTALKING", () => { var r = Answered(); r.Hear(S.StartsTalking); return r; }),
                ("UnbuiltMiddle.Waiting", () => { var r = Answered(); PlayDisclosures(r); return r; }),
                ("Closing.CONFIRMINGAPPOINTMENT", () => InClosing(new CallSetup { Middle = new[] { MiddleOutcome.ReachedBooking } })),
                ("Closing.CONFIRMINGCALLBACK", () => InClosing(new CallSetup { Middle = new[] { MiddleOutcome.CallbackAsked } })),
                ("Closing.ONHOLD", () => InClosing(new CallSetup { Middle = new[] { MiddleOutcome.HumanAsked }, TransferAvailable = true })),
                ("Closing.STILLCONNECTING", () => { var r = InClosing(new CallSetup { Middle = new[] { MiddleOutcome.HumanAsked }, TransferAvailable = true }); r.Hear(S.PersonSpeaks); return r; }),
                ("Closing.POLITECLOSE", () => InClosing(new CallSetup())),
                ("Closing.THANKINGFORBOOKING", () => { var r = InClosing(new CallSetup { Middle = new[] { MiddleOutcome.ReachedBooking } }); r.Hear(S.Yes); return r; }),
                ("Closing.ACKNOWLEDGINGSTOP", () => { var r = Answered(); r.Hear(S.Stop); return r; }),
                ("Closing.ANSWERINGLASTQUESTION", () => { var r = InClosing(new CallSetup()); r.Hear(S.Question); return r; }),
                ("Closing.FINALGOODBYE", () => { var r = InClosing(new CallSetup()); r.Hear(S.Question); r.Hear(S.Question); return r; }),
                ("Closing.WAITINGFORBYE", () => { var r = InClosing(new CallSetup()); r.PlaybackFinished(r.PlaybackToken); return r; }),
                ("Closing.HANGINGUP", () => { var r = InClosing(new CallSetup()); r.Hear(S.Bye); return r; }),
            };
            var ends = new List<string>();
            foreach (var (name, reach) in places)
            {
                foreach (var how in new[] { LineSignal.CallerHungUp, LineSignal.LineDropped })
                {
                    var call = reach();
                    string at = call.Where;
                    int playsBefore = call.Trace.Count(s => s.Kind == StepKind.Play);
                    call.Line(how);
                    int playsAfter = call.Trace.Count(s => s.Kind == StepKind.Play);
                    var problem = Broken(call, true);
                    var o = call.Outcome();
                    check($"RT.H {how} during {name}", problem ?? $"{at} -> {o.End} {o.Answer} plays+{playsAfter - playsBefore}",
                        $"{name} -> {o.End} {o.Answer} plays+0");
                    if (how == LineSignal.CallerHungUp) ends.Add($"{name}>{o.End}");
                }
            }
            check("RT.H ends after a caller hang-up", string.Join(" ", ends),
                "Pickup.SILENTPICKUP>Pickup.CALLERHUNGUP Pickup.AGENTSAYSHELLO>Pickup.CALLERHUNGUP Pickup.INBOUNDCALL>Pickup.CALLERHUNGUP Pickup.ALREADYTALKING>Pickup.CALLERHUNGUP Pickup.RELAYORCAPTIONS>Pickup.CALLERHUNGUP Pickup.ONEWAYAUDIO>Pickup.CALLERHUNGUP Pickup.ASKINGFORLEAD>Pickup.CALLERHUNGUP Pickup.HOLDINGFORLEAD>Pickup.CALLERHUNGUP Pickup.WAITINGFORBEEP>Closing.AGENTHUNGUP Pickup.LEAVINGMESSAGE>Closing.AGENTHUNGUP Pickup.SCREENINGASSISTANT>Pickup.CALLERHUNGUP Pickup.BOTANSWERS>Closing.AGENTHUNGUP Pickup.LEADAWAY>Pickup.CALLERHUNGUP Disclosures.PLAYINGSEGMENT>Disclosures.HUNGUP Disclosures.CALLERTALKING>Disclosures.HUNGUP UnbuiltMiddle.Waiting>UnbuiltMiddle.CallerHungUp Closing.CONFIRMINGAPPOINTMENT>Closing.CALLERHUNGUP Closing.CONFIRMINGCALLBACK>Closing.CALLERHUNGUP Closing.ONHOLD>Closing.CALLERHUNGUP Closing.STILLCONNECTING>Closing.CALLERHUNGUP Closing.POLITECLOSE>Closing.CALLERHUNGUP Closing.THANKINGFORBOOKING>Closing.CALLERHUNGUP Closing.ACKNOWLEDGINGSTOP>Closing.CALLERHUNGUP Closing.ANSWERINGLASTQUESTION>Closing.CALLERHUNGUP Closing.FINALGOODBYE>Closing.CALLERHUNGUP Closing.WAITINGFORBYE>Closing.CALLERHUNGUP Closing.HANGINGUP>Closing.AGENTHUNGUP");

            check("RT.O scripted call outcomes", string.Join(" ", answers.Select(a => $"{a.Key}={a.Value}")),
                "CallBack=6 DoNotCallBack=1 NoCallBack=4 ScriptedAppointmentConfirmed=1 ScriptedAppointmentTentative=1 StopCalling=2 Transferred=1");

            var sw = System.Diagnostics.Stopwatch.StartNew();
            string fail = null;
            long totalSteps = 0, totalTime = 0;
            var seen = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var cover = new SortedDictionary<string, int>(StringComparer.Ordinal);
            for (int seed = 1; seed <= seeds && fail == null; seed++)
            {
                var problem = RunSeed(seed, steps, out var call);
                if (problem != null) { fail = $"seed {seed}: {problem}"; break; }
                totalSteps += call.Trace.Count;
                foreach (var st in call.Trace)
                {
                    string c = st.Kind switch
                    {
                        StepKind.StageStart => "start." + st.Stage,
                        StepKind.StartTransfer => "legs",
                        StepKind.CapFired => "caps",
                        StepKind.BridgeTransfer => "bridged",
                        StepKind.StaleReceipt => "staleReceipts",
                        StepKind.StaleTransfer => "staleTransfer",
                        StepKind.LateStop => "lateStops",
                        StepKind.Tick => "ticks",
                        StepKind.Play => "prompts",
                        StepKind.HangUpSent => "hangUps",
                        _ => null,
                    };
                    if (c != null) cover[c] = cover.TryGetValue(c, out var m) ? m + 1 : 1;
                }
                var o = call.Outcome();
                var extra = new List<string>();
                if (o.PickupEnd != "") extra.Add("pickup." + o.PickupEnd);
                if (call.Trace.Any(x => x.Kind == StepKind.StageStart && x.Stage == RuntimeStage.Disclosures)) extra.Add("disclosures." + call.DisclosuresState);
                if (call.PickupRelay && call.Trace.Any(x => x.Kind == StepKind.StageStart && x.Stage == RuntimeStage.Closing)) extra.Add("relay.Closing");
                if (call.Trace.Any(x => x.Kind == StepKind.Dispatch && x.What == "D.TALK_TIMEOUT")) extra.Add("talkTimeouts");
                foreach (var k in extra) cover[k] = cover.TryGetValue(k, out var x2) ? x2 + 1 : 1;
                var endKey = "end." + o.End;
                cover[endKey] = cover.TryGetValue(endKey, out var e2) ? e2 + 1 : 1;
                totalTime += call.Now;
                var key = call.Outcome().Answer.ToString();
                seen[key] = seen.TryGetValue(key, out var n) ? n + 1 : 1;
            }
            var okText = $"no invariant broken in {seeds} seeded calls of {steps} random steps";
            check("RT.X1 seeded search over the linked call", fail ?? okText, okText);
            Console.WriteLine($"RT.X1 answers {string.Join(" ", seen.Select(a => $"{a.Key}={a.Value}"))} trace steps={totalSteps} virtual hours={totalTime / 3600000.0:F1}");
            Console.WriteLine("RT.X1 coverage " + string.Join(" ", cover.Select(a => $"{a.Key}={a.Value}")));
            if (showTime) Console.WriteLine($"RT.X1 took {sw.ElapsedMilliseconds} ms");
        }
    }
}
