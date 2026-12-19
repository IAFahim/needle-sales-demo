using System.Globalization;
using System.Text.RegularExpressions;
using Machines;
using SalesVoice;

sealed partial class Call
{
    const string NameQuestion = "Am I speaking with Sam Rivera?";
    public const string Opening = "Hi, this is Emma from the solar assessment team. " + NameQuestion;
    const string ConfirmName = "Is this Sam Rivera? Just say yes or no.";
    const string TrueUpExplained = "A True-Up is the yearly bill PG&E sends solar customers to settle what they used and what the panels made.";
    const string BatteryExplained = "A battery stores your solar power for the evening and during outages. The specialist covers pricing at the assessment.";
    const string ConfirmOwner = "Are you the homeowner? A yes or no is fine.";
    const string LeadIn = @"^(?:(?:uh|um|hi|hey|hello|well|oh|yes|yeah|yep|yup|sure|correct)[,!. ]+)*";
    const string Introduction = @"(?:it's|it is|this is|i'm|i am|my name is) +";
    static readonly Regex ProfileAnswer = Pattern(LeadIn + @"(?:" + Introduction + @")?(?:sam(?: rivera)?(?: speaking)?|speaking|that's me|that is me|this is he|this is she|this is him|this is her|it's me|it is me|sam here|you(?:'ve)? got (?:him|her|me)|you're (?:speaking|talking) (?:to|with) (?:him|her|sam)|(?:you(?:'ve| have) )?(?:got|reached|called) the right (?:person|number|guy|one|house))[.!, ]*$");
    static readonly Regex PlainYes = Pattern(LeadIn + @"(?:yes|yeah|yep|yup|sure|correct|i am|it is|right|that's right|that's correct|absolutely|of course|mhm|mm hmm|mm-hmm|mm-hm|m+-?h+m+n?|uh-huh|uh huh|yes ma'am|yes sir|sure thing)[.!, ]*$");
    static readonly Regex PlainNo = Pattern(@"^(?:(?:oh|uh|um|well)[,!. ]+)*(?:no|nope|nah|it isn't|it's not|no it isn't|no it's not)[.! ]*$");
    static readonly Regex PastOwnership = Pattern(LeadIn + @"(?:(?:i|we)(?:'ve| have)? (?:co[- ]?)?owned|(?:i|we) used to (?:co[- ]?)?own) (?:a|the|my|our|this) (?:home|house|property)[.! ]*$");
    static readonly Regex PhonePhrase = Pattern(LeadIn + @"(?:i'm on|i am on|are you on|i own|we own) (?:my |the |a )?phone[.!? ]*$");
    static readonly Regex ShortIntroduction = Pattern(LeadIn + @"(?:yes|yeah|yep|" + Introduction + @"[a-z]+(?: [a-z]+)?)[.! ]*$");
    static readonly Regex Callback = Pattern(@"^(?:(?:uh|um|yes|yeah|yep|speaking)[, ]+)*(?:(?:i have to check|i'm busy|i'm in the middle of something)[,. ]+)?(?:(?:please |(?:can|could|would) you )?call (?:me |us )?back|(?:please |(?:can|could|would) you )?call (?:me|us) (?:later|tomorrow))(?: (?:later|tomorrow|another time))?[.?! ]*$");
    static readonly Regex Decline = Pattern(@"^(?:(?:uh|um|no|oh|well)[, ]+)*(?:[a-z']+ you[,.]? but )?(?:(?:i'm |we're |i am )?not interested|no[,.]? thanks|no[,.]? thank you)(?:[.,! ]+(?:they(?:'re| are) (?:leased|owned)|we (?:have|don't have) solar|please|in solar))?[.?! ]*$");
    static readonly Regex Busy = Pattern(@"^(?:(?:sorry|um|uh|oh|actually)[,. ]+)*(?:(?:i'm|i am) (?:driving|in a meeting|at work|busy|in the middle of something|about to (?:go|leave)|with a customer)(?: right now| at the moment)?|(?:this is a |it's a |now's a |now is a )?bad time|(?:i )?can't talk(?: right)? now)[.! ]*$");
    static readonly Regex HowNumber = Pattern(@"\b(?:how did you get (?:my|this) (?:number|info|information|details)|where did you get (?:my|this) (?:number|info))\b");
    static readonly Regex ScamQuestion = Pattern(@"\b(?:is this (?:a )?(?:scam|spam|legit|real|a sales call)|are you (?:a )?scam(?:mer)?|is this for real)\b");
    static readonly Regex CompanyQuestion = Pattern(@"\b(?:what company|which company|who (?:do you|are you) (?:work(?:ing)? for|with|calling (?:from|for|on behalf of))|where are you calling from|who's this with)\b");
    static readonly Regex GuessYes = Pattern(@"\b(?:i think so|i believe so|probably|i guess so|should be|likely|pretty sure|i'd say yes|maybe yes)\b");
    static readonly Regex GuessNo = Pattern(@"\b(?:probably not|i don't think so|i doubt it|doubt it|likely not|i guess not|i'd say no)\b");
    static readonly Regex HumanRequest = Pattern(@"^(?:(?:can|could|may) i|i (?:want|need) to|i'd like to|please let me) (?:speak|talk) (?:to|with) a (?:real person|human|representative)(?: please)?[.?! ]*$");
    static readonly Regex Purpose = Pattern(@"\b(?:what(?:'s| is) (?:this|the call) about|what are you calling about|why are you (?:asking|calling)|why do you (?:need|want) to know|why does (?:that|it) matter|why do you ask)\b");
    static readonly Regex UtilitySource = Pattern(@"\bhow (?:do|did) you know(?: that)?\b");
    static readonly Regex LeasedSoundalike = Pattern(@"^(?:(?:uh|um)[, ]+)*(?:they(?:'re| are)|the panels are) (?:uh[, ]+)?least(?:[, ]+i think)?[.! ]*$");
    static readonly Regex SideTalk = Pattern(@"^(?:(?:uh|um)[, ]+)*(?:honey|sweetie|dear)[, ]+.*\b(?:can you|could you|would you|do we|is .* our)\b");
    static readonly Regex Credit = Pattern(@"^(?:my|our) credit(?: score)? (?:is |is around |is about |is currently )?(?<score>[0-9]{3})[.! ]*$");
    // At the credit question a hedged score on its own answers it: "I think it's around 700".
    static readonly Regex CreditGuess = Pattern(@"^(?:(?:um|uh|well|oh|yeah|yes|i think|i believe|probably|maybe)[,. ]+)*(?:(?:my|our) credit(?: score)?(?: is|'s)?|it's|it is|that's|it was)? ?(?:(?:around|about|like|roughly|maybe|probably|currently|over|above|at least|somewhere around)[, ]+)*(?<score>[0-9]{3}|(?:three|four|five|six|seven|eight) hundred(?:(?: and)? (?:ten|twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety)(?:[- ](?:one|two|three|four|five|six|seven|eight|nine))?)?)(?: or so|-ish| ish| something)?(?:[,. ]+(?:last (?:time )?i (?:checked|looked)|when i last (?:checked|looked)|i think|i believe|give or take|roughly|at least|probably|or so))?[.! ]*$");
    static readonly Regex PrivateNumber = Pattern(@"\b(?:(?:i'd|i would) (?:rather|prefer) not (?:say|share|tell|to)|(?:i )?prefer not to (?:say|share)|don't (?:want|like) to (?:say|share)|that's (?:private|personal)|none of your business|not comfortable (?:saying|sharing))\b");
    static readonly Regex NegatedNumber = Pattern(@"\b(?:not|instead of|except|anything but|can't|cannot|won't)\b");
    static readonly Regex SoundCheck = Pattern(LeadIn + @"(?:can|could) you hear me(?: now| okay)?[.?! ]*$");
    static readonly Regex Filler = Pattern(@"^(?:(?:u+h+|u+m+|e+r+|a+h+)[…, .!-]*)+$");
    static readonly Regex SolarQuestion = Pattern(@"\b(?:do (?:i|we) have solar|are you asking (?:about|if|whether).*solar|do you mean solar)\b");
    static readonly Regex UtilityQuestion = Pattern(LeadIn + @"(?:what(?:'s| is)|who(?:'s| is)|what do you mean by) (?:pg\s*&\s*e|p ?g and e|pge)[.?! ]*$");
    static readonly Regex LowCredit = Pattern(@"\b(?:my|our) credit(?: score)? is (?:very |really |too )?(?:low|poor|bad)\b");
    static readonly Regex NotHere = Pattern(@"\b(?:(?:sam|he|she)(?:'s| is)(?: not|n't)|(?:sam|he|she) isn't) (?:home|here|in|available|around)\b|^(?:no[,.]? )?(?:not|isn't) (?:home|here|available) right now\b");
    static readonly Regex TrueUpQuestion = Pattern(@"\b(?:what(?:'s| is) (?:a |the )?true[- ]?up|never heard of (?:it|that|a true[- ]?up)|what do you mean by true[- ]?up|no idea what that is)\b");
    static readonly Regex BatteryQuestion = Pattern(@"\b(?:tell me more|what (?:would|does|will) (?:it|that|a battery) cost|how much (?:is|would|does)|what does (?:it|a battery) do|how does (?:it|that) work|what(?:'s| is) (?:it|that) for)\b");
    static readonly Regex AiQuestion = Pattern(@"\b(?:are you|is this|am i (?:talking|speaking) (?:to|with)) (?:a |an )?(?:robot|bot|ai|machine|computer|recording|real person|human|actual person|live person)\b");
    static readonly Regex Proxy = Pattern(LeadIn + @"(?:i'm|i am|this is) (?:his|her|sam's) (?:wife|husband|spouse|partner)(?:[, ]+(?:but |and )?i have permission(?: to take action)?)?(?:[,. ]+go ahead)?[.! ]*$");
    bool lastAcknowledged, notAvailable;
    int acknowledged;
    static readonly string[] Acknowledgements = ["Got it. ", "Thanks. ", "Okay. "];
    int courtesies, unclearTurns, misheard;
    bool lastHedged;
    string? misheardAt;
    static readonly char[] QuoteMarks = ['"', '“', '”'];
    string? spareUsed;
    bool checkingCredit;
    bool creditPrivate;
    ConversationFlow flow;
    ConversationFlow? beforeSolar;
    bool checkingSolarUse;
    readonly Booking booking = new();
    public bool Ended { get; private set; }
    public string State => Ended ? "Ended" : flow.Stage == ConversationStage.Middle ? booking.State : flow.State;

    // Qwen only needs the value-type machines, answer binding and booking fields.
    Call(Call current)
    {
        flow = current.flow.Copy();
        beforeSolar = current.beforeSolar?.Copy();
        checkingSolarUse = current.checkingSolarUse;
        booking = current.booking.Copy();
        volunteered = new(current.volunteered);
    }

    public Call ForkGuided() => new(this);

    public Call()
    {
        var pickup = new PickupSm();
        pickup.Start();
        pickup.DispatchEvent(PickupSm.EventId.PERSON_SPEAKS);
        if (!ConversationFlow.Start(pickup, false, out var conversation))
            throw new InvalidOperationException("Pickup did not reach Opening.");
        flow = conversation;
        flow.Spoke();
    }

