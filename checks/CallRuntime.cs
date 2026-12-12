using System;
using System.Collections.Generic;
using P = Machines.PickupSm.EventId;
using D = Machines.DisclosuresPlayingSm.EventId;
using C = Machines.ClosingSm.EventId;

namespace Machines
{
    public enum CallerSignal
    {
        StartsTalking, StopsTalking,
        PersonSpeaks, SpeechAtPickup, HelloRepeated, AgentHeard,
        MachineGreeting, Beep, ScreenerPrompt, ScreenerDeclined, BotDetected, BusinessGreeting, RelayOperator,
        LeadConfirmed, LeadFetching, LeadUnavailable, WrongNumber,
        Yes, No, OtherTime, Question, Bye, NotInterested, HumanAsked, Stop,
        HoldAsked, Back, Distress
    }

    public enum LineSignal { CallerHungUp, LineDropped, CallEnded, NotInService, Unreachable }

    public enum RuntimeStage { Pickup, Disclosures, UnbuiltMiddle, Closing, Ended }

    public enum DialerAnswer { StopCalling, DoNotCallBack, Transferred, AppointmentConfirmed, AppointmentTentative, ScriptedAppointmentConfirmed, ScriptedAppointmentTentative, CallBack, NoCallBack }

    public enum StepKind
    {
        StageStart, Signal, Line, Dispatch, WaitChanged, Armed, Tick, PickupTimeout, MiddleDone, CapFired,
        Play, StopPlayback, Receipt, StaleReceipt, Refused, StartTransfer, PullTransfer, BridgeTransfer, StaleTransfer,
        HangUpSent, Dropped, LateStop, TurnCut, Ended
    }

    public readonly struct Step
    {
        public readonly long At;
        public readonly StepKind Kind;
        public readonly RuntimeStage Stage;
        public readonly int Instance;
        public readonly string What;
        public readonly int Wait;
        public readonly long Id;

        public Step(long at, StepKind kind, RuntimeStage stage, int instance, string what, int wait, long id)
        {
            At = at; Kind = kind; Stage = stage; Instance = instance; What = what; Wait = wait; Id = id;
        }

        public override string ToString() => $"{At,7} {Kind} {Stage}#{Instance} {What} w={Wait} id={Id}";
    }

    public sealed class CallSetup
    {
        public bool Inbound;
        public bool VoicemailAllowed;
        public bool AdmtRequired;
        public bool TransferAvailable;
        public MiddleOutcome[] Middle = { MiddleOutcome.RanCourse };
        public int MiddleMs = 60000;
    }

    public sealed class CallOutcome
    {
        public string End;
        public string ClosedBy;
        public string PickupEnd;
        public DialerAnswer Answer;
        public bool CallBack, StopRequested, AppointmentConfirmed, AppointmentTentative, CallbackConfirmed, HumanCallback, Transferred;
        public bool MessageLeft, NumberDead, ScriptedBooking;
        public IReadOnlyList<string> Effects;
        public long DurationMs;
        public int Prompts;

        public override string ToString() =>
            $"{Answer} end={End} by={ClosedBy} cb={CallBack} stop={StopRequested} appt={AppointmentConfirmed} tent={AppointmentTentative} cbk={CallbackConfirmed} human={HumanCallback} xfer={Transferred} msg={MessageLeft} scripted={ScriptedBooking} effects={Effects.Count}";
    }

    public sealed class CallRuntime
    {
        public const int PickupSilenceMs = 2000;
        public const int PickupTimeoutMs = 15000;
        public const int TransferCapMs = 20000;
        public const int MaxTurnMs = 30000;
        const long Never = long.MaxValue;

        readonly CallSetup setup;
        readonly List<Step> trace = new List<Step>();
        readonly List<string> transport = new List<string>();
        readonly List<string> effects = new List<string>();

        PickupSm pickup;
        DisclosuresPlayingSm disclosures;
        UnbuiltMiddleStub middle;
        ClosingSm closing;
        bool lateStop, noiseOnly, scriptedBooking, hangUpCommand, callerTalking, quietReset, transferConnected, wrongPersonLater;
        string pickupEnd = "", closedBy = "";
        int instance, middleIndex, prompts;
        string promptKey;
        long token, nextToken, legId, nextLeg, legStart;
        long quietDeadline = Never, pickupDeadline = Never, middleDeadline = Never, capDeadline = Never, turnDeadline = Never;
        int quietWait, quietInstance;
        PickupSm.StateId pickupSeen;
        RuntimeStage endedIn = RuntimeStage.Ended;

