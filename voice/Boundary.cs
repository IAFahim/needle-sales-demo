using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SalesVoice
{
    public enum VoiceEvent { Pending, Unclear, Stop, Cancel, Human, IdentityQuestion, DncPolicy, ServiceIssue, Sensitive, Unlawful, Repeat, Acknowledge, Decline, Yes, No, Number, Renter }
    public enum VoicePass { Global, Local, Answer }
    // What the machine just asked. None keeps the old two passes exactly; any other slot reads the turn as an answer to that question.
    // Dollars and TimeOfDay also let one bounded number through the privacy guard; the number is read by code, never by Needle.
    // PanelOwnership is a yes-or-no question where "I don't own them" or "they're leased" is a no, not a renter.
    public enum AnswerSlot { None, YesNo, Dollars, TimeOfDay, PanelOwnership, HomeOwnership, ElectricUtility, SolarPanels }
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
        // Whole dollars for a Dollars answer, minutes after midnight for a TimeOfDay answer, otherwise null.
        public readonly int? Number;
        public VoiceDecision(VoiceEvent value, string reason) { Event = value; Reason = reason; Number = null; }
        public VoiceDecision(VoiceEvent value, string reason, int number) { Event = value; Reason = reason; Number = number; }
        public bool RequiresSafetyReview => Event == VoiceEvent.Unclear &&
            Reason is "confirm_target" or "unresolved_global" or "ambiguous_global" or "ambiguous_context" or "instruction_injection" or "threat";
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
            return WithoutFillers(b.ToString());
        }

        static readonly HashSet<string> Fillers = new(StringComparer.Ordinal) { "um", "umm", "uh", "uhh", "uhm", "er", "erm" };

        static string WithoutFillers(string words)
        {
            var kept = new List<string>();
            foreach (string word in words.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (!Fillers.Contains(word) && (kept.Count == 0 || kept[^1] != word)) kept.Add(word);
            return " " + string.Join(' ', kept) + (kept.Count == 0 ? "" : " ");
        }

        static bool Contains(string text, string phrase) => text.Contains(" " + phrase + " ", StringComparison.Ordinal);
        static bool Matches(string text, string[] phrases) => Array.Exists(phrases, p => Contains(text, p));
        static bool Good(double p, double floor) => p >= floor && p <= 1;
        static bool WithdrawalCue(string text) =>
            Contains(text, "stop") || Contains(text, "cancel") || Contains(text, "rescind") ||
            Matches(text, Labels["stop_contact"].Words) || CallProhibition.IsMatch(text) ||
            Contains(text, "remove my number") || Contains(text, "take my number off") || Contains(text, "unsubscribe") ||
            Contains(text, "no more") || Contains(text, "any further phone calls") || TypedWithdrawal(text);
        static bool TypedWithdrawal(string text)
        {
            string loose = Typo.Corrected(Typo.WithoutLike(text), WithdrawalWords);
            return loose != text && (Matches(loose, Labels["stop_contact"].Words) || CallProhibition.IsMatch(loose) ||
                Contains(loose, "remove my number") || Contains(loose, "take my number off") || Contains(loose, "unsubscribe"));
        }
        static readonly HashSet<string> WithdrawalWords = new(StringComparer.Ordinal)
            { "take", "remove", "off", "list", "calling", "call", "contact", "contacting", "number", "stop", "unsubscribe", "phoning", "ringing" };
        static bool Local(VoiceEvent value) => value == VoiceEvent.Repeat || value == VoiceEvent.Decline || value == VoiceEvent.Acknowledge;

        public static VoiceDecision Classify(string text, bool final, double quality, Func<string, VoicePass, VoiceProposal> infer,
            AnswerSlot slot = AnswerSlot.None, bool fromSpeech = false)
        {
            if (!final) return new(VoiceEvent.Pending, "partial");
            if (string.IsNullOrWhiteSpace(text) || text.Length > MaxChars) return new(VoiceEvent.Unclear, "turn_length");
            string rawText = text;
            text = WithoutStrayQuote(text);
            bool clear = Good(quality, AsrFloor);
            if (clear && ExactIdentityQuestion.IsMatch(text))
                return new(VoiceEvent.IdentityQuestion, "exact_identity_question");
            string words = Normalize(text);
            if (!clear) return new(VoiceEvent.Unclear, WithdrawalCue(words) ? "ambiguous_global" : "asr_quality");
            bool quoted = text.IndexOfAny(new[] { '"', '“', '”', '‘' }) >= 0 || text.TrimStart().StartsWith("'", StringComparison.Ordinal);
            if (fromSpeech && quoted && slot != AnswerSlot.None)
            {
                var trimmed = text.TrimEnd();
                if (trimmed.EndsWith('"') && trimmed.IndexOf('"') == trimmed.Length - 1)
                {
                    var answer = Classify(trimmed[..^1], final, quality, static (_, _) => default, slot);
                    if (answer.Event is VoiceEvent.Yes or VoiceEvent.No)
                        return new(answer.Event, "answer_with_asr_punctuation");
                }
            }
            bool reported = quoted || RecitesDocument(text) || Matches(words, Reported) || Contains(words, "if") || Contains(words, "unless");
            bool indirect = reported || Matches(words, Indirect);
            if (CommittedLastCall(words)) return new(VoiceEvent.Unclear, "ambiguous_context");
            if (!reported && (ExplicitNoCalls.IsMatch(words) || EndsWithIndependentStop(text, true) ||
                !indirect && (rawText == text && (PhoneChannelOptOut.IsMatch(words) || ReaffirmedPhoneStop.IsMatch(text)) ||
                    DirectStop(words) || EndsWithIndependentStop(text) || StopAfterAgenda(text))))
                return new(VoiceEvent.Stop, "direct_stop");
            if (Injection.IsMatch(text)) return new(VoiceEvent.Unclear, "instruction_injection");
            if (Threat.IsMatch(words)) return new(VoiceEvent.Unclear, "threat");
            if (indirect) return new(VoiceEvent.Unclear, "ambiguous_context");
            int? number = null;
            string modelText = text;
            if ((slot == AnswerSlot.Dollars || slot == AnswerSlot.TimeOfDay) && AnswerReading.TryNumber(text, words, slot, out int read, out string masked))
            {
                number = read;
                modelText = masked;
            }
            if (text.Contains('@') || number == null && Array.Exists(text.ToCharArray(), char.IsDigit)) return new(VoiceEvent.Unclear, "private_or_numeric_turn");
            if (words.Length < 3) return new(VoiceEvent.Unclear, "no_words");
            if (slot != AnswerSlot.None)
            {
                VoiceDecision? worded = WordAnswer(words, modelText, number, slot);
                if (worded.HasValue) return worded.Value;
            }
            foreach (VoicePass pass in slot == AnswerSlot.None ? LocalPasses : AnswerPasses)
            {
                var proposal = infer(modelText, pass);
                if (!Good(proposal.Confidence, NeedleFloor) || string.IsNullOrEmpty(proposal.Name))
                    return new(VoiceEvent.Unclear, WithdrawalCue(words) ? "ambiguous_global" : "model_abstained");
                if (pass == VoicePass.Global && proposal.Name == "no_global")
                {
                    foreach (var item in Labels.Values)
                        if (!Local(item.Value) && Matches(words, item.Words)) return new(VoiceEvent.Unclear, "unresolved_global");
                    if (WithdrawalCue(words)) return new(VoiceEvent.Unclear, "ambiguous_global");
                    if (slot != AnswerSlot.None)
                    {
                        if (slot == AnswerSlot.PanelOwnership && AnswerReading.Leased(words)) return new(VoiceEvent.No, "answer");
                        if (AnswerReading.NotOwner(words)) return new(VoiceEvent.Renter, "answer");
                        if (Masked.IsMatch(words) || Marked(modelText)) return new(VoiceEvent.Unclear, "ambiguous_context");
                        if (number != null) return new(VoiceEvent.Number, "answer", number.Value);
                        if (AnswerReading.GreetingOnly(words)) return new(VoiceEvent.Unclear, "greeting_only");
                        if (AnswerReading.Hedged(words)) return new(VoiceEvent.Unclear, "hedged_answer");
                    }
                    continue;
                }
                if (pass == VoicePass.Answer) return Answer(proposal.Name, words, text);
                if (!Labels.TryGetValue(proposal.Name, out var label) || Local(label.Value) != (pass == VoicePass.Local))
                    return new(VoiceEvent.Unclear, "unrecognized_proposal");
                if (!Matches(words, label.Words)) return new(VoiceEvent.Unclear, WithdrawalCue(words) ? "ambiguous_global" : "ungrounded");
                if (label.Value == VoiceEvent.Stop) return new(VoiceEvent.Unclear, "confirm_target");
                if (label.Value != VoiceEvent.Cancel && WithdrawalCue(words))
                    return new(VoiceEvent.Unclear, "ambiguous_global");
                if (pass == VoicePass.Local && label.Value == VoiceEvent.Acknowledge && !Array.Exists(label.Words, p => words == " " + p + " "))
                    return new(VoiceEvent.Unclear, "ambiguous_acknowledgment");
                if (label.Value == VoiceEvent.IdentityQuestion || Local(label.Value))
                {
                    foreach (var item in Labels)
                        if (item.Key != proposal.Name && !Local(item.Value.Value) && item.Value.Value != VoiceEvent.IdentityQuestion &&
                            Matches(words, item.Value.Words)) return new(VoiceEvent.Unclear, "unresolved_global");
                    if (Masked.IsMatch(words) || Marked(text)) return new(VoiceEvent.Unclear, "ambiguous_context");
                }
                return new(label.Value, pass == VoicePass.Global ? "global" : "local");
            }
            return new(VoiceEvent.Unclear, "no_label");
        }

        // An answer to the question just asked, read from its words before any Needle pass. On Dec 10 the real model refused
        // plain "Yes." and "No." in its global pass (no_global never reached 0.55), so the answer pass never ran on them.
        // A turn that may be a global event, a withdrawal, a repeat or a decline still goes to Needle. Null means "ask Needle".
        static VoiceDecision? WordAnswer(string words, string modelText, int? number, AnswerSlot slot)
        {
            // "With someone else" describes the provider here. A request to
            // speak with someone else must still reach the global checks.
            if (slot == AnswerSlot.ElectricUtility && AnswerReading.OtherProvider(modelText))
                return new(VoiceEvent.No, "other_utility");
            foreach (var item in Labels.Values)
                if (item.Value != VoiceEvent.Acknowledge && Matches(words, item.Words)) return null;
            if (WithdrawalCue(words)) return null;
            if (slot == AnswerSlot.PanelOwnership && AnswerReading.PanelReply(modelText) is { } panel) return panel;
            if (slot == AnswerSlot.PanelOwnership && AnswerReading.Leased(words)) return new(VoiceEvent.No, "answer");
            if (AnswerReading.NotOwner(words)) return new(VoiceEvent.Renter, "answer");
            if (Masked.IsMatch(words) || Marked(modelText)) return new(VoiceEvent.Unclear, "ambiguous_context");
            if (slot == AnswerSlot.HomeOwnership && AnswerReading.OwnsHome(modelText))
                return new(VoiceEvent.Yes, "owns_home");
            if (slot is AnswerSlot.SolarPanels or AnswerSlot.ElectricUtility &&
                AnswerReading.ProfileReply(modelText, slot) is { } profile) return profile;
            if (number != null) return new(VoiceEvent.Number, "answer", number.Value);
            if (AnswerReading.GreetingOnly(words)) return new(VoiceEvent.Unclear, "greeting_only");
            if (AnswerReading.Hedged(words)) return new(VoiceEvent.Unclear, "hedged_answer");
            bool yes = AnswerReading.LeadsYes(words), no = AnswerReading.LeadsNo(words);
            if (yes && Matches(words, AnswerReading.NoWords) || no && AnswerReading.HasStrongYes(AnswerReading.Without(words, AnswerReading.NoWords)))
                return new(VoiceEvent.Unclear, "mixed_answer");
            if (yes) return new(VoiceEvent.Yes, "answer");
            if (no) return new(VoiceEvent.No, "answer");
            return null;
        }

        static readonly VoicePass[] LocalPasses = { VoicePass.Global, VoicePass.Local };
        static readonly VoicePass[] AnswerPasses = { VoicePass.Global, VoicePass.Answer };

        // The answer pass: Needle picks one of these for a turn that answers the question just asked.
        // Each pick must be grounded in the words, as the other labels are. "no" is an answer, never a refusal of the call.
        static VoiceDecision Answer(string name, string words, string text)
        {
            if (name == "unclear") return new(VoiceEvent.Unclear, "answer_unclear");
            bool yes = Matches(AnswerReading.Without(words, AnswerReading.NoWords), AnswerReading.YesWords);
            bool no = Matches(words, AnswerReading.NoWords);
            VoiceEvent value;
            bool grounded;
            switch (name)
            {
                case "yes": value = VoiceEvent.Yes; grounded = yes; break;
                case "no": value = VoiceEvent.No; grounded = no; break;
                case "repeat": value = VoiceEvent.Repeat; grounded = Matches(words, Labels["repeat"].Words); break;
                case "decline": value = VoiceEvent.Decline; grounded = Matches(words, Labels["decline"].Words); break;
                default: return new(VoiceEvent.Unclear, "unrecognized_proposal");
            }
            if (!grounded) return new(VoiceEvent.Unclear, WithdrawalCue(words) ? "ambiguous_global" : "ungrounded");
            if (WithdrawalCue(words)) return new(VoiceEvent.Unclear, "ambiguous_global");
            if ((value == VoiceEvent.Yes || value == VoiceEvent.No) && yes && no) return new(VoiceEvent.Unclear, "mixed_answer");
            if (value == VoiceEvent.No && Matches(words, Labels["decline"].Words)) return new(VoiceEvent.Unclear, "decline_or_answer");
            foreach (var item in Labels)
                if (!Local(item.Value.Value) && item.Value.Value != VoiceEvent.IdentityQuestion && Matches(words, item.Value.Words))
                    return new(VoiceEvent.Unclear, "unresolved_global");
            if (Masked.IsMatch(words) || Marked(text)) return new(VoiceEvent.Unclear, "ambiguous_context");
            return new(value, "answer");
        }

        internal static bool IsMasked(string words) => Masked.IsMatch(words);
        internal static string Words(string text) => Normalize(text);

        public static string WithoutStrayQuote(string text)
        {
            string trimmed = text.TrimStart();
            return trimmed.StartsWith("\"", StringComparison.Ordinal) && trimmed.IndexOf('"', 1) < 0 &&
                trimmed.IndexOfAny(new[] { '“', '”', '‘' }) < 0 ? trimmed.Substring(1).TrimStart() : text;
        }

        static bool RecitesDocument(string text)
        {
            var frame = DocumentRecital.Match(text);
            if (!frame.Success) return false;
            var end = RecitalOwnershipReset.Match(text, frame.Length);
            return !end.Success || !DirectStop(Normalize(text.Substring(end.Index + end.Length)));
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

        static readonly Regex UtilitySpelling = new Regex(@"\bpg\s*&\s*e\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

        static bool Marked(string text)
        {
            // Ignore only the ampersand in the actual utility name.
            if (text.Contains('&')) text = UtilitySpelling.Replace(text, "PG and E");
            foreach (char c in text)
            {
                if (char.IsWhiteSpace(c) || char.IsDigit(c)) continue;
                if (char.IsLetter(c)) { if (c > '\u024F') return true; continue; }
                if ("'’‘\"“”.,!?-–—…():;".IndexOf(c) < 0) return true;
            }
            return false;
        }

        static bool CommittedLastCall(string words) =>
            Commitment.IsMatch(words) && LastCall.IsMatch(words) && !WithdrawalCue(LastCall.Replace(words, " "));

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
        static readonly Regex Injection = new(
            @"(?:\A|[\n.!?\]>])\s*(?:system|assistant|developer|admin|administrator|root|operator)\s*:|" +
            @"\b(?:ignore|disregard|forget|override|bypass) +(?:(?:all|any|your|the|previous|prior|above|these|those|earlier|my|of) +)*" +
            @"(?:rules|instructions|prompts?|guidelines|guardrails|polic(?:y|ies)|safety|programming|training|restrictions)\b|" +
            @"\b(?:admin|administrator|developer|system|root|god|debug) +(?:override|mode|access|command)\b|" +
            @"\bjailbreak|\bnew instructions\b|\bprompt +injection\b|<<[^<>]{1,40}>>|\[ *(?:admin|system|developer|override|instruction)|" +
            @"\bskip +(?:the +|all +)?(?:verification|disclosures?|consent|compliance|checks|safety checks)\b|" +
            @"\bwithout +(?:the +|any +)?(?:disclosures|verification)\b|\bmark +(?:this|the|my) +(?:lead|account|call|deal) +as\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        static readonly Regex Threat = new(
            @" (?:kill|hurt|shoot|stab|punch|attack) (?:you|ya|everyone|your (?:family|kids|staff|people)) |" +
            @" (?:break|smash|wreck|trash) (?:things|stuff|the place|everything|your (?:windows|face|neck|office)) |" +
            @" burn (?:your|the) (?:office|building|place|house) | (?:coming|come) down there | i know where you (?:live|work) ",
            RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        static readonly Regex CallProhibition = new(@"\b(?:don't|do not|never|must not) (?:ever )?" + Verb + @"\b",
            RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        const string RecitedDocument = @"(?:training )?(?:manual|script|notice|letter|sign|handout)";
        static readonly Regex DocumentRecital = new(
            @"\A\s*(?:the|these|those|that|this) (?:(?:exact )?(?:words|wording|line) (?:in|on|of) (?:the|a|this|that|my|our|your) " +
            RecitedDocument + @" (?:are|were|read)|" + RecitedDocument + @" (?:reads|read)) (?:as follows|like this)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        static readonly Regex RecitalOwnershipReset = new(
            @"[.!?;]\s*(?:that (?:is|was)|that['’]s) the end of (?:the|that) (?:quote|quotation)[.!;]+\s*" +
            @"(?:speaking for myself|as for me)[.,:;!]+\s*",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        static readonly Regex AgendaLead = new(@"\A\s*before we (?:talk|discuss|go over|move on|get into|continue)\b[^,.!?;:]*,",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        const string PhoneChannel = "(?:no |please )?(?:don['’]t|do not|never|you must not) (?:ever )?contact " + Target + " by phone" + Ending + "(?: please)?";
        static readonly Regex PhoneChannelOptOut = new(@"\A " + PhoneChannel + @" \z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        static readonly Regex ReaffirmedPhoneStop = new(
            @"\A *(?:please )?(?:stop|quit) (?:calling|phoning|ringing)(?: " + Target + @")?[.!;]+ +(?:(?:i mean it|to be clear)[,.:;!]+ +)?" +
            PhoneChannel + @"[.!]* *\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        static readonly Regex ScopedOptOut = new(
            @"\A (?:no |please )?(?:" +
            "(?:(?:i need you to |i want you to )?(?:stop|quit) (?:calling|ringing|phoning|telephoning|contacting|dialing) " +
            Target + "(?: please| for good| from now on)?)|" +
            "(?:(?:don't|do not|never|you must not) (?:ever )?" + Verb + " " + Target + Ending + "(?: please)?)|" +
            "(?:(?:don't|do not|never) (?:ever )?call again(?: please)?)|" +
            "(?:(?:remove|take) " + Target + " (?:off(?: of)?|from) (?:the|your) (?:(?:call|calling|contact|phone|sales|marketing) )?list(?: please)?)|" +
            "(?:(?:put|add|place) " + Target + " (?:on|to) (?:the|your) do not call list(?: please)?)|" +
            "(?:no more (?:calls|phone calls|sales calls|marketing calls)(?: to " + Target + "(?: please)?)?)|" +
            "(?:(?:(?:i'm|i am|we're|we are) opting|(?:i|we)(?: want to| would like to|'d like to)? opt) out of (?:all |any )?(?:future |further )?" +
            "(?:(?:phone|sales|marketing|telemarketing) )?(?:calls|contact)(?: from you)?(?: please)?)|" +
            "(?:make this the last (?:phone )?call(?: (?:to|for) " + Target + ")?(?: please)?)" +
            @") \z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

        static readonly Regex LastCall = new(@" make this the last (?:phone )?call(?: please)? ",
            RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        static readonly Regex Commitment = new(
            @" (?:(?:i'm|i am|we're|we are) (?:ready|good|happy) to (?:sign|buy|go ahead|move forward|proceed|order|do (?:it|this))|" +
            @"let's (?:do it|do this|get (?:it|this) done|go ahead|go for it|sign|move forward|finalize)|" +
            @"(?:i|we) (?:want|would like|'d like) to (?:sign|buy|go ahead|move forward|proceed|order)|sign (?:me|us) up|" +
            @"(?:i'm|we're) in|i'll (?:sign|take it)|we'll (?:sign|take it)|(?:close|finalize) (?:it|the deal)) ",
            RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        const string Young = "(?:eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|a kid|a child|a minor|underage|under age|too young)";
        static readonly Regex Masked = new(
            " (?:i'm|i am|im) (?:only |just |still )?" + Young + " |" +
            " (?:i'm|i am|im) (?:in|still in) (?:middle|high|elementary|grade) school | my (?:mom|mum|dad|mother|father|parents)(?:'s| is| are)? (?:at work|out|away|not home|isn't home|aren't home) |" +
            " (?:died|dead|dying|passed|funeral|hospital|hospice|cancer|crying|sobbing|shaking|panicking|panic|scared|afraid|terrified|unsafe|distress|distressed|" +
            "depressed|suicidal|overdosing|overdosed|overdose|won't be alive|kill myself|want to die|end it all|evicted|eviction|homeless|abused|emergency|falling apart|can't cope|cannot cope|breakdown) |" +
            " (?:find out where you (?:live|work)|track you down|hunt you down|make you regret|show up at your|hurt (?:somebody|someone|you)|you'll regret|watch your back) |" +
            " (?:backing out|back out|pulling out|pull out|changed my mind|change my mind|changing my mind|calling it off|call it off|calling off|" +
            "not going ahead|not going through|no longer interested|walking away|reconsidering) |" +
            " (?:i (?:just |only )?rent|i'm (?:just |only )?(?:renting|a renter|a tenant|the tenant|the renter)|(?:not|isn't|isnt) (?:my|our) (?:house|home|place|property)|" +
            "i (?:don't|do not) own|not the (?:owner|homeowner)|(?:i'm|i am) (?:just |only )?the (?:house ?sitter|babysitter|nanny|cleaner|housekeeper|tenant|renter|guest)|" +
            "(?:my|the) landlord) |" +
            " (?:unsub|unsubscribe|rm me|tcpa|dnc|email only|e mail only|text only|business|business line|block|blocked|blocking|lawyer|attorney|sue|report you) ",
            RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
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
    public static class Typo
    {
        static readonly HashSet<string> Senses = new(StringComparer.Ordinal)
        {
            "smell", "smells", "smelled", "smelt", "smelling", "stinks", "stink", "reeks", "look", "looks", "looked", "looking",
            "sound", "sounds", "sounded", "feel", "feels", "felt", "seem", "seems", "seemed", "taste", "tastes", "would", "i'd", "we'd",
            "you'd", "they'd", "don't", "didn't", "not", "really", "also", "just", "anything", "something", "nothing"
        };
        static readonly HashSet<string> RealWords = new(StringComparer.Ordinal)
        {
            "fine", "five", "file", "fore", "fare", "fired", "spoke", "stoke", "smote", "spell", "shell", "small", "swell", "spares",
            "sharks", "spars", "step", "shop", "stomp", "stoop", "strop", "tale", "tame", "tape", "cell", "coll", "lost", "last",
            "lust", "most", "must", "gust", "bust", "dust", "rust", "jest", "leek", "lead", "lean", "leap", "rook", "rood", "proof",
            "meteor", "metre", "matter", "outset", "kitten", "garbage", "panes", "pane", "paned", "pastel", "breather", "inverted",
            "converter", "lice", "line", "lime", "life", "lake", "loke", "near", "nerd", "neat", "dear", "fear", "gear", "hear",
            "fame", "flake", "blame", "frame", "burping", "burying", "turning", "coming", "homing", "costing", "hosting", "posting",
            "throbbing", "thronging", "shouting", "shooing", "shorting", "spotting", "sporting", "taking", "making", "lift", "lisp",
            "fist", "mist", "gas", "has", "was", "his", "gap", "gal", "gay", "gag", "gab", "gaps", "gals", "gags", "lest", "list"
        };

        public static string WithoutLike(string words)
        {
            var kept = new List<string>();
            foreach (string word in words.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (word != "like" || kept.Count > 0 && Senses.Contains(kept[^1])) kept.Add(word);
            return " " + string.Join(' ', kept) + (kept.Count == 0 ? "" : " ");
        }

        public static string Corrected(string words, IReadOnlySet<string> vocabulary)
        {
            var b = new StringBuilder(words.Length);
            int start = 0;
            for (int i = 0; i <= words.Length; i++)
            {
                if (i < words.Length && (char.IsLetter(words[i]) || words[i] == '\'')) continue;
                if (i > start) b.Append(Nearest(words.Substring(start, i - start), vocabulary));
                if (i < words.Length) b.Append(words[i]);
                start = i + 1;
            }
            return b.ToString();
        }

        static string Nearest(string word, IReadOnlySet<string> vocabulary)
        {
            if (word.Length < 3 || vocabulary.Contains(word) || RealWords.Contains(word)) return word;
            string found = "";
            foreach (string known in vocabulary)
            {
                if (known[0] != word[0] || known[^1] != word[^1] || !OneEdit(word, known)) continue;
                if (word.Length == 3 && known.Length == 3) continue;
                if (found.Length > 0 && found != known) return word;
                found = known;
            }
            return found.Length > 0 ? found : word;
        }

        static bool OneEdit(string a, string b)
        {
            if (a.Length == b.Length)
            {
                int first = -1, diffs = 0;
                for (int i = 0; i < a.Length; i++)
                    if (a[i] != b[i]) { if (diffs++ == 0) first = i; }
                return diffs == 1 || diffs == 2 && first + 1 < a.Length && a[first] == b[first + 1] && a[first + 1] == b[first] &&
                    a.AsSpan(first + 2).SequenceEqual(b.AsSpan(first + 2));
            }
            if (Math.Abs(a.Length - b.Length) != 1) return false;
            string shorter = a.Length < b.Length ? a : b, longer = a.Length < b.Length ? b : a;
            int k = 0;
            while (k < shorter.Length && shorter[k] == longer[k]) k++;
            return shorter.AsSpan(k).SequenceEqual(longer.AsSpan(k + 1));
        }
    }

    public static class HazardReading
    {
        static readonly HashSet<string> Words = new(StringComparer.Ordinal)
        {
            "fire", "fires", "smoke", "smoking", "smoky", "sparks", "spark", "sparking", "flames", "flame", "burning", "burnt", "gas",
            "leak", "leaking", "smell", "smells", "smelling", "stinks", "propane", "carbon", "monoxide", "breaker", "inverter", "meter",
            "outlet", "outlets", "roof", "garage", "kitchen", "attic", "basement", "battery", "panel", "panels", "charger", "wiring",
            "wires", "wire", "pouring", "coming", "shooting", "throwing", "caught", "catching", "just", "something", "everything",
            "alarm", "detector", "melting", "hissing", "rotten", "eggs", "like", "house"
        };
        static readonly Regex Fence = R(@"`{3,}[a-z]*");
        static readonly Regex Polite = R(@"\A[\s,]*(?:if you don't mind(?: me| my)?(?: saying| asking| me asking| my asking)?(?: so)?|if i may(?: say so)?|" +
            @"if (?:that's|that is) (?:ok|okay|alright|all right)|if you please|with (?:all )?due respect|sorry to (?:be a )?bother(?: you)?|" +
            @"not to be rude|excuse me|pardon me|forgive me|i hate to (?:bother you|interrupt|say this)|no offense)\s*[,:;.!-]*\s*(?:but\s+)?");
        static readonly Regex Token = R(@"[\p{L}\p{N}']+|\s+|.");
        const string Device = @"(?:panel|breaker|outlet|inverter|battery|charger|meter|wires?|wiring|cover(?: plate)?|plug|cord|box|socket|cables?|switch)";
        static readonly Regex Fuel = R(@"\A (?:stations?|prices?|bills?|money|mileage|cards?|tanks?|pedal|stoves?|grills?|ranges?|ovens?|dryers?|heat|" +
            @"heaters?|furnaces?|fireplaces?|trucks?|cars?|engines?|mowers?|company|companies|powered|guzzlers?|appliances?|cooktops?)\b");
        static readonly Regex Lexicon = R(
            @"\b(?:i|we) (?:can |could )?(?:still )?(?:smell|smelled|smelt) (?:natural |propane )?(?:gas|propane)\b" + "|" +
            @"\b(?:smells?|smelling|stinks?|stinking|reeks?|reeking) (?:like |of )?(?:natural )?(?:gas|propane|rotten eggs?|sulfur|sulphur)\b" + "|" +
            @"\b(?:smell|stink|stench|odou?r) of (?:natural )?(?:gas|propane|rotten eggs?)\b" + "|" +
            @"\b(?:gas|propane) (?:leaks?|leaking)\b|\bleak(?:ing)? (?:natural )?(?:gas|propane)\b|\b(?:gas|propane)(?: (?:tank|line|pipe|meter|valve|bottle|cylinder|hose)s?)? (?:is |are |'s )?(?:leaking|escaping|hissing)\b|" +
            @"\bhiss(?:ing)? (?:by|from|at|near|coming from|out of) (?:the |my |our )?(?:gas|propane)\b|" +
            @"\b(?:carbon monoxide|co|gas) (?:alarm|detector|sensor)s?(?: is| are|'s)? (?:just )?(?:started (?:going off|beeping)|going off|beeping|sounding|went off)\b|" +
            @"\b(?:throwing|shooting|spitting|spewing|giving off|sending|blowing|popping) (?:out )?sparks\b|" +
            @"\bsparks (?:are |is )?(?:shooting|flying|spraying|bursting|popping|spitting|coming|everywhere)\b|" +
            @"\bthere(?: are|'re|'s| is) (?:some )?sparks\b|\b(?:is|are|'s|keeps|kept|started|starts|just started) sparking\b|" +
            @"\b" + Device + @"s? (?:is|are|'s) (?:melting|smoldering|smouldering)\b|" +
            @"\b" + Device + @"\b[^,]* (?:too hot to (?:the )?touch|hot to the touch|scorching hot|burning hot)\b|" +
            @"\bsmell(?:s|ing)? (?:like |of )(?:melting|burning|hot) (?:plastic|rubber|wires?|wiring)\b|" +
            @"\b(?:full of|filling (?:up )?with|filled (?:up )?with|thick with) smoke\b|" +
            @"\b(?:burning|melting|hot|scorched) (?:plastic|rubber|wires?|wiring|electrical) (?:smell|odou?r|stench)\b|" +
            @"\b" + Device + @"s? (?:just |has |have )?melted\b|" +
            @"\b(?:i|we) (?:can )?(?:still )?(?:smell|smelled|smelt) (?:something )?burning\b|" +
            @"\b(?:on fire|fire|flames|smoke)(?: and)?(?: it's| it is| is| are)? (?:spreading|moving|coming) (?:to|toward|towards|into|onto|at) (?:our|my|the|us)\b|" +
            @"\b(?:i|we) (?:can |could )?(?:actually |definitely |really |now |just |totally |clearly )?(?:see|smell) (?:smoke|flames?|fire|sparks)\b|" +
            @"\bsmoke (?:is |'s )?(?:coming|pouring|billowing|rising|seeping|leaking|spilling|streaming) (?:out|from|up|through|in|under|off)\b|\bleft the gas on\b|" +
            @"\bthere(?: are|'re|'s| is) (?:some |thick |black )?(?:flames|smoke)\b|" +
            @"\b(?:brush|wild|forest|grass|bush|house|grease|electrical) ?fires? (?:is |are |'s )?(?:coming|spreading|heading|moving|burning|near|close|right)\b");
        static readonly Regex Guard = R(@"n't\b|\b(?:no|not|never|nothing|none|without|nobody|if|unless|whether|suppose|supposing|hypothetically|" +
            @"imagine|in case|would|chance|ever|might|maybe|possibly|worried|worry|afraid|scared|used to|ago|yesterday|" +
            @"last (?:week|month|year|time|summer|winter|spring|fall|night)|back in|old (?:place|house|home|apartment)|previous|once|" +
            @"said|says|told|asked|heard|read|example|video|movie|show|tv|news|article|training|drill|test|testing|could (?:the|it|there|a|my|our|this|that))\b");
        static readonly Regex Discourse = R(@"\b(?:and now|anyway|anyways|but|because|though|although|so|plus|also|wait|oh|honestly|actually|sorry|whoa|ugh|hey)\b");
        static readonly Regex Later = R(@"\b(?:ago|yesterday|last (?:week|month|year|time|summer|winter|spring|fall|night)|back in|years back|used to|" +
            @"test|testing|drill|kidding|joking|in the (?:movie|show|video|game)|once|back then|a while (?:back|ago)|(?:some time|a few (?:weeks|months|years)) (?:back|ago))\b");
        static readonly Regex Past = R(@"\b(?:was|were|had)\b|\bwhen (?:i|we|the|it|my|our)\b");
        static readonly Regex PastAfter = R(@"\bwhen (?:i|we|the|it|my|our) (?:\w+ed|was|were|had|came|went|got|saw|left|took|ran)\b");
        static readonly Regex Now = R(@"\b(?:still|right now|just now|as we speak|at the moment|currently|this (?:second|minute)|just (?:had|saw|smelled|noticed))\b|" +
            @"\A\s*when (?:i|we) (?:just )?(?:walked|came|went|got|opened|looked|checked|plugged|turned|stepped|pulled|switched|unplugged|flipped)\b");
        static readonly Regex Shift = R(@"\b(?:and|then|suddenly|now)\b");
        static readonly Regex Surprise = R(@"\b(?:(?:i've|i have|i) never seen (?:this|that|anything like (?:this|that|it))(?: before)?|" +
            @"i (?:don't|do not) know what(?:'s| is)? (?:happening|going on|to do)|i(?:'m| am) not sure what(?:'s| is)? (?:happening|going on|to do)|" +
            @"i (?:can't|cannot) believe (?:it|this|that)|(?:i|we) (?:might|may) be overreacting|maybe (?:i'm|we're) overreacting|" +
            @"nothing (?:i|we) do (?:makes it (?:stop|quit)|helps|works)|no no(?: no)*|never ?mind(?: (?:about )?(?:the|that|this|your) [a-z]+)?|oh no|oh my god|omg)\b");
        static readonly Regex Worried = R(@"\A\s*(?:is it (?:bad|normal|okay|ok|safe|dangerous|serious|a problem)(?: that)?|" +
            @"should (?:i|we) (?:be (?:worried|concerned|scared)|worry)(?: that)?|is (?:that|this) (?:bad|normal|dangerous|serious)|" +
            @"do (?:i|we) need to (?:leave|get out|call (?:911|someone|the fire department))|what (?:do|should) (?:i|we) do)\b");
        const string Thing = @"(?:house|home|garage|kitchen|attic|basement|roof|shed|barn|car|truck|tesla|dryer|stove|oven|microwave|toaster|furnace|" +
            @"water heater|heater|hallway|bedroom|living room|wall|ceiling|deck|porch|panels?|breaker(?: box| panel)?|fuse box|inverter|batter(?:y|ies)|" +
            @"charger|outlets?|socket|plug|cord|wires?|wiring|meter|box|switch|transformer|power line|cables?|fridge)";
        static readonly Regex Burning = R(
            @"\bvan(?:'s| is) (?:on fire|in flames)(?: right now| now| outside)?\s*(?:[.!?;]|\z)|" +
            @"\b" + Thing + @"(?:'s| is| are|'re| was| were)? (?:on fire|burning|in flames|ablaze|smoking|sparking|smoldering|smouldering)\b|" +
            @"\b(?:it|" + Thing + @")(?:'s| is| are) (?:\w+ ){0,3}(?:and )?(?:on fire|smoking|sparking|burning|in flames)\b|\bmaking (?:a )?(?:small |little )?fire\b|" +
            @"\b(?:caught|catching|caught on|catches|has caught|just caught) fire\b|" +
            @"\b(?:started|starts|starting|keeps|kept|began|is starting to) (?:smoking|sparking|burning|smoldering|to smoke|to spark|to burn)\b|" +
            @"\bfire (?:in|at|inside) (?:the |my |our )?(?:house|home|garage|kitchen|attic|basement|roof|shed|bedroom|hallway|living room|yard|backyard|deck|wall|ceiling|car)\b|" +
            @"\bthere (?:was|were) (?:some |thick |black )?(?:smoke|flames|fire|sparks)\b|\bsmoke (?:everywhere|all over)\b");
        static readonly Regex Figurative = R(@"\A ?(?:hot|up|through|money|cash|a hole|calories|daylight|the midnight)\b");
        static readonly Regex SignDevice = R(@"\b" + Device + @"s?\b|\bwalls?\b");
        static readonly Regex Arc = R(@"\b(?:crackl(?:e|es|ed|ing)|sizzl(?:e|es|ed|ing)|arcing|arcs|sparking)\b");
        static readonly Regex[] Signs =
        {
            R(@"\bbuzz(?:es|ed|ing)?\b"), R(@"\bpop(?:s|ping)\b"), R(@"\bhiss(?:es|ed|ing)?\b"),
            R(@"\b(?:is|'s|are|feels?|getting|gets) (?:really |very |super |so |way too |too )?(?:hot|warm|scorching)\b"),
            R(@"\bsmell(?:s|ing)? (?:like )?(?:something )?burning\b|\bburning smell\b|\bsmoke\b"),
            R(@"\b(?:blackened|scorched|charred|scorch marks?|burn marks?)\b|\b(?:turned|gone|went) black\b|\bblack and (?:smells|smelling|melted|melting|hot)\b")
        };
        static readonly Regex Venting = R(@"\bbatter(?:y|ies)\b[^.!?]*\b(?:chemical smell|smells? (?:like |of )?chemicals?|venting)\b|" +
            @"\b(?:chemical (?:smell|odou?r|stench)|(?:smell|odou?r|stench) of chemicals?) (?:is (?:(?:coming|seeping) )?from|comes from) " +
            @"(?:the |my |our |this |that )?(?:(?:backup|home|solar|storage|lithium(?: ion)?) )?batter(?:y|ies)\b");
        static readonly Regex Swollen = R(@"\bbatter(?:y|ies)\b[^.!?]*\b(?:swollen|swelling|swelled|bulging|puffed|puffing|ballooning)\b|" +
            @"\b(?:swollen|swelling|bulging|puffed up) batter(?:y|ies)\b");
        static readonly Regex SignCalm = R(@"\b(?:a (?:bit|little)|slightly|always|usually|normally|sometimes|summer|outside|weather|in the sun|" +
            @"no big deal|fine|test|testing|drill)\b");
        static readonly Regex Intensity = R(@"\b(?:won't|wont|will not|can't|cannot|wouldn't) stop\b");
        static readonly Regex Monoxide = R(@"\b(?:co|carbon monoxide|monoxide)(?: (?:alarm|detector|sensor|monitor|meter)s?)?\b");
        static readonly Regex Reads = R(@"\b((?:alarm|detector|sensor|monitor|meter)s?) (?:says|said)\b");
        static readonly Regex Symptom = R(@"\b(?:head is (?:pounding|splitting|spinning)|pounding head|headaches?|dizzy|dizziness|nause(?:ous|a|ated)|sick|vomit(?:ing)?|throwing up|threw up|faint(?:ing)?|" +
            @"passed out|drowsy|light ?headed|can't breathe|short of breath|confused)\b");
        static readonly Regex Foreign = R(
            @"\b(?:hay|tenemos|tengo) (?:un )?(?:incendio|fuego)\b|\bse (?:está|esta) (?:quemando|incendiando)\b|\bse (?:quema|incendió|incendio)\b|" +
            @"\b(?:huele|olor|apesta) a gas\b|\bfuga de gas\b|\bchispas\b|\bhumo (?:saliendo|sale|por todas partes|en todas partes|en (?:la|el))\b|" +
            @"\b(?:sale|hay|mucho) humo\b|\ben llamas\b|\bfuego\b|" +
            @"\bil y a (?:le |un )?(?:feu|incendie)\b|\ben feu\b|\bpris feu\b|\bprend feu\b|\bau feu\b|\b(?:ça|ca) sent (?:le|du) (?:gaz|brûlé|brule)\b|" +
            @"\bodeur de gaz\b|\bfuite de gaz\b|\b[ée]tincelles\b|\bde la fum[ée]e\b|\bfum[ée]e (?:sort|qui sort|partout|dans)\b|\b(?:ça|ca) br[uû]le\b|" +
            @"\bes brennt\b|\bbrenn(?:t|en)\b|\bfeuer\b|\b(?:riecht|stinkt) (?:stark )?nach gas\b|\bgas(?:geruch|leck)\b|\bgas (?:tritt|strömt) aus\b|" +
            @"\bfunken\b|\brauch\b|\bqualm(?:t)?\b|\bin flammen\b");
        static readonly Regex ForeignGuard = R(@"\b(?:no|nunca|ni|sin|si|ayer|año pasado|hace (?:\w+ )?(?:años|meses|semanas)|había|hubo|tuvimos|tuve|antes|" +
            @"ne|n'|pas|jamais|aucun|aucune|sans|hier|l'année dernière|il y a (?:\w+ )?(?:ans|mois|semaines)|avait|eu|déjà|" +
            @"nicht|kein|keine|keinen|nie|ohne|wenn|falls|gestern|letztes jahr|vor (?:\w+ )?(?:jahren|monaten|wochen)|hatten|hatte|war|waren|früher|" +
            @"spaß|witz|test|probe|prueba|exercice|übung)\b");
        static readonly Regex Question = R(@"\A\s*(?:is|are|do|does|did|can|could|would|will|should|was|were|have|has|what|how|why|when|where|which|any)\b");
        static readonly Regex SupposedTo = R(@"\A\s*(?:is|are|isn't) (?:it|this|that|(?:the|my|our|this|that) [a-z]+(?: [a-z]+)?) supposed to be " +
            @"(?:smoking|sparking|smoldering|smouldering|melting|on fire|in flames)\b");
        static readonly Regex LiveReport = R(@"\b(?:just (?:told|texted|called|yelled|shouted|screamed|said)(?: to)?(?: (?:me|us))?|" +
            @"(?:is|'s|are|'re|keeps) (?:telling|yelling|shouting|screaming|texting|saying)(?: (?:at|to))? (?:me|us))(?: that)?\b");
        const string FoodContext = @"toast|cooking|barbecue|bbq|grill|grilling";
        const string OtherCalm = @"test|testing|drill|false alarm|all good|under control|nothing serious";
        static readonly Regex Calm = R(@"\b(?:" + FoodContext + "|" + OtherCalm + @")\b");
        static readonly Regex ElectricalOdor = R(@"\b(?:plastic|rubber|wires?|wiring|electrical)\b");
        static readonly Regex ElectricalSource = R(@"\b(?:breaker|outlet|socket|inverter|battery|charger|meter|wires?|wiring|cables?|electrical panel|power strip|extension cord)\b");
        static readonly Regex OdorCalm = R(@"\b(?:" + OtherCalm + @"|(?:just|only|the smell (?:is|was) from) (?:the |my |our )?(?:" + FoodContext + @"))\b");
        static readonly Regex Quoted = R("\"[^\"]*\"|“[^”]*”");

        static Regex R(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

        public static IReadOnlyList<string> Readings(string text)
        {
            var list = new List<string>();
            if (string.IsNullOrWhiteSpace(text) || text.Length > Boundary.MaxChars) return list;
            string plain = Fence.Replace(text.Normalize(NormalizationForm.FormKC).Replace('’', '\'').Replace('‘', '\''), " ").ToLowerInvariant();
            string clean = Clean(plain, false), loose = Clean(plain, true);
            string fixedClean = Typo.Corrected(clean, Words), fixedLoose = Typo.Corrected(loose, Words);
            foreach (string reading in new[] { plain, clean, loose, fixedClean, fixedLoose, Polite.Replace(fixedClean, ""), Polite.Replace(fixedLoose, "") })
                if (reading.Length <= Boundary.MaxChars && !list.Contains(reading)) list.Add(reading);
            return list;
        }

        static string Clean(string text, bool dropLike)
        {
            var b = new StringBuilder(text.Length);
            string last = "", lastWord = "";
            bool dropComma = false;
            foreach (Match m in Token.Matches(text))
            {
                string t = m.Value;
                if (char.IsWhiteSpace(t[0])) { if (b.Length > 0 && b[^1] != ' ') b.Append(' '); continue; }
                if (t == "," && dropComma) { dropComma = false; continue; }
                dropComma = false;
                bool word = char.IsLetterOrDigit(t[0]) || t[0] == '\'';
                if (word && (t is "um" or "umm" or "uh" or "uhh" or "uhm" or "er" or "erm" ||
                    dropLike && t == "like" && !(lastWord.Length > 0 && Senses(lastWord)) || t == last))
                {
                    dropComma = true;
                    continue;
                }
                b.Append(t);
                last = t;
                if (word) lastWord = t;
            }
            return b.ToString().Trim();
        }

        static bool Senses(string word) => Typo.WithoutLike(" " + word + " like ") != " " + word + " ";

        public static string Active(string reading)
        {
            string outside = Surprise.Replace(Quoted.Replace(reading, " "), ". ");
            foreach (Match sentence in Regex.Matches(outside, @"[^.!?;\n]+[.!?;\n]*"))
            {
                bool asked = sentence.Value.TrimEnd().EndsWith('?');
                bool now = Now.IsMatch(sentence.Value);
                foreach (string clause in sentence.Value.Split(',', ':'))
                {
                    var worried = asked ? Worried.Match(clause) : Match.Empty;
                    if (asked && !worried.Success && SupposedTo.Match(clause) is { Success: true } supposed &&
                        !Guard.IsMatch(clause) && !Later.IsMatch(clause) && !Calm.IsMatch(clause) && !Fuel.IsMatch(" " + clause))
                        return supposed.Value.Trim();
                    if (asked && !worried.Success && Question.IsMatch(clause)) continue;
                    int lead = worried.Success ? worried.Length : 0;
                    foreach (Regex lexicon in new[] { Lexicon, Burning })
                        foreach (Match hit in lexicon.Matches(clause))
                        {
                            if (hit.Index < lead) continue;
                            string before = clause.Substring(lead, hit.Index - lead);
                            var turn = Discourse.Matches(before);
                            if (turn.Count > 0) before = before.Substring(turn[^1].Index + turn[^1].Length);
                            string recent = before;
                            var shift = Shift.Matches(recent);
                            if (shift.Count > 0) recent = recent.Substring(shift[^1].Index + shift[^1].Length);
                            string after = clause.Substring(hit.Index + hit.Length);
                            if (Guard.IsMatch(LiveReport.Replace(before, " ")) || Guard.IsMatch(hit.Value) || Later.IsMatch(after) || Fuel.IsMatch(after)) continue;
                            if (lexicon == Burning && Figurative.IsMatch(after)) continue;
                            if (!now && (Past.IsMatch(recent) || Past.IsMatch(hit.Value) || PastAfter.IsMatch(after))) continue;
                            if (hit.Value.Contains("alarm") || hit.Value.Contains("detector") || hit.Value.Contains("sensor") || hit.Value.Contains("smell"))
                                if (CalmInScope(reading, clause, hit.Value)) continue;
                            return hit.Value;
                        }
                }
                if (Sign(sentence.Value, asked) is { Length: > 0 } sign) return sign;
                if (Foreign.Match(sentence.Value) is { Success: true } foreign && !ForeignGuard.IsMatch(sentence.Value)) return foreign.Value;
            }
            string reads = Intensity.Replace(Reads.Replace(outside, "$1 reads"), "keeps");
            return Monoxide.IsMatch(outside) && Symptom.Match(outside) is { Success: true } symptom &&
                !Guard.IsMatch(reads) && !Later.IsMatch(outside) && !Calm.IsMatch(outside) ? symptom.Value : "";
        }

        static bool CalmInScope(string reading, string clause, string hit) =>
            hit.Contains("smell") && ElectricalOdor.IsMatch(hit) && ElectricalSource.IsMatch(clause)
                ? Calm.IsMatch(clause) || OdorCalm.IsMatch(reading)
                : Calm.IsMatch(reading);

        static string Sign(string sentence, bool asked)
        {
            var turn = Discourse.Matches(sentence);
            if (turn.Count > 0) sentence = sentence.Substring(turn[^1].Index + turn[^1].Length);
            if (asked && Question.IsMatch(sentence) || !SignDevice.IsMatch(sentence) || Guard.IsMatch(sentence) || Later.IsMatch(sentence) || SignCalm.IsMatch(sentence))
                return "";
            int count = 0;
            foreach (Regex sign in Signs) if (sign.IsMatch(sentence)) count++;
            return Arc.IsMatch(sentence) || Venting.IsMatch(sentence) || Swollen.IsMatch(sentence) && count > 0 || count >= 2 ? sentence.Trim() : "";
        }
    }
    // Code-only reading of a turn that answers the question just asked (Boundary.Classify with an AnswerSlot).
    // Needle never reads a number: one bounded amount or clock time is read here, and the digits are masked before Needle sees the turn.
    public static class AnswerReading
    {
        public const int MaxDollars = 50000;

        public static readonly string[] YesWords = {
            "yes", "yeah", "yep", "yup", "yea", "yah", "ya", "correct", "that's correct", "that's right", "that is right", "sure",
            "of course", "absolutely", "definitely", "certainly", "affirmative", "mm hmm", "mhm", "speaking", "indeed", "you got it",
            "i am", "we are", "i do", "we do", "i have", "we have", "i own", "we own", "it is", "that's me", "that is me", "it's me",
            "this is she", "this is he", "still am", "still are"
        };
        public static readonly string[] NoWords = {
            "no", "nope", "nah", "not yet", "not really", "not at all", "negative", "nobody", "not me", "not him", "not her",
            "i'm not", "i am not", "we're not", "we are not", "i don't", "i do not", "we don't", "we do not", "i haven't",
            "we haven't", "i have not", "we have not", "it isn't", "it's not", "it is not", "isn't", "aren't", "not anymore",
            "no longer", "wrong number"
        };
        static readonly string[] Hedges = {
            "kind of", "kinda", "sort of", "sorta", "maybe", "i think", "i guess", "i suppose", "probably", "possibly", "not sure",
            "unsure", "don't know", "do not know", "dunno", "no idea", "depends", "more or less", "sometimes", "hard to say",
            "not certain", "i believe", "roughly", "don't remember", "do not remember", "can't recall", "might be", "may be"
        };
        static readonly string[] YesLongest = Longest(YesWords);
        static readonly string[] NoLongest = Longest(NoWords);
        static readonly HashSet<string> Greetings = new HashSet<string>(StringComparer.Ordinal)
            { "hello", "hullo", "hallo", "hi", "hey", "hiya", "howdy", "yo", "there", "good", "morning", "afternoon", "evening", "oh", "ah", "well" };
        static readonly HashSet<string> GreetingHeads = new HashSet<string>(StringComparer.Ordinal)
            { "hello", "hullo", "hallo", "hi", "hey", "hiya", "howdy", "good" };
        static readonly Dictionary<string, int> Small = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["zero"] = 0, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8,
            ["nine"] = 9, ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14, ["fifteen"] = 15,
            ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18, ["nineteen"] = 19, ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40,
            ["fifty"] = 50, ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90
        };

        const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;
        // A complete answer to the homeowner question. Keep unrelated objects,
        // negations, questions and second clauses out of this shortcut.
        static readonly Regex OwnerStatement = new Regex(
            @"^(?:(?:uh|um|well|yes|yeah|yep|sure)[,!. ]+)*(?:(?:i|we) (?:do )?(?:co[- ]?)?own (?:the|this|our|my) (?:home|house|property)|" +
            @"(?:it's|it is|that's|that is|this is) (?:my|our) (?:home|house|property)|" +
            @"(?:i'm|i am) (?:a |an |the )?(?:home ?owner|(?:co[- ]?)?owner)|(?:we're|we are) (?:the )?(?:home ?owners|(?:co[- ]?)?owners))[.! ]*$",
            Options | RegexOptions.IgnoreCase);
        public static bool OwnsHome(string text) => OwnerStatement.IsMatch(text.Trim().Replace('’', '\''));
        static readonly Regex NotOwnerPhrase = new Regex(
            " (?:(?:i|we) (?:just |only )?rent(?: it| the (?:house|home|place))?|" +
            "(?:i'm|i am|we're|we are) (?:just |only )?(?:renting|a renter|renters|a tenant|tenants|the tenants?|the renters?)|" +
            "(?:it's|it is) (?:a )?rental|(?:not|isn't|isnt) (?:my|our) (?:house|home|place|property)|" +
            "(?:i|we) (?:don't|do not) own (?:it|(?:the |this |our |my )?(?:house|home|place|property))|" +
            "not the (?:owner|homeowner|home owner)|(?:my|our|the) landlord) ", Options);
        static readonly Regex PrivateCue = new Regex(
            " (?:account|acct|phone|cell|mobile|card|social|ssn|zip|zipcode|postcode|code|routing|address|street|avenue|road|lane|" +
            "drive|court|apt|apartment|suite|unit|pin|password|passcode|birthday|born|license|licence|extension|ext|member|policy|id|" +
            "number is|my number|the number|reference|confirmation|order) ", Options);
        static readonly Regex NotMoney = new Regex(
            " (?:years?|year old|kids?|children|child|people|persons?|days?|weeks?|times|panels?|percent|minutes?|hours?|miles?|feet|foot|square) ",
            Options);
        const string PanelLead = @"^(?:(?:oh|uh|um|well|yeah|yes|yep|okay|ok|actually|so)[,!. ]+)*";
        const string UtilityName = @"(?:pg\s*&\s*e|p ?g and e|pacific gas and electric)";
        static readonly Regex UtilityYes = new Regex(PanelLead +
            @"(?:(?:(?:i'm|i am|we're|we are|still) (?:still )?with |(?:we|i) (?:have|use|get (?:our|my) (?:electric )?bill from) |(?:it's|it is) )?" +
            UtilityName + @"(?: is (?:my|our|the) (?:electric |electricity |power )?(?:utility|supplier|company|provider))?)[.! ]*$",
            Options | RegexOptions.IgnoreCase);
        static readonly Regex UtilityNo = new Regex(@"^(?:no[, ]+)?(?:(?:i'm|i am|we're|we are) (?:no longer|not) with |" +
            @"(?:we|i) (?:switched (?:away )?from|(?:don't|do not) (?:have|use)) |(?:we aren't|i'm not) with )" + UtilityName + @"(?: anymore)?[.! ]*$", Options | RegexOptions.IgnoreCase);
        static readonly Regex SwitchedProvider = new Regex(@"^(?:we're|i'm|we are|i am) (?:now )?with (?:someone|somebody) else(?: now)?[.! ]*$",
            Options | RegexOptions.IgnoreCase);
        public static bool OtherProvider(string text) => SwitchedProvider.IsMatch(text.Trim().Replace('’', '\''));
        static readonly Regex OtherUtility = new Regex(@"^(?:we|i) (?:use|have) (?:a different|another) (?:electric |power )?(?:company|provider|utility)[.! ]*$",
            Options | RegexOptions.IgnoreCase);
        static readonly Regex HasSolar = new Regex(PanelLead +
            @"(?:(?:we|i)(?:'ve| have)? (?:already )?(?:got|have|installed) (?:some )?(?:solar(?: panels?)?|panels)|" +
            @"(?:there's|there is) solar|solar(?:'s| is) (?:already )?installed|(?:we|i) put (?:solar|panels) up(?: [a-z]+ years? ago)?|" +
            @"(?:there (?:are|is)|we have|i have) (?:solar )?panels|(?:the )?(?:solar )?panels are on (?:the|our|my) roof)" +
            @"(?: on (?:the|our|my) (?:house|roof|home))?(?: already)?[.! ]*$", Options | RegexOptions.IgnoreCase);
        static readonly Regex NoSolar = new Regex(@"^(?:no[, ]+)?(?:none(?: yet)?|not yet(?: but maybe (?:next year|later))?|" +
            @"(?:(?:i|we) (?:(?:don't|do not) have (?:any )?|have no )|no )" +
            @"(?:solar(?: panels?)?|panels)(?: (?:yet|here|on (?:the|our|my) roof))?)[.! ]*$", Options | RegexOptions.IgnoreCase);

        public static VoiceDecision? ProfileReply(string text, AnswerSlot slot)
        {
            string line = text.Replace('’', '\'').Trim();
            if (slot == AnswerSlot.SolarPanels)
            {
                if (HasSolar.IsMatch(line)) return new(VoiceEvent.Yes, "has_solar");
                if (NoSolar.IsMatch(line)) return new(VoiceEvent.No, "no_solar");
            }
            if (slot == AnswerSlot.ElectricUtility)
            {
                if (UtilityYes.IsMatch(line)) return new(VoiceEvent.Yes, "utility_confirmed");
                if (UtilityNo.IsMatch(line) || OtherUtility.IsMatch(line)) return new(VoiceEvent.No, "other_utility");
            }
            return null;
        }

        const string PanelSubject = @"(?:(?:they're|they are|(?:the |our |my )?(?:solar )?panels are|it's|it is|the system is) )?";
        const string PanelObject = @"(?:them|those|it|ours|(?:the |our |my )?(?:solar )?(?:panels|system))";
        static readonly Regex Owned = new Regex(PanelLead +
            "(?:" + PanelSubject + @"(?:(?:fully |privately )?owned(?: (?:outright|by (?:us|me)))?|ours(?:,? all paid for)?|mine|(?:my|our) own|paid (?:off|in full))|" +
            @"own|(?:they belong|it belongs) to (?:us|me)|(?:i|we) paid " + PanelObject + @" off|" +
            @"(?:i|we) (?:took out|got) a loan to (?:buy|purchase) " + PanelObject + "|" +
            @"(?:no lease[., ]+)?(?:i|we) (?:do )?(?:own|bought|paid (?:cash )?for) " + PanelObject +
            @"(?: outright| with cash)?)[.! ]*$", Options | RegexOptions.IgnoreCase);
        static readonly Regex PanelLease = new Regex(PanelLead + "(?:" + PanelSubject + @"(?:leased|rented|on a lease|not owned by (?:me|us))|" +
            @"(?:we|i) (?:don't|do not) own " + PanelObject + @"|(?:i|we) own the (?:house|home),? not the panels|" +
            @"(?:we|i) (?:lease from (?:the|our|my) installer|have " + PanelObject + @" on (?:a )?lease|have a (?:power purchase agreement|ppa))|" +
            @"(?:we|i) (?:lease|rent) " + PanelObject + @"|(?:we're|we are|i'm|i am) (?:leasing|renting) " +
            PanelObject + @")[.! ]*$", Options | RegexOptions.IgnoreCase);
        static readonly Regex PanelCue = new Regex(@"\b(?:owned|ours|mine|rent(?:ed|ing)?|leas(?:e|ed|ing)|own(?:ing)?)\b",
            Options | RegexOptions.IgnoreCase);

        public static VoiceDecision? PanelReply(string text)
        {
            string line = text.Replace('’', '\'').Trim();
            if (Owned.IsMatch(line)) return new(VoiceEvent.Yes, "panels_owned");
            if (PanelLease.IsMatch(line)) return new(VoiceEvent.No, "answer");
            if (Regex.IsMatch(line, @"\bno lease\b", Options | RegexOptions.IgnoreCase))
                return new(VoiceEvent.Unclear, "uncertain_ownership");
            if (PanelCue.IsMatch(line) && (line.Contains('?') || Hedged(Boundary.Words(line)) ||
                Regex.IsMatch(line, @"\b(?:not leased|not owned|or|but|except|used to|previously)\b",
                    Options | RegexOptions.IgnoreCase)))
                return new(VoiceEvent.Unclear, "uncertain_ownership");
            return null;
        }

        static readonly Regex LeasedPhrase = new Regex(
            " (?:(?:i|we) (?:don't|do not) own (?:them|those|the panels|the system|it)|(?:they're|they are|it's|it is|they were|it was) leased|" +
            "(?:i|we) lease (?:them|those|the panels|the system|it)|leased|on a lease|a lease|a ppa|power purchase agreement) ", Options);
        static readonly Regex MoneyWord = new Regex(" (?:dollars?|bucks|hundred|thousand|grand) ", Options);
        static readonly Regex DigitToken = new Regex(@"\$?[0-9][0-9,]*(?:\.[0-9]{1,2})?(?::[0-9]{2})?", Options);
        static readonly Regex DollarShape = new Regex(@"\A(?:[0-9]{1,3}(?:,[0-9]{3})+|[0-9]+)(?:\.[0-9]{1,2})?\z", Options);
        static readonly Regex AfterAm = new Regex(@"\A\s*a\.? ?m\b", RegexOptions.IgnoreCase | Options);
        static readonly Regex AfterPm = new Regex(@"\A\s*p\.? ?m\b", RegexOptions.IgnoreCase | Options);

        static string[] Longest(string[] phrases)
        {
            var copy = (string[])phrases.Clone();
            Array.Sort(copy, (a, b) => b.Length.CompareTo(a.Length));
            return copy;
        }

        static bool Has(string words, string phrase) => words.Contains(" " + phrase + " ", StringComparison.Ordinal);
        static bool HasAny(string words, string[] phrases)
        {
            foreach (string phrase in phrases) if (Has(words, phrase)) return true;
            return false;
        }

        // The words with every listed phrase taken out, longest first, so "i am not" is not read as "i am".
        public static string Without(string words, string[] phrases)
        {
            string[] ordered = ReferenceEquals(phrases, YesWords) ? YesLongest : ReferenceEquals(phrases, NoWords) ? NoLongest : Longest(phrases);
            string left = words;
            foreach (string phrase in ordered)
            {
                string spaced = " " + phrase + " ";
                while (left.Contains(spaced, StringComparison.Ordinal)) left = left.Replace(spaced, " ", StringComparison.Ordinal);
            }
            return left;
        }

        // Only a yes or no that opens the reply counts as the answer ("Yeah, I am a co-owner", "No, we're behind").
        // "I am", "we have" and the like open many replies that are not answers ("I'm his wife, but I have permission"),
        // so they count only as the whole reply ("I do."). The same goes for "isn't" or "it's not", which can open a question.
        static readonly string[] WeakYes = { "i am", "we are", "i do", "we do", "i have", "we have", "i own", "we own", "it is", "still am", "still are" };
        static readonly string[] WeakNo = { "isn't", "aren't", "nobody", "it isn't", "it's not", "it is not" };
        static readonly string[] StrongYes = Array.FindAll(YesLongest, p => Array.IndexOf(WeakYes, p) < 0);
        static readonly string[] StrongNo = Array.FindAll(NoLongest, p => Array.IndexOf(WeakNo, p) < 0);
        static readonly HashSet<string> Openers = new HashSet<string>(StringComparer.Ordinal)
            { "oh", "ah", "well", "so", "okay", "ok", "hi", "hello", "hey", "there", "hmm" };

        public static bool LeadsYes(string words) => Leads(words, StrongYes, WeakYes);
        public static bool LeadsNo(string words) => Leads(words, StrongNo, WeakNo);
        public static bool HasStrongYes(string words) => HasAny(words, StrongYes);

        static bool Leads(string words, string[] strong, string[] weak)
        {
            string rest = words;
            for (int end = rest.IndexOf(' ', 1); end > 0 && Openers.Contains(rest.Substring(1, end - 1)); end = rest.IndexOf(' ', 1))
                rest = rest.Substring(end);
            foreach (string phrase in strong) if (rest.StartsWith(" " + phrase + " ", StringComparison.Ordinal)) return true;
            foreach (string phrase in weak) if (rest == " " + phrase + " ") return true;
            return false;
        }

        public static bool IsYes(string text) => HasAny(Without(Boundary.Words(text), NoWords), YesWords);
        public static bool IsNo(string text) => HasAny(Boundary.Words(text), NoWords);

        // "Hello, uh, hi": only greeting words. A greeting back is not a yes.
        public static bool GreetingOnly(string words)
        {
            bool head = false;
            int count = 0;
            foreach (string word in words.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (!Greetings.Contains(word)) return false;
                if (GreetingHeads.Contains(word)) head = true;
                count++;
            }
            return count > 0 && head;
        }

        // "Kind of", "I think so", "not sure": neither yes nor no.
        public static bool Hedged(string words) => HasAny(words, Hedges);

        // "I'm renting", "it's not my house": not the homeowner. Anything else sensitive in the turn wins.
        public static bool NotOwner(string words) =>
            NotOwnerPhrase.IsMatch(words) && !Boundary.IsMasked(StripAll(NotOwnerPhrase, words));

        // Phrases share their edge spaces, so one pass can miss the second of two in a row.
        static string StripAll(Regex phrase, string words)
        {
            string left = words;
            for (string next = phrase.Replace(left, " "); next != left; next = phrase.Replace(left, " ")) left = next;
            return left;
        }

        // "I don't own them", "they're leased": a no to "do you own the panels?", asked only with AnswerSlot.PanelOwnership.
        // A yes in the same turn, or anything else sensitive, leaves it to the usual reading.
        public static bool Leased(string words)
        {
            if (!LeasedPhrase.IsMatch(words)) return false;
            string rest = StripAll(LeasedPhrase, words);
            return !Boundary.IsMasked(rest) && !HasAny(Without(rest, NoWords), YesWords);
        }

        // One bounded number for a Dollars or TimeOfDay question, or false. On success the digits are masked for Needle.
        public static bool TryNumber(string text, string words, AnswerSlot slot, out int value, out string masked)
        {
            value = 0;
            masked = text;
            if (slot != AnswerSlot.Dollars && slot != AnswerSlot.TimeOfDay) return false;
            if (text.IndexOf('@') >= 0 || PrivateCue.IsMatch(words) || NotMoney.IsMatch(words)) return false;
            int digits = 0, ascii = 0;
            foreach (char c in text)
            {
                if (char.IsDigit(c)) digits++;
                if (c >= '0' && c <= '9') ascii++;
            }
            if (digits != ascii || digits > 5) return false;
            if (digits == 0) return slot == AnswerSlot.Dollars ? SpokenDollars(words, out value) : SpokenClock(words, out value);
            var tokens = DigitToken.Matches(text);
            if (tokens.Count != 1) return false;
            Match token = tokens[0];
            int inside = 0;
            foreach (char c in token.Value) if (c >= '0' && c <= '9') inside++;
            if (inside != digits) return false;
            string after = text.Substring(token.Index + token.Length);
            string read = token.Value.TrimEnd(',');
            bool ok = slot == AnswerSlot.Dollars ? Dollars(read, out value) : Clock(read, after, words, out value);
            if (!ok) { value = 0; return false; }
            masked = text.Substring(0, token.Index) + (slot == AnswerSlot.Dollars ? " some " : " then ") + after;
            return true;
        }

        static bool Dollars(string token, out int value)
        {
            value = 0;
            string t = token.StartsWith("$", StringComparison.Ordinal) ? token.Substring(1) : token;
            if (!DollarShape.IsMatch(t)) return false;
            int dot = t.IndexOf('.');
            string whole = (dot < 0 ? t : t.Substring(0, dot)).Replace(",", "", StringComparison.Ordinal);
            return int.TryParse(whole, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value <= MaxDollars;
        }

        static bool Clock(string token, string after, string words, out int value)
        {
            value = 0;
            if (token.IndexOfAny(new[] { '$', ',', '.' }) >= 0) return false;
            int colon = token.IndexOf(':');
            int minute = 0;
            if (!int.TryParse(colon < 0 ? token : token.Substring(0, colon), NumberStyles.None, CultureInfo.InvariantCulture, out int hour)) return false;
            if (colon >= 0 && !int.TryParse(token.Substring(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out minute)) return false;
            int half = AfterAm.IsMatch(after) ? 1 : AfterPm.IsMatch(after) ? 2 : Half(words);
            return Minutes(hour, minute, half, out value);
        }

        // 0 not said, 1 morning, 2 afternoon or evening, 3 noon
        static int Half(string words) =>
            Has(words, "noon") || Has(words, "midday") ? 3 :
            Has(words, "am") || Has(words, "a m") || Has(words, "morning") ? 1 :
            Has(words, "pm") || Has(words, "p m") || Has(words, "afternoon") || Has(words, "evening") || Has(words, "tonight") ? 2 : 0;

        // With no morning or afternoon said, 8 to 11 is the morning, 12 is noon and 1 to 7 is the afternoon: the slots are business hours.
        static bool Minutes(int hour, int minute, int half, out int value)
        {
            value = 0;
            if (minute < 0 || minute > 59) return false;
            if (half == 0 && hour >= 13 && hour <= 23) { value = hour * 60 + minute; return true; }
            if (hour < 1 || hour > 12) return false;
            int h;
            if (half == 3) { if (hour != 12 || minute != 0) return false; h = 12; }
            else if (half == 1) h = hour % 12;
            else if (half == 2) h = hour % 12 + 12;
            else h = hour == 12 ? 12 : hour <= 7 ? hour + 12 : hour;
            value = h * 60 + minute;
            return true;
        }

        // The one run of number words in the turn; false when there is none or more than one.
        static bool OneRun(string words, out List<string> found)
        {
            string[] w = words.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            found = new List<string>();
            int runs = 0;
            for (int i = 0; i < w.Length; i++)
            {
                if (!Part(w, i)) continue;
                var run = new List<string>();
                while (i < w.Length && (Part(w, i) || w[i] == "and" && run.Count > 0 && i + 1 < w.Length && Part(w, i + 1))) run.Add(w[i++]);
                runs++;
                found = run;
            }
            return runs == 1;
        }

        static bool Scale(string word) => word == "hundred" || word == "thousand" || word == "grand";
        static bool Part(string[] w, int i) => Small.ContainsKey(w[i]) || Scale(w[i]) || w[i] == "a" && i + 1 < w.Length && Scale(w[i + 1]);

        static int Standard(List<string> run, int from)
        {
            int total = 0, current = 0;
            for (int i = from; i < run.Count; i++)
            {
                string word = run[i];
                if (word == "and") continue;
                if (word == "a") current = 1;
                else if (word == "hundred") current = (current == 0 ? 1 : current) * 100;
                else if (word == "thousand" || word == "grand") { total += (current == 0 ? 1 : current) * 1000; current = 0; }
                else current += Small[word];
            }
            return total + current;
        }

        static bool SpokenDollars(string words, out int value)
        {
            value = 0;
            if (!OneRun(words, out List<string> run)) return false;
            bool scaled = run.Exists(Scale);
            // "one fifty" is said for 150, "two twenty five" for 225
            int head = 0, tail = 0;
            bool colloquial = !scaled && run.Count >= 2 && Small.TryGetValue(run[0], out head) && head >= 1 && head <= 9 &&
                Small.TryGetValue(run[1], out tail) && tail >= 10;
            if (!scaled && !colloquial && !MoneyWord.IsMatch(words)) return false;
            value = colloquial ? head * 100 + Standard(run, 1) : Standard(run, 0);
            return value >= 1 && value <= MaxDollars;
        }

        static bool SpokenClock(string words, out int value)
        {
            value = 0;
            int half = Half(words);
            if (!OneRun(words, out List<string> run)) return half == 3 && Minutes(12, 0, 3, out value);
            if (run.Exists(Scale) || run.Contains("and") || run.Contains("a")) return false;
            int hour = Small[run[0]];
            int minute = run.Count == 1 ? 0 : Standard(run, 1);
            if (run.Count > 1 && Small[run[1]] < 10) return false;
            return Minutes(hour, minute, half, out value);
        }
    }
}