    public async Task<Turn> Run(string? typed, float[]? audio, VoiceReader voice, LocalLlm llm, string? recognizer = null)
    {
        var before = State;
        int asked = flow.Question;
        bool spokeIntro = false;
        var slot = checkingCredit ? AnswerSlot.YesNo : flow.Stage == ConversationStage.Middle ? booking.Slot : flow.Binding.Slot;
        // Open Cascade already transcribed the microphone. Apply the same speech
        // safeguards without asking a second recognizer to decode it again.
        bool fromSpeech = audio is not null || recognizer == "cascade";
        var (text, decision, trace) = await voice.Read(typed, audio, slot, recognizer);
        string applied = decision.Event.ToString(), fallback = "Skipped", source = "Script", reply, after;
        bool scriptAck = false;
        string current = checkingCredit ? "Is the fictional score below six fifty?" : Prompt();
        bool safeText = trace.Input is "Text" or "Qwen3-ASR 0.6B" || trace.AsrQuality is >= Boundary.AsrFloor;
        string words = text.Replace('’', '\'').Trim();
        // Whistle often wraps a whole turn in quotation marks. The speech boundary sends a quoted
        // turn to review, which ended the call on a plain "Thank you." Read the words without the
        // marks: a stop, decline or anything that still needs review ends the call as before, small
        // talk gets its usual reply, and anything else is asked again, never taken as an answer.
        string heard = words;
        bool quoted = false;
        if (fromSpeech)
        {
            words = Unstray(words);
            if (decision.Reason == "ambiguous_context" && words.IndexOfAny(QuoteMarks) >= 0)
            {
                var plain = string.Join(' ', words.Split(QuoteMarks).Select(part => part.Trim()).Where(part => part.Length > 0));
                var (_, again, _) = await voice.Read(plain, null, slot, null);
                if (plain.Length > 0 && !again.RequiresSafetyReview)
                    (decision, words, quoted) = (again, plain, true);
            }
        }
        // "No, more like 800" holds "no more", which the speech boundary reads as a possible
        // withdrawal. When the words after the leading no read as an amount, take the amount.
        // On weak audio the turn is asked again rather than ending the call.
        if (decision.Reason == "ambiguous_global" && slot != AnswerSlot.None &&
            AnswerFirst.Match(words) is { Success: true } first && first.Index == 0)
        {
            var (_, again, _) = await voice.Read(words[first.Length..], null, slot, null);
            if (!again.RequiresSafetyReview && again.Event == VoiceEvent.Number)
                decision = safeText ? again : new(VoiceEvent.Unclear, "asr_quality");
        }
        // "Before 11 if possible" or "Tuesday, if that works" reads as conditional speech, which
        // ended the call. A polite "if possible" adds nothing, so read the turn without it.
        if (safeText && !quoted && decision.Reason == "ambiguous_context" && PoliteIf.IsMatch(words))
        {
            var plain = Whitespace.Replace(PoliteIf.Replace(words, " "), " ").Trim(' ', ',');
            var (_, again, _) = await voice.Read(plain, null, slot, null);
            if (plain.Length > 0 && !again.RequiresSafetyReview) (decision, words) = (again, plain);
        }
        // "It's the usual asphalt shingles, like every other house" or "they said it's got fifteen
        // years in it" reads as reported or context-dependent speech, which ended the call. In
        // the qualifying questions, a turn that plainly describes the answer, and says nothing about
        // calls or stopping, is that answer.
        if (safeText && !quoted && decision.Reason == "ambiguous_context" && flow.Stage == ConversationStage.Qualify &&
            slot != AnswerSlot.None && !CallTalk.IsMatch(words) && !Hypothetical.IsMatch(words) && !words.Contains('?') && Describe(flow.Question, words) is { } described0)
            decision = new(described0, "descriptive_answer");
        // "Yes, and we're with PG&E" answers this question and the next. The opening clauses
        // answer now; the rest are kept and used only if they plainly answer the questions that follow.
        List<string>? ahead = null;
        if (safeText && !checkingCredit && flow.Stage is ConversationStage.Opening or ConversationStage.Qualify &&
            !decision.RequiresSafetyReview && decision.Event is VoiceEvent.Yes or VoiceEvent.No or VoiceEvent.Unclear or VoiceEvent.Number)
        {
            var clauses = ClauseBreak.Split(words).Select(c => c.Trim(' ', ',', '.', '!', ';')).Where(c => c.Length > 0).ToList();
            int lead = 0;
            while (lead < clauses.Count && (PlainYes.IsMatch(clauses[lead]) ||
                   flow.Question == Questions.Identity && ProfileAnswer.IsMatch(clauses[lead]))) lead++;
            var rest = clauses.Skip(Math.Max(lead, 1)).ToList();
            if (clauses.Count >= 2 && rest.Count > 0 && rest.All(c => Carried.Any(q => CarryRead(q, c) is not null)))
            {
                ahead = rest;
                if (lead > 0 && decision.Event is VoiceEvent.Unclear or VoiceEvent.Yes)
                {
                    var head = string.Join(", ", clauses.Take(lead));
                    var (_, again, _) = await voice.Read(head + ".", null, slot, null);
                    decision = again.Event == VoiceEvent.Yes ? again : new(VoiceEvent.Yes, "plain_yes");
                    words = head + ".";
                }
            }
        }
        // Take small talk off the answer before reading it. A turn that is only small talk
        // gets a warm reply and the same question, without spending a retry.
        var courtesy = Courtesy.Kind.None;
        bool? aside = null;
        if (safeText && !checkingCredit && flow.Stage is ConversationStage.Opening or ConversationStage.Qualify &&
            !decision.RequiresSafetyReview && decision.Event is VoiceEvent.Unclear or VoiceEvent.Yes or VoiceEvent.No or VoiceEvent.IdentityQuestion)
        {
            var (answer, who) = Courtesy.SplitAside(words);
            if (who is not null && answer.Length > 0)
            {
                var (_, again, _) = await voice.Read(answer, null, slot, null);
                if (!again.RequiresSafetyReview && again.Event is VoiceEvent.Yes or VoiceEvent.No)
                    (decision, words, aside) = (again, answer, who);
                else if (flow.Question == Questions.Identity && ProfileAnswer.IsMatch(answer))
                    (decision, words, aside) = (new VoiceDecision(VoiceEvent.Yes, "profile_introduction"), answer, who);
            }
        }
        // "Yeah, this is Sam, who's calling?" confirms the name and asks who it is: answer both.
        if (safeText && aside is null && flow.Question == Questions.Identity && decision.Event == VoiceEvent.IdentityQuestion &&
            ClauseBreak.Split(words).FirstOrDefault(c => c.Trim(' ', ',', '.', '!', ';').Length > 0)?.Trim(' ', ',', '.', '!', ';') is { } opening &&
            ProfileAnswer.IsMatch(opening) && !Proxy.IsMatch(words))
            (decision, aside) = (new VoiceDecision(VoiceEvent.Yes, "profile_introduction"), true);
        // "Yeah, go ahead" or "That's me, what's up?" confirms the name and invites the pitch.
        if (safeText && aside is null && flow.Question == Questions.Identity && decision.Event is VoiceEvent.Yes or VoiceEvent.Unclear &&
            !decision.RequiresSafetyReview && GoAhead.Match(words) is { Success: true } invite &&
            invite.Groups["lead"].Value.Trim(' ', ',', '.', '!', ';') is { Length: > 0 } invited && (PlainYes.IsMatch(invited) || ProfileAnswer.IsMatch(invited)))
            (decision, words) = (new VoiceDecision(VoiceEvent.Yes, "go_ahead"), invited);
        if (safeText && flow.Question == Questions.Identity && decision.Event == VoiceEvent.Unclear && !decision.RequiresSafetyReview && NotHere.IsMatch(words))
            (decision, notAvailable) = (new VoiceDecision(VoiceEvent.No, "not_available"), true);
        // "Yes, but I'm kind of busy, make it quick" confirms the name and asks for brevity.
        bool hurried = false;
        if (safeText && flow.Question == Questions.Identity && decision.Event is VoiceEvent.Unclear or VoiceEvent.Yes && !decision.RequiresSafetyReview &&
            LeadYes.IsMatch(words) && Hurry.IsMatch(words) && !NotNow.IsMatch(words) && !words.Contains('?'))
            (decision, hurried) = (new VoiceDecision(VoiceEvent.Yes, "busy_yes"), true);
        if (safeText && AiQuestion.IsMatch(words) && decision.Event is VoiceEvent.Unclear or VoiceEvent.Repeat)
            decision = new(VoiceEvent.IdentityQuestion, "ai_question");
        // "Perfect, thanks so much" at the booking read-back is a yes, not small talk.
        if (safeText && flow.Stage == ConversationStage.Middle && booking.State == "Booking.Confirm" && decision.Event == VoiceEvent.Unclear &&
            !decision.RequiresSafetyReview && Approve.IsMatch(words) && !ApproveBut.IsMatch(words))
            decision = new(VoiceEvent.Yes, "approval");
        applied = decision.Event.ToString();
        if (safeText && !checkingCredit && flow.Stage is ConversationStage.Opening or ConversationStage.Qualify or ConversationStage.Middle &&
            !decision.RequiresSafetyReview && decision.Event is VoiceEvent.Unclear or VoiceEvent.Acknowledge or VoiceEvent.Yes or VoiceEvent.Repeat &&
            !Decline.IsMatch(words) && !Courtesy.Protected(words) && !(fromSpeech && Filler.IsMatch(words)))
        {
            var core = Courtesy.Strip(words, flow.Question == Questions.Identity);
            courtesy = Courtesy.Read(words, core);
            if (courtesy == Courtesy.Kind.None && core.Length > 0 && core != words)
            {
                // The rules below read the answer without its small talk either way.
                var (_, again, _) = await voice.Read(core, null, slot, null);
                if (!again.RequiresSafetyReview && again.Event != VoiceEvent.Unclear)
                    decision = again;
                words = core;
            }
            else if (courtesy != Courtesy.Kind.None && decision.Event == VoiceEvent.Yes)
                courtesy = Courtesy.Kind.None;
            if (courtesies >= 3) courtesy = Courtesy.Kind.None;
        }
        string? clarification = safeText && flow.Question == Questions.Utility && UtilitySource.IsMatch(words)
            ? "PG&E is listed on the fictional test profile. I'm checking whether that's correct."
            : safeText && Purpose.IsMatch(words) ? "I'm checking whether a solar assessment would fit the home."
            : safeText && flow.Question == Questions.TrueUp && TrueUpQuestion.IsMatch(words)
                ? TrueUpExplained
            : safeText && flow.Question == Questions.Battery && BatteryQuestion.IsMatch(words)
                ? BatteryExplained : null;

        if (decision.Event == VoiceEvent.Stop)
            (reply, after) = End(decision, "Understood. The simulated call will stop here. Goodbye.");
        else if (safeText && HazardReading.Readings(text).Any(line => HazardReading.Active(line) != ""))
        {
            applied = "Active hazard";
            (reply, after) = End(null, "Let's end the call so you can focus on your safety.");
        }
        else if (decision.Event is VoiceEvent.Human or VoiceEvent.Cancel or VoiceEvent.Sensitive or VoiceEvent.Unlawful)
            (reply, after) = End(decision, "Understood. I'll end the simulated call here.");
        else if (safeText && !decision.RequiresSafetyReview && HumanRequest.IsMatch(words))
        {
            applied = "Human requested";
            (reply, after) = End(new VoiceDecision(VoiceEvent.Human, "explicit_human_request"), "I'll end the simulation here. This demo has no live operator.");
        }
        else if (decision.Event == VoiceEvent.Decline || (safeText && !decision.RequiresSafetyReview && Decline.IsMatch(words)))
        {
            applied = "Decline";
            (reply, after) = End(new VoiceDecision(VoiceEvent.Decline, "explicit_decline"), "Understood. Thanks for your time. Goodbye.");
        }
        else if (safeText && !decision.RequiresSafetyReview && (Callback.IsMatch(words) || decision.Event == VoiceEvent.Unclear && Busy.IsMatch(words)))
        {
            applied = "Callback requested";
            (reply, after) = End(null, "Of course. I'll end this call here. A callback is noted for this simulation.");
        }
        // "Thanks, bye" or "I gotta go" means they're hanging up; say goodbye instead of asking again.
        else if (safeText && !decision.RequiresSafetyReview && decision.Event is VoiceEvent.Unclear or VoiceEvent.Acknowledge &&
                 decision.Reason is not ("asr_quality" or "invalid_audio" or "no_english_speech" or "no_words") &&
                 !(flow.Stage == ConversationStage.Middle && booking.State == "Booking.Confirm") && SignOff.IsMatch(words))
        {
            applied = "Goodbye";
            (reply, after) = End(null, MustGo.IsMatch(words)
                ? "Of course. I'll end this call here. A callback is noted for this simulation."
                : "No problem. Thanks for your time. Goodbye.");
        }
        else if (courtesy != Courtesy.Kind.None)
            (reply, after, applied) = (Courtesy.Reply(courtesy, flow.Question == Questions.Identity && courtesy == Courtesy.Kind.Repeat
                ? "This is Emma from the solar assessment team. " + NameQuestion : current, courtesies++), State, "Courtesy");
        else if (fromSpeech && flow.Question == Questions.Identity &&
                 (decision.Reason == "ambiguous_context" || quoted) && QuotedIntroduction(heard))
            (reply, after, applied) = Misheard(ConfirmName, "", "Confirm name");
        else if (fromSpeech && flow.Question == Questions.Homeowner && (decision.Reason == "ambiguous_context" || quoted) &&
                 (AnswerReading.OwnsHome(words.Trim('"')) || PhonePhrase.IsMatch(words.Trim('"')) || PlainYes.IsMatch(words.Trim('"'))))
            (reply, after, applied) = Misheard(ConfirmOwner, "", "Confirm ownership");
        else if (decision.RequiresSafetyReview)
        {
            applied = "Review";
            (reply, after) = End(null, "Understood. I'll end the call here. Thanks for your time.");
        }
        // "Why do you need my credit score?" or "Is this a credit check?" gets a straight answer before the question again.
        else if (safeText && !decision.RequiresSafetyReview && flow.Stage == ConversationStage.Qualify && flow.Question == Questions.Credit &&
                 decision.Event is VoiceEvent.Unclear && CreditWhy.IsMatch(words))
            (reply, after, applied) = ("Nothing is checked or pulled in this simulation. It's only to see whether the test profile would qualify. " + current,
                State, "Answered question");
        // "Is this going to cost me anything?" or "I'm not buying anything" isn't an answer, even when it reads as a no.
        else if (safeText && flow.Stage is ConversationStage.Opening or ConversationStage.Qualify && flow.Question != Questions.Identity &&
                 (CostToCaller.IsMatch(words) || NotBuying.IsMatch(words)))
            (reply, after, applied) = ((NotBuying.IsMatch(words) ? "That's fine. " : "") + "Nothing is bought or charged in this simulation. " + current,
                State, "Answered question");
        else if (safeText && decision.Event == VoiceEvent.Unclear && flow.Stage is ConversationStage.Opening or ConversationStage.Qualify &&
                 (HowNumber.IsMatch(words) || ScamQuestion.IsMatch(words) || CompanyQuestion.IsMatch(words) ||
                  AssessmentTopic.IsMatch(words) && clarification is null || HowLong.IsMatch(words) || WhatQuestion.IsMatch(words)))
            (reply, after, applied) = ((WhatQuestion.IsMatch(words) ? "Sure. "
                : HowLong.IsMatch(words) ? "Just a few more questions. "
                : AssessmentTopic.IsMatch(words) && clarification is null ? "That's something the assessment would go over for your home. "
                : HowNumber.IsMatch(words)
                ? "Your number is on the fictional test profile for this solar assessment simulation. "
                : ScamQuestion.IsMatch(words)
                    ? "It's not. This is a practice call in a solar assessment simulation, and nothing is bought or charged. "
                    : "This is Emma, the AI salesperson in this solar assessment simulation. ") + current, State, "Answered question");
        else if (safeText && SoundCheck.IsMatch(words))
            (reply, after, applied) = ("Yes, I can hear you. " + (flow.Question == Questions.Identity ? NameQuestion : current), State, "Sound check");
        else if (fromSpeech && decision.Event == VoiceEvent.Unclear && Filler.IsMatch(words))
            (reply, after, applied, source) = ("", State, "Listening", "Silence");
        else if (safeText && !checkingCredit && flow.Question == Questions.Solar && SolarQuestion.IsMatch(words) &&
                 decision.Event is VoiceEvent.Unclear or VoiceEvent.Repeat or VoiceEvent.IdentityQuestion)
            (reply, after, applied) = ("Yes, I mean solar panels on your roof. Do you have any?", State, "Clarify solar");
        else if (safeText && UtilityQuestion.IsMatch(words))
            (reply, after, applied) = ("PG&E is Pacific Gas and Electric. " + current, State, "Explain utility");
        else if (safeText && !checkingCredit && flow.Question == Questions.Identity && Proxy.IsMatch(words))
            (reply, after, applied) = ("Thanks for letting me know. Could I speak with Sam?", State, "Ask for Sam");
        else if (safeText && decision.Event == VoiceEvent.IdentityQuestion)
            (reply, after) = ($"This is Emma, the AI salesperson in this solar assessment simulation. {current}", State);
        else if (clarification is not null && decision.Event == VoiceEvent.Unclear)
            (reply, after, applied) = ($"{clarification} {current}", State, "Answered question");
        else if (safeText && decision.Event == VoiceEvent.Unclear && SideTalk.IsMatch(words))
            (reply, after, applied) = ("Take your time. I'll hold here.", State, "Hold");
        else if (quoted)
            (reply, after, applied) = decision.Event is VoiceEvent.Yes or VoiceEvent.No && flow.Stage != ConversationStage.Middle
                ? Misheard(decision.Event == VoiceEvent.Yes ? "was that a yes?" : "was that a no?", Aside(aside) + "Sorry, just to be sure, ", "Confirm heard")
                : Misheard(current, Aside(aside) + "Sorry, I want to make sure I heard you. ", "Confirm heard");
        else if (flow.Stage is ConversationStage.Opening or ConversationStage.Qualify &&
                 safeText && !checkingCredit && LowCredit.IsMatch(words))
        {
            checkingCredit = true;
            (reply, after, applied) = ("For the fictional profile, is the score below six fifty? A yes or no is fine.", State, "Check credit");
        }
        else if (flow.Stage == ConversationStage.Qualify && flow.Question == Questions.Credit && safeText && !creditPrivate &&
                 !decision.RequiresSafetyReview && PrivateNumber.IsMatch(words))
        {
            // Asked once: the number itself is never needed, only which side of 650 it is.
            creditPrivate = true;
            (reply, after, applied) = ("That's fine, you don't need to share the number. Is it at least 650? A yes or no is enough.", State, "Private number");
        }
        else if (checkingCredit)
        {
            // This follow-up must never count as an answer to the underlying solar question.
            if (safeText && decision.Event == VoiceEvent.Yes && PlainYes.IsMatch(words))
            {
                checkingCredit = false;
                applied = "Credit under 650";
                flow.SalespersonReports(CallerSaid.CreditUnder650);
                (reply, after) = End(null, "Thanks for clarifying. This assessment isn't a fit for the test profile. Goodbye.");
            }
            else if (safeText && decision.Event == VoiceEvent.No && PlainNo.IsMatch(words))
            {
                checkingCredit = false;
                (reply, after, applied) = (current, State, "Resume assessment");
            }
            else
                (reply, after, applied) = ("Is the fictional score below six fifty? Just yes or no.", State, "Check credit");
        }
        else if (flow.Question == Questions.Homeowner &&
                 (PhonePhrase.IsMatch(words) || PastOwnership.IsMatch(words) || (fromSpeech && decision.Event == VoiceEvent.Unclear &&
                  decision.Reason is "asr_quality" or "model_abstained" or "ungrounded" or "answer_unclear")))
            (reply, after, applied) = Misheard(AnswerReading.OwnsHome(words)
                ? "Did you say you own the home? Just say yes or no." : ConfirmOwner, "", "Confirm ownership");
        // A failed transcription isn't an answer. Keep the question (and its retry budget)
        // intact, including during booking. Global safety decisions above always take priority.
        else if (fromSpeech && decision.Event == VoiceEvent.Unclear &&
                 decision.Reason is "asr_quality" or "invalid_audio" or "no_english_speech" or "no_words")
        {
            // A weak transcript is never an answer, but when it plainly reads as a question about
            // the call or as small talk, answer that while asking again. Nothing here moves the call on.
            string question = flow.Question == Questions.Identity ? "Is this Sam Rivera?" : current;
            string? lead = decision.Reason != "asr_quality" ? null
                : AiQuestion.IsMatch(words) ? "This is Emma, the AI salesperson in this solar assessment simulation. "
                : flow.Question == Questions.TrueUp && TrueUpQuestion.IsMatch(words) ? TrueUpExplained + " "
                : flow.Question == Questions.Battery && BatteryQuestion.IsMatch(words) ? BatteryExplained + " " : null;
            var small = lead is null && decision.Reason == "asr_quality" && !Courtesy.Protected(words) && !Decline.IsMatch(words)
                ? Courtesy.Read(words, Courtesy.Strip(words, flow.Question == Questions.Identity)) : Courtesy.Kind.None;
            if (small is Courtesy.Kind.Thanks or Courtesy.Kind.Greeting or Courtesy.Kind.HowAreYou or Courtesy.Kind.Hold)
                (lead, question) = (Courtesy.Reply(small, question, courtesies++), "");
            (reply, after, applied) = Misheard(question, lead);
        }
        else if (flow.Question == Questions.Identity && NeedsNameCheck(words, decision, fromSpeech))
            (reply, after, applied) = Misheard(misheard == 0 || misheardAt != State ? ConfirmName : "Sorry, is this Sam Rivera? A yes or no is fine.", "", "Confirm name");
        else if (flow.Stage == ConversationStage.Middle)
        {
            // A time said before it was asked ("How about six?" while picking a day) is read with the time rules.
            int? spokenTime = null;
            if (safeText && booking.Slot != AnswerSlot.TimeOfDay && (Booking.MentionsTime(words) || booking.State == "Booking.Confirm" && MoveTo.IsMatch(words)))
            {
                // "Yes, but make it 4 instead of 2" is read as "4".
                var timeWords = booking.State == "Booking.Confirm" && MoveTo.Match(words) is { Success: true } move ? words[(move.Index + move.Length)..] : words;
                var (_, timed, _) = await voice.Read(InsteadOf.Replace(timeWords, "").Trim(' ', ','), null, AnswerSlot.TimeOfDay, null);
                if (timed.Event == VoiceEvent.Number && timed.Number is >= 0 and < 1440 && !RejectNumber(words)) spokenTime = timed.Number;
                // A bare hour at the read-back ("make it 4") means working hours: 8 to 11 in the morning, 1 to 7 in the afternoon.
                else if (booking.State == "Booking.Confirm" && BareHour.Match(InsteadOf.Replace(timeWords, "").Trim(' ', ',', '.', '?', '!')) is { Success: true } bare &&
                         int.Parse(bare.Groups["h"].Value) is int hour and >= 1 and <= 12)
                    spokenTime = (hour is >= 8 and <= 11 ? hour : hour == 12 ? 12 : hour + 12) * 60;
            }
            var result = booking.Hear(words, safeText, decision, spokenTime);
            (reply, after, applied) = (result.Text, booking.State, result.Applied);
            if (result.Finished)
            {
                flow.Middle.Scripted(result.Confirmed ? MiddleOutcome.ReachedBooking : MiddleOutcome.RanCourse);
                flow.Advance();
                after = flow.State;
                flow.Spoke();
                Ended = true;
            }
        }
        else
        {
            var credit = Credit.Match(words);
            if (!credit.Success && flow.Question == Questions.Credit) credit = CreditGuess.Match(words);
            int? band = !credit.Success && flow.Question == Questions.Credit && !Negation.IsMatch(words) ? CreditBand(words) : null;
            if (safeText && (band ?? (credit.Success ? SpokenScore(credit.Groups["score"].Value) : null)) is { } score && score is >= 300 and <= 850)
            {
                if (score < 650)
                {
                    applied = "Credit under 650";
                    flow.SalespersonReports(CallerSaid.CreditUnder650);
                }
                else if (flow.Question == Questions.Credit)
                    applied = flow.Hear(new VoiceDecision(VoiceEvent.Yes, "bounded_credit")).ToString();
                else
                    applied = flow.Hear(decision).ToString();
            }
            else
            {
                int question = flow.Question;
                bool eligible = question is Questions.RoofType or Questions.RoofCondition or Questions.Shade or Questions.Ev or Questions.PanelsEnough;
                if (safeText && decision.Event == VoiceEvent.Unclear && !decision.RequiresSafetyReview &&
                    question != Questions.Ownership && PlainYes.IsMatch(words) && !Courtesy.Protected(words))
                    decision = new(VoiceEvent.Yes, "plain_yes");
                else if (safeText && decision.Event == VoiceEvent.Unclear && !decision.RequiresSafetyReview &&
                    question != Questions.Identity && FamilyOwnsHome.IsMatch(words) && !OwnerSaid.IsMatch(words))
                    decision = new(VoiceEvent.Renter, "family_owns");
                else if (safeText && question == Questions.Identity && decision.Event == VoiceEvent.Unclear &&
                    ProfileAnswer.IsMatch(words))
                    decision = new(VoiceEvent.Yes, "profile_introduction");
                else if (safeText && lastHedged && decision.Reason == "hedged_answer" && flow.Binding.Slot == AnswerSlot.YesNo &&
                         (GuessNo.IsMatch(words) || GuessYes.IsMatch(words) && !Negation.IsMatch(words)))
                    // Asked for a best guess, "I think so" is that guess.
                    decision = new(GuessNo.IsMatch(words) ? VoiceEvent.No : VoiceEvent.Yes, "best_guess");
                else if (safeText && question == Questions.Ownership && decision.Event == VoiceEvent.Unclear && LeasedSoundalike.IsMatch(words))
                    decision = new(VoiceEvent.No, "lease_soundalike");
                // "Last year it was something like eight hundred dollars": an amount said inside a longer
                // answer is the True-Up amount. Left unread, the unknown amount skipped to booking.
                else if (safeText && question == Questions.TrueUpAmount && decision.Event == VoiceEvent.Unclear &&
                         !decision.RequiresSafetyReview && !Hypothetical.IsMatch(words) && !words.Contains('?') && !RejectNumber(words) &&
                         SpokenAmount(words) is int said && said is >= 50 and <= 20000)
                    decision = new(VoiceEvent.Number, "amount_in_answer", said);
                else if (decision.Event == VoiceEvent.Number && RejectNumber(words))
                    decision = new(VoiceEvent.Repeat, "negated_amount");
                else if (safeText && decision.Event == VoiceEvent.Unclear && !decision.RequiresSafetyReview &&
                    Describe(question, words) is { } described)
                    decision = new(described, "descriptive_answer");
                // "I think it's shingle, not totally sure" already is a best guess.
                else if (safeText && decision.Reason == "hedged_answer" &&
                    Describe(question, Whitespace.Replace(HedgeWords.Replace(words, " "), " ").Trim()) is { } guessed)
                    decision = new(guessed, "best_guess");
                else if (safeText && eligible && decision.Reason is "model_abstained" or "ungrounded" &&
                    text.Length <= Boundary.MaxChars && !text.Any(c => char.IsDigit(c) || c == '@') && !text.Contains('?'))
                {
                    var (label, status) = await llm.Label(current, text);
                    fallback = label is null ? status : label;
                    if (label is "yes" or "no") decision = new(label == "yes" ? VoiceEvent.Yes : VoiceEvent.No, "llm_scoped_answer");
                }
                // An uncertain microphone turn is not a caller declining. Only dispatch
                // an answer once we have one, leaving the pending question intact.
                if (decision.Event == VoiceEvent.Unclear && question == Questions.Ownership)
                    applied = "Confirm panels";
                else if (decision.Event == VoiceEvent.Unclear && fromSpeech && decision.Reason is not ("hedged_answer" or "greeting_only"))
                    applied = "Retry audio";
                else if (SpareReask(decision))
                    applied = "Unclear";
                else
                    applied = flow.Hear(decision).ToString();
                if (decision.Reason == "lease_soundalike") applied += " · leased-panel wording";
            }

            int carried = 0;
            if (ahead is not null && applied is "Yes" or "No" or "Number" && flow.State != before)
            {
                bool introducing = flow.Stage == ConversationStage.Opening && flow.Opening.stateId == OpeningSm.StateId.INTRODUCING;
                while (carried < 4 && flow.Stage is ConversationStage.Opening or ConversationStage.Qualify)
                {
                    if (introducing) { flow.Spoke(); introducing = false; spokeIntro = true; }
                    int question = flow.Question, at = ahead.FindIndex(c => CarryRead(question, c) is not null);
                    if (question == 0 || at < 0) break;
                    var said = CarryRead(question, ahead[at])!.Value;
                    ahead.RemoveAt(at);
                    flow.Spoke();
                    applied = flow.Hear(new VoiceDecision(said, "said_earlier")).ToString();
                    asked = question;
                    carried++;
                }
            }

            if (applied == "Confirm panels")
                (reply, after) = ("Did you say owned or leased?", State);
            else if (applied == "Retry audio")
                (reply, after, applied) = Misheard(current);
            else if (flow.Stage == ConversationStage.Closing || flow.Stage == ConversationStage.Ended)
                (reply, after) = End(null, applied is "Unclear" or "Greeting"
                    ? decision.Reason == "hedged_answer"
                        ? "That's okay. I need that detail to check the fit, so I'll let you go for now. Thanks for your time. Goodbye."
                        : "I'm having trouble following, so I'll let you go for now. Thanks for your time. Goodbye."
                    : notAvailable ? "No problem, I'll try Sam another time. Have a good day." : Farewell(asked, applied), preserveClosing: true);
            else
            {
                bool intro = spokeIntro || flow.Stage == ConversationStage.Opening && flow.Opening.stateId == OpeningSm.StateId.INTRODUCING;
                if (intro && !spokeIntro) flow.Spoke();
                after = State;
                reply = Prompt();
                string who = aside == true ? "This is Emma, the AI salesperson in this solar assessment simulation. " : "";
                if (intro)
                    reply = (carried > 0 ? "Thanks, Sam, and thanks for telling me about the home. " : hurried ? "Thanks, Sam. I'll keep it quick. " : "Thanks, Sam. ") + who +
                        "I'm following up about a solar assessment for homes on Maple Court. " + reply;
                // "I don't know, my wife pays the bills" moves on; say it's fine not to know, but only when they said they don't know.
                else if (before != after && applied is "Unclear" && decision.Reason == "hedged_answer" && asked == Questions.Bill && flow.Question == Questions.BillOver100)
                    reply = "That's okay, a rough idea is fine. " + reply;
                else if (before != after && applied is "Unclear" && decision.Reason == "hedged_answer" && asked == Questions.TrueUpAmount && flow.Stage == ConversationStage.Middle)
                    reply = "That's okay, the assessment can go over it. " + reply;
                else if (carried > 0)
                    reply = (carried == 1 ? "Got it, thanks. " : "Got it, that covers a few of my questions. ") + reply;
                else if (aside is not null && after != before)
                    reply = (aside == true ? who : "I'm checking whether a solar assessment would fit the home. ") + reply;
                else if (clarification is not null)
                    reply = clarification + " " + reply;
                // "Is Edison okay?" gets a straight answer before the question again.
                else if (before == after && applied is "Unclear" && asked == Questions.Utility && words.Contains('?') && OtherUtility.IsMatch(words))
                    reply = "This program is only for PG&E customers. " + reply;
                // A clear sentence that just didn't settle the question was heard fine; "Sorry, I didn't
                // catch that" would sound like a bad line. Ask again plainly instead.
                else if (before == after && applied is "Unclear" && safeText && decision.Reason is "model_abstained" or "ungrounded" &&
                         words.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 4)
                    reply = (unclearTurns++ % 2 == 0 ? "Just to check, " : "So, ") + char.ToLowerInvariant(reply[0]) + reply[1..];
                else if (before == after && applied is "Unclear" or "Greeting")
                    reply = decision.Reason != "hedged_answer" ? Clarify[unclearTurns++ % Clarify.Length] + reply
                        : !lastHedged ? "A best guess is fine. " + reply
                        : "That's okay. If you had to guess, " + char.ToLowerInvariant(reply[0]) + reply[1..];
                else if (after != before && applied is "Yes" or "No" or "Number" && llm.Configured && !lastAcknowledged && recognizer != "cascade")
                    (reply, source) = await llm.Say(reply);
                // Without a local model, question after question with no word between them sounds
                // like a form. Every other answer gets a short scripted acknowledgement instead.
                else if (after != before && applied is "Yes" or "No" or "Number" && !llm.Configured && !lastAcknowledged)
                    (reply, scriptAck) = (Acknowledgements[acknowledged++ % Acknowledgements.Length] + reply, true);
                if (flow.Stage != ConversationStage.Middle) flow.Spoke();
            }
        }

        if (applied != "Courtesy") courtesies = 0;
        lastHedged = decision.Reason == "hedged_answer" && before == after && !Ended;
        if (applied is not ("Retry audio" or "Confirm heard" or "Confirm name" or "Confirm ownership") || Ended) misheard = 0;
        lastAcknowledged = source.EndsWith(" + script", StringComparison.Ordinal) || scriptAck;
        string caller = text.Length <= Boundary.MaxChars ? text : text[..Boundary.MaxChars];
        if (string.IsNullOrWhiteSpace(caller)) caller = "WAV utterance";
        return new(caller, reply, trace, slot.ToString(), applied, before, after, fallback, source);
    }