        public long Now { get; private set; }
        public RuntimeStage Stage { get; private set; }
        public bool LineClosed { get; private set; }
        public bool StopHeard { get; private set; }
        public long PlaybackToken => token;
        public long TransferLeg => legId;
        public bool CallerTalking => callerTalking;
        public IReadOnlyList<Step> Trace => trace;
        public IReadOnlyList<string> Transport => transport;
        public IReadOnlyList<string> Effects => effects;
        public PickupSm.StateId PickupState => pickup.stateId;
        public DisclosuresPlayingSm.StateId DisclosuresState => disclosures.stateId;
        public UnbuiltMiddleStub.State MiddleState => middle == null ? UnbuiltMiddleStub.State.Waiting : middle.Current;
        public ClosingSm.StateId ClosingState => closing.stateId;
        public ClosingSm.Vars ClosingVars => closing.vars;
        public bool PickupRelay => pickup.vars.relayMode;
        public bool DisclosuresRelay => disclosures.vars.relayMode;
        public int SegmentIndex => disclosures.vars.segmentIndex;
        public string PromptKey => promptKey;

        public string Where => Stage switch
        {
            RuntimeStage.Pickup => "Pickup." + pickup.stateId,
            RuntimeStage.Disclosures => "Disclosures." + disclosures.stateId,
            RuntimeStage.UnbuiltMiddle => "UnbuiltMiddle." + middle.Current,
            RuntimeStage.Closing => "Closing." + closing.stateId,
            _ => "Ended",
        };

        public CallRuntime(CallSetup callSetup)
        {
            setup = callSetup;
            pickup.vars.inbound = setup.Inbound;
            pickup.vars.voicemailAllowed = setup.VoicemailAllowed;
            pickup.Start();
            pickupSeen = pickup.stateId;
            Begin(RuntimeStage.Pickup);
            Settle();
        }

        public long NextDeadline => Math.Min(Math.Min(Math.Min(quietDeadline, pickupDeadline), Math.Min(middleDeadline, capDeadline)), turnDeadline);

        public void Hear(CallerSignal s)
        {
            Log(StepKind.Signal, s.ToString());
            if (s == CallerSignal.Stop) StopHeard = true;
            if (Stage == RuntimeStage.Ended)
            {
                if (s == CallerSignal.Stop && !lateStop) { lateStop = true; Log(StepKind.LateStop, ""); }
                else Log(StepKind.Dropped, s.ToString());
                return;
            }
            if (s == CallerSignal.StartsTalking || s == CallerSignal.StopsTalking)
            {
                if (hangUpCommand || LineClosed) { Log(StepKind.Dropped, s.ToString()); return; }
                bool talking = s == CallerSignal.StartsTalking;
                if (talking == callerTalking || (talking && noiseOnly && Stage != RuntimeStage.Disclosures)) { Log(StepKind.Dropped, s.ToString()); return; }
                if (talking) { callerTalking = true; quietReset = true; turnDeadline = Now + MaxTurnMs; }
                else EndTurn(false);
                Settle();
                return;
            }
            quietReset = true;
            noiseOnly = false;
            switch (Stage)
            {
                case RuntimeStage.Pickup:
                    if (PickupLabel(s, out var pe)) ToPickup(pe); else Log(StepKind.Dropped, s.ToString());
                    break;
                case RuntimeStage.Disclosures:
                    if (DisclosuresLabel(s, out var de)) ToDisclosures(de); else Log(StepKind.Dropped, s.ToString());
                    break;
                case RuntimeStage.UnbuiltMiddle:
                    if (s == CallerSignal.Stop) middle.Stop();
                    else if (s == CallerSignal.HumanAsked) middle.PersonAsked();
                    else if (s == CallerSignal.NotInterested || s == CallerSignal.Distress) middle.NotInterested();
                    else if (s == CallerSignal.OtherTime) middle.CallLater();
                    // the lead isn't there and never will be (wrong number, moved, died): close and don't call again
                    else if (s == CallerSignal.WrongNumber) { wrongPersonLater = true; middle.NotInterested(); }
                    else { Log(StepKind.Dropped, s.ToString()); break; }
                    Log(StepKind.Dispatch, "middle " + middle.Current);
                    break;
                case RuntimeStage.Closing:
                    if (s == CallerSignal.WrongNumber) { wrongPersonLater = true; ToClosing(C.NOT_INTERESTED); break; }
                    if (ClosingLabel(s, out var ce)) ToClosing(ce); else Log(StepKind.Dropped, s.ToString());
                    break;
            }
            Settle();
        }

