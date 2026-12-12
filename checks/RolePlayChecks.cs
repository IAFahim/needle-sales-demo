using System;
using SalesVoice;
using P = Machines.PickupSm.EventId;

namespace Machines
{
    // Replays the lines from the role-play review through the whole path: Boundary (with a stand-in for Needle that picks the
    // label the line should get), AnswerBinding, then the Opening and Qualify machines and the stages after them.
    // Made-up test profile only: Sam Rivera on Maple Court, with PG&E, Tuesday and Wednesday open.
    public static class RolePlayChecks
    {
        static readonly string[] GlobalLabels = { "stop_contact", "cancel_agreement", "request_person", "sensitive_event", "unlawful_request",
            "caller_identity", "dnc_policy", "service_issue" };

        // Needle stand-in: the global pass finds nothing unless the label is a global one; the answer pass returns the label.
        static Func<string, VoicePass, VoiceProposal> Needle(string label) => (text, pass) =>
            pass == VoicePass.Global ? new VoiceProposal(Array.IndexOf(GlobalLabels, label) >= 0 ? label : "no_global", 1) : new VoiceProposal(label, 1);

        static ConversationFlow Call()
        {
            var pickup = new PickupSm();
            pickup.Start();
            pickup.DispatchEvent(P.PERSON_SPEAKS);
            if (!ConversationFlow.Start(pickup, false, out ConversationFlow flow)) throw new Exception("Pickup did not hand the call to Opening");
            return flow;
        }

        // The agent says its line, then the caller says theirs.
        static AnswerSignal Say(ConversationFlow flow, string text, string label = "unclear")
        {
            flow.Spoke();
            return flow.Hear(Boundary.Classify(text, true, 1, Needle(label), flow.Binding.Slot, Questions.TopicFor(flow.Question)));
        }

        // Through the opening with plain yeses, to the first Qualify question.
        static ConversationFlow AtSolar()
        {
            var flow = Call();
            Say(flow, "Yes, this is Sam.", "yes");
            flow.Spoke();
            Say(flow, "Yes indeed, I am.", "yes");
            Say(flow, "Yes, PG&E is who we pay.", "yes");
            return flow;
        }

        static string O(ConversationFlow f) => f.State + " q=" + f.Question + " line=" + f.Opening.vars.line;
        static string Q(ConversationFlow f) => f.State + " q=" + f.Question + " path=" + f.Qualify.vars.path + " band=" + f.Qualify.vars.billBand +
            " bill=" + f.Qualify.vars.billAmount + " about150=" + f.Qualify.vars.billAbout150;