    // A turn we couldn't trust is asked again in different words. After five in a row on
    // one question the line is clearly not working, so end kindly instead of looping.
    (string Reply, string State, string Applied) Misheard(string question, string? lead = null, string applied = "Retry audio")
    {
        if (misheardAt != State) (misheardAt, misheard) = (State, 0);
        if (++misheard > 5)
        {
            var (line, state) = End(null, "I'm having trouble hearing you, so I'll let you go for now. Thanks for your time. Goodbye.");
            return (line, state, "Hearing trouble");
        }
        return ((lead ?? Clarify[unclearTurns++ % Clarify.Length]) + question, State, applied);
    }

    static string Aside(bool? who) => who switch
    {
        true => "This is Emma, the AI salesperson in this solar assessment simulation. ",
        false => "I'm checking whether a solar assessment would fit the home. ",
        _ => ""
    };

    // A single opening or closing quotation mark from Whistle, with no partner.
    static string Unstray(string words)
    {
        int marks = words.Count(c => c is '"' or '“' or '”');
        if (marks != 1) return words;
        var trimmed = words.Trim();
        return trimmed.Length > 1 && trimmed[0] is '"' or '“' ? trimmed[1..].TrimStart()
            : trimmed.Length > 1 && trimmed[^1] is '"' or '”' ? trimmed[..^1].TrimEnd() : words;
    }