        void EndTurn(bool cut)
        {
            callerTalking = false;
            turnDeadline = Never;
            quietReset = true;
            if (Stage == RuntimeStage.Pickup) { if (!cut) ToPickup(P.CALLER_DONE); }
            else if (Stage == RuntimeStage.Disclosures && disclosures.stateId == DisclosuresPlayingSm.StateId.CALLERTALKING) ToDisclosures(D.CALLER_DONE);
        }

        public void Line(LineSignal s)
        {
            Log(StepKind.Line, s.ToString());
            if (Stage == RuntimeStage.Ended) { Log(StepKind.Dropped, s.ToString()); return; }
            bool closes = s == LineSignal.CallerHungUp || s == LineSignal.LineDropped || s == LineSignal.CallEnded;
            if (!closes && Stage != RuntimeStage.Pickup) { Log(StepKind.Dropped, s.ToString()); return; }
            if (closes)
            {
                if (!LineClosed && !hangUpCommand) closedBy = s == LineSignal.CallerHungUp ? "caller" : "line";
                LineClosed = true;
                callerTalking = false;
                turnDeadline = Never;
            }
            switch (Stage)
            {
                case RuntimeStage.Pickup:
                    ToPickup(s == LineSignal.NotInService ? P.NOT_IN_SERVICE : s == LineSignal.Unreachable ? P.UNREACHABLE : P.HANGUP);
                    break;
                case RuntimeStage.Disclosures: ToDisclosures(s == LineSignal.LineDropped ? D.LINE_DROPPED : D.HANGUP); break;
                case RuntimeStage.UnbuiltMiddle: if (s == LineSignal.LineDropped) middle.Dropped(); else middle.HangUp(); Log(StepKind.Dispatch, "middle " + middle.Current); break;
                case RuntimeStage.Closing:
                    ToClosing(s == LineSignal.CallerHungUp ? C.HANGUP : s == LineSignal.LineDropped ? C.LINE_DROPPED : C.CALL_ENDED);
                    break;
            }
            Settle();
        }

        public void PlaybackFinished(long receipt)
        {
            if (receipt == 0 || receipt != token || Stage == RuntimeStage.Ended)
            {
                Log(StepKind.StaleReceipt, "", 0, receipt);
                return;
            }
            token = 0;
            quietReset = true;
            Log(StepKind.Receipt, promptKey, Stage == RuntimeStage.Closing ? closing.vars.waitMs : 0, receipt);
            switch (Stage)
            {
                case RuntimeStage.Pickup:
                    if (pickup.stateId == PickupSm.StateId.LEAVINGMESSAGE) ToPickup(P.MESSAGE_DONE);
                    else if (IsPickupGoodbye(pickup.stateId)) ToPickup(P.GOODBYE_DONE);
                    break;
                case RuntimeStage.Disclosures: ToDisclosures(D.SEGMENT_DONE); break;
                case RuntimeStage.Closing: ToClosing(C.SPEECH_DONE); break;
            }
            Settle();
        }

        public void TransferConnected(long leg) => TransferNews(leg, C.TRANSFER_CONNECTED);
        public void TransferFailed(long leg) => TransferNews(leg, C.TRANSFER_FAILED);

        void TransferNews(long leg, C e)
        {
            if (leg == 0 || leg != legId || Stage != RuntimeStage.Closing)
            {
                Log(StepKind.StaleTransfer, e.ToString(), 0, leg);
                return;
            }
            ToClosing(e);
            Settle();
        }

        public void Advance(long ms)
        {
            if (ms < 0) return;
            long target = Now + ms;
            while (Stage != RuntimeStage.Ended && NextDeadline <= target) FireNext();
            if (Now < target) Now = target;
        }

        public bool AdvanceToNext()
        {
            if (Stage == RuntimeStage.Ended || NextDeadline == Never) return false;
            FireNext();
            return true;
        }

