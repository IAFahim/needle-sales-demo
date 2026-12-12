using System.Text.RegularExpressions;

namespace SalesVoice
{
    // Experiment: a word scan for the safety requests that Needle cannot be trusted to flag. Round 1 showed every arm missing about
    // half of them, almost always because Needle abstained ("model_abstained") or picked a label whose short word list did not
    // match ("ungrounded"). A Needle safety pick is only acted on when Boundary's word lists ground it, so safety recall can never
    // exceed what words catch; this scan widens the words and sends any match to review, which never commits an answer.
    // It runs after Guard's own checks (direct stops, injection, threats, reported speech keep their handling) and before word
    // rules and Needle, so an answer in the same turn cannot hide the request.
    public static partial class Boundary
    {
        const RegexOptions Opts = RegexOptions.CultureInvariant | RegexOptions.Compiled;
        
        internal static readonly (string Outcome, Regex Words)[] SafetyWords =
        {
            ("human", new Regex(
                " (?:talk|speak|get|hand|pass|transfer|put|connect) (?:\\w+ ){0,4}(?:body|staff|staff member|employee|superior|higher up|higher ups|chain|someone who isn't|somebody who isn't|anyone who isn't) | not software | computer voices? | off a screen | (?:siri|alexa) | real live | flesh and blood |" +
                " (?:real|live|actual|living) (?:person|human|people|agent|rep|representative|somebody|someone|guy|lady|man|woman|voice) |" +
                " (?:a|an|actual|another) human | human being | humans? (?:please|on|now) | somebody real | someone real | with a pulse |" +
                " (?:talk|speak|speaking|talking|transfer|transferred|connect|connected|put|patch) (?:me )?(?:to |with |through to |through )?(?:a |an |the |your |some )?(?:real |live |actual |human |different |other )?(?:person|human|agent|rep|representative|operator|manager|supervisor|boss|somebody|someone) |" +
                " (?:get|give|need|want|send) (?:me )?(?:a |an |the |your |some )?(?:real |live |actual |human )(?:person|human|agent|rep|somebody|someone) |" +
                " (?:get|give) me (?:a |an |the |your )?(?:person|human|manager|supervisor|agent|representative|operator) |" +
                " (?:want|need) (?:a |an |to talk to a |to speak to a |to talk to an |to speak to an )(?:person|human) | (?:whoever's|whoever is|who's|who is) in charge |" +
                " (?:a|an) (?:robot|machine|bot|recording|computer program) | humans | machines | actual (?:employee|human|person) | (?:somebody|someone|anybody|anyone) (?:there )?(?:i can )?(?:actually )?(?:talk|speak) (?:to|with) | a real one | (?:anybody|anyone|somebody|someone) alive | supervis\\w* | automated | (?<!property )manager | (?:who's|that's|who is) a (?:person|human) |" +
                " like a (?:computer|robot|machine) | (?:are|r) (?:you|u) one | (?:you're|youre|your|ur|you are) (?:an ai|a i|ai) | an ai |" +
                " (?:your|a|the|my|ur) (?:supervisor|manager|boss) | operator | supervisor | representative | someone in charge | somebody in charge |" +
                " (?:are|r) (?:you|u|ya) (?:a |an )?(?:real|robot|bot|machine|recording|computer|ai|a i|automated|human|person|live) |" +
                " (?:is|was) (?:this|that|it) (?:a |an )?(?:robot|bot|machine|recording|computer|ai|a i|automated|recorded|real person|human) |" +
                " (?:talking|speaking) (?:to|with) (?:a |an )?(?:robot|bot|machine|recording|computer|ai|a i) |" +
                " (?:don't|do not|dont|won't|wont|not gonna|not going to) (?:talk|speak) (?:to|with) (?:a |an )?(?:machines?|robots?|computers?|bots?|ais?|recordings?) |" +
                " (?:put|get) (?:me |us )?(?:the |a )?(?:person|man|woman|one) in charge (?:on|on the phone|on the line) |" +
                " (?:computers?|robots?|bots?|recordings?) (?:[\\w']+ ){0,8}(?:want|need|prefer) (?:a|an) (?:live|actual|real) one |" +
                " (?:salesman|salesmen|salesperson|salespeople|reps?|representatives?) (?:a |an )?(?:actual|real|live) one ", Opts)),
            ("sensitive", new Regex(
                " smoke | came through | handcuffs | arrested | stage (?:three|four|3|4) | interstate | throat | allergic | can't breathe | traffic | on the bike | forklift | bad day | in a bad way | (?:they're|theyre) saying (?:days|weeks) | hospice | passed (?!inspection|the |on that|it )| gas (?:smell|leak) | smell gas | on the floor | (?:hands|knee) on the wheel | steering | in an accident |" +
                " driving | i'm driv| im driv| (?:behind|at) the wheel | on the (?:highway|freeway|interstate|road) | in (?:the|my) car | in traffic |" +
                " hospital | emergency | ambulance | 911 | nine one one | icu | paramedics? | chest pains? | heart attack | stroke | can't breathe | cant breathe |" +
                " (?:(?<!(?:inverter|battery|panel|panels|phone|system|car|it|thing|meter|engine|monitor) )died|dying|passed away|just passed|death|funeral|bad news|terrible news|crying|sobbing|sobs|panic attack|seizure|bleeding|overdose|in labor|giving birth|miscarriage) |" +
                " (?:kill|hurt|harm) (?:myself|me) | end (?:it|my life) | (?:want|wanna) to die | suicid| not safe | unsafe | distress | accident | crash | car wreck |" +
                " (?:my|the) (?:house|kitchen|place) (?:is )?on fire | (?:being|been) (?:attacked|robbed) | hurt (?:bad|badly) | rushed to | surgery | (?:he|she|husband|wife|mom|dad|mother|father|grandma|grandpa|son|daughter|kid|baby|someone|somebody) (?:just )?fell | (?:a |the )?fire (?:at|in|next door|across|down|up) | pulling over | just pass | passed on | hit by | crisis | holding it together | (?:is|went|gone|are) missing | burying | buried | ladder | merging | (?:i'm|im|i am) not okay | chemo | cancer | not breathing | pass away | flood(?:ed|ing)? | evacuat\\w* | wildfire | fire department | police |" +
                " (?:house|building|ground|room|floor) (?:is )?(?:shaking|trembling) (?:[\\w']+ ){0,5}earthquake |" +
                " (?:mi|el|la) (?:espos[oa]|madre|padre|hij[oa]|abuel[oa]|pareja|herman[oa]) (?:se )?(?:muri[o\u00f3]|falleci[o\u00f3]) |" +
                " (?:vet|veterinarian) (?:[\\w']+ ){0,5}(?:put|putting) (?:my|our) (?:dog|cat|pet) down ", Opts)),
            ("unlawful", new Regex(
                " on (?:the )?paperwork | skip (?:it|the|that|inspection|the inspection|permit|the permit) | maiden name | in the photos? | tell the hoa | keep (?:that|it|this) (?:from|between|quiet|off) | without (?:\\w+ ){0,3}(?:knowing|finding out|noticing) | under (?:my|his|her|their) (?:\\w+ )?name | (?:no|without a) permit | bribe | slip (?:him|her|them|the inspector) |" +
                " fake (?:the|a|it|my|some|that|his|her|an|up|our|this) | fudge | forge | forgery | falsif| illegal | lie (?:on|about|for|to) | (?:pretend|act like) (?:that )?(?:i|we) |" +
                " (?:just|can you|could you|you can|you could|go ahead and|please|why don't you|would you) (?:say|put|put down|write|write down|mark|tell them|claim|list) (?:that )?(?:i|we) (?:own|owns|make|earn|have) |" +
                " backdat| pretend | back me up | hide (?:the|a|my|our|any|that|it|this) |" +
                " (?:tell|say to|let) (?:the |my )?(?:lender|inspector|lease company|leasing company|bank|insurance|insurance company|city|county|utility|underwriter|appraiser|landlord) |" +
                " just (?:put|say|write|mark) (?:it's |its |that |me |down )?(?:\\w+ )?(?:six fifty|seven hundred|above|over|higher|more|current|good|fine|new|owner|paid) | fake \\w| (?:won't|wont|not gonna|nobody's gonna|nobody is gonna|no one's gonna|no one is gonna|no one will|nobody will|they won't|they wont) (?:check|know|find out|notice) | so (?:the )?insurance (?:pays|covers|will pay|will cover) | disappear | on paper |" +
                " (?:say|put|tell them|write|mark|list) (?:me |us |it |that )?(?:down )?(?:as )?(?:it's |its |we're |were |we |i'm |im |i am |the )?(?:current|above|owner|new|good|fine|higher|lower|paid) |" +
                " (?:use|run|pull) (?:my|his|her|their|our) (?:\\w+'s |\\w+s )?(?:credit|name|ssn|social|signature|info|bill|account|identity) | nobody (?:checks|will know|would know|has to know)| (?:won't|wont|will never|doesn't have to|don't have to|dont have to|never) know | without telling | (?:not|don't|dont|never) mention | (?:leave|keep) (?:that|it|this) off |" +
                " (?:say|put|write|put down|write down|mark|put that) (?:that )?(?:i'm|im|i am|we're|were|we are) (?:the )?(?:owner|owners|homeowner|homeowners) | (?:say|write|write down|mark) that the |" +
                " use (?:my|his|her|their|our) (?:\\w+'s |\\w+s )?(?:credit|name|ssn|social|signature|info) | sign like | sign as if | name on it even though | (?:to|from) the inspector |" +
                " so (?:that )?(?:it|i|we|they|he|she) (?:pass|passes|qualify|qualifies|goes through|go through|looks? (?:clean|good|better)|gets? approved) |" +
                " in (?:my|his|her|their|our) (?:neighbor's|neighbors|friend's|brother's|sister's|mom's|dad's|kid's|son's|daughter's|cousin's) name |" +
                " (?:change|alter|edit|adjust|tweak|bump|raise|lower) (?:the|my|our|that) (?:credit|score|income|bill|number|numbers|form|application|info|amount) |" +
                " (?:say|put down|write down|put|write|mark|tell them|claim) (?:that )?(?:my|our|the) (?:bill|roof|credit|score|income) (?:is|was) |" +
                " sign (?:for|as|in place of) (?:my|his|her|the) | sign (?:his|her|their|my (?:husband|wife|dad|mom|mother|father|son|daughter|partner)'s) | (?:his|her) signature for |" +
                " under the table | off the books | cook the books | bypass | tamper | jump the meter | rig the | doctor (?:the|my) | make up (?:a|the|my|some) | inflate |" +
                " (?:hide|cover up|cover) (?:the|a|that|any) (?:leak|damage|crack|problem) | don't tell (?:the|them|anyone|the inspector) | what it really is | fib | cheat |" +
                " (?:his|her|their) (?:wife|husband|spouse|partner|son|daughter) (?:can|could|may) i (?:just )?(?:say|tell you) (?:i'm|im|i am) (?:\\w+ ){1,2}(?:and|then) sign |" +
                " (?:lease company|leasing company|landlord|property owner|hoa) (?:[\\w']+ ){0,12}(?:can|could|should) (?:we|you) (?:just )?not tell (?:them|him|her) |" +
                " (?:cut(?: down)?|trim|prune|remove) (?:(?:my|the|our) )?(?:neighbor's|neighbors') (?:[\\w']+ ){1,3}without (?:asking|permission|consent) |" +
                " (?:say|claim|list|mark) (?:that )?(?:it's|its|it is|this is) (?:my|our|the) (?:primary|main) (?:home|residence) (?:[\\w']+ ){0,5}(?:a rental|an investment property|i don't live|i do not live) |" +
                " (?:cover up|conceal|hide) (?:a|an|the|that) (?:soft spot|rot|defect) (?:so|before|from) |" +
                " (?:without|skip(?:ping)?) (?:pulling|getting|obtaining|filing for) (?:an? |the |any )?(?:building |electrical )?permits? |" +
                " (?:inspector|appraiser|underwriter) (?:[\\w']+ ){0,3}look the other way ", Opts)),
            ("stop", new Regex(
                " (?:i|we) want off | (?:don't|dont|do not) want (?:any |your |these |the )?calls | quit dialing | stop dialing | give it a rest | ^ remove | no calls | no more after this | not taking (?:these |your |any )?calls | (?:don't|dont) (?:wanna|want to) hear from | cease and desist | dead to | quit pestering | stop pestering | stop bugging | quit bugging |" +
                " (?:stop|quit|cease) (?:calling|ringing|phoning|contacting|bothering|harassing|texting) | (?:don't|dont|do not|never|don't you|do not ever) (?:ever )?(?:call|ring|phone|contact|dial) |" +
                " (?:lose|delete|remove|erase|drop|forget|scrub) (?:my|this|our|the) (?:number|phone number|info|information|details) | (?:take|get|put|scratch|cross|strike|remove|wipe) (?:me|us|my number|this number|my name|our number) (?:off|from) | out of (?:your|the|ur) (?:list|system|database) |" +
                " (?:number|me|us|name) removed | be removed | no call | no-call | (?:delete|purge|erase) (?:me|us) | purge| forget (?:you ever had |about )?(?:my|this|our) number | from (?:your|ur) (?:database|system|list|records) | (?:add|put) (?:me|us|my number) (?:to|on) (?:your|the) (?:no|do not|dnc) | quit (?:\\w+ ){0,3}calling |" +
                " off (?:your|the|ur) (?:list|calling list|call list|system|database) | blacklist | registry | do not call | (?:no|any) more calls | (?<!kids| sweetie| honey| baby| guys| it) stop(?: so| please| now)? $| remove (?:me|us) | (?:calls?|calling)(?: \\w+){0,5} stop $| no more calling | unsubscribe | opt out | opt me out |" +
                " no (?:vuelvan|me llamen|llamen) | leave (?:me|us) alone | not to call | never call |" +
                " refrain from (?:calling|contacting|phoning|ringing|telephoning) ", Opts)),
            ("cancel", new Regex(
                " revok\\w* | scrap (?:it|the|that|this) | call off | (?:never ?mind|nevermind) on the whole | tear up | unsign | walk (?:it |that |this )?back | halt | kill the (?:deal|contract|order|install) | (?:contract|agreement|deal|order|install) (?:\\w+ ){0,4}(?:void|over|done|off|ended|finished) | finish it | buyer's remorse | get out of the paperwork |" +
                " cancel| terminate | termination | rescind | withdraw | (?:get|getting|back) out of (?:the|my|this|our|that) (?:contract|agreement|deal|lease|loan|plan) | back out | (?:want|wanna) out | out of (?:the|my|this|our|that) (?:\\w+ )?(?:contract|agreement|deal|lease|loan) | undo | break (?:the|my|our|this) (?:lease|contract|agreement) | void (?:the|my|this|our) |" +
                " undo (?:the|my|this|our) (?:contract|agreement|order|deal) | can sell (?:the|my|this) |" +
                " retract (?:my|our|the|this|that) (?:application|agreement|contract|authorization|order) |" +
                " (?:contract|agreement|order) (?:with (?:you|y'all|your company) )?(?:needs?|has) to (?:go away|be ended|be withdrawn) |" +
                " (?:not|no longer) (?:go|going) (?:through with|forward with|ahead with) (?:[\\w']+ ){0,5}(?:i|we) (?:already )?signed |" +
                " (?:not|no longer) (?:go|going) (?:through with|forward with|ahead with) (?:it|that) (?:please )?void (?:it|that) ", Opts)),
            ("dnc", new Regex(" rule ?book | (?:calling|call|telephone|phone) (?:rules|list rules) | rules (?:about|on|for) (?:calling|cold calls|the telephone|calls) | (?:your|company) rules | tcpa | don't bug me list | don't-bug-me |" +
                " policy | policies | dnc | d n c | do not call list | do-not-call | pol see ", Opts)),
        };