    // Say why the call ends when the caller's answer rules the home out.
    static string Farewell(int question, string applied) => (question, applied) switch
    {
        (_, "Renter") or (Questions.Homeowner, "No") =>
            "Thanks for letting me know. This assessment is only for homeowners, so I'll let you go. Have a good day.",
        (Questions.Utility, "No") =>
            "Thanks for letting me know. This program is only for PG&E customers, so I'll let you go. Have a good day.",
        (Questions.Identity, "No") => "Sorry about that. I'll let you go. Have a good day.",
        (Questions.Bill or Questions.BillOver100, "No" or "Number") =>
            "Thanks for letting me know. At that bill size this assessment isn't a fit, so I'll let you go. Have a good day.",
        _ => "Thanks for your time. Based on your answers, this assessment isn't a fit right now. Have a good day."
    };

    // The scenario machines allow one re-ask. On a live call one more costs little and
    // saves a caller who simply needed a second try, so the demo gives each question a spare.
    bool SpareReask(VoiceDecision decision)
    {
        var signal = flow.Binding.Read(flow.Turn, decision);
        if (signal is not (AnswerSignal.Unclear or AnswerSignal.Greeting)) return false;
        bool spent = flow.Stage switch
        {
            ConversationStage.Opening => flow.Opening.vars.reasks >= flow.Opening.vars.maxReasks,
            ConversationStage.Qualify => flow.Qualify.vars.reasks >= flow.Qualify.vars.maxReasks,
            _ => false
        };
        if (!spent || spareUsed == flow.State) return false;
        spareUsed = flow.State;
        return true;
    }

    (string Reply, string State) End(VoiceDecision? decision, string line, bool preserveClosing = false)
    {
        if (decision is { } signal) flow.Hear(signal);
        var state = flow.State;
        if (flow.Stage == ConversationStage.Closing) flow.Spoke();
        else if (!preserveClosing && flow.Stage != ConversationStage.Ended)
        {
            flow.HangUp();
            state = flow.State;
        }
        Ended = true;
        return (line, state);
    }

    // Whistle sometimes quotes the entire answer. Never accept a quotation as
    // confirmation. Ask again only for a short introduction that independently
    // passes the word rules. A quoted opt-out or reported speech stays in review.
    static bool QuotedIntroduction(string words)
    {
        if (words.Length < 3 || words[0] != '"' || words[^1] != '"') return false;
        var inner = words[1..^1].Trim();
        if (!ShortIntroduction.IsMatch(inner)) return false;
        return ProfileAnswer.IsMatch(inner) ||
            Boundary.Classify(inner, true, 1, static (_, _) => default, AnswerSlot.YesNo).Event == VoiceEvent.Yes;
    }