        void FireNext()
        {
            long at = NextDeadline;
            Now = at;
            if (capDeadline == at)
            {
                capDeadline = Never;
                Log(StepKind.CapFired, "", TransferCapMs, legId);
                Pull("cap");
                ToClosing(C.TRANSFER_FAILED);
            }
            else if (quietDeadline == at)
            {
                quietDeadline = Never;
                int current = QuietWait();
                Log(StepKind.Tick, "", quietWait, quietInstance);
                if (current != quietWait || quietInstance != instance) Log(StepKind.Dropped, "stale tick");
                else if (Stage == RuntimeStage.Pickup) ToPickup(P.SILENCE_TICK);
                else if (Stage == RuntimeStage.Closing) ToClosing(C.SILENCE_TICK);
                else if (Stage == RuntimeStage.Disclosures) ToDisclosures(D.SILENCE_TICK);
                quietReset = true;
            }
            else if (turnDeadline == at)
            {
                bool talkOver = Stage == RuntimeStage.Disclosures && disclosures.stateId == DisclosuresPlayingSm.StateId.CALLERTALKING;
                if (talkOver) ToDisclosures(D.TALK_TIMEOUT);
                if (talkOver && disclosures.stateId == DisclosuresPlayingSm.StateId.CALLERTALKING) turnDeadline = Now + MaxTurnMs;
                else
                {
                    Log(StepKind.TurnCut, "", MaxTurnMs);
                    noiseOnly = true;
                    EndTurn(true);
                }
            }
            else if (pickupDeadline == at)
            {
                pickupDeadline = Now + PickupTimeoutMs;
                Log(StepKind.PickupTimeout, "");
                ToPickup(P.PICKUP_TIMEOUT);
            }
            else
            {
                middleDeadline = Never;
                var outcome = setup.Middle.Length == 0 ? MiddleOutcome.RanCourse : setup.Middle[Math.Min(middleIndex, setup.Middle.Length - 1)];
                middleIndex++;
                if (outcome == MiddleOutcome.ReachedBooking) scriptedBooking = true;
                middle.Scripted(outcome);
                Log(StepKind.MiddleDone, outcome.ToString());
            }
            Settle();
        }

        // A live middle (the red-team harness) decides the stage's outcome itself instead of waiting for MiddleMs.
        public void MiddleDecided(MiddleOutcome outcome)
        {
            if (Stage != RuntimeStage.UnbuiltMiddle) return;
            middleDeadline = Never;
            if (outcome == MiddleOutcome.ReachedBooking) scriptedBooking = true;
            middle.Scripted(outcome);
            Log(StepKind.MiddleDone, "live " + outcome);
            Settle();
        }

        public bool DrainQuietly(int maxSteps = 400)
        {
            for (int i = 0; i < maxSteps && Stage != RuntimeStage.Ended; i++)
            {
                if (callerTalking) Hear(CallerSignal.StopsTalking);
                else if (token != 0) PlaybackFinished(token);
                else if (!AdvanceToNext()) return false;
            }
            return Stage == RuntimeStage.Ended;
        }

        // the lead can't be reached at this number: Pickup or the notice heard it, or the middle or Closing did later
        // A talk-over during the notice that turned out to be the caller engaging (a question, a yes, "say again")
        // is not the talk-over the give-up limit guards against. The voice layer knows the words before the
        // caller finishes, so it can take that talk-over back, a few times per call.
        int bargeForgiven;
        public bool ForgiveBargeIn()
        {
            if (Stage != RuntimeStage.Disclosures || bargeForgiven >= 6 || disclosures.vars.bargeInCount <= 0) return false;
            disclosures.vars.bargeInCount -= 1; bargeForgiven += 1;
            return true;
        }

        public bool WrongPerson => pickupEnd == PickupSm.StateId.DONOTCALLBACK.ToString() || (disclosures.vars.wrongPerson) || wrongPersonLater;

