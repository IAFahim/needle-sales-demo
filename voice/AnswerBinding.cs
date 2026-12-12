using System;

namespace SalesVoice
{
    // What one labelled turn means for the question the machine is waiting on.
    public enum AnswerSignal { Ignore, Yes, No, Number, Unclear, Greeting, Repeat, Decline, Renter, Stop, Human, Review, Purpose, CallBack, Disqualified }

    // Reads each turn against the question just asked, and only that question.
    // Ask() opens a question and returns its turn number; a decision made for an older turn is ignored as an answer.
    // Stop, a request for a person, a refusal of the call, "I rent", "call me later" and a fact that rules the caller out
    // (low credit, behind on the bills, another utility) always count, whatever was asked. A purpose question counts only as
    // a turn on the open question: the agent answers it and asks again.
    public sealed class AnswerBinding
    {
        public int Question { get; private set; }
        public AnswerSlot Slot { get; private set; }
        public int Turn { get; private set; }

        public int Ask(int question, AnswerSlot slot)
        {
            if (question <= 0) throw new ArgumentOutOfRangeException(nameof(question));
            if (slot == AnswerSlot.None) throw new ArgumentOutOfRangeException(nameof(slot));
            Question = question;
            Slot = slot;
            return ++Turn;
        }

        public void Close()
        {
            Question = 0;
            Slot = AnswerSlot.None;
            Turn++;
        }

        public AnswerSignal Read(int turn, VoiceDecision decision)
        {
            switch (decision.Event)
            {
                case VoiceEvent.Stop: return AnswerSignal.Stop;
                case VoiceEvent.Human: return AnswerSignal.Human;
                case VoiceEvent.Decline: return AnswerSignal.Decline;
                case VoiceEvent.Renter: return AnswerSignal.Renter;
                case VoiceEvent.CallBack: return AnswerSignal.CallBack;
                case VoiceEvent.Disqualified: return AnswerSignal.Disqualified;
                case VoiceEvent.Cancel:
                case VoiceEvent.IdentityQuestion:
                case VoiceEvent.DncPolicy:
                case VoiceEvent.ServiceIssue:
                case VoiceEvent.Sensitive:
                case VoiceEvent.Unlawful:
                    return AnswerSignal.Review;
                case VoiceEvent.Pending:
                    return AnswerSignal.Ignore;
            }
            if (decision.RequiresSafetyReview) return AnswerSignal.Review;
            if (Question == 0 || turn != Turn) return AnswerSignal.Ignore;
            switch (decision.Event)
            {
                case VoiceEvent.Yes: return AnswerSignal.Yes;
                case VoiceEvent.No: return AnswerSignal.No;
                case VoiceEvent.Repeat: return AnswerSignal.Repeat;
                case VoiceEvent.Purpose: return AnswerSignal.Purpose;
                case VoiceEvent.Number:
                    return decision.Number.HasValue && (Slot == AnswerSlot.Dollars || Slot == AnswerSlot.TimeOfDay)
                        ? AnswerSignal.Number : AnswerSignal.Unclear;
                case VoiceEvent.Unclear:
                    return decision.Reason == "greeting_only" ? AnswerSignal.Greeting : AnswerSignal.Unclear;
                default:
                    return AnswerSignal.Unclear;
            }
        }
    }
}
