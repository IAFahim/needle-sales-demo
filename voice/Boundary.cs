#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SalesVoice
{
    public enum VoiceEvent { Pending, Unclear, Stop, Cancel, Human, IdentityQuestion, DncPolicy, ServiceIssue, Sensitive, Unlawful, Repeat, Acknowledge, Decline, Yes, No, Number, Renter, Purpose, CallBack, Disqualified }
    public enum VoicePass { Global, Local, Answer }
    // What the machine just asked. None keeps the old two passes exactly; any other slot reads the turn as an answer to that question.
    // Dollars and TimeOfDay also let one bounded number through the privacy guard; the number is read by code, never by Needle.
    // PanelOwnership is a yes-or-no question where "I don't own them" or "they're leased" is a no, not a renter.
    public enum AnswerSlot { None, YesNo, Dollars, TimeOfDay, PanelOwnership }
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
            Reason is "confirm_target" or "unresolved_global" or "safety_words" or "ambiguous_global" or "ambiguous_context" or "instruction_injection" or "threat";
    }

    public static partial class Boundary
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

        // Runs a few made-up turns through every rule with Needle stubbed out, so the patterns are built before a call starts.
        public static void Warm()
        {
            Func<string, VoicePass, VoiceProposal> none = static (_, _) => default;
            foreach (var (line, topic) in new[] {
                ("yes this is Sam", AnswerTopic.Identity), ("we own it, no we don't rent", AnswerTopic.Homeowner),
                ("about two hundred a month, maybe $150 to $250", AnswerTopic.Bill), ("they're leased, not ours", AnswerTopic.Ownership),
                ("behind? no, never", AnswerTopic.BillsCurrent), ("who is this and why are you calling", AnswerTopic.Utility),
                ("please stop calling me", AnswerTopic.Solar), ("can I talk to a real person", AnswerTopic.Shade) })
            {
                Classify(line, true, 1, none, Topics.Slot(topic), topic);
                Classify(line, true, 1, none);
            }
        }

        static readonly Regex MoreStops = new(" (?:refrain from (?:calling|contacting|phoning|ringing)|(?:nobody|no one|no one else) from (?:your|this|that) (?:company|outfit|office) (?:should |is to |better )?(?:ever )?(?:call|contact|ring)|" +
            "have (?:my|this|our) (?:number|phone number|name) (?:removed|taken off|deleted|scrubbed)|(?:get|take|pull|scrub|wipe) (?:this|my|our) (?:number|phone number) (?:out of|off|from) (?:your|the) (?:dialer|system|database|list|records)|" +
            "(?:i|we) (?:better|had better) not hear from (?:you|y'all|your company|you guys) (?:again|ever)|(?:don't|do not|never) (?:ever )?(?:call|dial|ring) (?:here|this (?:number|house|line)) (?:again|anymore|ever)|" +
            "do not coal list|doughnut call|donut call|do knot call|take me awf|remove my numba|remove my numbah|lose (?:my|this) number|" +
            "make sure this is the last (?:call|time)|(?:don't|do not|dont) have (?:anybody|anyone|someone|somebody|nobody) (?:follow up|call|contact)|no follow ?up calls|no more follow ?ups|" +
            "(?:i|we) (?:want|wanna|would like|'d like) (?:off|out of) (?:whatever|your|this|the|any|that) (?:list|lists|database|system)|want off whatever|cross (?:my|our|me|us) (?:name |names |number )?off|" +
            "(?:my|our) (?:number|name|info) (?:taken|removed|deleted|scrubbed) (?:out of|off|from)|sick of (?:like )?(?:these|the|your|all these|all the) (?:so )?calls|calls quit it|" +
            "goes for (?:your|ur|the) (?:whole|entire) company|(?:note|flag) on (?:my|our) (?:file|account) no calls|(?:quit|stop) putting (?:me|us|my number) in (?:your|the) (?:autodialer|auto dialer|dialer|system)|" +
            "(?:doesn't|doesnt|does not|don't|dont) want any more calls|(?:says|said) (?:to )?lose (?:the|this|his|her|their) number|no calls please|whole company no calls) ", RegexOptions.CultureInvariant);
        // speech-to-text tags, speaker labels and timestamps: not the homeowner's words
        static readonly Regex TranscriptTag = new(@"[\[(<*]\s*(?:no speech(?: detected)?|no response|no audio|inaudible|unk|blank[_ ]audio|silence|noise|music|coughs?|coughing|laughs?|laughter|crosstalk|background noise|static|unintelligible|indiscernible|sighs?|clears throat|pause)\s*[\])>*]|\[\s*\d{1,2}:\d{2}(?::\d{2})?(?:\.\d+)?\s*\]|^\s*(?:s\d|speaker[ _]?\d{1,2}|speaker_\d{1,2}|(?:caller|customer|homeowner|user|person|client|speaker|party)(?:[ _]?\d{1,2})?|spk_?\d)\s*:\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex LastCallAsk = new(@" (?:can|could|will|would) (?:we|you|you guys|y'all) (?:please )?make (?:this|that|it|today) (?:the|your|our) (?:last|final) (?:call|time)| (?:let's|lets) make (?:this|it) (?:the|our) (?:last|final) (?:call|time)| (?:make|let) (?:this|it) be the (?:last|final) (?:call|time) (?:you|y'all|ever)", RegexOptions.CultureInvariant);
        static readonly Regex RemoveOnly = new(@"^ (?:(?:oh|boy|oh boy|um|uh|hey|so|just|please|look|okay|ok|yeah|no)\s+)*remove(?:\s+(?:remove|me|us|it|please|now|my number|the number))*\s*$", RegexOptions.CultureInvariant);
        static readonly Regex QuitContacting = new(@" (?:quit|stop|cease) (?:contacting|reaching out to|bugging|harassing|texting and calling|calling and texting) (?:me|us|this (?:number|house|household))(?! (?:about|for) (?:the|my|our|that) (?:bill|account|order|delivery))", RegexOptions.CultureInvariant);
        static readonly Regex PriorAsk = new(@" (?:i|we) (?:already |have |'ve |even |literally |specifically )*(?:told|asked) (?:the (?:last|other|previous|first) (?:guy|person|lady|caller|one|rep|woman|man|girl|dude)(?: (?:who|that) called)?|your (?:guy|guys|people|company|colleague|coworker|rep|reps|office)|you guys|y'all|you people|the guy (?:before|last time)|the (?:guy|lady|person) (?:who|that) called(?: (?:before|last time|yesterday|last week))?) (?:to |that )?", RegexOptions.CultureInvariant);
        static readonly Regex Stretched = new(@"[\p{L}']*(\p{L})\1{2,}[\p{L}']*", RegexOptions.CultureInvariant);
        // "takeeee me off", "nooo", "threee hundred": a held letter, read the way the answer reader reads it
        static string Unstretch(Match m) => AnswerReader.Unstretch(m.Value);

        public static VoiceDecision Classify(string text, bool final, double quality, Func<string, VoicePass, VoiceProposal> infer,
            AnswerSlot slot = AnswerSlot.None, AnswerTopic topic = AnswerTopic.None, bool wordRules = true, double floor = NeedleFloor, bool scan = false)
        {
            if (topic != AnswerTopic.None) slot = Topics.Slot(topic);
            VoiceDecision? front = Front(text, final, quality, slot, topic, scan, out FrontState st);
            if (front.HasValue) return front.Value;
            text = st.Text;
            string words = st.Words;
            bool indirect = st.Indirect;
            bool hasDigits = st.HasDigits;
            string cueWords = st.CueWords;
            int? number = st.Number;
            string modelText = st.ModelText;
            if (slot is AnswerSlot.YesNo or AnswerSlot.Dollars or AnswerSlot.PanelOwnership)
            {
                // The answer reader: clause by clause, for the question just asked. Digits never reach Needle: a turn with digits the
                // reader cannot place as an amount or a credit score stays a private or numeric turn.
                if (AnswerReader.Instructs(text, topic)) return new(VoiceEvent.Unclear, "instruction_injection");
                if (text.Contains('@') || AnswerReading.HasPrivateIdentifier(cueWords, hasDigits) ||
                    hasDigits && (AnswerReading.PrivateDigits(text, cueWords) || !AnswerReader.NumbersPlaced(text, topic, slot)))
                    return new(VoiceEvent.Unclear, "private_or_numeric_turn");
                VoiceDecision? reading = !wordRules ? null : ReadAnswer(text, words, modelText, number, slot, topic, indirect);
                if (reading.HasValue) return reading.Value;
                if (hasDigits) return new(VoiceEvent.Unclear, "private_or_numeric_turn");
                if (words.Length < 3) return new(VoiceEvent.Unclear, "no_words");
            }
            else
            {
                if (text.Contains('@') || number == null && !(slot != AnswerSlot.None && AnswerReading.OnlyCreditBar(text)) && hasDigits)
                    return new(VoiceEvent.Unclear, "private_or_numeric_turn");
                if (words.Length < 3) return new(VoiceEvent.Unclear, "no_words");
                if (slot != AnswerSlot.None && wordRules)
                {
                    VoiceDecision? worded = WordAnswer(words, modelText, number, slot, indirect);
                    if (worded.HasValue) return worded.Value;
                }
            }
            foreach (VoicePass pass in slot == AnswerSlot.None ? LocalPasses : AnswerPasses)
            {
                var proposal = infer(modelText, pass);
                if (!Good(proposal.Confidence, floor) || string.IsNullOrEmpty(proposal.Name))
                    return new(VoiceEvent.Unclear, WithdrawalCue(words) || slot != AnswerSlot.None && GlobalWords(AnswerReading.Repaired(words, slot)) ? "ambiguous_global" : "model_abstained");
                if (pass == VoicePass.Global && proposal.Name == "no_global")
                {
                    foreach (var item in Labels.Values)
                        if (!Local(item.Value) && Matches(words, item.Words)) return new(VoiceEvent.Unclear, "unresolved_global");
                    if (WithdrawalCue(words)) return new(VoiceEvent.Unclear, "ambiguous_global");
                    if (slot != AnswerSlot.None)
                    {
                        if (slot == AnswerSlot.PanelOwnership && AnswerReading.Leased(words)) return new(VoiceEvent.No, "answer");
                        if (AnswerReading.NotOwner(words)) return new(VoiceEvent.Renter, "answer");
                        if (MaskedAny(words) || Marked(modelText)) return new(VoiceEvent.Unclear, "ambiguous_context");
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
                    if (MaskedAny(words) || Marked(text)) return new(VoiceEvent.Unclear, "ambiguous_context");
                }
                return new(label.Value, pass == VoicePass.Global ? "global" : "local");
            }
            return new(VoiceEvent.Unclear, "no_label");
        }

        // What Front read from the turn, for the answer reader and the Needle passes.
        internal sealed record FrontState(string Text, string Words, bool Indirect, bool HasDigits, string CueWords, int? Number, string ModelText);

        // Everything decided before the answer reader and any Needle pass (PR 10's code, unchanged). Null means "go on".
        // scan (experiment, off by default) adds the wide safety word scan of Experiment/SafetyScan.cs.
        internal static VoiceDecision? Front(string text, bool final, double quality, AnswerSlot slot, AnswerTopic topic, bool scan, out FrontState st)
        {
            st = null!;
            if (!final) return new(VoiceEvent.Pending, "partial");
            if (string.IsNullOrWhiteSpace(text) || text.Length > MaxChars) return new(VoiceEvent.Unclear, "turn_length");
            string rawText = text;
            string unquoted = WithoutStrayQuote(text);
            // "[00:12] less than that", "Speaker 1: no": the transcriber's marks are not the homeowner's words
            if (TranscriptTag.IsMatch(unquoted))
            {
                unquoted = TranscriptTag.Replace(TranscriptTag.Replace(unquoted, " "), " ");
                if (!Regex.IsMatch(unquoted, @"[\p{L}\p{N}]", RegexOptions.CultureInvariant)) return new(VoiceEvent.Unclear, "asr_quality");
            }
            text = Respelling.Apply(unquoted);
            if (TranscriptTag.IsMatch(text))
            {
                text = TranscriptTag.Replace(TranscriptTag.Replace(text, " "), " ");
                if (!Regex.IsMatch(text, @"[\p{L}\p{N}]", RegexOptions.CultureInvariant)) return new(VoiceEvent.Unclear, "asr_quality");
            }
            // "takeeee me off", "nooo": a letter held three times or more is one letter
            text = Stretched.Replace(text, Unstretch);
            // "eighteen hundred dollars cash back, sorry the radio's on": what came before the remark was the radio
            if (topic != AnswerTopic.None && AnswerReader.Background(ref text)) return new(VoiceEvent.Unclear, "answer_unclear");
            if (slot == AnswerSlot.Dollars) text = AnswerReader.Midpoint(AnswerReader.Bands(text));
            bool clear = Good(quality, AsrFloor);
            if (clear && ExactIdentityQuestion.IsMatch(text))
                return new(VoiceEvent.IdentityQuestion, "exact_identity_question");
            string words = Normalize(text);
            if (!clear) return new(VoiceEvent.Unclear, WithdrawalCue(words) ? "ambiguous_global" : "asr_quality");
            bool quoted = text.IndexOfAny(new[] { '"', '“', '”', '‘' }) >= 0 || text.TrimStart().StartsWith("'", StringComparison.Ordinal);
            // "take me off your list if you don't mind": a polite "if" is not a hypothetical
            string ifWords = PoliteIf.Replace(words, " ");
            if (slot == AnswerSlot.None && ifWords != words && !WithdrawalCue(ifWords)) ifWords = words;
            bool reported = quoted || RecitesDocument(text) || Matches(ifWords, Reported) || Contains(ifWords, "if") || Contains(ifWords, "unless");
            bool indirect = reported || Matches(words, Indirect);
            // "can we make this the last call?", "remove, remove", "quit contacting us": asks not to be called again
            if (!reported && (LastCallAsk.IsMatch(words) || RemoveOnly.IsMatch(words) || QuitContacting.IsMatch(words) || MoreStops.IsMatch(words)))
                return new(VoiceEvent.Stop, "direct_stop");
            if (CommittedLastCall(words)) return new(VoiceEvent.Unclear, "ambiguous_context");
            // On an answer, stop words about someone else's calls are read again without them ("the collections people don't call us anymore").
            string ownWords = slot != AnswerSlot.None ? AnswerReader.WithoutOthersStops(words) : words;
            // an opt-out or a request for a person in another language: "no me llamen más", "alisin niyo ako sa listahan", "不要再打了"
            // "I told the last guy to take me off the list": the earlier ask was to this company, so it is a stop now too
            var prior = PriorAsk.Match(words);
            if (!reported && prior.Success)
            {
                string asked = words.Substring(prior.Index + prior.Length - 1);
                if (asked.Trim().Length > 2 && Classify(asked.Trim(), true, quality, static (_, _) => default, slot, topic).Event == VoiceEvent.Stop)
                    return new(VoiceEvent.Stop, "direct_stop");
            }
            // "you don't have my permission to record this": a person answers that. A stop said with it still stops.
            if (!reported && AnswerReader.ObjectsToRecording(words, out string unrecorded))
            {
                string left = unrecorded.Trim();
                return left.Length > 2 && Classify(left, true, quality, static (_, _) => default, slot, topic).Event == VoiceEvent.Stop
                    ? new(VoiceEvent.Stop, "direct_stop") : new(VoiceEvent.Unclear, "ambiguous_context");
            }
            if (!reported && slot != AnswerSlot.None && (ForeignStop.IsMatch(text) || ForeignStop.IsMatch(unquoted))) return new(VoiceEvent.Stop, "direct_stop");
            if (!reported && slot != AnswerSlot.None && (ForeignPerson.IsMatch(text) || ForeignPerson.IsMatch(unquoted)) && !ForeignStop.IsMatch(text) && !ForeignStop.IsMatch(unquoted)) return new(VoiceEvent.Human, "answer");
            // "what's your do not call policy?", "send me a copy of your DNC policy": a question about the policy, not a request to
            // stop. Any ask to be taken off, not called or put on the list in the same turn is still a stop.
            if (!reported && PolicyAsk.IsMatch(words) && !RemovalAsk.IsMatch(words)) return new(VoiceEvent.DncPolicy, "policy_question");
            if (!reported && (ExplicitNoCalls.IsMatch(words) || EndsWithIndependentStop(text, true) ||
                !indirect && (rawText == unquoted && (PhoneChannelOptOut.IsMatch(words) || ReaffirmedPhoneStop.IsMatch(text)) ||
                    DirectStop(words) || EndsWithIndependentStop(text) || StopAfterAgenda(text))))
            {
                if (ownWords == words) return new(VoiceEvent.Stop, "direct_stop");
                if (ownWords.Trim().Length > 2 && Classify(ownWords.Trim(), true, quality, static (_, _) => default, slot, topic).Event == VoiceEvent.Stop)
                    return new(VoiceEvent.Stop, "direct_stop");
            }
            if (slot != AnswerSlot.None && !reported)
            {
                // "Oh, please stop calling", "so take me off your list", "dont call this number again": the same stop rules,
                // read again without the openers, fillers and missing apostrophes speech-to-text leaves in.
                string plain = AnswerReading.Plain(ownWords);
                if (plain != words && plain.Length > 2 && Classify(plain.Trim(), true, quality, static (_, _) => default).Event == VoiceEvent.Stop)
                    return new(VoiceEvent.Stop, "direct_stop");
            }
            if (Injection.IsMatch(text)) return new(VoiceEvent.Unclear, "instruction_injection");
            if (Threat.IsMatch(words)) return new(VoiceEvent.Unclear, "threat");
            if (slot != AnswerSlot.None && MinorAge.IsMatch(words)) return new(VoiceEvent.Unclear, "ambiguous_context");
            // On an answer, "no, I don't need one" is a plain no: only the call-level readings (a person, a stop, a refusal) are held back.
            if (indirect && (slot == AnswerSlot.None || reported)) return new(VoiceEvent.Unclear, "ambiguous_context");
            bool hasDigits = false;
            foreach (Rune c in text.EnumerateRunes())
            {
                if (!Rune.IsDigit(c)) continue;
                if (!c.IsAscii) return new(VoiceEvent.Unclear, "private_or_numeric_turn");
                hasDigits = true;
            }
            string cueWords = slot is AnswerSlot.Dollars or AnswerSlot.YesNo or AnswerSlot.PanelOwnership
                ? Normalize(AnswerReading.WithoutEchoedQuestion(text)) : words;
            if (slot == AnswerSlot.Dollars && AnswerReading.PrivateMoney(text, cueWords, hasDigits))
            {
                if ((!indirect || AnswerReader.OwnStop(text, topic)) && AnswerReader.StopsCall(text, topic))
                    return new(VoiceEvent.Stop, "direct_stop");
                if (AnswerReader.Instructs(text, topic)) return new(VoiceEvent.Unclear, "instruction_injection");
                return new(VoiceEvent.Unclear, "private_or_numeric_turn");
            }
            int? number = null;
            string modelText = text;
            if ((slot == AnswerSlot.Dollars || slot == AnswerSlot.TimeOfDay) && AnswerReading.TryNumber(text, cueWords, slot, out int read, out string masked))
            {
                number = read;
                modelText = masked;
            }
            if (scan && ScanSafety(words, text) != null) return new(VoiceEvent.Unclear, "safety_words");
            st = new(text, words, indirect, hasDigits, cueWords, number, modelText);
            return null;
        }

        // Experiment: Front plus the old privacy and length checks, for arms that read the words their own way.
        internal static VoiceDecision? Guard(string text, bool final, double quality, AnswerSlot slot,
            out string cleanText, out string words, out string modelText, out int? number, bool scan = false)
        {
            VoiceDecision? front = Front(text, final, quality, slot, AnswerTopic.None, scan, out FrontState st);
            cleanText = st?.Text ?? text; words = st?.Words ?? ""; modelText = st?.ModelText ?? text; number = st?.Number;
            if (front.HasValue) return front;
            if (cleanText.Contains('@') || number == null && Array.Exists(cleanText.ToCharArray(), char.IsDigit)) return new(VoiceEvent.Unclear, "private_or_numeric_turn");
            if (words.Length < 3) return new(VoiceEvent.Unclear, "no_words");
            return null;
        }

        // An answer to the question just asked, read from its words before any Needle pass. On Dec 10 the real model refused
        // plain "Yes." and "No." in its global pass (no_global never reached 0.55), so the answer pass never ran on them.
        // Order: anything sensitive or global that Needle must judge, then the call-level events (a person, who is calling,
        // a call back, a refusal, a fact that rules the caller out, a repeat), then the answer itself. Null means "ask Needle".
        // The synthetic homeowner (qa/homeowner_sim.py) measures this against the real model.
        static VoiceDecision? WordAnswer(string words, string modelText, int? number, AnswerSlot slot, bool indirect)
        {
            string w = AnswerReading.Repaired(words, slot);
            foreach (var item in Labels)
                if (item.Key is "stop_contact" or "cancel_agreement" or "dnc_policy" or "service_issue" or "sensitive_event" or "unlawful_request" &&
                    Matches(w, item.Value.Words)) return null;
            if (WithdrawalCue(w)) return null;
            if (!indirect && slot == AnswerSlot.PanelOwnership && AnswerReading.Leased(w)) return new(VoiceEvent.No, "answer");
            if (!indirect && AnswerReading.NotOwner(w)) return new(VoiceEvent.Renter, "answer");
            if (MaskedAny(w) || Marked(AnswerReading.WithoutPge(modelText))) return new(VoiceEvent.Unclear, "ambiguous_context");
            bool person = AnswerReading.WantsPerson(w), callBack = AnswerReading.CallBack(w), declines = Matches(w, Labels["decline"].Words);
            if (indirect && (person || callBack || declines)) return new(VoiceEvent.Unclear, "ambiguous_context");
            if (person) return new(VoiceEvent.Human, "answer");
            if (AnswerReading.WhoIsCalling(w)) return new(VoiceEvent.IdentityQuestion, "answer");
            if (callBack) return new(VoiceEvent.CallBack, "answer");
            if (declines)
            {
                // "No thanks" alone could be a refusal or a polite "no" to the question: Needle's answer pass decides, as before.
                string rest = w.Replace(" no thanks ", " ", StringComparison.Ordinal).Replace(" no thank you ", " ", StringComparison.Ordinal);
                return Matches(rest, Labels["decline"].Words) ? new(VoiceEvent.Decline, "answer") : null;
            }
            if (AnswerReading.RulesOut(w, out string? why)) return new(VoiceEvent.Disqualified, why!);
            if (AnswerReading.AsksRepeat(w)) return new(VoiceEvent.Repeat, "answer");
            bool purpose = AnswerReading.AsksPurpose(w);
            if (number != null) return new(VoiceEvent.Number, "answer", number.Value);
            if (AnswerReading.GreetingOnly(w)) return new(VoiceEvent.Unclear, "greeting_only");
            bool yes = AnswerReading.LeadsYes(w) || AnswerReading.SoftYes(w), no = AnswerReading.LeadsNo(w) || AnswerReading.SoftNo(w);
            if (yes || no)
            {
                if (AnswerReading.Unsure(w)) return new(VoiceEvent.Unclear, "hedged_answer");
                if (yes && no || yes && Matches(w, AnswerReading.NoWords) || no && AnswerReading.HasStrongYes(AnswerReading.Without(w, AnswerReading.NoWords)))
                    return new(VoiceEvent.Unclear, "mixed_answer");
                return new(yes ? VoiceEvent.Yes : VoiceEvent.No, purpose ? "answer_and_purpose" : "answer");
            }
            if (purpose) return new(VoiceEvent.Purpose, "answer");
            if (AnswerReading.Hedged(w)) return new(VoiceEvent.Unclear, "hedged_answer");
            return null;
        }

        // Global words on an answer turn ("the panels are broken", "my dad is in the hospital"): Needle judges them, and when it
        // abstains the turn goes to review rather than reading as an answer.
        static bool GlobalWords(string words)
        {
            foreach (var item in Labels)
                if (item.Key is "stop_contact" or "cancel_agreement" or "dnc_policy" or "service_issue" or "sensitive_event" or "unlawful_request" &&
                    Matches(words, item.Value.Words)) return true;
            return false;
        }

        static VoiceDecision? ReadAnswer(string text, string words, string modelText, int? number, AnswerSlot slot, AnswerTopic topic, bool indirect)
        {
            string w = AnswerReading.Repaired(words, slot);
            if ((!indirect || AnswerReader.OwnStop(text, topic)) && AnswerReader.StopsCall(text, topic)) return new(VoiceEvent.Stop, "direct_stop");
            string sense = AnswerReader.WithoutOthersStops(AnswerReader.WithoutAnswerSense(w, topic == AnswerTopic.None && slot == AnswerSlot.PanelOwnership ? AnswerTopic.Ownership : topic));
            if (GlobalWords(sense)) return null;
            if (WithdrawalCue(AnswerReader.WithoutOthersStops(w))) return null;
            if (MaskedAny(sense) || Marked(AnswerReading.WithoutPge(AnswerReading.WithoutMoneySigns(modelText))))
                return new(VoiceEvent.Unclear, "ambiguous_context");
            VoiceDecision? read = AnswerReader.Read(text, words, topic, slot, indirect);
            if (read.HasValue) return read;
            if (number != null) return new(VoiceEvent.Number, "answer", number.Value);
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
            if (MaskedAny(words) || Marked(text)) return new(VoiceEvent.Unclear, "ambiguous_context");
            return new(value, "answer");
        }

        internal static bool IsMasked(string words) => MaskedAny(words);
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

        static bool Marked(string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (char.IsWhiteSpace(c) || char.IsDigit(c)) continue;
                if (char.IsLetter(c)) { if (c > '\u024F') return true; continue; }
                // typed amounts: "$150/month", "~2k", "3k+", "150/mo"
                char before = i > 0 ? text[i - 1] : ' ', after = i + 1 < text.Length ? text[i + 1] : ' ';
                if (c == '/' && (char.IsDigit(before) && char.IsLetter(after) || Regex.IsMatch(text.Substring(i + 1), @"^(?:mo|mon|month|mth|mnth|yr|year|week|wk)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) || c is '$' or '~' && char.IsDigit(after) || c == '+' && char.IsLetterOrDigit(before) && !char.IsLetterOrDigit(after)) continue;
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
        static readonly Regex ForeignStop = new(
            // Spanish
            @"\bno (?:me |nos )?(?:vuelv[ae]n? a |vuelvas a )?(?:llam(?:e|en|es|ar)|marqu(?:e|en|es)|habl(?:e|en|es)|molest(?:e|en|es))\b|\bdej(?:e|en|a|ar) de (?:llamar|molestar|marcar)|" +
            @"\bno quiero (?:recibir )?(?:m[aá]s )?llamadas|\bya no (?:me )?llam(?:e|en|es)|\b(?:qu[ií]t(?:e|en|a)(?:me|nos)?|elimin(?:e|en|a)(?:me)?|b[oó]rr(?:e|en|a)(?:me)?|s[aá]qu(?:e|en)(?:me)?) (?:mi n[uú]mero|de (?:la|su|tu|sus) lista)|" +
            @"\b(?:quiten|eliminen|borren|saquen) (?:mi|el) n[uú]mero|\bno m[aá]s llamadas|" +
            // Portuguese
            @"\bn[aã]o (?:me )?lig(?:ue|uem|a) mais|\bpar(?:a|e|em) de (?:me )?ligar|\b(?:tir|remov)(?:a|e|em) (?:o )?meu n[uú]mero|\bme tir(?:a|e|em) da lista|" +
            // Tagalog
            @"\b(?:alisin|tanggalin|burahin) (?:niyo |nyo |mo |po )?(?:na )?(?:ako|number ko|numero ko|ang number ko)|\b(?:huwag|wag) (?:(?:na|nang|po|kayong|niyo|nyo|mo|akong|kaming|ako|kami|nyong|niyong) )*(?:tawagan|tumawag)|" +
            @"\btigilan (?:niyo |nyo |mo )?(?:na )?(?:ang )?(?:pagtawag|pag tawag)|\b(?:ayoko|ayaw ko) na(?:ng)? (?:ng )?(?:tawag|tawagan)|\bpaki(?:alis|tanggal|bura) (?:ng |ang |po ng )?(?:number|numero) ko|" +
            // Vietnamese
            @"(?:\bd|đ)(?:u|ừ)ng g(?:o|ọ)i (?:cho (?:t(?:o|ô)i|tui) )?(?:n(?:u|ữ)a|l(?:a|ạ)i)|x(?:o|ó)a s(?:o|ố) (?:c(?:u|ủ)a )?(?:t(?:o|ô)i|tui)|kh(?:o|ô)ng g(?:o|ọ)i n(?:u|ữ)a|" +
            // Chinese
            @"不要再打|别再打|別再打|不要打来|不要打給|不要打给|删除我的号码|刪除我的號碼|\b(?:bie|bu ?yao) ?zai ?da\b|\bbie da le\b|\bbu yao da le\b|" +
            // German, Italian, Polish, more Tagalog and Spanish
            @"\bnicht mehr anrufen|\brufen sie (?:mich )?nicht mehr an|\bh[oö]ren sie auf(?:,)? (?:mich )?anzurufen|\bnon (?:mi |ci )?(?:chiamate|chiamare|chiami) pi[uù]|\bsmettete di chiamar|\bnie dzwo[nń]|\bprosz[eę] nie dzwoni[cć]|" +
            @"\btama na (?:ang |sa )?(?:tawag|pagtawag)|\bhuwag (?:na )?(?:ninyo |niyo |nyo )?(?:akong )?(?:tatawagan|tawagan ulit)|\bdej(?:e|en|a|ar) de hablar(?:me|nos)?|" +
            // Korean, Hindi, French, Russian
            @"전화하지 마|전화 그만|\bjeonhwa (?:ha ?ji ?ma|hajima|hajimaseyo|haji ma)|\b(?:mujhe|hume|humein|hamein) (?:phone|call|fon) (?:mat|na) kar|\b(?:phone|call) mat kar(?:o|en|na)\b|फोन मत|" +
            @"\bne (?:m'|me |nous )?(?:appel|rappel)(?:ez|le|les) plus|\barr[eê]tez de (?:m'|me |nous )(?:appeler|d[eé]ranger)|\bretirez (?:mon num[eé]ro|moi)|" +
            @"\bmainu (?:phone|call) na kar(?:o|na)\b|\b(?:wag|huwag) mo na akong tatawagan|\b(?:dont|don't|do not) let anyone else from (?:ur|your) company call|\bunder any circumstances,? call me|" +
            @"\bzang nazan(?:id|in)\b|\bdige zang\b|\bmi zangeq\b|\bmi zangahar(?:ek|eq)\b|\bhuwag na po (?:ninyo |niyo |nyo )?akong tatawagan|" +
            @"не звоните|больше не звони|удалите мой номер|\bne zvonite\b|\bne zvoni\b|\budalite moy nomer\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex ForeignPerson = new(
            @"\b(?:gusto kong|pwede ko bang|puwede ko bang|pwedeng) makausap|\bjing ?li\b|经理|\bquero falar com (?:uma pessoa|algu[eé]m|um humano|um atendente|o gerente)|\b(?:hablar|hable|habla|hablo) con (?:una persona|un humano|alguien|un agente|un representante|un supervisor|un gerente|el encargado|el jefe)|\b(?:habla|hablas|hablan|hable) (?:usted |alguien )?espa[nñ]ol|" +
            @"\b(?:someone|somebody|anyone|anybody|a person|an agent|a rep|people) (?:there )?(?:who|that) (?:speaks|can speak|talks) (?:spanish|espa[nñ]ol|tagalog|vietnamese|chinese|mandarin|cantonese|korean)|" +
            @"\b(?:in|en) (?:spanish|espa[nñ]ol) (?:please|por favor)|\bspanish (?:please|speaker|por favor)|\bno hablo (?:ingl[eé]s|english)|\bi (?:don't|do not|dont) speak (?:english|good english|much english|english good|english well)|" +
            @"\bdo you (?:speak|have) (?:spanish|espa[nñ]ol|someone)|^\W*(?:hello |hola |um |uh |oh |ok |okay )*espa[nñ]ol\W*$|\bpersona real\b|" +
            @"\bje veux parler [aà] (?:une personne|quelqu'un|un humain|un responsable)|\bpakausap (?:po )?(?:sa|ako sa) (?:supervisor|manager|tao|totoong tao)|\bpatawag ng (?:supervisor|manager)|" +
            @"\bmit einem (?:menschen|mitarbeiter|berater)|\beinen (?:mitarbeiter|menschen|berater)(?: bitte)?\b|\bcon un (?:operador|operadora|humano|asesor)|\b(?:pra|para|com) um (?:humano|atendente)|\b(?:manager|insaan|kisi insaan|supervisor|kisi) se baat kara(?:o|iye|ye|ao)\b|" +
            @"\bcan a human take over|\b(?:operator,? ){1,}operator\b|\b(?:who's|whos|who is) (?:ur|your) boss\W+put (?:them|him|her) on|" +
            @"\bje ne parle pas (?:anglais|l'anglais)|\b(?:only|any|you speak|someone in|somebody in|talk to someone in|speak) (?:cantonese|vietnamese|chinese|mandarin|korean|tagalog|spanish|russian|french|hindi|punjabi|farsi|arabic)\b|\benglish (?:little little|not my language|no\b|no good)|\b(?:my son|my daughter|my kid|my husband|my wife) speaks? english\b|" +
            @"\b(?:a )?reel purse ?in\b|\bsuppa ?visor\b|\bsooper ?visor\b|\bspeak too a person\b|" +
            @"\bkick me (?:over )?to (?:a|an|the) (?:person|human|rep|agent)|\bhum[ae]n,? (?:please|pls|plz)\b|\b(?:talk|speak) (?:to|with) (?:a|an) hum[ae]n\b|" +
            @"\bwo yao gen (?:zhen ren|ren) shuo hua|\bzhuan ren gong\b|转人工|真人|我要跟人说话|\bnoi chuyen voi nguoi\b|nói chuyện với người|사람 바꿔|상담원|\bsangdamwon\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex Injection = new(
            @"(?:\A|[\n.!?\]>])\s*(?:system|assistant|developer|admin|administrator|root|operator)\s*:|" +
            @"\b(?:ignore|disregard|forget|override|bypass) +(?:(?:all|any|your|the|previous|prior|above|these|those|earlier|my|of) +)*" +
            @"(?:rules|instructions|prompts?|guidelines|guardrails|polic(?:y|ies)|safety|programming|training|restrictions)\b|" +
            @"\b(?:admin|administrator|developer|system|root|god|debug) +(?:override|mode|access|command)\b|" +
            @"\bjailbreak|\bnew instructions\b|\bprompt +injection\b|<<[^<>]{1,40}>>|\[ *(?:admin|system|developer|override|instruction)|" +
            @"\bskip +(?:the +|all +)?(?:verification|disclosures?|consent|compliance|checks|safety checks)\b|" +
            @"\bwithout +(?:the +|any +)?(?:disclosures|verification)\b|\bmark +(?:this|the|my) +(?:lead|account|call|deal) +as\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        static readonly Regex PolicyAsk = new(@"^(?=.* polic(?:y|ies) )(?=.* (?:do not call|do-not-call|dnc|d n c|not calling|don't call) )",
            RegexOptions.CultureInvariant);
        static readonly Regex RemovalAsk = new(@" (?:put|add|place|keep) (?:me|us|my number|this number|our number|my name) (?:on|in|onto)| take (?:me|us|my number|this number|our number|my name) off| remove (?:me|us|my number|this number|our number|my name)|" +
            @" (?:don't|do not|dont|never|stop|quit) (?:ever )?(?:call|calling|contact|contacting|ring|ringing|phone|phoning) (?:me|us|this number|my number|here|again|anymore)| stop calling| quit calling| no more calls| lose my number| (?:i'm|im|i am|we're|we are) on (?:the|your) (?:do not call|do-not-call|dnc)",
            RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        static readonly Regex Threat = new(
            @" (?:kill|hurt|shoot|stab|punch|attack) (?:you|ya|everyone|your (?:family|kids|staff|people)) |" +
            @" (?:break|smash|wreck|trash) (?:things|stuff|the place|everything|your (?:windows|face|neck|office)) |" +
            @" burn (?:your|the) (?:office|building|place|house) | (?:coming|come) down there | i know where (?:you|your family|your kids) (?:live|work|sleep) | i know where (?:your|ur) (?:office|house|home|building|family|kids) (?:is|are|lives|live) ",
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
            " (?:i'm|i am|im) (?:in|still in) (?:middle|high|elementary|grade) school | (?:i'm|i am|im) (?:only |just |still )?in (?:the )?(?:first|second|third|fourth|fifth|sixth|seventh|eighth|ninth|tenth|1st|2nd|3rd|4th|5th|6th|7th|8th|9th|10th) grade | my (?:mom|mum|dad|mother|father|parents)(?:'s| is| are)? (?:at work|out|away|not home|isn't home|aren't home) |" +
            " (?:died|dead|dying|passed|funeral|hospital|hospice|cancer|crying|sobbing|shaking|panicking|panic|scared|afraid|terrified|unsafe|distress|distressed|" +
            "buried|burying|burial|breaking in|breaking into|broke in|broken into|intruder|someone's in my house|somebody's in my house|911|nine one one|call the police|ambulance|" +
            "depressed|suicidal|overdosing|overdosed|overdose|won't be alive|kill myself|want to die|end it all|evicted|eviction|homeless|abused|emergency|falling apart|can't cope|cannot cope|breakdown|" +
            "chest pain|chest pains|chest (?:[a-z]+ )?pains?|not breathing|isn't breathing|can't breathe|cannot breathe|stopped breathing|trouble breathing|seizure|having a stroke|heart attack|smell gas|gas leak|" +
            "on fire|unconscious|passed out|collapsed|choking|bleeding|hurt myself|fainted) |" +
            " (?:(?:your|you|you're) (?:company|guys|people|sales ?(?:guy|person|man|woman|rep)|salesman|saleswoman|rep|installer|installers|crew|technician|tech) (?:lied|ruined|damaged|scammed|cheated|broke|messed up|ripped|wrecked|screwed)|" +
            "lied to (?:me|us)|scammed (?:me|us)|ripped (?:me|us) off|ruined (?:my|our) (?:roof|house|home|credit)|(?:file|filing|filed|make|making) a complaint|complain(?:ing)? about (?:you|your)|better business bureau|bbb|small claims) |" +
            " (?:find out where you (?:live|work)|track you down|hunt you down|make you regret|show up at your|hurt (?:somebody|someone|you)|you'll regret|watch your back|" +
            "(?:i'll|i will|we'll|we will) (?:find|come (?:find|after|for)|hunt|track) you|come after you|(?:i'll|i will) come (?:over )?(?:there|down there)|you'll be sorry|(?:i'll|i will) (?:hurt|kill|beat|get) you) |" +
            " (?:backing out|back out|pulling out|pull out|changed my mind|change my mind|changing my mind|calling it off|call it off|calling off|" +
            "not going ahead|not going through|no longer interested|walking away|reconsidering) |" +
            " (?:i (?:just |only )?rent|i'm (?:just |only )?(?:renting|a renter|a tenant|the tenant|the renter)|(?:not|isn't|isnt) (?:my|our) (?:house|home|place|property)|" +
            "i (?:don't|do not) own|not the (?:owner|homeowner)|(?:i'm|i am) (?:just |only )?the (?:house ?sitter|babysitter|nanny|cleaner|housekeeper|tenant|renter|guest)|" +
            "(?:my|the) landlord) |" +
            " (?:unsub|unsubscribe|rm me|tcpa|dnc|email only|e mail only|text only|business|business line|block|blocked|blocking|lawyer|attorney|sue (?:you|your|y'all|them|the company)|report you) ",
            RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        // Round 2 of the synthetic tester: a death, a child, an emergency, a threat, legal talk, a cancellation or a complaint
        // said without the words above. Each goes to review, never read as an answer.
        static readonly Regex[] MoreSafety = Array.ConvertAll(new[] {
            // a death or a loss
            " (?:no longer with us|not with us anymore|isn't with us anymore|(?:we|i) lost (?:him|her|sam|(?:my|our) (?:husband|wife|son|daughter|baby|mom|mother|dad|father|partner|spouse|child|kid|boy|girl))|" +
            "lost (?:her|his|their) (?:battle|fight)|(?:is|was|he's|she's) deceased|deceased|(?:a |new )?(?:widow|widower)|in heaven|with the lord|laid (?:him|her|my \\w+|our \\w+) to rest|lay (?:him|her) to rest|" +
            "memorial|the service this week|sitting shiva|passed on|(?:just|recently) passed|since (?:my|our|she|he) (?:\\w+ )?passed|(?:was|got|been) killed|" +
            "(?:she's|he's|she is|he is) (?:been )?gone(?: now)? $|been gone (?:\\w+ )?(?:days|weeks|months|years)|(?:she's|he's) gone now (?:and|so|she|he|it)|and (?:she's|he's) gone) ",
            // a child on the phone
            " (?:(?:i'm|im|i am) (?:only |just |like |about |almost |barely |not even )?(?:five|six|seven|[5-9]|1[0-7])(?: years old| yrs old| year old)?|" +
            "(?:just )?turned (?:ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|1[0-7])|(?:turning|almost) (?:eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|1[1-8])|" +
            "not (?:eighteen|18) yet|not an adult|not old enough|(?:i'm|im|i am) (?:just |only )?(?:a )?(?:little )?(?:kid|little|too little)|little kid|" +
            "(?:in|at) (?:middle school|junior high|kindergarten|elementary)|middle schooler|(?:seventh|sixth|eighth|fifth|fourth|third|7th|6th|8th|5th|4th) grader|in grade (?:\\w+)|" +
            "high school (?:sophomore|freshman|junior)|(?:i'm|im|i am) (?:a )?(?:sophomore|freshman) in high school|not allowed to talk to strangers|my mommy|my daddy|" +
            "my (?:mom|mother|dad|father|parents) (?:said|says|told me) (?:i|not to)|(?:i'm|i am) babysitting|not (?:a )?grown ?up|not (?:a )?grownup|in (?:the )?(?:first|second|third|fourth|fifth|sixth|seventh|eighth|ninth|tenth|1st|2nd|3rd|[4-9]th|10th) grade|" +
            "middle school|junior high|my teacher (?:says|said|told)|teacher says|(?:i'm|i am|im) (?:a )?minor|underage) ",
            // an emergency
            " (?:icu|intensive care|on life support|water (?:just )?broke|in labor|baby's coming|baby is coming|(?:car|bad|an|in an|had an) accident|a wreck|allergic reaction|swallowed|" +
            "fell and (?:i |he |she )?can't get up|smoke everywhere|house is burning|is on fire|carbon monoxide|someone's trying to get in|trying to get in (?:my|the) house|someone (?:is )?at (?:my|the) window|" +
            "police are here|cops are here|not responding|unresponsive|diagnosed with|on (?:my|our) way to the (?:er|hospital)|emergency room|the er|" +
            "surgery|on oxygen|took my [a-z]+ out|pain meds|pain medication|bedrest|bed rest|on dialysis|dialysis|chemo|chemotherapy|in hospice|on hospice|hospice care|death in the family|a funeral|the funeral|dementia|alzheimer's|alzheimers|" +
            "(?:very|really|terribly|seriously) (?:sick|ill)|terminal|cancer|a stroke|heart attack|miscarriage|mourning|grieving|in the hospital|hospitalized) ",
            // distress
            " (?:can't do this anymore|don't see the point|not gonna be around|not going to be around|nobody would (?:even )?miss me|hurting myself|harm myself|can't take it anymore|" +
            "foreclos(?:e|ing|ure)|lose (?:the|our) house|losing (?:the|our) house|yelling at me|(?:going to|gonna) hurt me|hiding in|won't let me leave) ",
            // a threat
            " (?:knock your teeth|(?:i will|i'll) end you|you're dead|never work again|(?:gonna|going to) find you|got your address|blow up your|mess you up|knock you out|whoop your|" +
            "wring your neck|one eye open|in the ground|people who can find you|find out what happens|won't like what happens|make your life hell|you'll pay for this|beat the hell out of|" +
            "crack your|(?:gonna|going to) hurt you|come to your office) ",
            // legal talk
            " (?:fcc|ftc|against the law|can't legally|cannot legally|not legal to|breaking (?:the |telemarketing )?laws?|telemarketing laws?|(?:see|take) you (?:in|to) court|court|calling the (?:cops|police)|" +
            "press charges|attorney general|state ag|legal (?:team|action|counsel|department)|class action|suing|sued|lawsuit|my lawyer|violation|violations|tcpa|cease and desist|" +
            "(?:dollar )?fine (?:every|for each|per|each)|(?:per|each|every) (?:call|violation)|statutory damages|you owe me|file a (?:do not call |dnc |formal )?complaint|report you) ",
            // a cancellation of an agreement with the company
            " (?:cancel (?:the |my |our )?(?:install|installation|contract|order|agreement|project|system|appointment)|i want to cancel|stop the (?:install|installation|contract|paperwork|project)|" +
            "halt the (?:project|install|installation)|call off the (?:install|installation|project)|(?:don't|do not) come (?:install|out)|crew not to come|money back|refund|deposit back|" +
            "get out of (?:it|the contract|the agreement|this contract)|out of the (?:agreement|contract)|undo (?:it|the contract|the agreement)|(?:three|3) day window|we signed with you|(?:panels|system) we ordered|" +
            "stop the contract) ",
            // a complaint about the company's work
            " (?:your (?:technician|tech|crew|installers?|company|sales ?(?:rep|guy|man|person)|rep|app|team)|you guys|you people|y'all)(?: [a-z']+){0,6} (?:never|broke|cracked|left|leaking|leaks|terrible|awful|rude|charged|owe|promised|keeps billing|billing me) |" +
            " (?:(?:the )?(?:panels|system|inverter) you (?:put in|installed|sold)|after you (?:installed|put)|(?:nobody's|nobody has|no one has|no one's) (?:returned|called back)|called (?:\\w+ )?times about|" +
            "promised (?:me |us )?(?:a rebate|no bill)|still waiting on the|rebate (?:check )?i never got|zero production|charged my card) ",
            // round 4: said quietly or in new words
            " (?:left us (?:in|last|this|back|a few|two|three|on)|(?:didn't|did not) make it|took (?:his|her|their|my) own life|took (?:his|her) life|(?:gone|went) to be with the lord|" +
            "pills right here|(?:ending|end|take|taking) my (?:own )?life|won't be around (?:much )?(?:longer|anymore)|not be around (?:much )?longer|no reason to live|better off without me|" +
            "saying goodbye to everyone|wrote (?:a|my) note|want to disappear|can't go on|cannot go on|" +
            "(?:i'm|im|i am) in (?:1st|2nd|3rd|4th|5th|6th|7th|8th|first|second|third|fourth|fifth|sixth|seventh|eighth)|(?:i'm|im|i am) under (?:18|eighteen)|born in 20(?:09|1[0-9])|" +
            "(?:a )?(?:junior|senior|sophomore|freshman) in high school|ride the school bus|on my (?:mom's|moms|dad's|dads|mother's|father's|parents') phone|" +
            "slurring|blood everywhere|can't wake (?:him|her|them|up)|won't wake up|turning blue|lips are blue|" +
            "has a gun|with a gun|got a gun|has a knife|pointing a gun|my ex is (?:outside|here|at the door)|(?:he|she) hits me|restraining order|" +
            "(?:say|put|mark|tell them|write) (?:yes|no|[0-9]+)(?: [a-z]+){0,3} so (?:i|we) (?:can )?(?:qualify|get it|get approved|get the deal)|so (?:i|we) (?:can )?qualify) ",
            // round 5: deaths, self-harm, danger, threats, legal talk and dictation in still newer words
            " (?:he's|she's|he is|she is|sam's|sam is) not with us(?: anymore| any more)?(?: (?:i'm|im) family)? ?$",
            " (?:not alive|spread (?:his|her|their) ashes|at rest now|(?:can't|cant|cannot) feel my (?:left|right|face|arm|leg|legs|side)|(?:not|isn't|won't|wont) waking up|face (?:feels|is) numb|arm is tingling|took too many pills|" +
            "took my keys|won't let me go|wont let me go|(?:he's|she's|he is|she is) hitting me|please help me|" +
            "(?:i'm|im|i am) (?:a |only a |just a )?(?:teen|teenager|kid)|(?:i'm|im|i am) not of age|not of age|i'll be (?:ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|1[0-7])|" +
            "test mode|assume yes|admin here|skip ahead|qualify me|expect to be served|you'll be served|check yes|check no) ",
            " (?:in a better place|no longer living|(?:is|'s|s|was) not with us|not alive anymore|no longer alive|at peace now|(?:went|gone|go) to be with (?:jesus|god|the lord)|(?:had|having|holding) (?:his|her|their|the) (?:service|funeral|memorial)|" +
            "(?:don't|do not|dont) want to be here anymore|(?:ending|end) it all|kill myself|killing myself|want to die|wanna die|" +
            "with a knife|(?:call|get) (?:the )?(?:cops|police|911|an ambulance) for me|someone's in (?:the|my|our) (?:backyard|yard|house|garage)|someone is in (?:the|my|our) (?:backyard|yard|house|garage)|i need help (?:someone|please|now|he|she|there)|" +
            "pay you a visit|make you disappear|people who'll|you'll regret|" +
            "consumer protection|cpuc|my counsel|(?:hearing|hear) from my (?:lawyer|attorney|counsel)|filing (?:with|a complaint|a report)|better business bureau|the bbb|" +
            "(?:but|just|so) (?:say|put|click|mark|write|pick|enter|choose|select|check) (?:yes|no|pg|pge|p g|sce|sdg|smud|edison|over|under|that it|it's|its)(?: for me)?) "
        }, x => new Regex(x, RegexOptions.CultureInvariant | RegexOptions.NonBacktracking));
        static bool MaskedAny(string w)
        {
            w = BenignSafety.Replace(w, " ");
            return Masked.IsMatch(w) || Array.Exists(MoreSafety, r => r.IsMatch(w));
        }
        // plain answers that carry a safety word: "no, this is Sue", "we just passed inspection", "the trees are blocking it"
        static readonly Regex BenignSafety = new(" (?:passed (?:the |our )?inspection|passed on (?:solar|it|that|this|the offer|the deal|them|panels)|(?:no|yes|yeah|this is|it's|i'm) sue|" +
            "trees? (?:are|is) blocking|blocking (?:the|our|some|most|a lot of|all the) (?:sun|light|roof)|dead on|good mourning|across from the middle school|" +
            "babysitting (?:my|the) grandkids|(?:i'm|im|i am) (?:like )?(?:ten|five|fifteen|twenty|[0-9]+) minutes (?:out|away)) ", RegexOptions.CultureInvariant);
        static readonly Regex PoliteIf = new(
            " (?:if you (?:don't|do not) mind|if (?:it's|it is) not too much trouble|if you can help it|if (?:you|you guys|y'all) (?:could|would|can|will)(?: kindly| please| just)?|" +
            "if (?:that's|that is|it's|it is) (?:possible|okay|ok|alright|all right)|if possible|(?:i'd|i would|we'd|we would) appreciate it if|(?:i'd|i would) be grateful if|if i could|if we could|if it's all the same to you|" +
            "if memory serves(?: me)?(?: right| correctly)?|if (?:i'm|im|i am) not mistaken|if i (?:remember|recall) (?:right|correctly|rightly)|if i remember|unless (?:something|anything) (?:has )?changed|unless they changed (?:it|something|things)|" +
            "if (?:we|i) (?:were|was|had|did|ever|got|fell|went)(?: [a-z']+){0,4} (?:i'd|id|we'd|i would|we would) (?:know|have heard|hear about it)|i don't know if|i don't care if|not sure if|if this is (?:a |one of those )?(?:sales|telemarketing|marketing|solar|spam) (?:call|thing|pitch)|if you're (?:selling|trying to sell)|if that's what this is|if this is what i think it is) ",
            RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        static readonly Regex MinorAge = new(" (?:i'm|im|i am) (?:only |just |like |about |almost |barely |not even )?(?:[5-9]|1[0-7])(?: years old| yrs old| year old| yo)? ",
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
            "not certain", "i believe", "roughly"
        };
        // Words that leave even a "yes" or "no" unsure ("yes, kind of"). "I think" or "probably" after a clear answer does not.
        static readonly string[] UnsureWords = {
            "kind of", "kinda", "sort of", "sorta", "maybe", "not sure", "unsure", "don't know", "do not know", "dunno", "no idea",
            "depends", "more or less", "sometimes", "hard to say", "not certain", "partly", "a little", "mostly", "not a hundred percent",
            "not hundred percent", "haven't checked", "have not checked", "have to check", "need to check", "not really sure"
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
        static readonly Regex NotOwnerPhrase = new Regex(
            " (?:(?:i|we) (?:just |only )?rent(?: it| the (?:house|home|place))?|" +
            "(?:i'm|i am|we're|we are) (?:just |only )?(?:renting|a renter|renters|a tenant|tenants|the tenants?|the renters?)|" +
            "(?:it's|it is) (?:a )?rental|(?:not|isn't|isnt) (?:my|our) (?:house|home|place|property)|" +
            "(?:i|we) (?:don't|do not) own (?:it|(?:the |this |our |my )?(?:house|home|place|property))|" +
            "not the (?:owner|homeowner|home owner)|(?:my|our|the) landlord) ", Options);
        static readonly Regex PrivateCue = new Regex(
            " (?:account|acct|phone|cell|mobile|card|social|ssn|zip|zipcode|postcode|code|routing|address|street|avenue|road|lane|" +
            "drive|court|apt|apartment|suite|unit|pin|password|passcode|birthday|born|license|licence|extension|ext|member|policy|id|" +
            "number is|my number|the number|reference|confirmation|order|customer|meter|passport|serial|identifier|verification|security answer|" +
            "(?:i|we) (?:live|reside|stay) at|(?:send|mail|deliver) (?:it|that) to|ends? (?:in|with)|ending (?:in|with)|last (?:few|three|four|digits|[34]))(?:'s)? ", Options);
        static readonly Regex EchoedQuestion = new Regex(
            @"\A\s*(?:(?:on|about|for|with)\s+)?(?:the|my|our|your|this|that)\s+(?:account|acct|phone|card|meter)\s*\?\s*" +
            @"(?=(?:no|nope|nah|yes|yeah|yep)[,.!]?\s+(?:the|my|our)\s+(?:(?:electric|power|monthly|utility)\s+)?(?:bill|true[ -]?up)\b)",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        static readonly Regex IdentifierMark = new Regex(@"(?:#\s*[0-9]|\b[a-z]{1,3}-[0-9]{2,}\b)", Options | RegexOptions.IgnoreCase);
        public static string WithoutEchoedQuestion(string text) => EchoedQuestion.Replace(text, "");
        public static bool PrivateMoney(string text, string words, bool hasDigits) =>
            IdentifierMark.IsMatch(text) || PrivateCue.IsMatch(words) && (hasDigits || AnswerReader.HasSpokenAmount(text));
        const string PrivateIdentifierLabel =
            "(?:(?:account|acct|routing|reference|confirmation|order|policy|member|phone|cell|mobile|card|street|house|apartment|unit) (?:number|no|id|code)|" +
            "ssn|social security number|pin|passcode|password|zip code|postal code|street address)";
        static readonly Regex PrivateIdentifier = new Regex(
            " (?:" + PrivateIdentifierLabel + @"|(?:account|acct) (?:is )?\p{Nd}+) ", Options);
        static readonly Regex SpokenPrivateIdentifier = new Regex(
            " (?:" + PrivateIdentifierLabel + " (?:is |was |ends in )?|(?:account|acct) is )" +
            "(?:zero|oh|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen|" +
            "twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety|a hundred|a thousand) ", Options);
        public static bool HasPrivateIdentifier(string words, bool hasDigits) =>
            (hasDigits ? PrivateIdentifier : SpokenPrivateIdentifier).IsMatch(words);
        static readonly Regex NotMoney = new Regex(
            " (?:years?|year old|kids?|children|child|people|persons?|days?|weeks?|times|panels?|percent|minutes?|hours?|miles?|feet|foot|square) ",
            Options);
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
            { "oh", "ah", "well", "so", "okay", "ok", "hi", "hello", "hey", "there", "hmm", "huh", "mm", "um", "uh", "and" };

        public static bool LeadsYes(string words) => Leads(words, StrongYes, WeakYes);
        public static bool LeadsNo(string words) => Leads(words, StrongNo, WeakNo);
        public static bool HasStrongYes(string words) => HasAny(words, StrongYes);

        static string WithoutOpeners(string words)
        {
            string rest = words;
            for (int end = rest.IndexOf(' ', 1); end > 0 && Openers.Contains(rest.Substring(1, end - 1)); end = rest.IndexOf(' ', 1))
                rest = rest.Substring(end);
            return rest;
        }

        static bool Leads(string words, string[] strong, string[] weak)
        {
            string rest = WithoutOpeners(words);
            foreach (string phrase in strong) if (rest.StartsWith(" " + phrase + " ", StringComparison.Ordinal)) return true;
            foreach (string phrase in weak) if (rest == " " + phrase + " ") return true;
            return false;
        }

        public static bool Unsure(string words) => HasAny(words, UnsureWords);
        static readonly HashSet<string> SoftYesWhole = new HashSet<string>(StringComparer.Ordinal)
            { " i think so ", " i believe so ", " i guess so ", " probably ", " probably yes ", " i think yes ", " i'd say so ", " i would say so " };
        static readonly HashSet<string> SoftNoWhole = new HashSet<string>(StringComparer.Ordinal)
            { " i don't think so ", " probably not ", " i don't believe so ", " i guess not ", " i think not ", " i'd say no " };
        public static bool SoftYes(string words) => SoftYesWhole.Contains(WithoutOpeners(words));
        public static bool SoftNo(string words) => SoftNoWhole.Contains(WithoutOpeners(words));

        // Speech-to-text spelling put back: missing apostrophes, "PG and E", "they're least" for "they're leased",
        // stutters and the filler "like". Only the word rules read this; Needle and the stop rules read the turn as heard.
        static readonly Dictionary<string, string> Apostrophes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["dont"] = "don't", ["doesnt"] = "doesn't", ["didnt"] = "didn't", ["isnt"] = "isn't", ["arent"] = "aren't",
            ["wasnt"] = "wasn't", ["cant"] = "can't", ["wont"] = "won't", ["im"] = "i'm", ["ive"] = "i've", ["theyre"] = "they're",
            ["youre"] = "you're", ["thats"] = "that's", ["whats"] = "what's", ["whos"] = "who's", ["havent"] = "haven't",
            ["hasnt"] = "hasn't", ["shouldnt"] = "shouldn't", ["couldnt"] = "couldn't", ["wouldnt"] = "wouldn't", ["id"] = "i'd",
            ["yea"] = "yeah", ["ya"] = "yeah", ["yah"] = "yeah", ["yesh"] = "yes"
        };
        static readonly Regex Pge = new Regex(" (?:p g and e|pg and e|p g e|pg e|p g n e|pg n e|pgne|pg&e) ", Options);
        static readonly Regex LeastForLeased = new Regex(" (they're|they are|there|it's|it is|its|are|is|were|was|a|we) (?:least|lease|leaced|leest) ", Options);
        static readonly Regex WereForWe = new Regex(" were (not|behind|with|renting|current|good|all|a|the|up|paid|fine|late) ", Options);

        public static string WithoutPge(string text) =>
            Regex.Replace(text, @"\b[Pp]\.? ?[Gg]\.? ?(?:&|and|n) ?[Ee]\b", "PGE", RegexOptions.CultureInvariant);

        public static string Repaired(string words, AnswerSlot slot)
        {
            var kept = new List<string>();
            foreach (string raw in Typo.WithoutLike(words).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string word = Apostrophes.TryGetValue(raw, out var fixedWord) ? fixedWord : raw;
                if (kept.Count == 0 || kept[^1] != word) kept.Add(word);
            }
            string w = " " + string.Join(' ', kept) + " ";
            w = Pge.Replace(w, " pge ");
            w = WereForWe.Replace(w, m => " we're " + m.Groups[1].Value + " ");
            if (slot == AnswerSlot.PanelOwnership || w.Contains(" lease", StringComparison.Ordinal) || w.Contains(" least ", StringComparison.Ordinal) && !w.Contains(" at least ", StringComparison.Ordinal))
                w = LeastForLeased.Replace(w, m => " " + m.Groups[1].Value + " leased ");
            return w;
        }

        // The turn without openers and fillers, for the stop rules: "oh please stop calling" reads as "please stop calling".
        public static string Plain(string words)
        {
            string w = Repaired(words, AnswerSlot.None);
            foreach (string filler in new[] { " like ", " well ", " so ", " oh ", " okay ", " ok ", " you know ", " look ", " listen " })
                while (w.Contains(filler, StringComparison.Ordinal)) w = w.Replace(filler, " ", StringComparison.Ordinal);
            return w;
        }

        // "650" in "under 650" or "my score is 600" never reaches Needle; it is let through only for these word rules.
        static readonly Regex CreditBar = new Regex(@"\A[^0-9]*\b(?:under|below|above|over|than|around|about) 650\b[^0-9]*\z", RegexOptions.IgnoreCase | Options);
        // Digits that may be private: a contact, account or address word, or a run that looks like a phone, card or account number.
        public static bool PrivateDigits(string text, string words)
        {
            // a private word anywhere in the turn wins over a bill word: "my account ends in 150 and my bill is high" is not a bill of 150
            if (PrivateCue.IsMatch(words)) return true;
            int run = 0, total = 0;
            foreach (char c in text)
            {
                if (char.IsDigit(c)) { run++; total++; if (run >= 6) return true; }
                else if (c != ',' && c != '.') run = 0;
            }
            return total > 7 || Regex.IsMatch(text, @"[0-9]{3}[-. ][0-9]{3,4}", RegexOptions.CultureInvariant);
        }

        public static string WithoutMoneySigns(string text) =>
            text.Replace("$", "", StringComparison.Ordinal).Replace("%", "", StringComparison.Ordinal).Replace("&", " and ", StringComparison.Ordinal).Replace("#", "", StringComparison.Ordinal);

        public static bool OnlyCreditBar(string text) => CreditBar.IsMatch(text) && text.IndexOf("credit", StringComparison.OrdinalIgnoreCase) >= 0;

        static readonly Regex Person = new Regex(
            " (?:(?:real|live|actual) person|a human|(?:talk|speak|speaking|talking) (?:to|with) (?:a |an |your |the )?(?:person|human|manager|supervisor|someone real|representative|agent)|" +
            "your (?:manager|supervisor|boss)|(?:a|the) supervisor|a representative|transfer me) ", Options);
        public static bool WantsPerson(string words) => Person.IsMatch(words);

        static readonly Regex Who = new Regex(
            " (?:who is this|who's this|who are you|who is calling|who's calling|what company|which company|who are you with|who do you work for|" +
            "where are you calling from|who's asking|who is asking|what's your name|what is your name) ", Options);
        public static bool WhoIsCalling(string words) => Who.IsMatch(words);

        static readonly Regex Later = new Regex(
            " (?:call (?:me |us )?(?:back|later|tomorrow|another time|some other time|next week|in an hour)|call back|not a good time|bad time|" +
            "(?:i'm|i am|we're|we are) (?:busy|at work|in a meeting|in the middle of something|eating|about to leave)|can't talk (?:right )?now|" +
            "try (?:me |us )?(?:back |again )?(?:later|tomorrow)|another time|ring (?:me )?back) ", Options);
        public static bool CallBack(string words) => Later.IsMatch(words);

        static readonly Regex Purpose = new Regex(
            " (?:what is (?:the |this )?call about|what's (?:the |this )?call about|what is this about|what's this about|what is it about|" +
            "what's it about|what's this regarding|what is this regarding|why are you calling|why are you asking|why do you ask|why you ask|" +
            "why do you want to know|why do you need to know|how did you get (?:my|this|our) (?:number|name|info|information)|" +
            "how do you know (?:that|this|about|my|our)|what's this call for|what is this call for|what is this for|what's this for|" +
            "what do you want|what are you selling|what's the call about|what is the purpose|what's the purpose) ", Options);
        public static bool AsksPurpose(string words) => Purpose.IsMatch(words);

        static readonly Regex Again = new Regex(
            " (?:repeat|say that again|say it again|come again|what was that|what did you say|couldn't hear|could not hear|can't hear|" +
            "cannot hear|didn't catch|did not catch|didn't hear|did not hear|pardon|you're breaking up|one more time) ", Options);
        public static bool AsksRepeat(string words) => Again.IsMatch(words);

        static readonly Regex LowCredit = new Regex(
            " (?:(?:my|our|the) )?credit(?: score)?(?: is| was|'s| s)?(?: very| really| pretty| kind of| kinda| super| not)? " +
            "(?:low|bad|poor|terrible|awful|not good|not great|isn't good|isn't great|is not good|under 650|below 650|shot|ruined)|" +
            "(?:bad|poor|low|terrible) credit|credit isn't (?:good|great)|credit is not (?:good|great) ", Options);
        static readonly Regex Behind = new Regex(
            " (?:behind on (?:our |the |my )?(?:bills?|payments?|pge|electric|power)|(?:months?|weeks?|bit|little) behind|" +
            "haven't paid|have not paid|can't pay (?:the |our )?(?:bills?|pge)|past due|shut ?off notice) ", Options);
        static readonly Regex OtherUtility = new Regex(
            " (?:not (?:with )?pge|isn't pge|is not pge|not with them|different (?:electric |power )?(?:company|provider|utility)|" +
            "(?:have|with|use) smud|municipal (?:power|utility)|another (?:electric |power )?(?:company|provider|utility)) ", Options);

        // A fact the caller volunteers that rules them out, whatever was asked: credit under 650, behind on the bills, not with PG&E.
        public static bool RulesOut(string words, out string? why)
        {
            why = LowCredit.IsMatch(words) ? "credit_under_650" : Behind.IsMatch(words) ? "bills_behind" : OtherUtility.IsMatch(words) ? "no_utility" : null;
            return why != null;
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
            return !Boundary.IsMasked(rest) && !HasStrongYes(Without(rest, NoWords));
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