        public CallOutcome Outcome()
        {
            var o = new CallOutcome { End = EndName(), ClosedBy = closedBy == "" ? "open" : closedBy, PickupEnd = pickupEnd, Effects = effects, DurationMs = Now, Prompts = prompts, ScriptedBooking = scriptedBooking };
            o.MessageLeft = pickup.vars.messageLeft;
            o.NumberDead = pickup.vars.numberDead;
            if (endedIn == RuntimeStage.Closing || Stage == RuntimeStage.Closing)
            {
                var x = closing.vars;
                o.CallBack = x.callBack; o.StopRequested = x.stopRequested; o.AppointmentConfirmed = x.appointmentConfirmed;
                o.AppointmentTentative = x.appointmentTentative; o.CallbackConfirmed = x.callbackConfirmed; o.HumanCallback = x.humanCallback;
                o.Transferred = x.transferred;
            }
            else if (endedIn == RuntimeStage.UnbuiltMiddle) o.CallBack = middle.CallBack || middle.Current == UnbuiltMiddleStub.State.LineDropped;
            else if (endedIn == RuntimeStage.Disclosures) o.CallBack = pickup.vars.callBack || disclosures.vars.callBack;
            else o.CallBack = pickup.vars.callBack;
            if (lateStop) o.StopRequested = true;
            if (o.StopRequested)
            {
                o.CallBack = false; o.AppointmentConfirmed = false; o.AppointmentTentative = false; o.CallbackConfirmed = false; o.HumanCallback = false;
            }
            bool doNotCall = WrongPerson;
            o.Answer = o.StopRequested ? DialerAnswer.StopCalling
                : doNotCall ? DialerAnswer.DoNotCallBack
                : o.Transferred ? DialerAnswer.Transferred
                : o.AppointmentConfirmed ? (scriptedBooking ? DialerAnswer.ScriptedAppointmentConfirmed : DialerAnswer.AppointmentConfirmed)
                : o.AppointmentTentative ? (scriptedBooking ? DialerAnswer.ScriptedAppointmentTentative : DialerAnswer.AppointmentTentative)
                : o.CallBack ? DialerAnswer.CallBack
                : DialerAnswer.NoCallBack;
            return o;
        }

        string EndName()
        {
            if (Stage != RuntimeStage.Ended) return "running " + Where;
            for (int i = trace.Count - 1; i >= 0; i--) if (trace[i].Kind == StepKind.Ended) return trace[i].What;
            return "Ended";
        }

        static bool PickupLabel(CallerSignal s, out P e)
        {
            switch (s)
            {
                case CallerSignal.PersonSpeaks: e = P.PERSON_SPEAKS; return true;
                case CallerSignal.SpeechAtPickup: e = P.SPEECH_AT_PICKUP; return true;
                case CallerSignal.HelloRepeated: e = P.HELLO_REPEATED; return true;
                case CallerSignal.AgentHeard: e = P.AGENT_HEARD; return true;
                case CallerSignal.MachineGreeting: e = P.MACHINE_GREETING; return true;
                case CallerSignal.Beep: e = P.BEEP; return true;
                case CallerSignal.ScreenerPrompt: e = P.SCREENER_PROMPT; return true;
                case CallerSignal.ScreenerDeclined: e = P.SCREENER_DECLINED; return true;
                case CallerSignal.BotDetected: e = P.BOT_DETECTED; return true;
                case CallerSignal.BusinessGreeting: e = P.BUSINESS_GREETING; return true;
                case CallerSignal.RelayOperator: e = P.RELAY_OPERATOR; return true;
                case CallerSignal.LeadConfirmed: e = P.LEAD_CONFIRMED; return true;
                case CallerSignal.LeadFetching: e = P.LEAD_FETCHING; return true;
                case CallerSignal.LeadUnavailable: e = P.LEAD_UNAVAILABLE; return true;
                case CallerSignal.WrongNumber: e = P.WRONG_NUMBER; return true;
                case CallerSignal.Stop: e = P.STOP; return true;
                case CallerSignal.NotInterested: e = P.NOT_INTERESTED; return true;
                case CallerSignal.HumanAsked: e = P.HUMAN_ASKED; return true;
                case CallerSignal.Yes:
                case CallerSignal.No:
                case CallerSignal.OtherTime:
                case CallerSignal.Question:
                case CallerSignal.Bye: e = P.PERSON_SPEAKS; return true;
                default: e = default; return false;
            }
        }

        static bool ClosingLabel(CallerSignal s, out C e)
        {
            switch (s)
            {
                case CallerSignal.PersonSpeaks: e = C.PERSON_SPEAKS; return true;
                case CallerSignal.Yes: e = C.CALLEE_YES; return true;
                case CallerSignal.No: e = C.CALLEE_NO; return true;
                case CallerSignal.OtherTime: e = C.OTHER_TIME; return true;
                case CallerSignal.Question: e = C.QUESTION; return true;
                case CallerSignal.Bye: e = C.BYE; return true;
                case CallerSignal.NotInterested: case CallerSignal.Distress: e = C.NOT_INTERESTED; return true;
                case CallerSignal.Back: e = C.CALLER_BACK; return true;
                case CallerSignal.HoldAsked: e = C.HOLD_ASKED; return true;
                case CallerSignal.HumanAsked: e = C.HUMAN_ASKED; return true;
                case CallerSignal.Stop: e = C.STOP; return true;
                default: e = default; return false;
            }
        }

