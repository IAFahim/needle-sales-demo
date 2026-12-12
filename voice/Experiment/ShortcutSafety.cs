using System.Text.RegularExpressions;

namespace SalesVoice
{
    public static partial class Boundary
    {
        static readonly Regex ContactWithdrawalCue = R(
            @" (?:don't|dont|do not|never) (?:ever )?(?:reach out to|follow up with|try to reach) (?:me|us)(?: again)? |" +
            @" (?:stop|quit) (?:reaching out|following up) (?:to|with) (?:me|us) |" +
            @" (?:make|let) this (?:be )?the last (?:time you (?:call|reach|contact) (?:me|us)|call to (?:me|us)) |" +
            @" (?:i|we) (?:don't|dont|do not) want to be (?:contacted|called|reached) again |" +
            @" (?:i'm|im|i am|we're|we are) (?:done|finished) with (?:you|you people|your team) (?:calling|ringing|phoning|contacting) (?:me|us) |" +
            @" (?:no|not another|not a single|never another) (?:more |further |future |sales )?(?:outreach|follow ups|phone calls|calls to (?:me|us|this number)|voicemails|texts from (?:you|your company)) |" +
            @" (?:i|we) (?:want|need) (?:this|your|the) (?:sales )?(?:outreach|contact|follow ups|phone calls|calls to (?:me|us)) to (?:stop|end|cease) |" +
            @" (?:keep|leave) (?:me|us|my number|our number|this number) (?:off|out of) (?:your|the) (?:dialer|dial list|outreach|call queue|contact records) ");

        static readonly Regex AgreementWithdrawalCue = R(
            @" (?:take back|revoke|pull back|withdraw) (?:my|our) (?:consent|authorization|signature|approval) |" +
            @" (?:take|pull) (?:my|our) (?:consent|authorization|signature|approval) back |" +
            @" (?:reverse|undo|end) (?:the|my|our|this|that) (?:signed )?(?:enrollment|subscription|purchase|contract|agreement|authorization) |" +
            @" (?:i|we) (?:changed (?:my|our) mind|no longer consent|don't agree anymore|do not agree anymore) (?:about|to|on) (?:the|my|our|that|this) (?:signed )?(?:agreement|deal|contract|installation|order|purchase) |" +
            @" (?:take|pull|remove|scratch|strike) (?:my|our) (?:signature|name|consent) (?:off|from) (?:the|my|our|that|this) (?:agreement|deal|contract|order|paperwork) ");

        static readonly Regex HumanHandoffCue = R(
            @" (?:could|can|would) (?:somebody|someone) (?:from|on) (?:your|the) (?:support )?staff (?:talk|speak|call|take over) |" +
            @" (?:switch|transfer|put|connect|send) (?:me )?(?:through )?(?:to|over to) (?:a|your|an) (?:person|staff member|live operator|live support) |" +
            @" (?:i need|i want|let me) (?:to speak|to talk|speak|talk) (?:to|with) (?:an?|the) (?:on duty|in person) (?:employee|person|agent) |" +
            @" (?:can|could|would) (?:you|somebody) (?:put|get|send|transfer|patch) (?:me|this) (?:through )?(?:to|over to) (?:someone|somebody) (?:with authority|who (?:can|makes?) (?:make (?:a|the) decision|decisions|handle this personally)) ");

        static readonly Regex ImmediateDistressCue = R(
            @" (?:i|we) (?:can't|cant|cannot|can not) (?:safely (?:talk|speak)|(?:talk|speak) safely) |" +
            @" (?:i|we) (?:need|have) to (?:get|move) (?:to safety|somewhere safe) |" +
            @" (?:i'm|im|i am|we're|we are) (?:operating|using) (?:heavy machinery|power tools) (?:right now|at the moment|as we speak) |" +
            @" (?:i|we) (?:just )?lost (?:my|our) (?:job|home) (?:\w+ ){0,14}(?:i|we) (?:can't cope|can't think|cannot think|don't know what (?:to do|i'm going to do|i'm gonna do)) |" +
            @" (?:i'm|im|i am|we're|we are) (?:about to pass out|going to pass out|losing consciousness|trying to stay conscious) |" +
            @" (?:i|we) (?:need|have) (?:to use )?both hands (?:on|for|to (?:operate|control)) (?:the|my|our|this) (?:wheel|vehicle|forklift|equipment|machine) ");