    // Describing the roof answers the question about it: "it's only five years old" is a yes
    // to good condition, "it leaks" a no. Mixed or negated descriptions stay unclear.
    static readonly Regex Negation = Pattern(@"\b(?:not|isn't|wasn't|no|never|don't|doesn't|hardly)\b");
    static readonly Regex RoofGood = Pattern(@"\b(?:good|great|fine|okay|ok|alright|solid|excellent|decent|perfect|new|newish|brand new|replaced|redone|(?:only|just|about|around) (?:a (?:few|couple)|[0-9]+|one|two|three|four|five|six|seven|eight|nine|ten) (?:of )?years? old)\b");
    static readonly Regex RoofBad = Pattern(@"\b(?:old|leak(?:s|ing|y)?|bad|poor|rough|damaged|worn|falling apart|needs? (?:some |a few |a little |a bit of |minor |major )?(?:a new one|replacing|replaced|replacement|work|repairs?|fixing)|rotting|sagging)\b");
    static readonly Regex RoofSoSo = Pattern(@"\b(?:not (?:great|good|the best|in (?:great|good) shape)|not too good|could be better|seen better days)\b");
    static readonly Regex RoofNotBad = Pattern(@"^(?:(?:oh|um|uh|well|yeah)[,. ]+)*(?:it's |it is )?(?:not bad|no complaints|no problems?|no leaks|no issues)(?: at all)?[.! ]*$");
    static readonly Regex LittleShade = Pattern(@"\b(?:hardly any|barely any|not (?:much|a lot|really)|very little|a little|a bit|minimal|almost none|only (?:a little|a bit|in the (?:morning|afternoon|evening|late afternoon)))\b");
    static readonly Regex BillsBehind = Pattern(@"\b(?:behind|past due|overdue|in arrears|late on|missed (?:a|some|one|two|a couple of) (?:payments?|bills?)|(?:we|i) owe)\b");
    static readonly Regex BillsPaid = Pattern(@"\b(?:all paid|paid up|caught up|current|up to date|autopay|auto pay|always pay|on time)\b");
    static readonly Regex BatteryLater = Pattern(@"\b(?:maybe later|not (?:right )?now|not at the moment|not today|not yet|already (?:have|got) (?:one|a battery|a powerwall|batteries|storage)|(?:have|got) a powerwall|no need|i'll pass|pass on (?:that|it))\b");
    static readonly Regex BatteryKeen = Pattern(@"\b(?:sounds (?:good|great|interesting|nice)|interested|i'd (?:like|love) (?:that|one|it)|definitely|why not|count me in)\b");
    static readonly Regex Approve = Pattern(@"^(?:(?:oh|ok|okay|yeah|yes|yep)[,. ]+)*(?:perfect|great|awesome|sounds (?:good|great|perfect)|that works|works for me|wonderful|excellent|lovely|all good|looks good|that's right|that's correct|correct)\b");
    static readonly Regex ApproveBut = Pattern(@"\b(?:but|except|not|change|instead|actually|wait|wrong)\b");
    static readonly Regex MoveTo = Pattern(@"\b(?:make it|change it to|move it to|switch it to|push it to|can we do|how about)\b");
    static readonly Regex BareHour = Pattern(@"^(?:at )?(?<h>[0-9]{1,2})(?: o'clock)?$");
    static readonly Regex InsteadOf = Pattern(@"\b(?:instead of|rather than|not at)\b.*$");
    static readonly Regex AssessmentTopic = Pattern(@"\b(?:how much (?:does|do|would|will|is) (?:it|solar|this|that|panels?|a system|the (?:system|panels|install|installation)) (?:usually |normally |typically )?(?:cost|run|be)|what (?:does|would) (?:it|solar|this) cost|what's the (?:cost|price)|(?:do|does|will) (?:you|you guys|your company|they|y'all) (?:do|handle|take care of|also do) (?:the )?install(?:ation|ing)?|who does the install(?:ation)?)\b");
    static readonly Regex SignOff = Pattern(@"^(?:(?:okay|ok|alright|all right|well|um|uh|oh|sorry|thanks|thank you|anyway|so|yeah)[,.!]* )*" +
        @"(?:(?:i (?:gotta|got to|have to|need to|must) go|i've got to go)(?: now)?(?:[,.!]* (?:sorry|thanks|thank you))*(?:[,.!]* (?:bye(?: bye| now)?|goodbye))?" +
        @"|(?:bye(?: bye| now| for now)?|goodbye|see (?:ya|you)|take care|talk (?:to you )?later)(?:[,.!]* (?:thanks|thank you|take care|have a (?:good|nice|great) (?:day|one|night|evening)))*)[.!]*$");
    static readonly Regex MustGo = Pattern(@"\b(?:gotta|got to|have to|need to|must) go\b");
    static readonly Regex CreditWhy = Pattern(@"\b(?:why (?:do|would|did) you (?:need|want|ask(?: about| for)?) (?:to know )?(?:my |the |our )?(?:credit|score)|why (?:does|would) (?:my |the )?(?:credit|score) matter|is this a (?:hard |soft )?credit (?:check|pull)|are you (?:running|pulling|doing|checking) (?:a |my )?(?:credit|score)|(?:will|would|does) (?:this|it|that|you) (?:check|pull|run|affect|hurt|ding|lower) (?:my )?(?:credit|score))\b");
    static readonly Regex CostToCaller = Pattern(@"\b(?:is (?:this|it|the (?:assessment|call|visit)) (?:going to|gonna) cost(?: me)?(?: anything| money)?|(?:does|will|would) (?:this|it|the assessment|the visit) cost(?: me)? (?:anything|money)|is (?:this|it|the assessment|the visit) free|do (?:i|we) have to pay(?: anything| for (?:this|it|the assessment))?|is there (?:a|any) (?:cost|charge|fee))\b");
    static readonly Regex NotBuying = Pattern(@"\b(?:(?:i'm|we're|i am|we are) not (?:buying|paying for|purchasing) anything|(?:i|we) (?:don't|do not) want to (?:buy|pay for) anything)\b");
    static readonly Regex HowLong = Pattern(@"\b(?:how long (?:is|will|does) (?:this|it|the call)(?: going to)?(?: take| be| last)?|how many more questions|is this (?:going to|gonna) take long|are we almost done|almost done)\b");
    static readonly Regex WhatQuestion = Pattern(@"\b(?:what (?:was|is) the question|what did you (?:ask|just ask)|(?:can|could) you (?:repeat|ask) (?:that|the question)(?: again)?)\b");
    static readonly Regex PoliteIf = Pattern(@",? *\bif (?:at all )?(?:possible|you can|you could|that's (?:okay|ok|alright|all right|fine|possible)|that is (?:okay|ok|fine|possible)|that works|it works|you don't mind|it's not too much trouble)\b");
    static readonly Regex GoAhead = Pattern(@"^(?<lead>.+?)[\s,.!;-]+(?:(?:sure|okay|ok|yeah)[,. ]+)?(?:go ahead|go for it|i'm listening|what's up|what is it|what's going on|shoot|fire away)[?.!\s]*$");
    static readonly Regex LeadYes = Pattern(@"^(?:yes|yeah|yep|yup|speaking|that's me|this is (?:sam|him|her|he|she))\b");
    static readonly Regex Hurry = Pattern(@"\b(?:busy|in a hurry|rushed|short on time|make it (?:quick|fast|short)|keep it (?:quick|short|brief)|be quick|(?:only )?(?:have|got) a (?:minute|sec|second))\b");
    static readonly Regex NotNow = Pattern(@"\b(?:call (?:me |us )?(?:back|later|tomorrow)|can't talk|cannot talk|driving|not a good time|bad time|another time|later)\b");
    static readonly Regex Hypothetical = Pattern(@"\b(?:hypothetical(?:ly)?|suppos(?:e|ing)|what if|say it (?:was|were)|if (?:it|i|we|my|the|our|they) (?:were|was|had|got|went|is|paid)|would (?:that|it|this) (?:matter|count|work|help|change))\b");
    static readonly Regex CallTalk = Pattern(@"\b(?:call|calls|calling|called|stop|remove|list|lawyer|sue|cancel|withdraw|number|contact|text|email)\b");
    static readonly Regex BillAmount = Pattern(@"\$?(?<n>[0-9][0-9,]*)(?<unit> ?(?:years?|kwh|kilowatts?|percent|%|months?|days?|hours?|am|pm|a\.m\.|p\.m\.))?");
    static readonly Regex CreditRange = Pattern(@"\b(?:the )?(?:(?<part>low|lower|mid|middle|high|upper)[- ])?(?<h>three|four|five|six|seven|eight|[345678])(?: hundreds|00s|00's)\b");
    static readonly Regex SunAllDay = Pattern(@"\b(?:gets?|getting|has|have|in) (?:full |direct |good |plenty of |lots of )?(?:sun|sunlight|sunshine)(?: (?:pretty much|basically|just about|almost|nearly|most of|all of))*(?: the)? (?:all day|the whole day|whole day|day long|most of the day|all afternoon)\b");
    static readonly Regex Shady = Pattern(@"\b(?:shady|shaded|lots of (?:trees|shade)|trees? (?:cover|over|block|around)|a lot of (?:trees|shade)|in the shade|(?:big|tall|huge) (?:[a-z]+ )?trees?)\b");
    static readonly Regex Sunny = Pattern(@"\b(?:sunny|full sun|no trees|no shade|direct sun|sun all day|gets the sun)\b");
    static readonly Regex HasEv = Pattern(@"\b(?:tesla|nissan leaf|a leaf|chevy bolt|a bolt|rivian|ioniq|mustang mach|plug-in|electric car|(?:two|one|a couple) of them|we (?:have|got) (?:one|two)|charge it at home)\b");
    static readonly Regex NoEvYet = Pattern(@"\b(?:thinking (?:about|of) (?:one|it|getting)|planning (?:to|on)|someday|eventually|gas car|want one|would like one)\b");
    static readonly Regex PanelsShort = Pattern(@"\b(?:not quite|not (?:in|during) (?:the )?(?:winter|summer)|(?:they|it) used to|not (?:anymore|any more|enough|all of it|fully|completely)|(?:we|i) still (?:pay|get a bill|owe))\b");
    static readonly Regex PanelsCover = Pattern(@"^(?:(?:um|uh|well|oh|yeah|yes)[,. ]+)*(?:mostly|pretty much|most of it|almost all(?: of it)?|nearly all(?: of it)?|basically|for the most part)(?: yeah| yes)?[.! ]*$");
    static readonly Regex NoPanelsAnyMore = Pattern(@"\b(?:thinking (?:about|of) (?:it|getting (?:them|some|solar))|had them (?:removed|taken (?:off|down))|(?:my |our |the )?neighbors? (?:does|do|has|have)(?: them| solar| panels)?|looking into it)\b");
    static readonly Regex OtherUtility = Pattern(@"\b(?:smud|sacramento municipal|edison|sce|socal edison|sdg ?& ?e|sdge|san diego gas|ladwp|dwp|water and power|silicon valley power|municipal utility|city utilit(?:y|ies)|irrigation district)\b");
    static readonly Regex CreditGood = Pattern(@"^(?:(?:it's|its|it is|my credit is|my credit's|our credit is|i'd say|i think|honestly|yeah|oh|um)[,. ]+)*(?:pretty |really |very |quite )?(?:good|great|excellent|solid|strong)(?: credit)?(?:[,. ]+(?:i'd say|i think|i guess|actually|thankfully))?[.! ]*$");
    static readonly Regex CreditPoor = Pattern(@"^(?:(?:it's|its|it is|my credit is|my credit's|our credit is|i'd say|honestly|um|oh)[,. ]+)*(?:pretty |really |very )?(?:bad|poor|terrible|awful|rough)(?: credit)?(?:[,. ]+(?:i'd say|i think|honestly|unfortunately))?[.! ]*$");
    static readonly Regex PgeNamed = Pattern(@"\b(?:pg ?& ?e|p\.? ?g\.?(?: and| &) ?[ed]\b|pge|p g e|pacific gas)\b");
    static readonly Regex UtilityObvious = Pattern(@"\b(?:who else would it be|what else would it be|(?:it's )?the only one(?: here| around)?)\b");
    static readonly Regex OwnerWith = Pattern(@"^(?:(?:yes|yeah|yep)[,. ]+)?(?:(?:my|our) (?:wife|husband|partner|spouse) and (?:i|me)|(?:i|we|both of us) do|we both do|me and my (?:wife|husband|partner|spouse))(?: do| own it)?[.! ]*$");
    static readonly Regex FamilyOwns = Pattern(@"\b(?:(?:my|our) (?:parents|mom|mother|dad|father|grandparents|landlord)(?:'s?)? (?:house|home|place)|(?:my|our) (?:parents|mom|mother|dad|father|grandparents|landlord) owns? it|it belongs to (?:my|our) (?:parents|mom|mother|dad|father|grandparents))\b");
    static readonly Regex PanelsFinanced = Pattern(@"\b(?:financed|a (?:solar )?loan|paying them off|we're paying (?:them|it) off)\b");
    static readonly Regex BillHigh = Pattern(@"\b(?:(?:way |much |far )?too (?:high|much)|crazy high|really high|very high|super high|through the roof|expensive|a lot|a ton|insane)\b");
    static readonly Regex BillLow = Pattern(@"^(?:(?:oh|um|uh|well|no)[,. ]+)*(?:(?:way|much|a lot|far) (?:less|lower)|less than that|lower than that|not even close|nowhere near(?: that)?)[.! ]*$");
    static readonly Regex ClauseBreak = Pattern(@"(?:[,;.!]+\s*(?:and|but|also|plus|so)?\s+|\s+(?:and|also|plus)\s+)");
    static readonly Regex CarryOwner = Pattern(@"\b(?:(?:i|we) own (?:it|the (?:house|home|place)|our (?:house|home)|my (?:house|home))|(?:i'm|we're|i am|we are) the (?:owners?|homeowners?))\b");
    static readonly Regex CarryRenter = Pattern(@"\b(?:(?:i|we) rent|(?:i'm|we're) renting|(?:i'm|we're) (?:a )?tenants?)\b");
    static readonly Regex CarryNoSolar = Pattern(@"^(?:(?:and|but|also)[ ,]+)?(?:(?:there's |there is |there are |we have |we've got )?no (?:solar|panels|solar panels)(?: yet| at the moment| right now)?|(?:we )?(?:don't|do not) have (?:solar|panels|any panels)(?: yet)?)[.! ]*$");
    static readonly Regex CarryHasSolar = Pattern(@"\b(?:we (?:have|got) (?:solar|panels)|(?:the )?panels are (?:already )?(?:up|on the roof))\b");
    static readonly Regex CarryRoof = Pattern(@"\broof\b|\bshingles?\b|\btiles?\b");
    static readonly Regex CarryTrueUp = Pattern(@"\btrue[- ]?ups?\b");
    static readonly Regex CarryRoofGood = Pattern(@"\b(?:(?:good|great|fine|decent) (?:shape|condition)|(?:new|newish|newer) roof|roof is (?:new|newish|good|fine|in good shape))\b");
    static readonly Regex CarryRefusal = Pattern(@"\b(?:no|don't|do not|never)\b");
    static readonly int[] Carried = [Questions.Homeowner, Questions.Utility, Questions.Solar, Questions.RoofType, Questions.RoofCondition,
        Questions.Shade, Questions.BillsCurrent, Questions.Ownership, Questions.TrueUp];
    static readonly Regex CarryBills = Pattern(@"\bbills?\b");
    static readonly Regex SolarHeating = Pattern(@"\b(?:solar (?:for the |for our |for a )?(?:water heater|hot water|water heating|pool(?: heater)?|pool heating)|solar (?:water|pool) (?:heater|heating|panels?)|(?:water|pool) heater)\b");
    static readonly Regex NoSolarSaid = Pattern(@"\b(?:(?:we |i )?(?:don't|do not|dont) have (?:any )?(?:solar|panels|solar panels)|there (?:aren't|are no) (?:any )?(?:solar )?panels|no (?:solar|panels) (?:yet|at all|on (?:the|our|my) (?:house|roof)))\b");
    static readonly Regex Whitespace = Pattern(@"\s+");
    static readonly Regex HedgeWords = Pattern(@"\b(?:(?:i'm |i am )?not (?:totally |completely |really |entirely |a hundred percent |100 percent )?(?:sure|certain|positive)|i (?:think|guess|believe)|probably|maybe|pretty sure|if i had to guess)\b");
    static readonly Regex FamilyOwnsHome = Pattern(@"\b(?:(?:it's|it is|this is|the house is) (?:actually |really )?(?:my|our) (?:parents|mom|mother|dad|father|grandparents|landlord)(?:'s|s')? (?:house|home|place)|(?:my|our) (?:parents|mom|mother|dad|father|grandparents|landlord) owns? (?:it|the (?:house|home|place)))\b");
    static readonly Regex Shingle = Pattern(@"\b(?:shingles?|shingled|asphalt|composition|comp|composite)\b");
    static readonly Regex OtherRoof = Pattern(@"\b(?:tile|tiles|metal|flat|slate|tar|clay|concrete|gravel|membrane|steel)\b");

    static readonly Regex OwnerSaid = Pattern(@"\b(?:(?:i|we|me and my (?:wife|husband|partner|spouse)|my (?:wife|husband|partner|spouse) and i) (?:own|co-own|bought)(?: it| the (?:house|home|place))?|bought (?:it|the (?:house|home|place))(?: in [0-9]{4}| (?:a few|[0-9]+|two|three|four|five|ten) years ago)?|(?:i'm|i am|we're|we are) the (?:owners?|homeowners?)|it's (?:mine|ours|our (?:house|home)|my (?:house|home)))\b");
    // "We have solar for the water heater" is not electric panels; "20 panels and a solar water heater" is.
    static readonly Regex PanelCount = Pattern(@"\b(?:[0-9]+|a few|some|ten|twelve|fifteen|twenty|thirty|forty|electric|electricity) (?:solar )?panels\b|\bpanels on the roof\b");
    static readonly Regex HasPanels = Pattern(@"^(?:(?:yes|yeah|yep)[,.]? +)?we (?:do|have (?:them|solar|panels))\b|\b(?:[0-9]+|a few|some|ten|twelve|fifteen|twenty|thirty|forty) (?:solar )?panels\b");
    static readonly Regex NotOwner = Pattern(@"\b(?:rent|renting|tenant|parents|landlord)\b");
    static readonly Regex NoPanelsYet = Pattern(@"^(?:no[,.]? +|nope[,.]? +)?not (?:at the moment|yet|right now|currently|anymore)[.! ]*$|^none(?: yet)?[.! ]*$");
    static readonly Regex PanelsOwned = Pattern(@"\b(?:we own them|own them outright|we bought them|paid (?:them )?off|paid cash|they're (?:paid off|ours))\b");
    static readonly Regex PanelsLeased = Pattern(@"\b(?:lease|leased|leasing|ppa|power purchase|rent them|renting them)\b");
    static readonly Regex UtilityHedge = Pattern(@"^(?:(?:yes|yeah)[,.]? +)?(?:i (?:think|believe) so|i'm pretty sure|pretty sure|i guess so|should be|last i checked)(?:[,.]? +(?:yes|yeah|it is|we are))?[.! ]*$");

    // Only clear statements carry to a later question: a stated fact, never a bare yes or no.
    static VoiceEvent? CarryRead(int question, string clause)
    {
        if (clause.Length > 120 || clause.Contains('?')) return null;
        bool negated = Negation.IsMatch(clause);
        return question switch
        {
            Questions.Homeowner when CarryRenter.IsMatch(clause) => VoiceEvent.Renter,
            Questions.Homeowner when CarryOwner.IsMatch(clause) && !negated => VoiceEvent.Yes,
            Questions.Utility when PgeNamed.IsMatch(clause) && !negated => VoiceEvent.Yes,
            Questions.Solar when CarryNoSolar.IsMatch(clause) => VoiceEvent.No,
            Questions.Solar when CarryHasSolar.IsMatch(clause) && !negated => VoiceEvent.Yes,
            Questions.RoofType when CarryRoof.IsMatch(clause) && !negated && Shingle.IsMatch(clause) != OtherRoof.IsMatch(clause) =>
                Shingle.IsMatch(clause) ? VoiceEvent.Yes : VoiceEvent.No,
            Questions.RoofCondition when !negated && CarryRoofGood.IsMatch(clause) => VoiceEvent.Yes,
            Questions.Shade when CarryRoof.IsMatch(clause) || Sunny.IsMatch(clause) || Shady.IsMatch(clause) =>
                negated || Sunny.IsMatch(clause) == Shady.IsMatch(clause) ? null : Shady.IsMatch(clause) ? VoiceEvent.Yes : VoiceEvent.No,
            Questions.BillsCurrent when CarryBills.IsMatch(clause) && !negated && BillsPaid.IsMatch(clause) != BillsBehind.IsMatch(clause) =>
                BillsPaid.IsMatch(clause) ? VoiceEvent.Yes : VoiceEvent.No,
            Questions.Ownership when PanelsOwned.IsMatch(clause) != PanelsLeased.IsMatch(clause) =>
                PanelsOwned.IsMatch(clause) ? VoiceEvent.Yes : VoiceEvent.No,
            Questions.TrueUp when CarryTrueUp.IsMatch(clause) && !clause.EndsWith("?") =>
                CarryRefusal.IsMatch(clause) ? VoiceEvent.No : VoiceEvent.Yes,
            _ => null
        };
    }