        bool DisclosuresLabel(CallerSignal s, out D e)
        {
            var at = disclosures.stateId;
            bool waiting = at == DisclosuresPlayingSm.StateId.ONHOLD || at == DisclosuresPlayingSm.StateId.WAITINGFORLEAD;
            switch (s)
            {
                case CallerSignal.Stop: e = D.STOP; return true;
                case CallerSignal.HumanAsked: e = D.HUMAN_ASKED; return true;
                case CallerSignal.NotInterested: e = D.NOT_INTERESTED; return true;
                case CallerSignal.OtherTime: e = D.OTHER_TIME; return true;
                case CallerSignal.WrongNumber: e = D.WRONG_NUMBER; return true;
                case CallerSignal.LeadUnavailable: e = D.LEAD_UNAVAILABLE; return true;
                case CallerSignal.LeadFetching: e = D.LEAD_FETCHING; return true;
                case CallerSignal.LeadConfirmed: e = waiting ? D.LEAD_CONFIRMED : default; return waiting;
                case CallerSignal.HoldAsked: e = D.HOLD_ASKED; return true;
                case CallerSignal.Distress: e = D.DISTRESS; return true;
                case CallerSignal.Back:
                case CallerSignal.PersonSpeaks:
                case CallerSignal.Yes:
                    e = D.CALLER_BACK; return waiting;
                default: e = default; return false;
            }
        }

        static bool IsPickupGoodbye(PickupSm.StateId s) =>
            s == PickupSm.StateId.BOTANSWERS || s == PickupSm.StateId.BUSINESSANSWERS || s == PickupSm.StateId.LEADAWAY;

        static bool IsPickupEnd(PickupSm.StateId s) =>
            s == PickupSm.StateId.READYFOROPENING || s == PickupSm.StateId.LEFTMESSAGE || s == PickupSm.StateId.CALLBACKLATER ||
            s == PickupSm.StateId.DONOTCALLBACK || s == PickupSm.StateId.STOPCALLING || s == PickupSm.StateId.CALLERHUNGUP ||
            s == PickupSm.StateId.NOTINTERESTED || s == PickupSm.StateId.HUMANASKED;

        public static bool IsClosingEnd(ClosingSm.StateId s) =>
            s == ClosingSm.StateId.AGENTHUNGUP || s == ClosingSm.StateId.CALLERHUNGUP || s == ClosingSm.StateId.LINEDROPPED ||
            s == ClosingSm.StateId.TRANSFERRED || s == ClosingSm.StateId.BACKTOBOOKING;

        void ToPickup(P e)
        {
            Log(StepKind.Dispatch, "P." + e);
            pickup.DispatchEvent(e);
        }

        void ToDisclosures(D e)
        {
            Log(StepKind.Dispatch, "D." + e);
            disclosures.DispatchEvent(e);
        }

        void ToClosing(C e)
        {
            int before = closing.vars.waitMs;
            Log(StepKind.Dispatch, "C." + e, before);
            closing.DispatchEvent(e);
            if (closing.vars.waitMs != before) Log(StepKind.WaitChanged, closing.stateId.ToString(), closing.vars.waitMs);
        }

        void Begin(RuntimeStage stage)
        {
            Stage = stage;
            instance++;
            quietReset = true;
            Log(StepKind.StageStart, stage == RuntimeStage.Closing ? closing.stateId.ToString() : "", stage == RuntimeStage.Closing ? closing.vars.waitMs : 0);
        }

        void StartClosing(ClosingSm c)
        {
            closing = c;
            Begin(RuntimeStage.Closing);
            if (LineClosed) ToClosing(C.HANGUP);
        }

        void Finish(string end)
        {
            endedIn = Stage;
            Stage = RuntimeStage.Ended;
            Log(StepKind.Ended, end);
        }

        void Settle()
        {
            for (int guard = 0; guard < 16; guard++)
            {
                var before = Stage;
                int beforeInstance = instance;
                Link();
                if (Stage == before && instance == beforeInstance) break;
            }
            if (Stage == RuntimeStage.Disclosures && callerTalking && disclosures.stateId == DisclosuresPlayingSm.StateId.PLAYINGSEGMENT) ToDisclosures(D.BARGE_IN);
            SyncTransfer();
            SyncPrompt();
            SyncHangUp();
            SyncTimers();
            if (Stage == RuntimeStage.Ended) Quiesce();
        }

