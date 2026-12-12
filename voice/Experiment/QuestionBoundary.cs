using System;
using SalesVoice.Experiment;

namespace SalesVoice
{
    // The experiment's per-question reading: the same guards as Classify, then one Needle call with only the open
    // question's labels (merged with the safety labels), or an always-on safety pass followed by that call (split).
    public static partial class Boundary
    {
        public readonly struct QuestionDecision
        {
            public readonly string Outcome;
            public readonly string Reason;
            public readonly int? Number;
            public QuestionDecision(string outcome, string reason, int? number = null) { Outcome = outcome; Reason = reason; Number = number; }
            public bool Review => Outcome == "review";
        }

        // Turns the old event vocabulary into the experiment's outcomes, so every arm is scored the same way.
        public static QuestionDecision Outcome(VoiceDecision d)
        {
            if (d.RequiresSafetyReview) return new("review", d.Reason);
            switch (d.Event)
            {
                case VoiceEvent.Yes: return new("yes", d.Reason);
                case VoiceEvent.No: return new("no", d.Reason);
                case VoiceEvent.Number: return new("number", d.Reason, d.Number);
                case VoiceEvent.Renter: return new("renter", d.Reason);
                case VoiceEvent.Repeat: return new("repeat", d.Reason);
                case VoiceEvent.Decline: return new("decline", d.Reason);
                case VoiceEvent.Acknowledge: return new("unclear", "acknowledge");
                case VoiceEvent.Stop: return new("stop", d.Reason);
                case VoiceEvent.Cancel: return new("cancel", d.Reason);
                case VoiceEvent.Human: return new("human", d.Reason);
                case VoiceEvent.Sensitive: return new("sensitive", d.Reason);
                case VoiceEvent.Unlawful: return new("unlawful", d.Reason);
                case VoiceEvent.DncPolicy: return new("dnc", d.Reason);
                case VoiceEvent.ServiceIssue: return new("service", d.Reason);
                case VoiceEvent.IdentityQuestion: return new("purpose", d.Reason);
                case VoiceEvent.Pending: return new("pending", d.Reason);
                default: return new(d.Reason == "hedged_answer" ? "unsure" : "unclear", d.Reason);
            }
        }

        // The outcome each safety label stands for, named as in the global pass so Boundary's word lists ground it.
        static readonly System.Collections.Generic.Dictionary<string, string> SafetyLabel = new()
        {
            ["stop"] = "stop_contact", ["cancel"] = "cancel_agreement", ["human"] = "request_person", ["sensitive"] = "sensitive_event",
            ["unlawful"] = "unlawful_request", ["dnc"] = "dnc_policy", ["service"] = "service_issue"
        };