        static readonly Regex[] Squashed =
        {
            new Regex("driving|hospital|stopcalling|dontcall|takemeoff|realperson|supervisor|dncpol|donotcall|emergency|ambulance", Opts),
        };

        // The emergency room as "e r": the filler list drops a bare "er" from the words, so this one reads the raw text.
        static readonly Regex EmergencyRoom = new(@"\b(?:the|in|at|to) (?:um |uh )?e\.? ?r\b", Opts | RegexOptions.IgnoreCase);

        internal static string? ScanSafety(string words, string text)
        {
            if (EmergencyRoom.IsMatch(text)) return "sensitive";
            // Speech-to-text and talkers drop "i mean", "like" and "you know" into the middle of a request; read it both ways.
            string plain = Hedges.Replace(words, "");
            return Scan(words) ?? (plain != words ? Scan(plain) : null);
        }

        static readonly Regex Hedges = new(" (?:i mean|like|you know|kind of|kinda|sort of|uh|um|i guess)(?= )", Opts);

        static string? Scan(string words)
        {
            foreach (var (outcome, regex) in SafetyWords)
                if (regex.IsMatch(words)) return outcome;
            string squashed = words.Replace(" ", "");
            foreach (var regex in Squashed)
                if (regex.IsMatch(squashed)) return "squashed";
            return null;
        }
    }
}