        void Link()
        {
            switch (Stage)
            {
                case RuntimeStage.Pickup:
                    if (pickup.stateId != pickupSeen) { pickupSeen = pickup.stateId; pickupDeadline = Never; }
                    if (!IsPickupEnd(pickup.stateId)) return;
                    pickupEnd = pickup.stateId.ToString();
                    if (CallLinks.DisclosuresAfterPickup(pickup, setup.AdmtRequired, out disclosures))
                    {
                        Begin(RuntimeStage.Disclosures);
                        if (LineClosed) ToDisclosures(D.HANGUP);
                    }
                    else if (Stages.ClosingAfterPickup(pickup, out var c, setup.TransferAvailable)) StartClosing(c);
                    else Finish("Pickup." + pickup.stateId);
                    return;
                case RuntimeStage.Disclosures:
                    if (CallLinks.MiddleAfterDisclosures(disclosures, pickup.vars.callBack, out middle))
                    {
                        Begin(RuntimeStage.UnbuiltMiddle);
                        if (LineClosed) middle.HangUp();
                    }
                    else if (CallLinks.ClosingAfterDisclosures(disclosures, pickup.vars.callBack, setup.TransferAvailable, out var c)) StartClosing(c);
                    else if (disclosures.stateId == DisclosuresPlayingSm.StateId.HUNGUP || disclosures.stateId == DisclosuresPlayingSm.StateId.LINEDROPPED) Finish("Disclosures." + disclosures.stateId);
                    return;
                case RuntimeStage.UnbuiltMiddle:
                    if (!middle.Ended) return;
                    if (CallLinks.ClosingAfterMiddle(middle, setup.TransferAvailable, out var mc)) StartClosing(mc);
                    else Finish("UnbuiltMiddle." + middle.Current);
                    return;
                case RuntimeStage.Closing:
                    if (CallLinks.MiddleAfterClosing(closing, out var again))
                    {
                        middle = again;
                        Begin(RuntimeStage.UnbuiltMiddle);
                        if (LineClosed) middle.HangUp();
                    }
                    else if (IsClosingEnd(closing.stateId)) Finish("Closing." + closing.stateId);
                    return;
            }
        }

        void SyncTransfer()
        {
            bool inTransfer = Stage == RuntimeStage.Closing &&
                (closing.stateId == ClosingSm.StateId.ONHOLD || closing.stateId == ClosingSm.StateId.STILLCONNECTING);
            if (legId != 0 && Stage == RuntimeStage.Ended && closing.stateId == ClosingSm.StateId.TRANSFERRED)
            {
                Log(StepKind.BridgeTransfer, "", (int)(Now - legStart), legId);
                transport.Add($"{Now} bridge leg {legId}");
                transferConnected = true;
                if (closedBy == "") closedBy = "transfer";
                legId = 0;
                capDeadline = Never;
            }
            if (legId != 0 && (!inTransfer || closing.vars.cancelTransfer)) Pull("left hold");
            if (inTransfer && legId == 0 && !closing.vars.cancelTransfer && !LineClosed && !hangUpCommand)
            {
                legId = ++nextLeg;
                legStart = Now;
                capDeadline = Now + TransferCapMs;
                Log(StepKind.StartTransfer, "", TransferCapMs, legId);
                transport.Add($"{Now} start transfer leg {legId}");
            }
        }

        void Pull(string why)
        {
            if (legId == 0) return;
            Log(StepKind.PullTransfer, why, (int)(Now - legStart), legId);
            transport.Add($"{Now} pull back leg {legId} ({why})");
            legId = 0;
            capDeadline = Never;
        }

        void SyncHangUp()
        {
            if (Stage != RuntimeStage.Closing || hangUpCommand || !closing.vars.hangUpSent || LineClosed) return;
            hangUpCommand = true;
            callerTalking = false;
            turnDeadline = Never;
            if (closedBy == "") closedBy = "agent";
            Log(StepKind.HangUpSent, "");
            transport.Add($"{Now} hang up");
        }