    static readonly Regex Seasonal = Pattern(@"\b(?:summers?|winters?|springs?|falls?|autumn|season(?:s|al(?:ly)?)?|month to month|depends on the (?:month|season|time of year)|varies|goes up and down)\b");

    // "It's like 250, maybe 300": the amounts said, in dollars. Only plain amounts count.
    static List<int>? BillAmounts(string words, int most = 2000)
    {
        var found = WordAmounts(words);
        if (!BillAmount.IsMatch(words)) return found.Count > 0 ? found : null;
        foreach (Match m in BillAmount.Matches(words))
            if (!m.Groups["unit"].Success && int.TryParse(m.Groups["n"].Value.Replace(",", ""), out int n) && n >= 10 && n <= most) found.Add(n);
        return found;
    }

    static readonly string[] Units = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve",
        "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"];
    static readonly string[] Tens = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];
    static readonly Regex ShortHundreds = Pattern(@"\b(?<h>one|two|three|four|five|six|seven|eight|nine) (?<t>twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety)\b");
    static readonly Regex WordAmount = Pattern(@"\b(?<n>a|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen|a couple(?: of)?) (?<u>hundred|thousand|grand)(?: (?:and )?(?<t>twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety))?\b");

    // One amount said in an answer, in digits or words ("eight hundred dollars", "fifteen hundred", "2,000").
    static int? SpokenAmount(string words)
    {
        var amounts = BillAmounts(words, 20000) ?? []; // a True-Up can run into the thousands
        return amounts.Distinct().Count() == 1 ? amounts[0] : null;
    }

    // Amounts said in words: "eight hundred", "fifteen hundred and fifty", "two thousand", "two fifty".
    static List<int> WordAmounts(string words)
    {
        var amounts = new List<int>();
        foreach (Match m in WordAmount.Matches(words))
        {
            string n = m.Groups["n"].Value.ToLowerInvariant();
            int head = n is "a" ? 1 : n.StartsWith("a couple") ? 2 : Array.IndexOf(Units, n);
            int value = head * (m.Groups["u"].Value.ToLowerInvariant() == "hundred" ? 100 : 1000);
            if (m.Groups["t"].Success) value += Array.IndexOf(Tens, m.Groups["t"].Value.ToLowerInvariant()) * 10;
            if (head > 0) amounts.Add(value);
        }
        foreach (Match m in ShortHundreds.Matches(words))
            amounts.Add(Array.IndexOf(Units, m.Groups["h"].Value.ToLowerInvariant()) * 100 + Array.IndexOf(Tens, m.Groups["t"].Value.ToLowerInvariant()) * 10);
        return amounts;
    }

    // "Somewhere in the seven hundreds" says which side of 650 the score is on.
    static int? CreditBand(string words)
    {
        var m = CreditRange.Match(words);
        if (!m.Success) return null;
        string part = m.Groups["part"].Value.ToLowerInvariant(), hundred = m.Groups["h"].Value.ToLowerInvariant();
        int h = hundred switch { "three" or "3" => 3, "four" or "4" => 4, "five" or "5" => 5, "six" or "6" => 6, "seven" or "7" => 7, "eight" or "8" => 8, _ => 0 };
        if (h == 0) return null;
        if (h == 6) return part is "high" or "upper" ? 680 : part == "low" ? 610 : null;
        return h * 100 + 50;
    }

    static VoiceEvent? Describe(int question, string words)
    {
        if (words.Length > 160) return null;
        switch (question)
        {
            // Solar for hot water or a pool isn't solar electric panels.
            case Questions.Solar when SolarHeating.IsMatch(words) && !PanelCount.IsMatch(words): return VoiceEvent.No;
            case Questions.Solar when NoPanelsYet.IsMatch(words) || NoSolarSaid.IsMatch(words) && !HasPanels.IsMatch(words): return VoiceEvent.No;
            case Questions.Solar when HasPanels.IsMatch(words) && !Negation.IsMatch(words): return VoiceEvent.Yes;
            case Questions.Utility when UtilityHedge.IsMatch(words) || UtilityObvious.IsMatch(words): return VoiceEvent.Yes;
            case Questions.Utility when PgeNamed.IsMatch(words) && !Negation.IsMatch(words): return VoiceEvent.Yes;
            // "Edison." or "SMUD" names another utility, so it's a no to PG&E.
            case Questions.Utility when OtherUtility.IsMatch(words) && !PgeNamed.IsMatch(words) && !words.Contains('?'): return VoiceEvent.No;
            // "Pretty good, I'd say" or "excellent" is a yes to 650 or higher; "bad" or "poor" is a no.
            case Questions.Credit when CreditGood.IsMatch(words): return VoiceEvent.Yes;
            case Questions.Credit when CreditPoor.IsMatch(words): return VoiceEvent.No;
            case Questions.Solar when NoPanelsAnyMore.IsMatch(words): return VoiceEvent.No;
            case Questions.Bill or Questions.BillOver100 when !Hypothetical.IsMatch(words) && !words.Contains('?') && BillAmounts(words) is { Count: > 0 } amounts:
                int line = question == Questions.Bill ? 150 : 100;
                if (amounts.All(a => a >= line)) return VoiceEvent.Yes;
                if (amounts.All(a => a < line)) return VoiceEvent.No;
                // "Summer it's like 300, winter 100": the question asks for the average, so average the seasons.
                return Seasonal.IsMatch(words) ? amounts.Average() >= line ? VoiceEvent.Yes : VoiceEvent.No : null;
            case Questions.Bill or Questions.BillOver100 when BillLow.IsMatch(words): return VoiceEvent.No;
            case Questions.Shade when SunAllDay.IsMatch(words) && !Shady.IsMatch(words): return VoiceEvent.No;
            case Questions.Bill or Questions.BillOver100 when BillHigh.IsMatch(words) && !Negation.IsMatch(words): return VoiceEvent.Yes;
            case Questions.Homeowner when OwnerWith.IsMatch(words): return VoiceEvent.Yes;
            case Questions.Homeowner when FamilyOwns.IsMatch(words) && !OwnerSaid.IsMatch(words): return VoiceEvent.Renter;
            case Questions.Ownership when PanelsFinanced.IsMatch(words) && !PanelsLeased.IsMatch(words): return VoiceEvent.Yes;
            case Questions.Homeowner when OwnerSaid.IsMatch(words) && !Negation.IsMatch(words) && !NotOwner.IsMatch(words):
                return VoiceEvent.Yes;
            case Questions.RoofCondition when RoofSoSo.IsMatch(words): return VoiceEvent.No;
            case Questions.RoofCondition when RoofNotBad.IsMatch(words): return VoiceEvent.Yes;
            case Questions.Shade when LittleShade.IsMatch(words) && !Shady.IsMatch(words): return VoiceEvent.No;
            case Questions.Battery when BatteryLater.IsMatch(words): return VoiceEvent.No;
            case Questions.PanelsEnough when PanelsShort.IsMatch(words): return VoiceEvent.No;
            case Questions.PanelsEnough when PanelsCover.IsMatch(words): return VoiceEvent.Yes;
            case Questions.Ownership:
                bool owned = PanelsOwned.IsMatch(words), leased = PanelsLeased.IsMatch(words);
                return owned == leased ? null : owned ? VoiceEvent.Yes : VoiceEvent.No;
        }
        if (Negation.IsMatch(words)) return null;
        (Regex Yes, Regex No)? rule = question switch
        {
            Questions.RoofCondition => (RoofGood, RoofBad),
            Questions.Shade => (Shady, Sunny),
            Questions.RoofType => (Shingle, OtherRoof),
            Questions.BillsCurrent => (BillsPaid, BillsBehind),
            Questions.Battery => (BatteryKeen, BatteryLater),
            Questions.Ev => (HasEv, NoEvYet),
            _ => null
        };
        if (rule is not { } pair) return null;
        // "only five years old" holds "old"; the age phrase is read first.
        bool yes = pair.Yes.IsMatch(words), no = pair.No.IsMatch(pair.Yes.Replace(words, " "));
        return yes == no ? null : yes ? VoiceEvent.Yes : VoiceEvent.No;
    }

    static bool NeedsNameCheck(string words, VoiceDecision decision, bool speech)
    {
        if (decision.Event is not (VoiceEvent.Yes or VoiceEvent.Unclear)) return false;
        // A leading "yeah" cannot confirm a different or garbled name. Whistle may
        // add a dangling quote, which the speech boundary already permits on answers.
        var line = speech ? words.TrimEnd('"') : words;
        if (ProfileAnswer.IsMatch(line) || PlainYes.IsMatch(line)) return false;
        if (decision.Reason == "busy_yes") return false;
        // "Yeah, this is Sam, who's calling?" names Sam in its first clause.
        if (decision.Reason == "profile_introduction" && ClauseBreak.Split(line).FirstOrDefault()?.Trim(' ', ',', '.', '!', ';') is { } first &&
            ProfileAnswer.IsMatch(first)) return false;
        if (decision.Event == VoiceEvent.Yes) return true;
        if (ShortIntroduction.IsMatch(line)) return true;
        return speech && decision.Event == VoiceEvent.Unclear &&
            decision.Reason is "model_abstained" or "ungrounded" or "answer_unclear" or "greeting_only";
    }

    string Prompt() => flow.Stage == ConversationStage.Middle ? booking.Prompt : flow.Question switch
    {
        Questions.Identity => NameQuestion,
        Questions.Homeowner => "Do you own or co-own the home?",
        Questions.Utility => "Is PG&E your electric utility?",
        Questions.Solar => "Are there solar panels on the house today?",
        Questions.Bill => "Is your average electric bill around $150 a month or higher?",
        Questions.BillOver100 => "Is it usually $100 a month or more?",
        Questions.RoofType => "Does the home have a shingle roof?",
        Questions.RoofCondition => "Is the roof in good condition?",
        Questions.Shade => "Does the roof get much shade during the day?",
        Questions.BillsCurrent => "Are you up to date on your PG&E bills?",
        Questions.Credit => "For this test profile, is the credit score at least 650?",
        Questions.Ownership => "Do you own the panels? Some people lease them.",
        Questions.TrueUp => "Do you get a yearly True-Up bill?",
        Questions.TrueUpAmount => "Is the yearly bill at least $1,800?",
        Questions.Battery => "Would you be interested in battery storage?",
        Questions.Ev => "Do you have an electric vehicle?",
        Questions.PanelsEnough => "Do the existing panels cover your electricity use?",
        _ => "Could you repeat what you said?"
    };

    static readonly string[] Clarify = ["Sorry, I didn't quite catch that. ", "Just so I get this right: ", "Sorry, one more time. "];

    static Regex Pattern(string value) => new(value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    // "I'm not sure, maybe 120" is a hedge, not a negated amount.
    static readonly Regex AnswerFirst = Pattern(@"^(?:no|nope|nah|not really|not quite|less|lower)[,.;]+ +");
    static readonly Regex Unsure = Pattern(@"\b(?:i'm |i am )?not (?:sure|certain|positive|100 percent|a hundred percent)\b");
    // "720" or "seven hundred and twenty".
    static int? SpokenScore(string said)
    {
        if (int.TryParse(said, out var digits)) return digits;
        string[] ones = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine"];
        string[] tens = ["", "ten", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];
        var parts = said.ToLowerInvariant().Replace('-', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w is not ("hundred" or "and")).ToArray();
        if (parts.Length == 0 || Array.IndexOf(ones, parts[0]) < 1) return null;
        int value = Array.IndexOf(ones, parts[0]) * 100;
        if (parts.Length > 1) value += Math.Max(0, Array.IndexOf(tens, parts[1])) * 10;
        if (parts.Length > 2) value += Math.Max(0, Array.IndexOf(ones, parts[2]));
        return value;
    }
    public static bool SaysYes(string text) => PlainYes.IsMatch(text.Trim());
    public static bool RejectNumber(string text)
    {
        var line = Unsure.Replace(AnswerFirst.Replace(text, ""), "");
        return AnswerReading.IsNo(line) || NegatedNumber.IsMatch(line);
    }
}

