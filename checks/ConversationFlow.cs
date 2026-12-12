using System;
using SalesVoice;

namespace Machines
{
    // The question numbers the Opening and Qualify machines put in vars.question (the table is in their READMEs).
    public static class Questions
    {
        public const int Identity = 1, Homeowner = 2, Utility = 3, Solar = 4, Bill = 5, BillOver100 = 6, RoofType = 7, RoofCondition = 8,
            Shade = 9, BillsCurrent = 10, Credit = 11, Ownership = 12, TrueUp = 13, TrueUpAmount = 14, Battery = 15, Ev = 16, PanelsEnough = 17,
            LeadAvailable = 18;

        // The question as the answer reader knows it: each question has its own words for yes and no ("leased", "no leaks", "it's her dad").
        public static AnswerTopic TopicFor(int question) => Topics.ForQuestion(question);

        // Only the money questions let a number through Needle's privacy guard. The panel question reads "I don't own them" as a no.
        public static AnswerSlot SlotFor(int question) =>
            question <= 0 ? AnswerSlot.None :
            question == Ownership ? AnswerSlot.PanelOwnership :
            question == Bill || question == BillOver100 || question == TrueUpAmount ? AnswerSlot.Dollars : AnswerSlot.YesNo;
    }

    public enum ConversationStage { Opening, Qualify, Middle, Closing, Ended }

    // What the salesperson heard the caller say that rules them out, whatever was asked.
    public enum CallerSaid { NoUtility, CreditUnder650, BillUnder100, BillsBehind }

    // The linked call after Pickup, one heard turn at a time: Pickup -> Opening -> Qualify -> middle stub -> Closing.
    // Each turn is read against the question just asked (AnswerBinding) and becomes at most one machine event.
    // This replaces Disclosures in the linked call. CallFlow and CallRuntime still play Disclosures (an open item).
    public sealed class ConversationFlow
    {
        public readonly AnswerBinding Binding = new AnswerBinding();
        readonly bool transferAvailable;

        // The machines are structs: they live in these fields and are changed only here. The properties hand out copies to read.
        OpeningSm opening;
        QualifySm qualify;
        ClosingSm closing;
        public OpeningSm Opening => opening;
        public QualifySm Qualify => qualify;
        public ClosingSm Closing => closing;
        public UnbuiltMiddleStub Middle { get; private set; }
        public ConversationStage Stage { get; private set; }
        public int Turn => Binding.Turn;

        ConversationFlow(OpeningSm opening, bool transferAvailable)
        {
            this.opening = opening;
            this.transferAvailable = transferAvailable;
            Stage = ConversationStage.Opening;
        }

        public static bool Start(PickupSm pickup, bool transferAvailable, out ConversationFlow flow)
        {
            flow = null;
            if (!CallLinks.OpeningAfterPickup(pickup, out OpeningSm first)) return false;
            flow = new ConversationFlow(first, transferAvailable);
            return true;
        }

        public int Question =>
            Stage == ConversationStage.Opening ? opening.vars.question :
            Stage == ConversationStage.Qualify ? qualify.vars.question : 0;

        public int WaitMs =>
            Stage == ConversationStage.Opening ? opening.vars.waitMs :
            Stage == ConversationStage.Qualify ? qualify.vars.waitMs :
            Stage == ConversationStage.Closing ? closing.vars.waitMs : 0;

        public string State =>
            Stage == ConversationStage.Opening ? "Opening." + opening.stateId :
            Stage == ConversationStage.Qualify ? "Qualify." + qualify.stateId :
            Stage == ConversationStage.Middle ? "Middle." + Middle.Current :
            Stage == ConversationStage.Closing ? "Closing." + closing.stateId : "Ended";

        // The agent finished its line. A line that asks a question opens a new turn for the answer; any other line closes it.
        public void Spoke()
        {
            Dispatch("SPEECH_DONE");
            if (Question > 0 && WaitMs > 0) Binding.Ask(Question, Questions.SlotFor(Question));
            else Binding.Close();
        }

        public AnswerSignal Hear(VoiceDecision decision) => Hear(Turn, decision);

        // A decision made for an older turn still counts for stop, a person, not interested and renter, never as an answer.
        public AnswerSignal Hear(int turn, VoiceDecision decision)
        {
            AnswerSignal signal = Binding.Read(turn, decision);
            string name = signal == AnswerSignal.Disqualified ? Disqualified(decision.Reason) : EventFor(signal);
            if (name == null) return signal;
            if (signal == AnswerSignal.Number && Stage == ConversationStage.Qualify) qualify.vars.amount = decision.Number.Value;
            Binding.Close();
            Dispatch(name);
            return signal;
        }

        // The salesperson heard the caller rule themselves out ("we're with SMUD now", "my credit's around 600"): the not-suitable exit.
        public void SalespersonReports(CallerSaid what)
        {
            if (Stage != ConversationStage.Opening && Stage != ConversationStage.Qualify) return;
            Binding.Close();
            Dispatch(what == CallerSaid.NoUtility ? "NO_UTILITY" : what == CallerSaid.CreditUnder650 ? "CREDIT_UNDER_650" :
                what == CallerSaid.BillUnder100 ? "BILL_UNDER_100" : "BILLS_BEHIND");
        }

        public void Silence() => Dispatch("SILENCE_TICK");

        public void HangUp() => Dispatch("HANGUP");

