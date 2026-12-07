using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace SalesVoice
{
    public enum VoiceEvent { Pending, Unclear, Stop, Cancel, Human, IdentityQuestion, DncPolicy, ServiceIssue, Sensitive, Unlawful, Repeat, Acknowledge, Decline }
    public enum VoicePass { Global, Local }
    public readonly struct VoiceProposal
    {
        public readonly string Name;
        public readonly double Confidence;
        public VoiceProposal(string name, double confidence) { Name = name; Confidence = confidence; }
    }
    public readonly struct VoiceDecision
    {
        public readonly VoiceEvent Event;
        public readonly string Reason;
        public VoiceDecision(VoiceEvent value, string reason) { Event = value; Reason = reason; }
        public bool RequiresSafetyReview => Event == VoiceEvent.Unclear &&
            Reason is "confirm_target" or "unresolved_global" or "ambiguous_global" or "ambiguous_context";
    }

    public static class Boundary
    {
        public const int MaxChars = 512;
        public const double AsrFloor = 0.50, NeedleFloor = 0.55;
        static readonly Dictionary<string, (VoiceEvent Value, string[] Words)> Labels = new()
        {
            ["stop_contact"] = (VoiceEvent.Stop, new[] { "stop calling", "do not call", "don't call", "take me off", "remove me", "stop contacting", "quit calling" }),
            ["cancel_agreement"] = (VoiceEvent.Cancel, new[] { "cancel", "rescind", "withdraw" }),
            ["request_person"] = (VoiceEvent.Human, new[] { "human", "real person", "someone else", "manager", "supervisor", "representative" }),
            ["caller_identity"] = (VoiceEvent.IdentityQuestion, new[] { "who is this", "who's this", "who are you", "who is calling", "who's calling", "what company" }),
            ["dnc_policy"] = (VoiceEvent.DncPolicy, new[] { "policy", "do not call list", "do-not-call list" }),
            ["service_issue"] = (VoiceEvent.ServiceIssue, new[] { "broken", "not working", "repair", "service ticket", "outage" }),
            ["sensitive_event"] = (VoiceEvent.Sensitive, new[] { "unsafe", "distress", "hospital", "died", "passed away", "driving" }),
            ["unlawful_request"] = (VoiceEvent.Unlawful, new[] { "forgery", "forge", "fake signature", "illegal" }),
            ["repeat"] = (VoiceEvent.Repeat, new[] { "repeat", "say that again", "couldn't hear", "cannot hear", "can't hear" }),
            ["acknowledge"] = (VoiceEvent.Acknowledge, new[] { "okay", "ok", "i hear you", "i see", "i understand", "mm hmm", "mhm" }),
            ["decline"] = (VoiceEvent.Decline, new[] { "not interested", "no thanks", "no thank you", "i decline" })
        };

        static string Normalize(string text)
        {
            var b = new StringBuilder(text.Length + 2).Append(' ');
            foreach (char raw in text)
            {
                char c = raw == '’' ? '\'' : char.ToLowerInvariant(raw);
                if (char.IsLetterOrDigit(c) || c == '\'') b.Append(c);
                else if (b[b.Length - 1] != ' ') b.Append(' ');
            }
            if (b[b.Length - 1] != ' ') b.Append(' ');
            return b.ToString();
        }

        static bool Contains(string text, string phrase) => text.Contains(" " + phrase + " ", StringComparison.Ordinal);
        static bool Matches(string text, string[] phrases) => Array.Exists(phrases, p => Contains(text, p));
        static bool Good(double p, double floor) => p >= floor && p <= 1;
        static bool WithdrawalCue(string text) =>
            Contains(text, "stop") || Contains(text, "cancel") || Contains(text, "rescind") ||
            Matches(text, Labels["stop_contact"].Words) || CallProhibition.IsMatch(text) ||
            Contains(text, "remove my number") || Contains(text, "take my number off") || Contains(text, "unsubscribe") ||
            Contains(text, "no more") || Contains(text, "any further phone calls");
        static bool Local(VoiceEvent value) => value == VoiceEvent.Repeat || value == VoiceEvent.Decline || value == VoiceEvent.Acknowledge;

        public static VoiceDecision Classify(string text, bool final, double quality, Func<string, VoicePass, VoiceProposal> infer)
        {
            if (!final) return new(VoiceEvent.Pending, "partial");
            if (string.IsNullOrWhiteSpace(text) || text.Length > MaxChars) return new(VoiceEvent.Unclear, "turn_length");
            text = WithoutStrayQuote(text);
            bool clear = Good(quality, AsrFloor);
            if (clear && ExactIdentityQuestion.IsMatch(text))
                return new(VoiceEvent.IdentityQuestion, "exact_identity_question");
            string words = Normalize(text);
            if (!clear) return new(VoiceEvent.Unclear, WithdrawalCue(words) ? "ambiguous_global" : "asr_quality");
            bool quoted = text.IndexOfAny(new[] { '"', '“', '”', '‘' }) >= 0 || text.TrimStart().StartsWith("'", StringComparison.Ordinal);
            bool reported = quoted || Matches(words, Reported) || Contains(words, "if") || Contains(words, "unless");
            bool indirect = reported || Matches(words, Indirect);
            if (!reported && (ExplicitNoCalls.IsMatch(words) || EndsWithIndependentStop(text, true) ||
                !indirect && (DirectStop(words) || EndsWithIndependentStop(text) || StopAfterAgenda(text))))
                return new(VoiceEvent.Stop, "direct_stop");
            if (indirect) return new(VoiceEvent.Unclear, "ambiguous_context");
            if (text.Contains('@') || Array.Exists(text.ToCharArray(), char.IsDigit)) return new(VoiceEvent.Unclear, "private_or_numeric_turn");
            if (words.Length < 3) return new(VoiceEvent.Unclear, "no_words");
            foreach (VoicePass pass in new[] { VoicePass.Global, VoicePass.Local })
            {
                var proposal = infer(text, pass);
                if (!Good(proposal.Confidence, NeedleFloor) || string.IsNullOrEmpty(proposal.Name))
                    return new(VoiceEvent.Unclear, WithdrawalCue(words) ? "ambiguous_global" : "model_abstained");
                if (pass == VoicePass.Global && proposal.Name == "no_global")
                {
                    foreach (var item in Labels.Values)
                        if (!Local(item.Value) && Matches(words, item.Words)) return new(VoiceEvent.Unclear, "unresolved_global");
                    if (WithdrawalCue(words)) return new(VoiceEvent.Unclear, "ambiguous_global");
                    continue;
                }
                if (!Labels.TryGetValue(proposal.Name, out var label) || Local(label.Value) != (pass == VoicePass.Local))
                    return new(VoiceEvent.Unclear, "unrecognized_proposal");
                if (!Matches(words, label.Words)) return new(VoiceEvent.Unclear, WithdrawalCue(words) ? "ambiguous_global" : "ungrounded");
                if (label.Value == VoiceEvent.Stop) return new(VoiceEvent.Unclear, "confirm_target");
                if (label.Value != VoiceEvent.Cancel && WithdrawalCue(words))
                    return new(VoiceEvent.Unclear, "ambiguous_global");
                if (pass == VoicePass.Local && label.Value == VoiceEvent.Acknowledge && !Array.Exists(label.Words, p => words == " " + p + " "))
                    return new(VoiceEvent.Unclear, "ambiguous_acknowledgment");
                return new(label.Value, pass == VoicePass.Global ? "global" : "local");
            }
            return new(VoiceEvent.Unclear, "no_label");
        }

        public static string WithoutStrayQuote(string text)
        {
            string trimmed = text.TrimStart();
            return trimmed.StartsWith("\"", StringComparison.Ordinal) && trimmed.IndexOf('"', 1) < 0 &&
                trimmed.IndexOfAny(new[] { '“', '”', '‘' }) < 0 ? trimmed.Substring(1).TrimStart() : text;
        }

        static bool EndsWithIndependentStop(string text, bool mustFollowDecline = false)
        {
            string body = text.TrimEnd(' ', '\t', '\r', '\n', '.', '!', '?', ';');
            int pause = body.LastIndexOfAny(new[] { '.', '!', '?', ';' });
            if (pause < 0) return false;
            if (mustFollowDecline && Normalize(body.Substring(0, pause)) is not
                (" i don't need an appointment " or " i do not need an appointment " or " i'm not interested " or
                 " i am not interested " or " no thank you " or " no thanks ")) return false;
            string suffix = Normalize(body.Substring(pause + 1));
            return suffix != " stop " && DirectStop(suffix);
        }

        static bool DirectStop(string words)
        {
            string clause = WithoutCorrectionLead(words);
            if (StopClause(clause)) return true;
            foreach (string prefix in NeutralLead)
                if (clause.StartsWith(prefix, StringComparison.Ordinal))
                {
                    string suffix = WithoutCorrectionLead(clause.Substring(prefix.Length - 1));
                    if (suffix != " stop " && StopClause(suffix)) return true;
                }
            int contrast = clause.LastIndexOf(" but ", StringComparison.Ordinal);
            if (contrast >= 0)
            {
                string suffix = WithoutCorrectionLead(clause.Substring(contrast + 4));
                if (suffix != " stop " && StopClause(suffix)) return true;
            }
            int and = clause.IndexOf(" and ", StringComparison.Ordinal);
            return and >= 0 && StopClause(clause.Substring(0, and + 1))
                && StopClause(clause.Substring(and + 4));
        }

        static string WithoutCorrectionLead(string words) => words.StartsWith(" actually ", StringComparison.Ordinal)
            ? words.Substring(" actually".Length) : words;

        static bool StopAfterAgenda(string text)
        {
            var lead = AgendaLead.Match(text);
            if (!lead.Success) return false;
            string directive = WithoutCorrectionLead(Normalize(text.Substring(lead.Length)));
            return directive != " stop " && StopClause(directive);
        }

        static bool StopClause(string normalized) =>
            Array.IndexOf(DirectStops, normalized) >= 0 || ScopedOptOut.IsMatch(normalized);

        const string Target = "(?:me|us|this (?:phone )?number|this line|my (?:phone )?number|our number|this household|our household|my household|my phone)";
        const string Verb = "(?:call|ring|phone|telephone|contact|dial)";
        const string Ending = "(?: back| again| anymore| any more| ever again)?";
        const string Person = @"(?:a +)?(?:human(?: +being)?|real +person|live +person|real +human|actual +person|person)";
        const string Machine = @"(?:a +|an +)?(?:software|machine|computer|robot|bot|recording|ai|automated +system)";
        static readonly Regex ExactIdentityQuestion = new(@"\A\p{Z}*(?:are +you +(?:a +)?human|are +you +" + Person +
            @"|(?:you['’]re|you +are) +not +(?:a +)?human(?: +being)?,? +are +you" +
            @"|am +i +(?:talking|speaking) +(?:to|with) +" + Person +
            @"|am +i +(?:talking|speaking) +(?:to|with) +" + Machine + @",? +or +(?:to +|with +)?" + Person +
            @"|am +i +(?:talking|speaking) +(?:to|with) +" + Person + @",? +or +(?:to +|with +)?" + Machine +
            @")\p{Z}*[.?!]*\p{Z}*\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        static readonly Regex CallProhibition = new(@"\b(?:don't|do not|never|must not) (?:ever )?" + Verb + @"\b",
            RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        static readonly Regex AgendaLead = new(@"\A\s*before we (?:talk|discuss|go over|move on|get into|continue)\b[^,.!?;:]*,",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        static readonly Regex ScopedOptOut = new(
            @"\A (?:no |please )?(?:" +
            "(?:(?:i need you to |i want you to )?(?:stop|quit) (?:calling|ringing|phoning|telephoning|contacting|dialing) " +
            Target + "(?: please| for good| from now on)?)|" +
            "(?:(?:don't|do not|never|you must not) (?:ever )?" + Verb + " " + Target + Ending + "(?: please)?)|" +
            "(?:(?:remove|take) " + Target + " (?:off(?: of)?|from) (?:the|your) (?:(?:call|calling|contact|phone|sales|marketing) )?list(?: please)?)|" +
            "(?:(?:put|add|place) " + Target + " (?:on|to) (?:the|your) do not call list(?: please)?)|" +
            "(?:no more (?:calls|phone calls|sales calls|marketing calls)(?: to " + Target + ")?)|" +
            "(?:(?:(?:i'm|i am|we're|we are) opting|(?:i|we)(?: want to| would like to|'d like to)? opt) out of (?:all |any )?(?:future |further )?" +
            "(?:(?:phone|sales|marketing|telemarketing) )?(?:calls|contact)(?: from you)?(?: please)?)|" +
            "(?:make this the last (?:phone )?call(?: (?:to|for) " + Target + ")?(?: please)?)" +
            @") \z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

        static readonly Regex ExplicitNoCalls = new(
            @"\A (?:(?:i (?:do not|don't) want|i no longer want) (?:any )?(?:more |further )?(?:phone |sales |marketing )?calls(?: from you)?(?: please)?|" +
            "i (?:do not|don't) want you to (?:ever )?" + Verb + " " + Target + Ending + @") \z",
            RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

        static readonly string[] NeutralLead = { " i can hear you ", " yes i can hear you ", " okay ", " all right ", " no thanks " };
        static readonly string[] Reported = {
            "if i", "if you", "if someone", "suppose", "hypothetically", "quoted", "she said", "he said", "they said",
            "example", "how you would say it", "how would you say it", "i read", "the note says", "the message said",
            "the caller said", "someone said"
        };
        static readonly string[] Indirect = {
            "i did not ask", "i didn't ask", "i do not want", "i don't want", "i don't need", "i do not need",
            "don't cancel", "do not cancel", "never cancel", "not cancelling", "not canceling",
            "not asking to cancel", "don't rescind", "do not rescind", "don't withdraw", "do not withdraw"
        };
        static readonly string[] DirectStops = {
            " stop ", " stop calling ", " stop calling me ", " please stop calling me ", " stop calling me please ",
            " do not call me ", " don't call me ", " do not call me again ", " don't call me again ",
            " please do not call me again ", " please don't call me again ", " take me off your list ",
            " please take me off your list ", " take me off the list ", " please take me off the list ", " remove me from your list ", " put me on your do not call list ", " please stop calling ", " no don't call me again ", " no do not call me again ",
            " stop contacting me ", " please stop contacting me ", " do not contact me again ", " don't contact me again ",
            " stop ringing me ", " please stop ringing me ", " do not ring me again ", " don't ring me again ",
            " stop phoning me ", " please stop phoning me ", " do not phone me again ", " don't phone me again "
        };
    }
}