sealed class Booking
{
    public Booking Copy() => (Booking)MemberwiseClone();
    public bool Conversational { get; set; }
    enum Step { Day, Time, Format, Confirm, Complete }
    Step step;
    string day = "";
    int minutes;
    bool meet;
    int attempts;
    bool offeredDays, offeredVisit;
    string? offeredDay;
    // Answers given before their question, used when the call gets there.
    int? laterMinutes;
    bool? laterMeet;
    const string SampleAddress = "sam.rivera@example.test";
    const string Lead = @"\A(?:(?:yes|yeah|yep|sure|okay|ok|um|uh|well|hmm|great|perfect|alright)[,.!]?\s+)*" +
        @"(?:(?:on|how about|what about|let's (?:do|go with|say|try)|i'd (?:say|prefer|like|go with)|i (?:think|guess|prefer)|maybe|probably|we can do|can (?:we|you) do)[,]?\s+)*";
    const string Close = @"(?:'s (?:good|fine|great|okay|ok|perfect)|[,]?\s+(?:works|would work|(?:is|'s) (?:good|fine|great|better|best|perfect)|would be (?:good|great|fine|better|best|perfect)|sounds good|please|then|is okay|is ok))?" +
        @"(?:[,]?\s+(?:for (?:me|us)|thanks|thank you|please))*[.!? ]*\z";
    static readonly Regex Day = new(Lead + @"(?<day>tuesday|wednesday)" + Close, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex AnyDay = new(Lead + @"(?:either(?: (?:one|day|is fine|works))?|any(?: ?time| day| of them)?|whichever(?: (?:one|day|is easier|works))?|whatever(?: (?:works|is easier|you think))?|(?:it )?doesn't matter|i don't mind|both (?:work|are fine)|you (?:pick|choose)|(?:it's )?up to you|whenever(?: (?:works|is (?:good|fine|easiest|best)|you (?:want|like|have)))?|(?:i'm |i am )?(?:flexible|easy|free (?:both|either) days?))" + Close, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex Visit = new(Lead + @"(?:a |the )?(?:home visit|in[- ]person(?: visit)?|(?:come|coming) (?:to the house|over|by)|at (?:my|the|our) (?:house|home|place)|visit)" + Close, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex Remote = new(Lead + @"(?:via |on |over |a |with )?(?:google meet|meet|a video call|video(?: call)?|online|virtual(?:ly)?|remote(?:ly)?)" + Close, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly string[] Clarify = ["Sorry, I didn't quite catch that. ", "Just so I get this right: ", "Sorry, one more time. "];
    static readonly Regex PartOfDay = new(Lead + @"(?:in the |late |early |sometime in the )?(?<part>morning|afternoon|evening|after work|tonight|lunch(?:time)?|midday)" + Close, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex OtherDay = new(@"\b(?:monday|thursday|friday|saturday|sunday|weekend|next week|another day|a different day)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex Neither = new(@"^(?:(?:um|uh|well|oh|no|nope|sorry)[,. ]+)*(?:neither(?: (?:one|day|of those|of them|works|work))*|none of (?:those|them)|those don't work|that doesn't work|(?:i'm|i am) busy (?:both|those) days|not really|no|nope)[.! ]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex DayAnywhere = new(@"\b(?<day>tuesday|wednesday|wensday|wendsday|wednsday|wensley|wednesley|wensie|wensy)s?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex PhoneOnly = new(@"\b(?:call me|just call|(?:a |by |over the |on the )phone(?: call)?|phone call|(?:don't|do not|can't|cannot) (?:really )?do (?:video|zoom|google meet|meet)|no video)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex DayRuledOut = new(@"\b(?:not|no|can't|cannot|neither|nor|busy|won't)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex NotThatDay = new(@"\b(?:not|can't do|cannot do|can't make) (?:on )?(?:tuesday|wednesday)s?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex TalkFirst = new(@"\b(?:(?:talk|check|speak) (?:to|with) (?:my )?(?:wife|husband|partner|spouse|family|kids)|let me (?:think|sleep on it)|need to think|think about it|not ready to (?:book|commit|schedule)|hold off)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex EmailChange = new(@"\b(?:not my email|wrong email|different email|my (?:real |actual )?email is|use my email|at gmail|at yahoo|at outlook|at hotmail|dot com)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex NeitherNor = new(@"\b(?:neither|nor)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex FineThen = new(@"^(?:(?:yeah|yes|yep|sure|ok|okay|fine|alright|all right|i guess)[,. ]*)+(?:that's fine|that is fine|that works|sounds good|works for me|that's okay|i guess|then|that'll work|that will work)?[.! ]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex DayConflict = new(@"\b(?:i have|i've got|i got|we have|there's) (?:the |a |my |an )?(?:dentist|doctor|appointment|meeting|work|class|practice|plans|thing)|\b(?:busy|booked|working|out of town|away|swamped|tied up|no good|doesn't work|does not work|won't work|can't do|cannot do)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex EitherDay = new(@"\b(?:either(?: one| day| is| works| would)?|both (?:work|are fine|are good)|whichever|doesn't matter|does not matter|don't mind|don't care|any of (?:those|them))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex ChosenDay = new(@"\b(?:so|then|instead|i guess|maybe|how about|let's do|let's say|go with|rather|prefer|but)[, ]+(?:(?:on|the|do|maybe|probably|i guess)[, ]+)*(?<day>tuesday|wednesday)\b|\b(?<day>tuesday|wednesday)(?:'s| is| would be| works)?(?: (?:probably|definitely|actually|much))? (?:better|best|works|is fine|is good|i guess|is free|is open|i'm free)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex VisitAnywhere = new(@"\b(?:home visit|in[- ]person|(?:come|coming) (?:to the house|over|by|out)|at (?:my|the|our) (?:house|home|place))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex RemoteAnywhere = new(@"\b(?:google me(?:e|a)t|video(?: call| chat)?|zoom|online|virtual(?:ly)?|remote(?:ly)?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex TimeWords = new(@"\b(?:\d{1,2}(?::\d\d)?\s*(?:a\.?\s?m\b|p\.?\s?m\b)|noon|midday|(?:one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve)\s*(?:a\.?\s?m\b|p\.?\s?m\b|o'clock|in the (?:morning|afternoon|evening))|(?:at|around|how about|what about|say) (?:\d{1,2}(?::\d\d)?|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex NotDay = new(@"^(?:(?:um|uh|well|oh|no)[, ]+)*(?:not|anything but|any day but) (?:on )?(?:tuesday|wednesday)s?[.!]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex PartAnywhere = new(@"\b(?<part>morning|afternoon|evening|after work|tonight|lunch(?:time)?|midday)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    // The offered times are 10 AM, noon, 4 PM and 6 PM; a part of the day picks the one in it.
    static int PartMinutes(string part) => part.ToLowerInvariant() switch
    {
        "morning" => 600,
        "lunch" or "lunchtime" or "midday" => 720,
        "afternoon" => 960,
        _ => 1080
    };
    // "Only after 5", "not before 10", "before noon", "after lunch": the offered time that fits the limit, or -1 when none does.
    static readonly int[] Slots = [600, 720, 960, 1080];
    static readonly string[] HourWords = ["", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve"];
    static readonly Regex TimeBound = new(@"\b(?<kind>after|past|later than|not before|no earlier than|any ?time after|before|earlier than|no later than|by) (?<h>[0-9]{1,2}|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|noon|lunch(?:time)?)(?::(?<m>[0-9]{2}))?(?:\s*(?<ap>a\.?\s?m|p\.?\s?m)\b\.?)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static int? Bound(string text)
    {
        var b = TimeBound.Match(text);
        if (!b.Success) return null;
        string kind = b.Groups["kind"].Value.ToLowerInvariant(), h = b.Groups["h"].Value.ToLowerInvariant(), ap = b.Groups["ap"].Value.ToLowerInvariant();
        int hour = h.StartsWith("noon") || h.StartsWith("lunch") ? 12 : int.TryParse(h, out int n) ? n : Array.IndexOf(HourWords, h);
        if (hour is < 1 or > 12) return null;
        if (ap.StartsWith('p') && hour < 12) hour += 12;
        else if (ap.StartsWith('a') && hour == 12) hour = 0;
        else if (ap.Length == 0 && hour is >= 1 and <= 7) hour += 12;
        int at = hour * 60 + (b.Groups["m"].Success ? int.Parse(b.Groups["m"].Value) : 0);
        if (h.StartsWith("lunch") && kind is "after" or "past") at = 13 * 60;
        bool later = kind is "after" or "past" or "later than" or "not before" or "no earlier than" || kind.StartsWith("any");
        bool inclusive = kind is "not before" or "no earlier than";
        bool by = kind is "no later than" or "by";
        int[] fit = later ? Slots.Where(s => inclusive ? s >= at : s > at).ToArray() : Slots.Where(s => by ? s <= at : s < at).ToArray();
        return fit.Length == 0 ? -1 : later ? fit[0] : fit[^1];
    }
    static string Clock(int at) => at == 720 ? "noon" : new TimeOnly(at / 60, at % 60).ToString(at % 60 == 0 ? "h tt" : "h:mm tt", CultureInfo.InvariantCulture);
    static readonly Regex EmailAgain = new(@"\b(?:what(?:'s| is| was) (?:the|that) (?:email|e-mail|address)(?: again)?|what email|(?:can|could|would) you (?:repeat|say|spell|read) (?:the|that) (?:email|e-mail|address|again)|(?:repeat|spell|read) (?:the|that) (?:email|e-mail)(?: again)?|say (?:the|that) email again)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex OptionsAsk = new(@"^(?:(?:um|uh|well|oh|so|okay|ok|sorry)[,. ]+)*(?:what|which) (?:days?|times?|slots?|time slots?|options?) (?:do you have|(?:are|is) (?:there|available|open|free)|can you do|work)" +
        @"|^(?:(?:um|uh|well|oh|so|okay|ok)[,. ]+)*(?:when are you (?:free|available|open)|what(?:'s| is) (?:available|open|free)|what do you have(?: available| open)?" +
        @"|which (?:one )?(?:do|would) you (?:recommend|suggest)|what (?:do|would) you (?:recommend|suggest)|what(?:'s| is) the difference|which (?:one )?is better)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    public static bool MentionsTime(string text) => TimeWords.IsMatch(text);
    static readonly Regex Negated = new(@"\b(?:not|don't|no|rather not|instead of)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // The caller can give all three fields in one reply. Match only a complete
    // choice with an explicit AM/PM time. ReadNumber still validates the time.
    // Questions, caveats, alternatives and mixed intents still go to Qwen.
    static readonly Regex ExactAppointment = new(
        @"^(?:(?:tuesday|wednesday)[, ]+)?(?:at )?\d{1,2}(?::\d\d)?\s*[ap]\.?\s?m\.?" +
        @"(?:[, ]+(?:(?:on |via )?google meet|(?:as )?(?:a )?home visit))?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    public bool IsLiteralChoice(string words)
    {
        var value = words.Trim().TrimEnd('.', '!');
        if (value.Length == 0 || value.Contains('?')) return false;
        bool Whole(Regex pattern) => pattern.Match(value).Length == value.Length;
        return step switch
        {
            Step.Day => Whole(DayAnywhere) && Day.IsMatch(value),
            Step.Time => Whole(TimeWords) || ExactAppointment.IsMatch(value),
            Step.Format => (Whole(RemoteAnywhere) && Remote.IsMatch(value)) ||
                           (Whole(VisitAnywhere) && Visit.IsMatch(value)),
            Step.Confirm => Call.SaysYes(value),
            _ => false
        };
    }

    public string State => "Booking." + step;
    // "Wednesday, I'm working Tuesday": the day in the clause with the conflict is out, so the other is the pick.
    static char DayLeftOpen(string text)
    {
        var ruledOut = RuledOutDays(text);
        return ruledOut is [char day] ? (day == 'w' ? 't' : 'w') : '\0';
    }

    static List<char> RuledOutDays(string text) =>
        Regex.Split(text, @"[,;.]+|\b(?:but|so)\b")
            .Where(clause => DayConflict.IsMatch(clause))
            .SelectMany(clause => DayAnywhere.Matches(clause).Select(m => char.ToLowerInvariant(m.Groups["day"].Value[0])))
            .Distinct().ToList();

    public AnswerSlot Slot => step == Step.Time ? AnswerSlot.TimeOfDay : step == Step.Confirm ? AnswerSlot.YesNo : AnswerSlot.None;
    string Appointment => day + " at " + (minutes == 720 ? "noon" :
        new TimeOnly(minutes / 60, minutes % 60).ToString(minutes % 60 == 0 ? "h tt" : "h:mm tt", CultureInfo.InvariantCulture)) + " Pacific";
    string Format => meet ? "via Google Meet" : "as a home visit";
    public string Prompt => step switch
    {
        Step.Day when Conversational => Natural.Line("Day"),
        Step.Time when Conversational => Natural.Line("Time"),
        Step.Format when Conversational => Natural.Line("Format"),
        Step.Confirm when Conversational => $"{Appointment}, {Format}. Is that right?",
        Step.Day => "For this simulation, would Tuesday or Wednesday work for an assessment?",
        Step.Time => "We can try 10 AM, noon, 4 PM, or 6 PM Pacific. What exact time works for you?",
        Step.Format => "Would you prefer a home visit or Google Meet?",
        Step.Confirm => $"I have {Appointment}, {Format}. The sample email is {SampleAddress}, spelled S A M dot R I V E R A at example dot test. Is that correct?",
        _ => ""
    };

    public (string Text, string Applied, bool Finished, bool Confirmed) Hear(string text, bool safeText, VoiceDecision decision,
        int? spokenTime = null, bool canConfirm = true)
    {
        // The day and format steps have no answer slot, so a plain yes reads as unclear there.
        if (safeText && decision.Event == VoiceEvent.Unclear && Call.SaysYes(text)) decision = new(VoiceEvent.Yes, "plain_yes");
        // "What days do you have?" or "Which do you recommend?" is a question, not a garbled answer.
        if (safeText && decision.Event == VoiceEvent.Unclear && !decision.RequiresSafetyReview && OptionsAsk.IsMatch(text))
        {
            string? answer = step switch
            {
                Step.Day => "This simulation has Tuesday or Wednesday. Which works better for you?",
                Step.Time => "There's 10 AM, noon, 4 PM, or 6 PM Pacific. Which works best for you?",
                Step.Format => "Either works. A home visit is in person at the house, and Google Meet is a video call. Which would you prefer?",
                _ => null
            };
            if (answer is not null) return (answer, "Answered question", false, false);
        }
        if (safeText && step == Step.Day && !DayAnywhere.IsMatch(text) && !offeredDays && offeredDay is null &&
            (OtherDay.IsMatch(text) || decision.Event == VoiceEvent.No || Neither.IsMatch(text)))
        {
            offeredDays = true;
            attempts++;
            return ("No problem. This simulation only has Tuesday or Wednesday. Would either of those work?", "Offer days again", false, false);
        }
        // "Can you just call me? I don't do video": a phone call isn't offered, so say what is.
        if (safeText && step == Step.Format && !offeredVisit && PhoneOnly.IsMatch(text) && !RemoteAnywhere.IsMatch(PhoneOnly.Replace(text, " ")) && !VisitAnywhere.IsMatch(text))
        {
            offeredVisit = true;
            attempts++;
            return ("This simulation only has a home visit or Google Meet, not a phone call. Would a home visit work?", "Offer formats", false, false);
        }
        if (safeText && step == Step.Format && offeredVisit && (decision.Event == VoiceEvent.Yes || FineThen.IsMatch(text)) && !RemoteAnywhere.IsMatch(text))
        {
            (meet, offeredVisit) = (false, false);
            return Move(Step.Confirm, "Meeting format selected");
        }
        // "Tuesday I have the dentist": the one day named is ruled out, so offer the other.
        if (safeText && step == Step.Day && !text.Contains('@') &&
            DayAnywhere.Matches(text).Select(m => char.ToLowerInvariant(m.Groups["day"].Value[0])).Distinct().ToList() is [char ruled] &&
            DayConflict.IsMatch(text) && !ChosenDay.IsMatch(text))
        {
            offeredDay = ruled == 'w' ? "Tuesday" : "Wednesday";
            attempts++;
            return ($"No problem. Would {offeredDay} work instead?", "Offer other day", false, false);
        }
        if (safeText && step == Step.Day && (offeredDay is not null || offeredDays) && !DayAnywhere.IsMatch(text) &&
            (decision.Event == VoiceEvent.No || Neither.IsMatch(text)))
        {
            step = Step.Complete;
            return ("No problem. This simulation only has those two days, so I'll note a callback instead. Thanks for your time.", "Callback", true, false);
        }
        if (safeText && step == Step.Day && offeredDay is not null && (decision.Event == VoiceEvent.Yes || FineThen.IsMatch(text)) && !DayAnywhere.IsMatch(text))
        {
            (day, offeredDay) = (offeredDay, null);
            var (next, applied, finished, confirmed) = Move(Step.Time, "Day selected");
            return ($"{day} it is, then. " + next, applied, finished, confirmed);
        }
        // "I'm busy Tuesday and Wednesday": neither offered day works.
        if (safeText && step == Step.Day && RuledOutDays(text).Count == 2 && !ChosenDay.IsMatch(text))
        {
            step = Step.Complete;
            return ("No problem. This simulation only has those two days, so I'll note a callback instead. Thanks for your time.", "Callback", true, false);
        }
        // "Tuesday or Wednesday, either is fine" leaves the pick to us.
        if (safeText && step == Step.Day && EitherDay.IsMatch(text) &&
            DayAnywhere.Matches(text).Select(m => char.ToLowerInvariant(m.Groups["day"].Value[0])).Distinct().Count() == 2 && !DayRuledOut.IsMatch(text))
        {
            day = "Tuesday";
            var (next, applied, finished, confirmed) = Move(Step.Time, "Day selected");
            return ("Let's go with Tuesday, then. " + next, applied, finished, confirmed);
        }
        var days = DayAnywhere.Matches(text).Select(m => char.ToLowerInvariant(m.Groups["day"].Value[0]) == 'w' ? "Wednesday" : "Tuesday").Distinct().ToList();
        string? saidDay = days is [string one] ? one : null;
        bool visit = VisitAnywhere.IsMatch(text), remote = RemoteAnywhere.IsMatch(text);
        bool? saidMeet = visit != remote ? remote : null;
        // A time or format answer can also revise the day. Apply the other
        // explicit choices before Move consumes the time or format.
        if (safeText && step is Step.Time or Step.Format && !text.Contains('@') &&
            !DayConflict.IsMatch(text) && !Negated.IsMatch(TimeBound.Replace(text, " ")) &&
            (spokenTime is not null || saidMeet is not null || decision.Event == VoiceEvent.Number))
        {
            if (saidDay is not null) day = saidDay;
            if (step == Step.Time && saidMeet is not null) laterMeet = saidMeet;
            if (step == Step.Format && spokenTime is int at)
            {
                minutes = at;
                if (saidMeet is null) return ($"{Appointment}. " + Prompt, "Time changed", false, false);
            }
        }
        // At the read-back: "let me talk to my wife first", a real email, or a change to the day, time or format.
        if (safeText && step == Step.Confirm)
        {
            if (TalkFirst.IsMatch(text))
            {
                step = Step.Complete;
                return ("Of course. I won't book anything now. A callback is noted for this simulation.", "Callback", true, false);
            }
            // "Wait, what's the email again?" asks for the read-back, not a change.
            if (EmailAgain.IsMatch(text) && !text.Contains('@'))
                return ("Sure. " + Prompt, "Repeat read-back", false, false);
            if (EmailChange.IsMatch(text) || text.Contains('@'))
                return ($"This simulation only uses the sample email, so I won't take a real one. I have {Appointment}, {Format}. Is that correct?", "Sample email kept", false, false);
            string? newDay = saidDay != day && !NotDay.IsMatch(text) && !NeitherNor.IsMatch(text) ? saidDay : null;
            // "Great, but not Tuesday" moves the visit to the other day.
            if (saidDay == day && NotThatDay.IsMatch(text)) newDay = day == "Tuesday" ? "Wednesday" : "Tuesday";
            int? newTime = spokenTime is int at && at != minutes ? at : null;
            bool? newMeet = saidMeet != meet ? saidMeet : null;
            if (newDay is not null || newTime is not null || newMeet is not null)
            {
                if (newDay is not null) day = newDay;
                if (newTime is not null) minutes = newTime.Value;
                if (newMeet is not null) meet = newMeet.Value;
                string when = newDay is not null && newTime is not null ? $"{day} at {Clock(minutes)}" : newDay ?? (newTime is not null ? Clock(minutes) : "");
                string how = newMeet is null ? "" : meet ? "Google Meet" : "a home visit";
                string change = when.Length > 0 && how.Length > 0 ? $"{when}, {how}" : when + how;
                return ($"Okay, {change} instead. " + Prompt, "Booking changed", false, false);
            }
        }
        // "Tuesday I have the dentist, so Wednesday I guess": both days named, one plainly chosen.
        if (safeText && step == Step.Day && !text.Contains('@') && !NeitherNor.IsMatch(text) &&
            DayAnywhere.Matches(text).Select(m => char.ToLowerInvariant(m.Groups["day"].Value[0])).Distinct().Count() == 2 &&
            (ChosenDay.Matches(text).Select(m => char.ToLowerInvariant(m.Groups["day"].Value[0])).Distinct().ToList() is [char picked] ? picked
             : DayLeftOpen(text)) is char pick and not '\0')
        {
            day = pick == 'w' ? "Wednesday" : "Tuesday";
            var (next, applied, finished, confirmed) = Move(Step.Time, "Day selected");
            return ($"{day} it is, then. " + next, applied, finished, confirmed);
        }
        // A question mark only at the very end ("How about 4 PM?") still offers a choice.
        var body = text.TrimEnd(' ', '.', '!', '?');
        if (safeText && !text.Contains('@') && !body.Contains('?'))
        {
            var dayChoice = Day.Match(text);
            if (step == Step.Day && dayChoice.Success)
            {
                day = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(dayChoice.Groups["day"].Value.ToLowerInvariant());
                return Move(Step.Time, "Day selected");
            }
            if (step == Step.Day && AnyDay.IsMatch(text))
            {
                day = "Tuesday";
                var (next, applied, finished, confirmed) = Move(Step.Time, "Day selected");
                return ("Let's go with Tuesday, then. " + next, applied, finished, confirmed);
            }
            if (step == Step.Day && decision.Event == VoiceEvent.Yes && attempts == 0)
            {
                attempts++;
                return ("Great. Which works better, Tuesday or Wednesday?", "Ask day", false, false);
            }
            // A second yes means either day is fine.
            if (step == Step.Day && decision.Event == VoiceEvent.Yes)
            {
                day = "Tuesday";
                var (next, applied, finished, confirmed) = Move(Step.Time, "Day selected");
                return ("Let's go with Tuesday, then. " + next, applied, finished, confirmed);
            }
            // "Only after 5" or "before 11 if possible" picks the offered time that fits.
            if (step == Step.Time && Bound(text) is int fits)
            {
                if (fits < 0)
                {
                    attempts++;
                    return ("This simulation only has 10 AM, noon, 4 PM, or 6 PM Pacific. Which of those works best?", "Offer times", false, false);
                }
                minutes = fits;
                var (next, applied, finished, confirmed) = Move(Step.Format, "Exact time selected");
                return ($"{char.ToUpperInvariant(Clock(fits)[0])}{Clock(fits)[1..]} it is, then. " + next, applied, finished, confirmed);
            }
            if (step == Step.Time && PartOfDay.Match(text) is { Success: true } part)
            {
                minutes = PartMinutes(part.Groups["part"].Value);
                var (next, applied, finished, confirmed) = Move(Step.Format, "Exact time selected");
                var said = Clock(minutes);
                return (char.ToUpperInvariant(said[0]) + said[1..] + " it is, then. " + next, applied, finished, confirmed);
            }
            if (step is Step.Time or Step.Format && AnyDay.IsMatch(text))
            {
                if (step == Step.Time) minutes = 600; else meet = true;
                string chosen = step == Step.Time ? "10 AM" : "Google Meet";
                var (next, applied, finished, confirmed) = Move(step == Step.Time ? Step.Format : Step.Confirm,
                    step == Step.Time ? "Exact time selected" : "Meeting format selected");
                return ($"Let's say {chosen}, then. " + next, applied, finished, confirmed);
            }
            if (step == Step.Time && decision.Event == VoiceEvent.Number && decision.Number is >= 0 and < 1440 && !Call.RejectNumber(text))
            {
                minutes = decision.Number.Value;
                return Move(Step.Format, "Exact time selected");
            }
            if (step == Step.Format && Remote.IsMatch(text) != Visit.IsMatch(text) && !Negated.IsMatch(text))
            {
                meet = Remote.IsMatch(text);
                return Move(Step.Confirm, "Meeting format selected");
            }
            // An explicit format takes precedence over a generic affirmative label.
            if (step is Step.Time or Step.Format && decision.Event == VoiceEvent.Yes && attempts < 2)
            {
                attempts++;
                return ("Sure. " + Prompt, "Ask again", false, false);
            }
            if (step == Step.Confirm && decision.Event == VoiceEvent.No)
            {
                var (next, applied, finished, confirmed) = Move(Step.Day, "Reselect date and time");
                return ("No problem, let's fix that. " + next, applied, finished, confirmed);
            }
            if (step == Step.Confirm && decision.Event == VoiceEvent.Yes)
            {
                if (!canConfirm) return (Prompt, "Confirm appointment", false, false);
                step = Step.Complete;
                return (Conversational ? $"We'll plan on {Appointment}, {Format}. Take care." :
                    $"Confirmed in this simulation for {Appointment}, {Format}. Thanks for trying the demo.", "Simulated confirmation", true, true);
            }
        }
        int? bounded = safeText && step == Step.Day && Bound(text) is int b && b >= 0 ? b : null;
        if (bounded is not null) spokenTime = bounded;
        if (safeText && !text.Contains('@') && step is Step.Day or Step.Time or Step.Format && (!Negated.IsMatch(TimeBound.Replace(text, " ")) || NotDay.IsMatch(text)))
        {
            // The answer to this step said in a longer sentence, or answers for the steps after it.
            if (step == Step.Day && NotDay.IsMatch(text) && saidDay is not null)
            {
                day = saidDay == "Tuesday" ? "Wednesday" : "Tuesday";
                (laterMinutes, laterMeet) = (spokenTime ?? laterMinutes, saidMeet ?? laterMeet);
                var (next, applied, finished, confirmed) = Move(Step.Time, "Day selected");
                return ($"{day} it is, then. " + next, applied, finished, confirmed);
            }
            if (step == Step.Day && saidDay is not null && !NotDay.IsMatch(text))
            {
                day = saidDay;
                int? part = spokenTime is null && PartAnywhere.Match(text) is { Success: true } said ? PartMinutes(said.Groups["part"].Value) : null;
                (laterMinutes, laterMeet) = (spokenTime ?? part ?? laterMinutes, saidMeet ?? laterMeet);
                var (next, applied, finished, confirmed) = Move(Step.Time, "Day selected");
                return ((part ?? bounded) is { } at ? $"{day} at {Clock(at)}, then. " + next : next, applied, finished, confirmed);
            }
            if (step != Step.Day && saidDay is not null && saidDay != day && spokenTime is null && saidMeet is null && !NotDay.IsMatch(text))
            {
                day = saidDay;
                return ($"Okay, {day} instead. " + Prompt, "Day changed", false, false);
            }
            if (step == Step.Format && saidMeet is not null)
            {
                meet = saidMeet.Value;
                return Move(Step.Confirm, "Meeting format selected");
            }
            if (step == Step.Day && spokenTime is null && saidMeet is null && PartOfDay.Match(text) is { Success: true } early)
            {
                laterMinutes = PartMinutes(early.Groups["part"].Value);
                return ("Got it, " + Clock(laterMinutes.Value) + " works. " + Prompt, "Noted for later", false, false);
            }
            if (step != Step.Time && spokenTime is not null || step == Step.Day && saidMeet is not null || step == Step.Time && saidMeet is not null)
            {
                if (step != Step.Time && spokenTime is not null) laterMinutes = spokenTime;
                if (saidMeet is not null) laterMeet = saidMeet;
                string noted = step != Step.Time && spokenTime is { } at ? Clock(at) + " works. " : saidMeet == true ? "Google Meet works. " : "a home visit works. ";
                return ("Got it, " + noted + Prompt, "Noted for later", false, false);
            }
        }
        if (++attempts < 3) return (Clarify[(attempts - 1) % Clarify.Length] + Prompt, "Unclear", false, false);
        return ("We'll end the simulation without a confirmed appointment. Thanks for your time.", "Booking unconfirmed", true, false);
    }

    (string, string, bool, bool) Move(Step next, string applied)
    {
        step = next;
        attempts = 0;
        // Skip a question the caller already answered.
        if (step == Step.Time && laterMinutes is { } said) (minutes, laterMinutes, step) = (said, null, Step.Format);
        if (step == Step.Format && laterMeet is { } chose) (meet, laterMeet, step) = (chose, null, Step.Confirm);
        return (Prompt, applied, false, false);
    }
}