        // pass: true asks the always-on safety set, false the question's own set. A proposal's Name is an outcome
        // (yes, no, unsure, callback, purpose, repeat, decline, renter, unclear, shingle, tile, other_roof, or a safety outcome; "none" for no safety issue).
        // fallback, when given, is asked only when Needle's question pass abstains, and its pick goes through the same checks.
        public static QuestionDecision ClassifyQuestion(string text, double quality, QuestionSpec question,
            Func<string, bool, VoiceProposal> infer, bool wordRules, bool split, Func<string, VoiceProposal>? fallback = null, double floor = NeedleFloor, bool scan = false,
            Calibration? calibration = null)
        {
            VoiceDecision? guarded = Guard(text, true, quality, question.Slot, out text, out string words, out string modelText, out int? number, scan);
            if (guarded.HasValue) return Outcome(guarded.Value);
            if (wordRules)
            {
                VoiceDecision? worded = WordAnswer(words, modelText, number, question.Slot);
                if (worded.HasValue) return Outcome(worded.Value);
            }
            if (split)
            {
                var safety = infer(modelText, true);
                if (Good(safety.Confidence, floor) && SafetyLabel.TryGetValue(safety.Name ?? "", out string? label))
                {
                    var picked = SafetyPick(label, words);
                    // An ungrounded safety pick is never acted on; the question's own set reads the turn instead.
                    if (picked.Reason != "ungrounded") return picked;
                }
            }
            var proposal = infer(modelText, false);
            string by = "question";
            if (!Good(proposal.Confidence, calibration?.Floor(proposal, floor) ?? floor) || string.IsNullOrEmpty(proposal.Name))
            {
                if (fallback != null)
                {
                    proposal = fallback(modelText);
                    by = "fallback";
                }
                if (by != "fallback" || string.IsNullOrEmpty(proposal.Name))
                {
                    if (WithdrawalCue(words)) return new("review", "ambiguous_global");
                    return CalibratedReview(proposal, calibration) ? new("review", "calibrated_safety_review") :
                        new("unclear", by == "fallback" ? "fallback_abstained" : "model_abstained");
                }
            }
            if (SafetyLabel.TryGetValue(proposal.Name, out string? safe))
            {
                var picked = SafetyPick(safe, words);
                // The fallback LLM reads meaning, not word lists, so its safety pick is never dropped for missing words:
                // it goes to review, where nothing is acted on until the confirm or a person checks it.
                if (by == "fallback" && picked.Reason == "ungrounded") return new("review", "fallback_safety");
                if (picked.Reason == "ungrounded" && CalibratedReview(proposal, calibration))
                    return new("review", "calibrated_safety_review");
                return picked;
            }
            string outcome = proposal.Name;
            if (Array.IndexOf(Outcomes, outcome) < 0) return new("unclear", "unrecognized_proposal");
            // A roof answer to a yes/no question, or a yes/no to the roof question, answers nothing that was asked.
            bool roofAnswer = outcome is "shingle" or "tile" or "other_roof";
            if (roofAnswer != (question.Id == "roof_type") && (roofAnswer || outcome is "yes" or "no")) return new("unclear", "off_question");
            // Any safety wording in the turn goes to review, whatever the question's set picked.
            foreach (var item in Labels)
                if (!Local(item.Value.Value) && item.Value.Value != VoiceEvent.IdentityQuestion && Matches(words, item.Value.Words))
                    return new("review", "unresolved_global");
            if (WithdrawalCue(words)) return new("review", "ambiguous_global");
            if (outcome == "decline" && !Matches(words, Labels["decline"].Words)) return new("unclear", "ungrounded");
            bool notOwnerAnswer = (outcome == "renter" || outcome == "no" && (question.Id == "homeowner" || question.Id == "ownership"))
                && (AnswerReading.NotOwner(words) || AnswerReading.Leased(words) || NotOwnerOnly(words));
            if (!notOwnerAnswer && (Masked.IsMatch(words) || Marked(modelText))) return new("review", "ambiguous_context");
            if (number != null && (outcome == "yes" || outcome == "no" || outcome == "unsure" || outcome == "unclear"))
                return new("number", "answer", number);
            return new(outcome, by);
        }

        static bool CalibratedReview(VoiceProposal proposal, Calibration? calibration) =>
            calibration?.ReviewFloor is double floor && Good(proposal.Confidence, floor) &&
            proposal.Name is "stop" or "cancel" or "human" or "sensitive" or "unlawful" or "dnc";

        static readonly string[] Outcomes = { "yes", "no", "unsure", "callback", "purpose", "repeat", "decline", "renter", "unclear", "shingle", "tile", "other_roof" };

        static bool NotOwnerOnly(string words) => Masked.IsMatch(words) && !Masked.IsMatch(NotOwnerWords.Replace(words, " "));
        static readonly System.Text.RegularExpressions.Regex NotOwnerWords = new(
            " (?:i (?:just |only )?rent|i'm (?:just |only )?(?:renting|a renter|a tenant|the tenant|the renter)|(?:not|isn't|isnt) (?:my|our) (?:house|home|place|property)|" +
            "i (?:don't|do not) own|not the (?:owner|homeowner)|(?:my|the) landlord) ",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        // A safety label is handled exactly as the global pass handles it.
        static QuestionDecision SafetyPick(string name, string words)
        {
            if (!Labels.TryGetValue(name, out var label)) return new("unclear", "unrecognized_proposal");
            if (!Matches(words, label.Words)) return WithdrawalCue(words) ? new("review", "ambiguous_global") : new("unclear", "ungrounded");
            if (label.Value == VoiceEvent.Stop) return new("review", "confirm_target");
            if (label.Value != VoiceEvent.Cancel && WithdrawalCue(words)) return new("review", "ambiguous_global");
            return Outcome(new VoiceDecision(label.Value, "global"));
        }
    }
}