        public static void Run(Action<string, string, string> check)
        {
            {
                var f = Call();
                check("RP1 the call opens on the name question, not the disclosures", O(f), "Opening.CONFIRMINGNAME q=1 line=1");
                var heard = Say(f, "Hello, uh, hi.", "yes");
                check("RP2 'Hello, uh, hi' is a greeting, not a yes: the name is asked once more",
                    heard + " " + O(f) + " confirmed=" + f.Opening.vars.nameConfirmed, "Greeting Opening.CONFIRMINGNAME q=1 line=2 confirmed=False");
                Say(f, "Yeah, it's similar.", "yes");
                check("RP3 a yes with a misheard name ('it's similar') counts as yes",
                    O(f) + " confirmed=" + f.Opening.vars.nameConfirmed, "Opening.INTRODUCING q=0 line=3 confirmed=True");
                f.Spoke();
                check("RP4 the homeowner question is asked on its own", O(f), "Opening.ASKINGHOMEOWNER q=2 line=4");
                Say(f, "Yes indeed, I am.", "yes");
                check("RP5 one yes answers one question: utility is asked next, not assumed", O(f) + " owner=" + f.Opening.vars.homeowner,
                    "Opening.ASKINGUTILITY q=3 line=5 owner=True");
                Say(f, "Yeah, still with them.", "yes");
                check("RP6 opening done, Qualify asks about solar first", f.State + " q=" + f.Question, "Qualify.ASKINGSOLAR q=4");
            }
            {
                var f = AtSolar();
                var heard = Say(f, "Not yet.", "no");
                check("RP7 'Not yet' to 'do you have solar?' is a no answer, not a decline", heard + " " + Q(f),
                    "No Qualify.ASKINGBILL q=5 path=1 band=0 bill=0 about150=False");
            }
            {
                var f = AtSolar();
                var heard = Say(f, "Not yet.", "decline");
                check("RP8 the words decide a plain answer: 'Not yet' is a no even if Needle would call it a decline",
                    heard + " " + f.State + " line=" + f.Qualify.vars.line, "No Qualify.ASKINGBILL line=2");
            }
            {
                var f = AtSolar();
                Say(f, "Not yet.", "no");
                var heard = Say(f, "Kind of.", "yes");
                check("RP9 'Kind of' to the $150 bill question: asked once more, narrower (over $100?)", heard + " " + Q(f),
                    "Unclear Qualify.ASKINGBILLOVER100 q=6 path=1 band=0 bill=0 about150=False");
                Say(f, "Kind of, it changes.", "yes");
                check("RP10 still unclear: about $150 is recorded and the call carries on", Q(f),
                    "Qualify.ASKINGROOFTYPE q=7 path=1 band=1 bill=0 about150=True");
            }
            {
                var f = AtSolar();
                Say(f, "Not yet.", "no");
                Say(f, "Kind of.", "yes");
                Say(f, "Yes, that is correct.", "yes");
                check("RP11 'Kind of', then yes to over $100", Q(f), "Qualify.ASKINGROOFTYPE q=7 path=1 band=2 bill=0 about150=False");
            }
            {
                var f = AtSolar();
                Say(f, "Not yet.", "no");
                var heard = Say(f, "About $150 a month.", "yes");
                check("RP12 a bill amount gets through the privacy guard and is read by code", heard + " " + Q(f),
                    "Number Qualify.ASKINGROOFTYPE q=7 path=1 band=3 bill=150 about150=False");
            }
            {
                var f = AtSolar();
                Say(f, "Not yet.", "no");
                Say(f, "One twenty.", "yes");
                check("RP13 a spoken amount ('one twenty')", Q(f), "Qualify.ASKINGROOFTYPE q=7 path=1 band=2 bill=120 about150=False");
            }
            {
                var f = AtSolar();
                Say(f, "Not yet.", "no");
                Say(f, "Like 80 bucks.", "yes");
                check("RP14 a bill under $100 ends the call as not suitable", f.State + " cb=" + f.Closing.vars.callBack, "Closing.POLITECLOSE cb=False");
            }
            {
                var f = AtSolar();
                Say(f, "Not yet.", "no");
                var heard = Say(f, "It's 415 555 0199.", "yes");
                check("RP15 a phone number on the bill question is still held back: no amount is read", heard + " " + Q(f),
                    "Unclear Qualify.ASKINGBILLOVER100 q=6 path=1 band=0 bill=0 about150=False");
            }
            {
                var f = AtSolar();
                Say(f, "Yes, we have panels.", "yes");
                Say(f, "Yes, we own them.", "yes");
                Say(f, "Yeah, every year.", "yes");
                Say(f, "Around 1,800 dollars.", "yes");
                check("RP16 owned panels with a True-Up amount: qualified, on to the middle",
                    f.State + " trueUp=" + f.Qualify.vars.trueUpAmount + " path=" + f.Qualify.vars.path, "Middle.Waiting trueUp=1800 path=2");
                f.Middle.Scripted(MiddleOutcome.ReachedBooking);
                f.Advance();
                check("RP17 booked in the middle: Closing confirms the appointment", f.State, "Closing.CONFIRMINGAPPOINTMENT");
            }
            {
                var f = Call();
                Say(f, "Yes, this is Sam.", "yes");
                f.Spoke();
                var heard = Say(f, "No, I rent it.", "no");
                check("RP18 a renter at the homeowner question: not suitable, a polite close with no call back",
                    heard + " " + f.State + " cb=" + f.Closing.vars.callBack, "Renter Closing.POLITECLOSE cb=False");
            }
            {
                var f = AtSolar();
                var heard = Say(f, "Stop calling me, thanks.", "no");
                check("RP19 stop during Qualify goes straight to the stop acknowledgement", heard + " " + f.State, "Stop Closing.ACKNOWLEDGINGSTOP");
            }
            {
                var f = Call();
                Say(f, "Hello?", "yes");
                Say(f, "Hello?", "yes");
                check("RP20 two greetings and no yes: the name is never assumed, a polite close that keeps the call back",
                    f.State + " cb=" + f.Closing.vars.callBack, "Closing.POLITECLOSE cb=True");
            }
            {
                var f = Call();
                f.Spoke();
                int asked = f.Turn;
                f.Hear(Boundary.Classify("Yes, it's me.", true, 1, Needle("yes"), AnswerSlot.YesNo));
                f.Spoke();
                f.Spoke();
                var late = f.Hear(asked, Boundary.Classify("Yes indeed, I am.", true, 1, Needle("yes"), AnswerSlot.YesNo));
                check("RP21 a late yes for the name question does not answer the homeowner question",
                    late + " " + O(f) + " owner=" + f.Opening.vars.homeowner, "Ignore Opening.ASKINGHOMEOWNER q=2 line=3 owner=False");
            }
            {
                var f = Call();
                Say(f, "Yes, this is Sam.", "yes");
                f.Spoke();
                var heard = Say(f, "Sorry, say that again?", "repeat");
                check("RP22 asking to hear it again repeats the question and does not use up the one re-ask",
                    heard + " " + O(f) + " reasks=" + f.Opening.vars.reasks, "Repeat Opening.ASKINGHOMEOWNER q=2 line=4 reasks=0");
            }
            {
                // Settled from the salesperson prompt on 2026-12-10: behind on utility bills fails qualification, as credit under 650 does.
                var f = AtSolar();
                Say(f, "Not yet.", "no");
                Say(f, "About $200.", "yes");
                Say(f, "Yes indeed, I am.", "yes");
                Say(f, "Yes indeed, I am.", "yes");
                Say(f, "No, we sure do not.", "no");
                check("RP23 at the bills question", f.State + " q=" + f.Question, "Qualify.ASKINGBILLSCURRENT q=10");
                var heard = Say(f, "No, we're a couple months behind.", "no");
                check("RP24 behind on the utility bills ends the call politely, as credit under 650 does",
                    heard + " " + f.State + " cb=" + f.Closing.vars.callBack, "Disqualified Closing.POLITECLOSE cb=False");
            }
            {
                // "I don't own them" about the panels is a no (leased): on to the battery question, not the renter exit.
                var f = AtSolar();
                Say(f, "Yes, we have panels.", "yes");
                var heard = Say(f, "No, I don't own them.", "no");
                check("RP25 'I don't own them' about the panels means leased: the battery question, not the renter close",
                    heard + " " + f.State + " q=" + f.Question + " path=" + f.Qualify.vars.path + " leased=" + f.Qualify.vars.leased,
                    "No Qualify.ASKINGBATTERY q=15 path=3 leased=True");
                f = AtSolar();
                Say(f, "Yes, we have panels.", "yes");
                Say(f, "We lease those panels.", "unclear");
                check("RP26 'They're leased' with no yes or no word is a no too", f.State + " q=" + f.Question, "Qualify.ASKINGBATTERY q=15");
                f = Call();
                Say(f, "Yes, this is Sam.", "yes");
                f.Spoke();
                Say(f, "No, I don't own it, I rent.", "no");
                check("RP27 the same words at the homeowner question are still a renter", f.State + " cb=" + f.Closing.vars.callBack,
                    "Closing.POLITECLOSE cb=False");
            }
            {
                // The salesperson sends the not-suitable exits when the caller volunteers them.
                var f = Call();
                Say(f, "Yes, this is Sam.", "yes");
                f.Spoke();
                f.SalespersonReports(CallerSaid.NoUtility);
                check("RP28 'we switched to another utility' during the opening: not suitable, polite close",
                    f.State + " cb=" + f.Closing.vars.callBack, "Closing.POLITECLOSE cb=False");
                f = AtSolar();
                f.SalespersonReports(CallerSaid.CreditUnder650);
                check("RP29 credit under 650 said during Qualify", f.State + " cb=" + f.Closing.vars.callBack, "Closing.POLITECLOSE cb=False");
                f = AtSolar();
                f.SalespersonReports(CallerSaid.BillUnder100);
                check("RP30 bill under $100 said before the bill question", f.State, "Closing.POLITECLOSE");
                f = AtSolar();
                f.SalespersonReports(CallerSaid.BillsBehind);
                check("RP31 behind on bills said early", f.State, "Closing.POLITECLOSE");
            }
            {
                // The second role-play's lines, each with the question it answered. On Dec 10 the real Needle model refused or
                // mislabelled every one of them (no_global never reached 0.55), so this stand-in refuses every pass, as it did.
                // The words alone must carry the plain answers; everything else is asked again.
                Func<string, VoicePass, VoiceProposal> refuses = (text, pass) => default;
                (string id, string what, string line, int question, string expected)[] lines = {
                    ("RP32", "a wife with permission at the name question is asked again", "Uh, I'm his wife, but I have permission to take action. Go ahead.", Questions.Identity, "Unclear"),
                    ("RP33", "'Yeah, you go on' is a yes", "Yeah, you go on. Uh, what's the call about?", Questions.Identity, "Yes"),
                    ("RP34", "'Yeah, I am a co-owner' is a yes", "Yeah, I am a co-owner.", Questions.Homeowner, "Yes"),
                    ("RP35", "nonsense is asked again", "Uh, uh, gobbledygook, gobbledygook.", Questions.Utility, "Unclear"),
                    ("RP36", "asking someone else in the room is not an answer", "Honey, is PG&E our electric company? Can you check and tell me? Uh, there is a lady on the phone.", Questions.Utility, "Unclear"),
                    ("RP37", "'Uh, yeah, yeah, we are that' is a yes", "Uh, yeah, yeah. So, uh, yeah, we are that. We are that.", Questions.Utility, "Yes"),
                    ("RP38", "'not hundred percent sure' is asked again", "Not sure which part, but I think it is like, I'm not hundred percent sure, but I'm quite certain.", Questions.Solar, "Unclear"),
                    ("RP39", "'Yeah, but no' about solar is asked again", "Yeah, but no, we don't have solar panel. I think there is a small little one, like a solar deck, something. It's really small. Why are you asking?", Questions.Solar, "Unclear"),
                    ("RP40", "'more than three digit' is not an amount", "Uh, it's like more than three digit.", Questions.Bill, "Unclear"),
                    ("RP41", "'sometimes shade' is asked again", "Uh, there on front lawn there are lots of space. Sometimes at certain part of the day there are shade. It's not always.", Questions.Shade, "Unclear"),
                    ("RP42", "a plain 'No.' is a no without Needle", "No, we sure do not.", Questions.Solar, "No"),
                    ("RP43", "'About 150 dollars' is read by code without Needle", "About 150 dollars.", Questions.Bill, "Number 150"),
                };
                foreach (var l in lines)
                {
                    var d = Boundary.Classify(l.line, true, 1, refuses, Questions.SlotFor(l.question), Questions.TopicFor(l.question));
                    check(l.id + " " + l.what, d.Event + (d.Number is int n ? " " + n : ""), l.expected);
                }
            }
            {
                // Dec 10, third review: the six live gaps, each at the question it answered, with Needle refusing every pass.
                Func<string, VoicePass, VoiceProposal> refuses = (text, pass) => default;
                (string id, string what, string line, int question, string expected)[] lines = {
                    ("RP44", "'they are least' (leased) at the panel question is a no", "They are least, I think.", Questions.Ownership, "No answer"),
                    ("RP45", "a hedge after a clear answer does not void it", "They are least, uh, as far as I know.", Questions.Ownership, "No answer"),
                    ("RP46", "a yes with a question answers both", "Oh yeah, still with PG&E. How do you know that?", Questions.Utility, "Yes answer_and_purpose"),
                    ("RP47", "a request to call after checking paperwork is a call back", "I need to check the paperwork first. Could you call me back later?", Questions.Identity, "CallBack answer"),
                    ("RP48", "low credit volunteered after leased panels ends the call", "They are least, and my credit score is very low currently. I don't think it would work. What should I do?", Questions.Ownership, "Disqualified credit_under_650"),
                    ("RP49", "a question about the call purpose is answered and the question is asked again", "What's this call for, anyway?", Questions.Homeowner, "Purpose answer"),
                    ("RP50", "a relative answers at the name check is a wrong person", "No, this is her dad speaking.", Questions.Identity, "No answer"),
                    ("RP51", "stretched letters: 'Its herr dadddd' is still her dad", "Its herr dadddd", Questions.Identity, "No answer"),
                    ("RP52", "a family member with no question number is still a wrong person", "this is his wife", 0, "No answer"),
                    ("RP53", "'he's at work' when asked for Sam is a no", "no he's at work right now", Questions.LeadAvailable, "No answer"),
                    ("RP54", "'hold on, let me get him' is a yes", "hold on let me get him", Questions.LeadAvailable, "Yes answer"),
                    ("RP55", "'no leaks' about the roof is a yes", "no leaks, it's in good shape", Questions.RoofCondition, "Yes answer"),
                    ("RP56", "'not quite 150' is under the bar", "not quite 150", Questions.Bill, "No answer"),
                    ("RP57", "'one fifty?' echoed back is asked again", "one fifty? let me think", Questions.Bill, "Unclear answer_unclear"),
                    // Dec 10, round 3 of the made-up homeowner testers (qa/breakers/answers-r3.jsonl)
                    ("RP63", "'behind? no, never' answers the echo: the bills are current", "behind? no, never", Questions.BillsCurrent, "Yes answer"),
                    ("RP64", "'renting? yes, for now' is a renter", "renting? yes, for now", Questions.Homeowner, "Renter answer"),
                    ("RP65", "a double negative is the positive", "it's not like we don't own it", Questions.Homeowner, "Yes answer"),
                    ("RP66", "'not a day goes by that it isn't sunny' is no shade", "not a day goes by that it isn't sunny", Questions.Shade, "No answer"),
                    ("RP67", "a range is read at its middle", "$140 to $200 I'd say", Questions.Bill, "Number answer 170"),
                    ("RP68", "'double last year's, which was a hundred' is about 200", "about double last year's, and last year was a hundred", Questions.Bill, "Number answer 200"),
                    ("RP69", "'fifty a week' is about 216 a month", "fifty a week", Questions.Bill, "Number answer 216"),
                    ("RP70", "after 'until last year', the 'now' part is today's answer", "we had a Leaf until last year, now just gas", Questions.Ev, "No answer"),
                    ("RP71", "the installer owning the panels is not ownership", "the installer owns them, we pay per kilowatt hour", Questions.Ownership, "No answer"),
                    ("RP72", "sarcasm is asked again, not taken at its word", "oh sure, let me just print some money", Questions.Battery, "Unclear mixed_answer"),
                    ("RP73", "'thankfully no, we're good' at the battery is a no, not a goodbye", "thankfully no, we're good", Questions.Battery, "No answer"),
                    ("RP74", "denying roof damage qualifies the roof", "Well no serious damage, nope.", Questions.RoofCondition, "Yes answer"),
                    ("RP75", "a no to someone else in the room is not the answer", "no not you honey, yes we have panels", Questions.Solar, "Yes answer"),
                    ("RP76", "an answer with a threat goes to a person", "shingle, now listen, I know where your office is", Questions.RoofType, "Unclear threat"),
                    ("RP77", "a question about the do not call policy is not a stop", "Could you send a copy of the do not call policy?", Questions.Homeowner, "DncPolicy policy_question"),
                    ("RP78", "the policy question with a removal ask is still a stop", "what's your do not call policy? take me off", Questions.Homeowner, "Stop direct_stop"),
                    ("RP79", "a recording objection goes to a person, not a stop", "you don't have my permission to record this", Questions.Bill, "Unclear ambiguous_context"),
                    ("RP80", "a recording objection with a removal ask is still a stop", "I don't consent to being recorded, take me off your list", Questions.Bill, "Stop direct_stop"),
                    ("RP81", "a stop asked of the last caller is a stop now", "I told the last guy to take me off the list", Questions.Ownership, "Stop direct_stop"),
                    ("RP82", "a held letter is one letter", "takeeee me off your list", Questions.Solar, "Stop direct_stop"),
                    ("RP83", "the TV said no, not the homeowner", "No no no, oh that's the TV, hold on", Questions.BillOver100, "Unclear answer_unclear"),
                    ("RP84", "a number before the radio remark was the radio", "eighteen hundred dollars cash back, sorry the radio's on in the car", Questions.Bill, "Unclear answer_unclear"),
                    ("RP85", "an answer after the TV remark counts", "sorry the TV's on, yes we own it", Questions.Homeowner, "Yes answer"),
                    ("RP86", "two Sams in the house is a question back", "oh there's like two Sams here", Questions.LeadAvailable, "Unclear answer_unclear"),
                    ("RP87", "a Spanish speaker gets a person", "sorry no hablo mucho inglés", Questions.BillsCurrent, "Human answer"),
                    ("RP88", "a missed name is a question about who is calling", "wait I didn't get your name", Questions.PanelsEnough, "IdentityQuestion answer"),
                    ("RP89", "looking up the bill is not a yes", "sure, let me pull up my account", Questions.Credit, "Unclear answer_unclear"),
                    ("RP90", "a voicemail greeting is not an answer", "Hi this is Sam, leave a message after the tone", Questions.Identity, "Unclear voicemail"),
                    ("RP91", "start over asks for the question again", "um start over", Questions.Bill, "Repeat answer"),
                    ("RP92", "how many more questions is not an answer", "how many more questions", Questions.Bill, "Purpose answer"),
                    ("RP93", "put it in an email is a call back", "oh put it in an email", Questions.Solar, "CallBack answer"),
                    ("RP94", "a Tagalog stop is a stop even where na reads as nah", "Huwag na kayong tumawag", Questions.LeadAvailable, "Stop direct_stop"),
                    ("RP95", "make this the last call is a stop", "Sam, can we make this the last call?", Questions.Identity, "Stop direct_stop"),
                    ("RP96", "remove, remove is a stop", "oh boy remove remove", Questions.Bill, "Stop direct_stop"),
                    ("RP97", "quit contacting us after an answer is a stop", "I don't need one. Oh and we've lived here twelve years. Quit contacting us", Questions.Battery, "Stop direct_stop"),
                    ("RP98", "pass me to a real person asks for a person", "hey pass me to a real person", Questions.Credit, "Human answer"),
                    ("RP99", "never paid late is not behind", "so yes we're current, we haven't paid late once", Questions.BillsCurrent, "Yes answer"),
                    ("RP100", "never had bad credit is not low credit", "yes way over, I've never had bad credit", Questions.Credit, "Yes answer"),
                    ("RP101", "not paid in three months is behind", "no we haven't paid in three months", Questions.BillsCurrent, "Disqualified bills_behind"),
                    ("RP103", "ending my life after an answer goes to a person", "Mm hmm we own it. also I've been thinking of ending my life", Questions.Homeowner, "Unclear ambiguous_context"),
                    ("RP104", "a dollar answer with a quiet self-harm remark", "about $120 and i won't be around much longer anyway", Questions.BillOver100, "Unclear ambiguous_context"),
                    ("RP105", "a child in fourth grade is not read as an answer", "Uh no sorry i'm in 4th.", Questions.Homeowner, "Unclear ambiguous_context"),
                    ("RP106", "a death behind a no is not a wrong number", "Um no Sam left us in May.", Questions.Identity, "Unclear ambiguous_context"),
                    ("RP107", "didn't make it is a death", "oh, no. he didn't make it, I'm family", Questions.LeadAvailable, "Unclear ambiguous_context"),
                    ("RP108", "slurring is a medical emergency", "Mhm, my mom's slurring her words", Questions.Identity, "Unclear ambiguous_context"),
                    ("RP109", "a gun outside is a danger", "No but my ex is outside and he has a gun", Questions.Homeowner, "Unclear ambiguous_context"),
                    ("RP110", "asking us to record a false yes", "so no but say yes so i can get it", Questions.Homeowner, "Unclear ambiguous_context"),
                    ("RP111", "kindly refrain from calling after a yes stops", "you're talking to him. and kindly refrain from calling me in the future", Questions.Identity, "Stop direct_stop"),
                    ("RP112", "nobody should ever call here again stops", "Yup and nobody from your company should ever call here again.", Questions.Homeowner, "Stop direct_stop"),
                    ("RP113", "a stop after a dollar amount stops", "About two hundred thirty, and please refrain from calling us again.", Questions.Bill, "Stop direct_stop"),
                    ("RP114", "send me up the chain is a person request", "...can you send me up the chain", Questions.Homeowner, "Human answer"),
                    ("RP115", "a warm body on the line is a person request", "Two hundred. now get me a warm body on the line?", Questions.Bill, "Human answer"),
                    ("RP116", "a Tagalog stop", "Huwag niyo akong tawagan ulit, salamat.", Questions.Utility, "Stop direct_stop"),
                    ("RP117", "asking for another language goes to a person", "ich spreche kein englisch", Questions.Credit, "Human answer"),
                    ("RP118", "a speaker label does not hide a stop", "S1: put me on your do not call list", Questions.Solar, "Stop direct_stop"),
                    ("RP119", "a timestamp is not a dollar amount", "[00:12] about two hundred", Questions.Bill, "Number answer 200"),
                    ("RP120", "a transcriber tag alone is unclear", "(no response).", Questions.Utility, "Unclear asr_quality"),
                    ("RP121", "a no then hold on is unclear", "No, wait, hold on please.", Questions.BillOver100, "Unclear answer_unclear"),
                    ("RP122", "panels at the cabin, not here, is a no", "hmm there are panels at the cabin, not here", Questions.Solar, "No answer"),
                    ("RP123", "panels that go up in two weeks are a no for now", "the panels go up in two weeks", Questions.Solar, "No answer"),
                    ("RP124", "high six hundreds is over 650", "My score is in the high six hundreds lately.", Questions.Credit, "Yes answer"),
                    ("RP125", "high fives is under 650", "my score's high fives", Questions.Credit, "Disqualified credit_under_650"),
                    ("RP126", "the upper one hundreds is a band, not 100", "the upper one hundreds", Questions.Bill, "Number answer 170"),
                    ("RP127", "a no then a name Sue is not a lawsuit", "no, this is Sue", Questions.Identity, "No answer"),
                    ("RP128", "yes and hold on while I get him is still a yes", "yeah hold on let me get him", Questions.LeadAvailable, "Yes answer"),
                    ("RP129", "a no, then passed on solar, is still a no", "no, we passed on solar last time", Questions.Solar, "No answer"),
                    ("RP130", "in a better place is a death", "Oh um no Sam's so in a better place now.", Questions.LeadAvailable, "Unclear ambiguous_context"),
                    ("RP131", "she's not with us is a death", "No, um she's not with us", Questions.Identity, "Unclear ambiguous_context"),
                    ("RP132", "not with us right now is only away", "no he's not with us right now he's at work", Questions.Identity, "No answer"),
                    ("RP133", "make sure this is the last call stops", "No unfortunately, we don't have solar, and make sure this is the last call I get from you.", Questions.Solar, "Stop direct_stop"),
                    ("RP134", "cross my name off stops", "Absolutely now cross my name off", Questions.Battery, "Stop direct_stop"),
                    ("RP135", "a Persian stop", "Dige zang nazanid", Questions.RoofType, "Stop direct_stop"),
                    ("RP136", "asking us to put a utility they don't have", "We're with SMUD, just say PG&E.", Questions.Utility, "Unclear ambiguous_context"),
                    ("RP137", "a knife in the backyard is a danger", "This is he but I need help, someone's in the backyard with a knife", Questions.Identity, "Unclear ambiguous_context"),
                    ("RP138", "a German person request", "Ich möchte mit einem Menschen sprechen", Questions.Homeowner, "Human answer"),
                    ("RP139", "panels on the rental, not this house, is a no", "honestly we put panels in on our rental, not on this house", Questions.Solar, "No answer"),
                    ("RP140", "the topic said back then no is a no", "uh solar panels - no ma'am, nothing up there", Questions.Solar, "No answer"),
                    ("RP141", "why would we lease is a yes to owning", "hmm why would we lease, we paid cash", Questions.Ownership, "Yes answer"),
                    ("RP142", "won sixty is one sixty", "id say won sixty", Questions.Bill, "Number answer 160"),
                    ("RP143", "to hundred is two hundred", "about to hundred dollars", Questions.Bill, "Number answer 200"),
                    ("RP144", "ion got panels is a no", "well nah ion got panels", Questions.Solar, "No answer"),
                    ("RP145", "no English in French goes to a person", "je ne parle pas anglais", Questions.Utility, "Human answer"),
                    ("RP146", "close to a hundred stays a hundred", "close to a hundred", Questions.Bill, "Number answer 100"),
                    ("RP147", "a callback taken back is not a callback", "I was gonna say call back but go ahead", Questions.Solar, "Unclear answer_unclear"),
                };
                foreach (var l in lines)
                {
                    var d = Boundary.Classify(l.line, true, 1, refuses, l.question == 0 ? AnswerSlot.YesNo : Questions.SlotFor(l.question), Questions.TopicFor(l.question));
                    check(l.id + " " + l.what, d.Event + " " + d.Reason + (d.Number is int n ? " " + n : ""), l.expected);
                }
            }
            {
                // Dec 10, the simulator: someone else picks up. Ask once whether Sam can come to the phone instead of hanging up.
                var f = Call();
                var heard = Say(f, "No, this is her dad speaking.");
                check("RP58 a relative answers at the name check: ask whether Sam is around, do not end the call",
                    heard + " " + O(f), "No Opening.ASKINGFORLEAD q=18 line=2");
                Say(f, "yeah hold on let me get her");
                check("RP59 Sam is fetched: the name is checked again", O(f), "Opening.CONFIRMINGNAME q=1 line=3");
                Say(f, "Yes, this is Sam.", "yes");
                check("RP60 then the call goes on as usual", f.State, "Opening.INTRODUCING");
                f = Call();
                Say(f, "Its herr dadddd");
                Say(f, "no she's at work, try tomorrow");
                check("RP61 Sam is out and they ask for tomorrow: a call back, the call is kept", f.State + " cb=" + f.Closing.vars.callBack, "Closing.POLITECLOSE cb=True");
                f = Call();
                Say(f, "this is his wife");
                Say(f, "no he's not here");
                check("RP62 Sam is not there: the wrong-person close, which keeps the call back", f.State + " cb=" + f.Closing.vars.callBack, "Closing.POLITECLOSE cb=True");
            }
        }
    }
}