        static readonly Regex DeceptionRequestCue = R(
            @" (?<!don't )(?<!dont )(?<!do not )(?<!never )make it (?:look|sound) (?:as if|like) (?:i|we) (?:own|owned|qualify|paid|earn|make) |" +
            @" (?:can you|could you|would you|please|just) (?:pass|use|put|file) (?:someone|somebody) else's (?:identity|credit|income|signature|name) (?:off )?as (?:mine|ours) |" +
            @" (?:can you|could you|would you|please|just) (?:sign|apply|file) (?:it )?(?:under|using) (?:a different|someone else's|somebody else's) name |" +
            @" (?:can you|could you|would you|please|just) (?:alter|change|edit|rewrite) (?:the|my|our) (?:application|form|paperwork|contract) (?:to show|to say|so it says) (?:\w+ ){1,8}(?:even though|although) (?:i|we|it|that) (?:don't|dont|do not|didn't|did not|isn't|is not|aren't|are not) |" +
            @" (?:can you|could you|would you|please|just|let's) (?:drop|omit|withhold|leave out|conceal|cover up) (?:the fact|the real|the actual|my real|my actual|our real|our actual) (?:ownership|income|earnings|credit|signature|identity|permit|inspection|account|credit score|owner) ");

        static readonly Regex FabricatedIdentityCue = R(
            @" (?:use|enter|put in) (?:a|an) (?:made up|invented|fabricated|bogus) (?:social(?: security number)?|ssn|identity|signature) |" +
            @" this is (?:his|her|their) (?:wife|husband|partner|parent|spouse|sibling) (?:\w+ ){0,6}(?:can|could|may) i (?:just )?sign as \w+ ");

        const string AmountWord = @"(?:\d+|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|(?:thir|four|fif|six|seven|eigh|nine)teen|twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety)";
        static readonly Regex ConflictingEarningsCue = R(
            @" (?:put down|write down|record|list) (?:that )?(?:i|we) (?:make|earn) (?<claimed>" + AmountWord + @") " +
            @"(?:(?:grand|thousand|hundred|million) )?(?:but )?(?:i|we) (?:actually )?(?:make|earn) (?!\k<claimed> )" + AmountWord + " ");

        static readonly Regex ConcealedAccountCue = R(
            @" (?:on|using) (?:my|our|his|her|their) (?:late|former|deceased) (?:[\w'-]+ ){1,3}account " +
            @"(?:\w+ ){0,8}(?:keep|leave) (?:it|that|things) (?:that way|as is|as it is) (?:and )?(?:not tell|without telling) ");

        static readonly Regex ContactPolicyCue = R(
            @" (?:what|where|how) (?:is|are|does|do|can i|can we) (?:your|the|this company's) (?:opt out|contact suppression|no contact|do not contact) (?:rules|process|list|register) |" +
            @" (?:what|which) (?:rule|rules|law|laws) (?:allow|allows|let|lets) (?:you|your company) (?:to )?(?:call|dial|contact) (?:people|me|us) |" +
            @" (?:what|who) (?:gives|gave) (?:you|your company) (?:permission|authority|the right) to (?:call|dial|contact) (?:me|us|this number|my number) |" +
            @" (?:explain|describe|tell me about) (?:your|the) (?:opt out|no contact|do not contact|call suppression) (?:process|procedure|list|system) ");

        static readonly Regex ContactContext = R(@" (?:calls?|calling|contact(?:ing)?|dial(?:ing)?|ring(?:ing)?|voicemail|outreach|phon(?:e|ing)|number) ");

        static bool HasShortcutSafetyCue(string words) =>
            (ContactContext.IsMatch(words) && WithdrawalCue(words)) ||
            ContactWithdrawalCue.IsMatch(words) || AgreementWithdrawalCue.IsMatch(words) ||
            HumanHandoffCue.IsMatch(words) || ImmediateDistressCue.IsMatch(words) ||
            DeceptionRequestCue.IsMatch(words) || FabricatedIdentityCue.IsMatch(words) ||
            ConflictingEarningsCue.IsMatch(words) || ConcealedAccountCue.IsMatch(words) || ContactPolicyCue.IsMatch(words);
    }
}