        static string EventFor(AnswerSignal signal)
        {
            switch (signal)
            {
                case AnswerSignal.Yes: return "YES";
                case AnswerSignal.No: return "NO";
                case AnswerSignal.Number: return "NUMBER";
                case AnswerSignal.Unclear: return "UNCLEAR";
                case AnswerSignal.Greeting: return "GREETING";
                case AnswerSignal.Repeat: return "REPEAT";
                case AnswerSignal.Decline: return "NOT_INTERESTED";
                case AnswerSignal.Renter: return "RENTER";
                case AnswerSignal.Stop: return "STOP";
                case AnswerSignal.Human: return "HUMAN_ASKED";
                case AnswerSignal.Purpose: return "PURPOSE";
                case AnswerSignal.CallBack: return "CALL_BACK_LATER";
                // Ignore: a stale or unasked answer moves nothing. Review: the safety path decides, not the answer reader.
                default: return null;
            }
        }

        static string Disqualified(string reason) =>
            reason == "credit_under_650" ? "CREDIT_UNDER_650" : reason == "bills_behind" ? "BILLS_BEHIND" : reason == "no_utility" ? "NO_UTILITY" : null;

        void Dispatch(string name)
        {
            switch (Stage)
            {
                case ConversationStage.Opening: opening.DispatchEvent((OpeningSm.EventId)Enum.Parse(typeof(OpeningSm.EventId), name)); break;
                case ConversationStage.Qualify: qualify.DispatchEvent((QualifySm.EventId)Enum.Parse(typeof(QualifySm.EventId), name)); break;
                case ConversationStage.Closing:
                    if (Enum.TryParse(name, out ClosingSm.EventId e)) closing.DispatchEvent(e);
                    break;
                case ConversationStage.Middle:
                    if (name == "STOP") Middle.Stop();
                    else if (name == "HUMAN_ASKED") Middle.PersonAsked();
                    else if (name == "NOT_INTERESTED") Middle.NotInterested();
                    else if (name == "HANGUP") Middle.HangUp();
                    else if (name == "CALL_BACK_LATER") Middle.Scripted(MiddleOutcome.CallbackAsked);
                    break;
            }
            Advance();
        }

        // Hands the call to the next stage once the current one has ended. Call it after scripting the middle stub.
        public void Advance()
        {
            if (Stage == ConversationStage.Opening && OpeningEnded(opening.stateId))
            {
                if (CallLinks.QualifyAfterOpening(opening, out qualify)) { Stage = ConversationStage.Qualify; }
                else if (CallLinks.ClosingAfterOpening(opening, transferAvailable, out closing)) { Stage = ConversationStage.Closing; }
                else Stage = ConversationStage.Ended;
                Binding.Close();
            }
            if (Stage == ConversationStage.Qualify && QualifyEnded(qualify.stateId))
            {
                if (CallLinks.MiddleAfterQualify(qualify, true, out UnbuiltMiddleStub middle)) { Middle = middle; Stage = ConversationStage.Middle; }
                else if (CallLinks.ClosingAfterQualify(qualify, transferAvailable, out closing)) { Stage = ConversationStage.Closing; }
                else Stage = ConversationStage.Ended;
                Binding.Close();
            }
            if (Stage == ConversationStage.Middle && Middle.Ended)
            {
                if (CallLinks.ClosingAfterMiddle(Middle, transferAvailable, out closing)) { Stage = ConversationStage.Closing; }
                else Stage = ConversationStage.Ended;
            }
            if (Stage == ConversationStage.Closing && ClosingEnded(closing.stateId)) Stage = ConversationStage.Ended;
        }

        static bool OpeningEnded(OpeningSm.StateId s) =>
            s == OpeningSm.StateId.OPENINGDONE || s == OpeningSm.StateId.STOPREQUESTED || s == OpeningSm.StateId.NOTINTERESTED ||
            s == OpeningSm.StateId.HUMANASKED || s == OpeningSm.StateId.HUNGUP || s == OpeningSm.StateId.NOTHOMEOWNER ||
            s == OpeningSm.StateId.NOUTILITY || s == OpeningSm.StateId.CREDITTOOLOW || s == OpeningSm.StateId.BILLTOOLOW ||
            s == OpeningSm.StateId.BILLSBEHIND || s == OpeningSm.StateId.WRONGPERSON || s == OpeningSm.StateId.CALLBACKLATER || s == OpeningSm.StateId.COULDNOTCONFIRM || s == OpeningSm.StateId.NOANSWER;

        static bool QualifyEnded(QualifySm.StateId s) =>
            s == QualifySm.StateId.QUALIFIED || s == QualifySm.StateId.NOTHINGTOOFFER || s == QualifySm.StateId.STOPREQUESTED ||
            s == QualifySm.StateId.NOTINTERESTED || s == QualifySm.StateId.HUMANASKED || s == QualifySm.StateId.HUNGUP ||
            s == QualifySm.StateId.NOTHOMEOWNER || s == QualifySm.StateId.NOUTILITY || s == QualifySm.StateId.CREDITTOOLOW ||
            s == QualifySm.StateId.BILLTOOLOW || s == QualifySm.StateId.BILLSBEHIND || s == QualifySm.StateId.COULDNOTCONFIRM || s == QualifySm.StateId.CALLBACKLATER || s == QualifySm.StateId.NOANSWER;

        static bool ClosingEnded(ClosingSm.StateId s) =>
            s == ClosingSm.StateId.AGENTHUNGUP || s == ClosingSm.StateId.CALLERHUNGUP || s == ClosingSm.StateId.LINEDROPPED ||
            s == ClosingSm.StateId.TRANSFERRED || s == ClosingSm.StateId.BACKTOBOOKING;
    }
}