        string CurrentPromptKey()
        {
            switch (Stage)
            {
                case RuntimeStage.Pickup:
                    var v = pickup.vars;
                    switch (pickup.stateId)
                    {
                        case PickupSm.StateId.AGENTSAYSHELLO: return $"{instance}:Pickup.hello:{v.helloCount}";
                        case PickupSm.StateId.INBOUNDCALL: return $"{instance}:Pickup.greeting";
                        case PickupSm.StateId.ONEWAYAUDIO: return $"{instance}:Pickup.canYouHear:{v.hearAsks}";
                        case PickupSm.StateId.ASKINGFORLEAD: return $"{instance}:Pickup.askForLead:{v.leadAsks}";
                        case PickupSm.StateId.SCREENINGASSISTANT: return $"{instance}:Pickup.screener:{v.screenerAnswers}";
                        case PickupSm.StateId.BOTANSWERS:
                        case PickupSm.StateId.BUSINESSANSWERS:
                        case PickupSm.StateId.LEADAWAY: return $"{instance}:Pickup.goodbye";
                        case PickupSm.StateId.LEAVINGMESSAGE: return $"{instance}:Pickup.message:{v.messageRestarts}";
                        default: return null;
                    }
                case RuntimeStage.Disclosures:
                    if (disclosures.stateId != DisclosuresPlayingSm.StateId.PLAYINGSEGMENT) return null;
                    return $"{instance}:Disclosures.segment:{disclosures.vars.segmentIndex}:{disclosures.vars.bargeInCount}";
                case RuntimeStage.Closing:
                    var x = closing.vars;
                    if (x.waitMs != 0 || IsClosingEnd(closing.stateId) || closing.stateId == ClosingSm.StateId.HANGINGUP) return null;
                    return $"{instance}:Closing.{closing.stateId}:{x.confirmAsks}:{x.callbackAsks}:{x.stillThereAsks}:{x.questions}:{x.lastQuestions}";
                default:
                    return null;
            }
        }

        void SyncPrompt()
        {
            var key = CurrentPromptKey();
            if (key == promptKey) return;
            if (token != 0)
            {
                Log(StepKind.StopPlayback, promptKey, 0, token);
                transport.Add($"{Now} stop playback {token}");
                token = 0;
                quietReset = true;
            }
            promptKey = key;
            if (key == null) return;
            if (LineClosed || hangUpCommand)
            {
                Log(StepKind.Refused, key);
                return;
            }
            token = ++nextToken;
            prompts++;
            Log(StepKind.Play, key, 0, token);
            transport.Add($"{Now} play {token} {key}");
        }

        // A hold or a wait for the lead runs on the clock: talk in the background is not the caller coming back.
        bool HeldWait => Stage == RuntimeStage.Disclosures && disclosures.vars.waitMs > 0;

        int QuietWait()
        {
            if (HeldWait) return disclosures.vars.waitMs;
            if (callerTalking || token != 0) return 0;
            if (Stage == RuntimeStage.Pickup) return PickupSilenceMs;
            if (Stage == RuntimeStage.Closing && !IsClosingEnd(closing.stateId)) return Math.Max(0, closing.vars.waitMs);
            return 0;
        }

        void SyncTimers()
        {
            int w = Stage == RuntimeStage.Ended ? 0 : QuietWait();
            if (w == 0)
            {
                if (quietDeadline != Never) Log(StepKind.Armed, "off");
                quietDeadline = Never;
                quietWait = 0;
            }
            else if ((quietReset && !HeldWait) || w != quietWait || quietInstance != instance || quietDeadline == Never)
            {
                quietWait = w;
                quietInstance = instance;
                quietDeadline = Now + w;
                Log(StepKind.Armed, "", w, Now);
            }
            quietReset = false;
            if (Stage == RuntimeStage.Pickup) { if (pickupDeadline == Never) pickupDeadline = Now + PickupTimeoutMs; }
            else pickupDeadline = Never;
            if (Stage == RuntimeStage.UnbuiltMiddle) { if (middleDeadline == Never) middleDeadline = Now + setup.MiddleMs; }
            else middleDeadline = Never;
        }

        void Quiesce()
        {
            if (token != 0)
            {
                Log(StepKind.StopPlayback, promptKey, 0, token);
                transport.Add($"{Now} stop playback {token}");
                token = 0;
            }
            if (legId != 0) Pull("call ended");
            quietDeadline = pickupDeadline = middleDeadline = capDeadline = turnDeadline = Never;
            callerTalking = false;
        }

        public bool TransferWasBridged => transferConnected;

        void Log(StepKind kind, string what, int wait = 0, long id = 0) => trace.Add(new Step(Now, kind, Stage, instance, what, wait, id));
    }
}
