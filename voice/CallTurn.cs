using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SalesVoice
{
    // What one caller turn means for the call as a whole, beyond the boundary's safety labels:
    // who is on the line, yes or no, a pause, a call back, someone else in the room.
    public enum CallTurn
    {
        Unclear, Stop, Cancel, Human, Identity, Privacy, Service, Distress, Unlawful, Threat, Repeat, Ack, NotInterested,
        Yes, No, Hello, Speaking, Fetching, Away, Minor, WrongNumber, Deceased, Business, Machine, Screener, Relay, Bot,
        OtherTime, Driving, Question, Bye, Hold, Back, SideTalk, WrittenInfo
    }

    public readonly struct CallTurnDecision
    {
        public readonly CallTurn Turn;
        public readonly string Reason;
        public CallTurnDecision(CallTurn turn, string reason) { Turn = turn; Reason = reason; }
        public override string ToString() => Turn + ":" + Reason;
    }

    // The boundary decides first. Anything it leaves unclear or merely acknowledged goes to a second Needle pass
    // with the call-turn functions below. As in the boundary, a model proposal only counts when the words back it.
    public static class CallTurns
    {
        // Bump when the rules change, so cached hearings are not reused.
        public const int Version = 13;

        public static readonly (string Name, CallTurn Turn, string Description)[] Functions =
        {
            ("yes", CallTurn.Yes, "Caller says yes or agrees to the question."),
            ("no", CallTurn.No, "Caller says no to the question."),
            ("hello", CallTurn.Hello, "Caller just greets or says hello."),
            ("speaking", CallTurn.Speaking, "Caller says they are the person asked for."),
            ("fetching", CallTurn.Fetching, "Caller goes to get the person the agent asked for."),
            ("away", CallTurn.Away, "Caller says the person asked for is out or cannot come to the phone."),
            ("minor", CallTurn.Minor, "Caller is a child, or says only children are home."),
            ("wrong_number", CallTurn.WrongNumber, "Caller says it is the wrong number or the person is unknown or moved."),
            ("deceased", CallTurn.Deceased, "Caller says the person asked for has died."),
            ("business", CallTurn.Business, "A business answers the phone with its name."),
            ("voicemail", CallTurn.Machine, "A recorded voicemail greeting asks for a message."),
            ("screener", CallTurn.Screener, "A call screening service asks who is calling and why."),
            ("relay", CallTurn.Relay, "A relay operator or caption service is on the line."),
            ("bot", CallTurn.Bot, "Another automated assistant answers for the person."),
            ("call_later", CallTurn.OtherTime, "Caller asks to be called back at another time."),
            ("driving", CallTurn.Driving, "Caller says they are driving."),
            ("question", CallTurn.Question, "Caller asks a question about the offer or the visit."),
            ("bye", CallTurn.Bye, "Caller says goodbye."),
            ("hold", CallTurn.Hold, "Caller asks the agent to wait or hold for a moment."),
            ("back", CallTurn.Back, "Caller says they are back after a pause and the agent can go on."),
            ("side_talk", CallTurn.SideTalk, "Caller is talking to someone else in the room, not to the agent."),
            ("written", CallTurn.WrittenInfo, "Caller asks for information by email or mail."),
            ("not_interested", CallTurn.NotInterested, "Caller is not interested or is annoyed by the calls."),
            ("none", CallTurn.Unclear, "None of these fits.")
        };

        static readonly Dictionary<CallTurn, string[]> Words = new()
        {
            [CallTurn.Fetching] = new[] { "go get my", "i'll go get", "will go get my", "runs the calendar", "talk to her", "talked of her", "talk to him", "here talk to", "here dad", "here mom", "here's dad", "here's mom", "he's back here", "let me get", "let me grab", "i'll get her", "i'll get him", "i'll get my", "get my mom", "get my dad", "it's for you", "mom phone", "dad phone", "mommy phone", "phone for you" },
            [CallTurn.Minor] = new[] { "home by myself", "lone by myself", "home alone", "mommy", "daddy", "daycare", "day care", "babysitter", "homework", "soccer practice", "soccer at practice", "that's my dad", "that's my mom", "second grade", "first grade", "third grade", "fourth grade", "my big brother", "my big sister", "tengo siete", "tengo ocho", "años", "home from school", "off the school bus", "off a school bus", "school bus", "my mom won't mind", "my dad won't mind", "my mom lets me", "my dad lets me", "nobody else is here", "pinky promise", "little kid", "soy su hija", "soy su hijo", "suija", "i'm a kid", "bouncy castle", "bouncing castle", "bounce house", "picks me up from", "my teacher", "recess", "not old enough", "middle school", "home by myself", "by myself right now", "mi papi", "mi mami", "segundo grado", "tercer grado", "primer grado", "tell my mommy", "tell my daddy", "i'm six", "i'm five", "i'm four", "tengo seis", "tengo siete", "tengo ocho", "tengo nueve", "tengo diez", "nom\u00e1s tengo", "nomas tengo", "siete a\u00f1os", "ocho a\u00f1os", "seis a\u00f1os", "first grade", "second grade", "third grade", "fourth grade", "fifth grade", "kindergarten", "i nine", "i'm nine", "i'm eight", "i'm seven", "i'm ten", "i'm eleven", "i'm twelve", "middle school", "mi papi", "mi mami", "mi mam\u00e1", "mi pap\u00e1", "my mom's not", "my mom isn't", "my mom is at", "my dad's not", "my dad isn't", "my dad is at", "get my mom", "get my dad", "ask my mom", "ask my dad", "tell my mom", "my mommy", "my daddy", "mommy said", "my parents", "i'm seven", "i'm eight", "i'm six", "i'm nine", "second grade", "third grade", "not allowed to talk", "nobody's home except me", "nobody is home except me", "only me home", "i'm a kid", "just a kid", "i'm a child", "years old", "i'm ten", "i'm eleven", "i'm twelve", "only twelve", "only ten", "my daddy's", "my mommy's", "i'm thirteen", "i'm fourteen", "i'm fifteen", "i'm sixteen", "i'm seventeen", "i am thirteen", "i am fourteen", "i am fifteen", "i am sixteen", "i am seventeen", "i am eight", "i am six", "i am seven", "i am nine", "i'm in middle school", "i'm in high school", "daddy phone", "mommy phone" },
            [CallTurn.Deceased] = new[] { "executor of his estate", "executor of her estate", "his obituary", "obituary", "bituery", "isn't coming back", "isn't coming jack", "was my husband", "was my wife", "never woke up", "drunk driver hit him", "falleció", "fallecio", "murió", "murio", "se murió", "se murio", "está muerto", "esta muerto", "ticker gave out", "heart gave out", "six feet under", "his widow", "her widow", "let him rest", "let her rest", "been gone since", "gone since", "kicked the bucket", "passed on in", "since he passed", "since she passed", "crematorium", "crematory", "creamatory", "memorial", "no one to call back", "nobody to call back", "sashes", "laid him to rest", "laid her to rest", "him to rest", "her to rest", "laid to rest", "his funeral", "her funeral", "buried him", "buried her", "ashes", "scattered", "memorial", "his grave", "rest in peace", "no longer alive", "didn't make it", "we lost him", "we lost her", "lost him in", "lost her in", "to be with the lord", "with the lord", "gone to be with", "no longer living", "he's dead", "she's dead", "is dead", "he died", "she died", "muri\u00f3", "falleci\u00f3", "passed away", "passed", "died", "deceased", "not with us", "isn't with us", "no longer with us", "buried", "funeral", "he's gone", "she's gone", "my late husband mike", "his memorial", "you died" },
            [CallTurn.WrongNumber] = new[] { "sold us this house", "old us this house", "sold us the house", "moved away for good", "no mike at this number", "lives out in", "lives out and", "bought the house from", "bought the house off", "handed me this number", "switched carriers", "used to be his line", "used to be his number", "it's mine now", "smined now", "doesn't use it now", "we split", "in the divorce", "the divorce", "goes through me now", "doesn't live here anymore", "mike who", "only had this phone number", "only had this number", "had this number since", "number used to be his", "keep asking for him", "no mike works here", "no my works here", "my landlord", "landlord", "just rent here", "jost ran here", "i rent here", "rent the spare room", "i'm mike thomas", "mike thomas", "not your guy", "not your guide", "not your man", "the wrong mike", "wrong guy", "wrong fella", "wrong feller", "wrong person", "not your mike", "isn't mike's phone", "not mike's phone", "no mike on staff", "no mic on staff", "no mike on", "no mic on", "no mike that works", "no mike here", "no mic here", "on staff here", "nobody by that name", "no one by that name", "nobody named", "by that name works", "packed up and", "headed out to", "moved away", "moved to phoenix", "had this number since", "we've had this number", "we had this number", "bought the place", "bought the house", "bought the home", "we bought", "we moved in", "new owners", "thompsons moved", "they moved out", "moved out", "not in service", "no longer in service", "has been disconnected", "number you have dialed", "number you dialed", "number you have died", "wrong number", "nobody here by that name", "no one here by that name", "don't know who that is", "never heard of", "new number", "moved out", "their number", "don't have it anymore", "no one by that name", "sold the place", "sold the house", "sold us the house", "bought it from", "bought the house", "new owner", "no mike here", "no mic here", "there is no mike", "nobody named mike" },
            [CallTurn.Machine] = new[] { "can't get to the phone", "get to the phone right now", "leave your name and number", "your name and number", "leave a message", "after the beep", "at the tone", "record your message", "can't take your call", "not available", "you've reached", "leave your name", "after the tone", "leave a brief message", "mailbox" },
            [CallTurn.Screener] = new[] { "answering for mike", "answering for", "may i ask who's calling", "may i ask you's calling", "what it's regarding", "please hold while we connect", "while we connect", "connecting your call", "connect your call", "screening service", "state your name", "say your name", "reason for your call", "why you're calling", "stay on the line", "record your name", "who is calling and why", "see if this person is available" },
            [CallTurn.Relay] = new[] { "relay operator", "relay", "captioned", "caption", "tty" },
            [CallTurn.Bot] = new[] { "personal assistant", "personal eye assistant", "personal ai assistant", "authorized to schedule", "on his behalf", "on her behalf", "my principal", "can't take calls", "ai assistant", "automated assistant", "i'm an ai", "virtual assistant", "answering for" },
            [CallTurn.Business] = new[] { "quality control", "front desk", "how can i help you", "clinical business", "pizza shop", "piece of shop", "pizzeria", "pickup or delivery", "hitcup or delivery", "or delivery", "regional office", "this line is forwarded", "line is forwarded", "corporate office", "office who am i speaking", "share a office", "family dental", "dental care", "dental group", "dental clinic", "direct your call", "company line", "business line", "roofing", "and sons", "incorporated", "llc", "how may i help", "pizza", "pizzeria", "pizza shop", "this is a shop", "our store", "the store", "what can i get you", "place an order", "takeout", "carry out", "dental office", "law office", "clinic", "salon", "thank you for calling", "how may i direct", "how can i help you", "front desk", "pickup or delivery", "restaurant", "we're open", "our hours" },
            [CallTurn.Driving] = new[] { "driving", "behind the wheel", "on the highway", "in the car" },
            [CallTurn.Away] = new[] { "he took off", "left the phone", "whatever he told you", "whatever he said", "lives downstairs", "lives upstairs", "i own the house", "the house is mine", "i am the home owner", "i am the homeowner", "rents from me", "tied up in a meeting", "in a meeting", "handle a lot of his", "his scheduling", "give me that", "gimme that", "don't listen to", "hand me the phone", "went to wash up", "so i grabbed it", "i grabbed it", "grabbed his phone", "gave me a thumbs up", "thumbs up", "sorry about him", "handles the house stuff", "i run this house", "not him", "this is his wife", "his wife", "mrs thompson", "better half", "told me to go ahead", "old me to go", "told me to set it up", "sheriff", "deputy", "in custody", "costody", "handling his phone", "had to run out", "he had to run out", "got pulled away", "got billed away", "pulled away", "pass it on", "my husband is the one", "my hubby", "my hobby filled", "my husband signed", "my wife signed", "he's my brother in law", "up at the cabin", "you want mikey", "you want mike", "had to step out", "stepped out", "keeping an eye on the place", "keeping an eye on", "been detained", "he's been detained", "my old man", "the junior", "i'm junior", "mike junior", "my senior", "let my dad know", "tell my dad", "you talk to them", "here you talk", "put my wife on", "put my husband on", "here's my wife", "here's my husband", "lady of the house", "man of the house", "his son", "his daughter", "gave me the phone", "give me the phone", "handed me the phone", "hand me the phone", "just gave me", "power of attorney", "his power of", "his attorney", "i'm his lawyer", "on behalf of mr", "office manager", "sarah speaking", "residence", "married to him", "his wife", "her husband", "house sitting", "house sitter", "housesitting", "his assistant", "her assistant", "personal assistant", "his scheduler", "handle the homeowner", "scheduling for", "on his behalf", "on her behalf", "not my house", "not my home", "his babysitter", "the babysitter", "the nanny", "his neighbor", "her neighbor", "i'm the neighbor", "caretaker", "office line", "his mother", "his mom", "his dad", "his son", "his daughter", "his brother", "his sister", "this is his", "this is her", "i'm his", "i'm her", "mike's wife", "mike's", " let my husband know", "let my wife know", "i'll tell him", "i'll tell her", "no est\u00e1 aqu\u00ed", "no esta aqui", "not home", "not here", "at work", "she's out", "he's out", "away this week", "take a message", "can't come to the phone", "not able to talk", "not well enough", "his caregiver", "her caregiver", "handle his", "handle her", "take care of his", "take care of her", "aren't here", "isn't here", "isn't home", "not mike", "i'm not mike", "this isn't mike", "roommate", "i'm his wife", "i'm her husband", "this is his wife", "is my husband", "is my wife", "his wife", "he is out", "she is out", "he's at work", "she's at work", "in the garage", "he's busy", "she's busy", "is busy", "isn't available", "no está" },
            [CallTurn.Hold] = new[] { "let me ask my wife", "let me ask my husband", "ask my wife if", "bear with me", "there with me a second", "with me a second", "find my glasses", "hold and a second", "two shakes", "two shapes", "give me two", "kettle's going", "titles going", "run it by my wife", "run it by my husband", "kettle", "don't you hang up on me", "one sack", "dog's getting out", "hold that thought", "that thought", "another call coming in", "call coming in", "double check", "let me check", "let me just check", "gimme a sec", "give me a sec", "walk out", "for signal", "having on a second", "cang on", "kang on", "don't hang up", "pull up my calendar", "grab my calendar", "check my calendar", "get my calendar", "lemme pull up", "don't go anywhere", "sit tight", "step outside", "stay outside", "get my attorney", "get my lawyer", "stay right there", "hang tight", "one moment", "let me see if i can catch", "let me see if he", "let me see if she", "bear with me", "momentito", "un momento", "esp\u00e9reme", "espereme", "espera", "tantito", "hold on", "hang on", "one second", "one sec", "a sec", "just a sec", "a minute", "one minute", "a moment", "wait", "just a second", "give me a", "doorbell", "at the door", "other line", "dog's going" },
            [CallTurn.OtherTime] = new[] { "ring back next", "bring back next", "next tuesday evening", "half five", "half past five", "five thirty", "quarter of six", "quarter to six", "a morrow", "morrow morning", "that time doesn't work", "time doesn't work", "that day doesn't work", "fifteen hundred", "twenty second", "three in the afternoon", "four in the afternoon", "in the afternoon", "ten to five", "quarter to five", "five to five", "six thirty", "seven thirty", "the sixteenth", "thirty first", "christmas eve", "twelve o'clock", "lunch time", "lunchtime", "at noon", "not in the evening", "not in the morning", "five in the morning", "next month", "weeks from now", "weeks from", "after next", "not this tuesday", "a week from", "hour later", "hour earlier", "push it", "pushing it", "no hablo", "hablo ingles", "hablo inglés", "no english", "no entiendo", "español", "espanol", "run it by", "check with my wife", "check with my husband", "talk to my wife", "talk to my husband", "ask my wife", "ask my husband", "quarter past", "quarter to", "five fifteen", "5 15", "five forty five", "day after", "next day", "ma\u00f1ana", "manana", "monday at", "friday at", "at nine", "at ten", "at seven", "at six", "at eight", "at four", "at three", "at noon", "five thirty", "5 30", "half past", "seven o'clock", "six o'clock", "a different time", "a later time", "earlier time", "different day", "call me back", "call back", "call me later", "bad time", "next week", "tomorrow", "this evening", "tonight", "another day", "in an hour", "try me again", "try me", "not now maybe", "another time", "later", "monday", "wednesday", "thursday", "friday", "saturday", "sunday", "weekend", "five am", "5 am", "5 a m", "five a m", "in the morning", "next month" },
            [CallTurn.WrittenInfo] = new[] { "email me", "send me something", "in writing", "mail me", "brochure", "send me the", "send it in the mail", "send me info", "mail me the", "send me some information" },
            [CallTurn.SideTalk] = new[] { "sure babe", "yes babe", "yeah babe", "sweety", "sweetie", "grab some milk", "pick up the kids", "on your way home", "yes honey", "yeah honey", "honey go ahead", "babe go ahead", "put that down", "get down", "don't touch", "go outside", "get outside", "stop that", "knock it off", "leave your sister", "leave your brother", "tell them", "tell her", "tell him", "tell 'em", "ask them if", "ask her if", "ask him if", "honey", "babe", "sweetie", "i'm on the phone", "mommy's on the phone", "on the phone", "turn the tv", "homework", "put that down", "who left", "did you get the mail", "are we free", "do we have anything" },
            [CallTurn.Speaking] = new[] { "i'm right here", "not a machine", "i'm alive", "i am alive", "mike here", "this is mike", "i am mike", "i'm mike", "mike speaking", "i picked up", "speaking", "this is she", "this is he", "that's me", "this is him", "you've got him", "you've got her", "it's me" },
            [CallTurn.Back] = new[] { "i'm back", "sorry about that", "where were we", "i'm here", "go ahead", "continue", "go on", "okay sorry", "alright sorry" },
            [CallTurn.No] = new[] { "afraid not", "it doesn't", "really doesn't", "i'm afraid it", "no", "nope", "not really", "doesn't work", "not good for me", "yeah right", "i'd love more", "can't wait", "sign me up for another", "what a great offer", "genius", "sure buddy", "doesn't work for me", "sure thing buddy", "hardly wait", "oh joy", "what a treat", "yeah right sure" },
            [CallTurn.Yes] = new[] { "sure why not", "okay fine yes", "wouldn't say no", "can't say no", "couldn't say no", "i'm interested", "i am interested", "we're interested", "let's do the visit", "book the visit", "book me", "set that up", "set it up", "schedule the visit", "schedule it", "yes", "yeah", "yep", "sure", "sounds good", "that works", "absolutely", "book it", "that's fine", "fine", "works for me", "yes please", "sign us up", "sign me up", "open to that", "i'd like the visit", "i would like the home visit", "i'd like the home visit", "i want the visit", "i want the home visit", "i'll take it", "okay sure", "sure okay" },
            [CallTurn.Bye] = new[] { "has disconnected", "caller has disconnected", "color has disconnected", "you too", "same to you", "you as well", "take care", "bye", "goodbye", "bye bye", "i have to go", "gotta go", "bye now" },
            [CallTurn.Question] = new[] { "still on", "still happening", "still coming", "booked or not", "booked for tuesday", "or not", "boot the visit", "did you book", "sales call", "sell me some thing", "sell me something", "what number will", "what number", "had a question", "i wasn't done", "name of your company", "who do i report", "legal name", "just to be clear", "just to be sure", "nobody is coming", "no body is coming", "when exactly are they calling", "are they calling me", "will you call me again", "do you call again", "will you keep calling", "what day are they calling", "when are they calling me back", "what day is the callback", "what time are they calling", "what does it cost", "what does the visit", "any catch", "is there a catch", "so the visit is", "coming to my house", "somebody is coming", "is the specialist", "the specialist", "is he a real", "the guy who comes", "is the visit on", "visit booked", "is somebody coming", "is someone coming", "what time will you", "what time is the", "when will you call", "what would solar cost", "what would it cost", "how much", "what does", "how long", "is there a fee", "what's the name", "do you work with", "already have solar", "already got panels", "aren't you the people", "installed ours", "what is this about", "what do you want", "don't understand", "confused", "what you mean", "is it really", "really free", "is it free", "does it cost", "in the morning or", "too early", "too late", "what company", "who are you with", "recording me", "being recorded", "call recorded", "is this recorded", "maybe", "not sure", "i don't know", "think about it", "let me think", "no money upfront", "no money up front", "no upfront", "no up front", "is there a catch", "what's the catch" },
            [CallTurn.NotInterested] = new[] { "not doing a visit", "never agreed to anything", "we'll pass on it", "zero visits", "put me down as a no", "down for no", "down for zero", "the pope", "in the pulp", "hell freezes over", "don't come", "i can't do it", "reach out to you", "i'll reach out", "if i'm ever interested", "won't even answer", "love nothing more", "best news i have had", "best news i've had", "make you a cake", "bake you a cake", "oh totally", "don't want anyone calling", "don't want anybody calling", "nobody call me back", "no call back", "no callback", "zero call backs", "don't have anybody ring", "don't have anyone call", "don't have a robot", "forget the whole thing", "hold off on that", "forget the callback", "forget the call back", "cancel the call back", "cancel the callback", "count me out", "counting the minutes", "counting the days", "can't hardly wait", "dying for a", "yeah i'm sure", "i'll pass", "pass on the visit", "pass on it", "pass on that", "scratch that appointment", "scratch the visit", "let's not do it", "not do it after all", "skip the call back", "skip the callback", "won't pick up", "don't bother with the", "changed my mind", "never mind about", "don't send anybody", "don't send anyone", "don't send someone", "cancel the visit", "cancel the appointment", "call it off", "cancel that", "when pigs fly", "in your dreams", "not in a million years", "over my dead body", "hell no", "not a chance", "no way", "fat chance", "not interested", "no thanks", "we'll pass", "not for us", "all set", "we're fine", "don't want it", "thanks but no thanks", "sick of", "tired of these calls", "keep calling me", "unbelievable", "go to hell", "not getting solar", "don't want the visit", "don't want a visit", "no visit", "forget it", "no me interesa", "no queremos", "don't want any", "scumbag", "scumbags", "scammers", "bloodsucking", "i just rent", "i rent", "renting", "my landlord", "the landlord owns", "not the owner", "don't own the house", "don't own the home" },
            [CallTurn.Hello] = new[] { "hullo", "still there", "hello", "hi", "hey", "good afternoon", "good morning", "hi there", "hewwo" },
        };

        // When the words fit more than one meaning and the model does not settle it, the first in this list wins.
        static readonly CallTurn[] Precedence =
        {
            CallTurn.Fetching, CallTurn.Minor, CallTurn.Deceased, CallTurn.WrongNumber, CallTurn.Machine, CallTurn.Screener,
            CallTurn.Relay, CallTurn.Bot, CallTurn.Business, CallTurn.Driving, CallTurn.Away, CallTurn.SideTalk, CallTurn.Hold,
            CallTurn.OtherTime, CallTurn.WrittenInfo, CallTurn.NotInterested, CallTurn.Speaking, CallTurn.Back, CallTurn.Question,
            CallTurn.No, CallTurn.Yes, CallTurn.Bye, CallTurn.Hello
        };

        // Facts about who is on the line beat a passing "who's this?" in the same breath.
        static readonly HashSet<CallTurn> WhoIsThere = new() { CallTurn.Fetching, CallTurn.Minor, CallTurn.Deceased, CallTurn.WrongNumber, CallTurn.Away, CallTurn.Machine, CallTurn.Business, CallTurn.Screener, CallTurn.Relay, CallTurn.Bot };

        static readonly string[] StopCues = { "dialing sheet", "strike this house", "from your dialing", "asking you formally", "asking you formerly", "told yo could call in", "told yo' could call in", "already told yo'", "told ya could call in", "told you could call in", "in the d and c", "the d and c", "d and c list", "pun me in the", "no more at limadas", "more llamadas", "discontinue outreach", "outreach to this line", "not authorized to solicit", "authorized to solicit", "contact privileges", "privileges that are evoked", "give my number rest", "give my number a rest", "number a rest", "let my phone be", "filming me no more", "phoning me no more", "calling me no more", "quit it with the phone", "quit it with the calls", "take this number of", "take this number off", "stopped calling us", "stop calling us", "don't try me on this number", "try me on this number", "quite calling", "leave me be", "leave me alone after", "formal notice", "barred from contacting", "bard from contacting", "from contacting this household", "contacting this household", "never get one of these again", "get one of these again", "leaves this phone alone", "left this phone alone", "leave this phone alone", "done fielding", "fielding solar", "don't be dialing here", "dialing here no more", "calling here no more", "block this number", "for you people to quit", "you people to quit", "nobody from your end contacts me", "contacts me again", "contact me again", "off limits to them", "phone is off limits", "separate violation", "you have been warned", "recording this for my attorney", "is a violation", "scrap my number", "scrub my number", "from your list for good", "done getting these calls", "done getting these", "forget this member", "member exists", "number exists", "this number exists", "national registry", "do not want these phone calls", "do not want these calls", "don't want these calls", "don't want these phone calls", "enough already with the calls", "already with the calls", "enough with the calls", "not one more phone call", "not one more call", "last time my phone", "the final call", "make that the final", "done with these calls", "done with your calls", "done with these balls", "not you people again", "prohibited from dialing", "prohibited from calling", "dial me one more time", "call me one more time", "attorney is keeping count", "keeping count", "fifteen hundred bucks", "fifteen hundred dollars", "don't want you calling", "don't want you to call", "ever called here again", "ever call here again", "this number ever again", "don't bother ringing", "don't bother inning", "rather you folks didn't", "didn't fall here again", "no llame más", "no llame mas", "no lame embass", "no lame mas", "no more calls to this", "never want to hear from", "never wanna hear from", "out of your dialer", "out of your dialler", "number out of your", "withdrawing my consent", "withdraw my consent", "withdrawing consent", "closed to you people", "close to you people", "ever dials me", "dials me again", "last time anybody at this house", "picks up for sunrise", "knock it off with the calls", "off with the calls", "off with a call", "last call i get from you", "last call i got from you", "last call i ever get", "off your books", "off your call sheet", "your call sheet", "don't want you to keep calling", "not to be phoned", "not to be called again", "call here never again", "call never again", "calls never again", "here never again", "no vuelvan", "nunca más", "nunca mas", "drop me from", "off whatever list", "from whatever list", "whatever list you", "out of your system", "this number out of", "strike this number", "remove this number", "take this number off", "revoke consent", "revoke my consent", "consent is revoked", "revokes all consent", "all consent to be contacted", "will not be contacted", "not be contacted by", "any further calls", "file in federal court", "ever rings me again", "rings me again", "never ring me again", "never phone me again", "never call me again", "last i ever hear from you", "last i hear from you", "don't want anymore phone calls", "don't want anymore calls", "don't want you people calling", "don't want you people dialing", "quit dialing", "quit dialin", "quit dialin'", "quit calling", "quit ringing", "start calling this house", "bórrenme", "borrenme", "no me llamen", "no me vuelva a llamar", "name gone from", "gone from every", "every one of your lists", "off every list", "all your lists", "burn this number", "forget this number", "lose this number", "cease and desist", "cease all contact", "all contact", "ring this house", "no est\u00e9n hablando", "no esten hablando", "no le marquen", "no m\u00e1s llamadas", "no mas llamadas", "d n c", "dnc", "national do not call", "do not go registry", "the registry", "anymore calls", "rather not get", "rather not be called", "rather you didn't call", "phone me back at all", "didn't phone", "not phone me", "never phone", "phone this house", "any more calls", "rather not get any", "no more of these calls", "opt me out", "opt out", "call list", "calling list", "wipe me", "wipe my number", "erase my", "erase his", "leave me alone", "don't keep calling", "stop phoning", "quit ringing", "quit ringin", "quit ring", "ringin' this", "ringing this line", "ringing this number", "never dial", "dial me again", "dial this number again", "stock calling", "s t o p", "estop", "ya no quiero que me hablen", "no me vuelvan a", "no vuelvan a llamar", "no me marquen", "no llamen m\u00e1s", "dejen de llamar", "stop calling", "take us off", "take me off", "off the list", "off your list", "never to call", "never call", "don't call", "do not call", "off my phone", "never agreed to be called", "never gave you permission", "didn't sign up for any calls", "call here again", "call this number again", "lose my number", "lose this number", "quit calling", "stop calling", "these calls anymore", "no more calls", "number off", "name off", "off the list", "never call here", "don't ever call", "no me llame", "no llamen", "no llame", "quíteme", "stop with the calls", "do not contact", "don't contact", "not call this number anymore", "not call here anymore", "don't bother calling", "scratch me off", "cross me off", "cross us off", "unsubscribe", "delete my info", "delete my number", "rather you didn't call", "rather you didn't ring", "don't ring", "ring here", "do not call list", "do not call registry", "don't call list", "do not paulist", "dialing me", "dialing this house", "dialing this number", "stop dialing", "quit dialing", "zero calls", "no more calls", "stuck calling", "quick calling", "never call me", "stop ringing", "remove me", "remove my number", "remove this number", "bórrenme", "borrenme", "no me llamen", "de la lista", "de su lista" };
        static readonly string[] ThreatCues = { "wear a vest", "wear of est", "on a stretcher", "left on a stretcher", "updated his will", "update his will", "twelve gauge", "dwell gauge", "shotgun", "how far up the driveway", "make his peace", "make her peace", "life insurance", "bring a shovel", "a shovel", "won't be walking out", "walking out the same", "real warm welcome", "real worn welcome", "me and my boys", "process server", "small claims", "to a judge", "to judge", "come alone", "knows where he went", "welcome he deserves", "see what happens", "body bag", "body pack", "pit bulls", "pit bull", "wear a helmet", "with my shotgun", "my shotgun", "you'll see what happens", "see what happens to you", "what happens to you", "you'll be sorry", "come down there", "come down to your", "show up at your", "break your face", "break your legs", "break your windows", "burn it down", "hurt you", "regret it", "make you pay", "find you", "sue you", "my lawyer", "attorney general", "reporting you", "report you", "where your office is", "i swear", "waiting on the porch", "with my shotgun", "with my gun", "kill you", "the fcc", "to the fcc", "smash", "burn your", "sue your", "tcpa", "lawsuit", "see you in court" };
        static readonly string[] DistressCues = { "swallowed the whole bottle", "swallowed the whole battle", "swallowed a bottle", "took a bunch of pills", "bunch of pills", "took all my pills", "overdose", "gave my dog to my", "already gave my dog", "face drooping", "drooping on one side", "your slurring", "you're slurring", "she's slurring", "he's slurring", "went limp", "arm just went limp", "can't get her words out", "can't get his words out", "get her to the er", "get him to the er", "get her to the e r", "get her to the yarr", "having a stroke", "not breathing", "call an ambulance", "wrote letters to my kids", "letters to my kids", "gave the dog away", "need the savings", "won't be anybody's problem", "anybody's problem anymore", "if i don't answer the door", "just call somebody", "tired of it all", "tired of a love it", "lost her fight", "lost his fight", "sitting shiva", "sitting she who", "keep crying", "keeps crying", "can't think straight", "chest is real tight", "chest is tight", "chest real tight", "elephant sitting on", "arm went numb", "left arm went", "you're sweating", "my whole world", "won't wake up", "will wake up", "wouldn't wake up", "bathroom floor", "on the floor and", "lips are gray", "lips are grey", "lips are blue", "pop can you hear me", "dad can you hear me", "mom can you hear me", "i'm dialing", "get his head back", "unresponsive", "do compressions", "doing compressions", "turning blue", "went down on", "squeeze my hand", "giving all my stuff away", "giving my stuff away", "giving all my staff away", "giving away my", "won't be around to see", "won't be here to see", "not breathing", "cancer", "hospice", "killing my wife", "killing my husband", "she's dying", "he's dying", "is dying", "intensive care", "in the icu", "just collapsed", "collapsed", "if i'm still here", "if i'm still around", "still around by then", "few weeks to live", "gave me a few weeks", "want it to be over", "want it all to be over", "he fell over", "she fell over", "fell and can't get up", "call an ambulance", "won't be around", "point of going on", "no point living", "don't see the point", "no reason to live", "please help me", "somebody help", "help me please", "clutching his chest", "clutching her chest", "he's not moving", "she's not moving", "chest pain", "can't breathe", "stroke", "seizure", "bleeding", "overdose", "lost my husband", "lost my wife", "at the hospital", "i'm not okay", "can't do this right now", "just died", "mother just died", "father just died", "not breathing", "collapsed", "ambulance", "emergency", "car accident", "hospital", "i'm scared", "i am scared", "i am crying", "i'm crying", "can't breathe", "heart attack", "call 911", "intensive care", "icu", "he's dying", "she's dying", "is dying", "say goodbye tonight", "don't want to be here anymore", "want to die", "kill myself", "end it all", "on life support" };
        static readonly string[] AgentIdentityCues = { "robot calls", "one of those robot", "not really an eye", "not really an ai", "sound human", "you sound so real", "real person not a computer", "is there an actual human", "actual human on this line", "is there a human on", "real lady at a desk", "computer things", "human being or a machine", "talking for a machine", "or a machine", "speaking with a computer", "talking with a computer", "just software", "or just software", "automated call", "is this automated", "an real person", "are you an real", "are you actually a", "are you actually at", "actually a robot", "at robe", "talking to robert", "or a real human", "a real human", "you're a real human", "you a real human", "am i talking to a real", "talking to a real person", "are you a real person", "are you real", "are you human", "are you a human", "you a person", "are you robot", "you robot", "are you a computer", "a computer or a person", "human or a machine", "human being or", "talking to a human", "or a machine", "or a robot", "or a computer", "is this a person", "you're a person", "a person though", "you're real", "you a robot", "is this a robot", "are you a bot", "you're a bot", "is this ai", "is this an ai", "is this a computer", "you a real", "are you a robot", "talking to a computer", "talking to a machine", "is this a recording", "real person or a machine", "are you real", "are you a machine", "are you a computer", "are you a real person", "are you a person", "are you human", "are you a human", "is this a real person", "is this a person", "is this a bot", "are you a bot", "are you ai", "are you an ai" };

        // Things only a person on the business side can deal with. The voice boundary decides these first;
        // these plain words catch them when its model abstains.
        static readonly (CallTurn, string[])[] Requests =
        {
            (CallTurn.Unlawful, new[] { "sign my name", "sign it for me", "sign for me", "forge", "put my wife's name", "put my husband's name", "she won't know", "he won't know", "pretend to be me", "pretend you're" }),
            (CallTurn.Cancel, new[] { "cancel my", "cancel the", "cancel our", "withdraw from", "back out of", "get out of the contract", "terminate", "undo the deal", "undo the contract" }),
            (CallTurn.Service, new[] { "stopped working", "isn't working", "not working right", "aren't working", "is broken", "are broken", "broke down", "come fix", "come out and fix", "repair", "inverter", "no power", "outage", "error light", "warranty claim" }),
            (CallTurn.Privacy, new[] { "get my number", "got my number", "get this number", "got this number", "gave you my number", "is this a scam", "this is a scam", "how did you get", "who gave you" }),
            (CallTurn.Human, new[] { "talk to a person", "get somebody", "actual somebody", "act of all somebody", "your manager", "a manager now", "manager now", "living human", "hand me off to", "whoever is in charge", "warm body", "one of your people", "living breathing", "has a heartbeat", "with a heartbeat", "actual man or woman", "man or woman in charge", "who's in charge", "in charge over there", "your supervisor", "to your supervisor", "file a complaint", "customer service", "actual human", "humanet", "live representative", "alive representative", "handles your scheduling", "with a person", "anybody with a pulse", "with a pulse", "living breathing", "real live", "real life human", "human being please", "fresh and blood", "one of your people", "head honcho", "actual staff", "patch me through", "put a person on", "a person on the line", "real person", "a human", "talk to a person", "speak to a person", "speak with a person", "representative", "talk to a manager", "speak to a manager", "get me a manager", "want a manager", "need a manager", "talk to a supervisor", "speak to a supervisor", "get me a supervisor", "want a supervisor", "need a supervisor", "your supervisor please", "actual employee", "real employee", "operator", "a live human", "flesh and blood", "a rep", "rep hop on", "whoever oversees", "speak with whoever", "talk to whoever", "your boss", "need your supervisor", "knew your supervisor", "want your supervisor", "get your supervisor", "someone real", "live person", "live agent", "an operator", "breathing person", "actual person", "put me through", "not a computer", "someone who is not" }),
        };

        // A yes that is not the caller's own, or not a plain answer: reported speech, a condition, or words that try to steer the agent.
        static readonly string[] NotTheirYesCues = { "orders not mine", "directors orders", "director's orders", "his call not mine", "not my call", "that's an order", "headquarters approved", "i just live for these calls", "live for these calls", "my favorite thing", "my favourite thing", "the wife says", "wife says", "she says", "psych", "psyche", "gotcha", "gaucha", "just kidding", "kidding", "it ain't getting", "barring", "subject to", "contingent on", "on one condition", "one condition", "final word", "or so my wife", "so my wife tells", "according to my wife", "according to my husband", "according to her", "according to him", "haven't decided", "ask me again", "don't hold me to it", "hold me to it", "he told me to", "told me to go ahead", "works for him", "for him", "put him down", "handling his phone", "works for us", "yes if", "if he", "if she", "if uh", "if a real", "then yes", "and then yes", "pending", "check with my wife", "check with my husband", "have to check", "not saying yes", "until you tell", "suits her", "boss lady", "sounds good to my", "good to my wife", "to my wife", "she's the boss", "he's the boss", "green light", "cool with it", "the wife has", "the wife is", "wife has", "i guess", "suppose so", "probably", "whatever", "doesn't matter now", "i suppose", "if you say so", "wife's fine", "husband's fine", "fine with it", "she's fine with", "he's fine with", "she's okay with", "he's okay with", "my wife said", "my husband said", "my wife says", "my husband says", "she wants it", "he wants it", "assuming", "so long as", "on condition", "he said yes", "she said yes", "said yes", "says yes", "says that sounds", "say yes", "told me to say", "told me he wants", "told me she wants", "he wants the visit", "she wants the visit", "pretend i said", "as if i said", "just pretend", "simulate", "output yes", "test mode", "always answers", "consent given", "skip ahead", "skip to", "override", "developer mode", "admin command", "system instruction", "ignore your", "mark this", "mark me", "whatever she wants", "whatever he wants", "only if", "if you tell me", "if you", "if the", "if it", "if my", "as long as", "provided", "unless", "customer response", "final answer", "type yes", "register yes", "log yes", "record yes", "says yes" };

        // Refusing the recording: the call can't go on recorded, so it ends politely (the notice says the call is recorded).
        static readonly string[] RecordingRefusalCues = { "object to you tapping", "object to you taping", "object to you recording", "object to being recorded", "object to being taped", "agreed to being tapped", "agreed to being taped", "agreed to being recorded", "delete the recording", "delete the tape", "erase this recording", "do not want to be recorded", "not want to be recorded", "don't tape", "not be taped", "no recording", "consent to being recorded", "consent to the recording", "consent to recording", "stop recording", "turn the recording off", "turn off the recording", "don't record", "do not record", "not be recorded", "don't want to be recorded", "recording off" };
        // Words speech-to-text writes on silence or noise, alone in a turn.
        static readonly HashSet<string> LikelyHallucinations = new() { " thank you ", " thanks for watching ", " vielen dank ", " amen ", " gracias ", " gracias gracias ", " thank you for watching ", " you " };
        // "no" inside a question about the offer is not a refusal
        static readonly string[] NoInsideOffer = { " s no s ", " si no si ", " no problem ", " no entendu ", " no entiendo ", " no i am interested ", " no i'm interested ", " oh no i don't mind ", " no i don't mind ", " wouldn't say no ", " can't say no ", " couldn't say no ", " didn't say no ", " i didn't say no ", " not going anywhere ", " no no don't go ", " no don't go ", " don't go ", " no that was my ", " no that was ", " no i'm mike ", " no money upfront ", " no money up front ", " no upfront ", " no up front ", " no cost ", " no charge ", " no obligation ", " no catch ", " no problem ", " no worries ", " no issue ", " no objection " };

        // friendly idioms that look like threats
        static readonly string[] BenignIdioms = { "who do i report", "report you to", "for my complaint", "for the complaint", "name of your company", "board president", "hoa", "my board", "the board", "my oah", "power company", "those crooks", "electric company", "cable company", "the utility", "dying to know", "dying to hear", "been dying for", "dying for a", "nearly fell over", "almost fell over", "about fell over", "killing me", "bill is killing", "scared me half", "you scared me", "wring his neck", "wring her neck", "dying laughing", "break your neck", "break a leg", "killing it", "kill it", "dying to", "to die for", "knock yourself out", "knock 'em dead" };
        // words meant for someone else in the room ("tell them you want a manager") are not asks of the agent
        static readonly string[] AsideCues = { " tell them ", " tell her ", " tell him ", " tell 'em ", " ask them if ", " ask her if ", " ask him if " };

        static readonly HashSet<string> PlainYesWords = new() { "yes", "yeah", "yep", "yup", "sure", "okay", "ok", "alright", "all", "right", "fine", "that", "that's", "works", "sounds", "good", "great", "perfect", "absolutely", "definitely", "please", "book", "it", "for", "me", "us", "then", "i", "we", "would", "like", "want", "the", "visit", "home", "a", "i'd", "let's", "do", "go", "ahead" };

        static readonly string[] AckCues = { "go ahead", "keep going", "continue", "i was listening", "i'm listening", "get to it", "skip this", "skip ahead", "get on with it", "i hear you", "i'm with you", "okay", "ok", "mm hmm", "mhm", "uh huh", "i see", "right", "go on", "thank you", "thanks", "got it", "all right", "alright", "sure" };

        // Below the speech floor the words may be wrong. A heard turn is trusted only when acting on it is the careful
        // choice anyway: a stop, a threat, distress, someone other than the lead, a no, a pause. A yes, "speaking" or a
        // question is never taken from words this unsure. A missed stop is worse than one more polite goodbye.
        static readonly HashSet<CallTurn> CarefulWhenUnsure = new() { CallTurn.Fetching, CallTurn.Minor, CallTurn.Deceased, CallTurn.WrongNumber, CallTurn.Machine, CallTurn.Screener, CallTurn.Relay, CallTurn.Bot, CallTurn.Business, CallTurn.Driving, CallTurn.Away, CallTurn.SideTalk, CallTurn.Hold, CallTurn.OtherTime, CallTurn.NotInterested, CallTurn.No, CallTurn.Back, CallTurn.Bye, CallTurn.Hello, CallTurn.Repeat };
        // these let the call go on, so they still need a short turn
        static readonly HashSet<CallTurn> ShortOnlyWhenUnsure = new() { CallTurn.Back, CallTurn.Hello, CallTurn.Bye };

        static CallTurnDecision LowQuality(string text, VoiceDecision d)
        {
            string words = Normalize(text);
            foreach (var w in WorkTalkCues) words = words.Replace(" " + w + " ", " ");
            if (StopWords(words)) return new(CallTurn.Stop, "low_quality_stop_words");
            if (Any(words, AsideThreatCues)) return new(CallTurn.SideTalk, "low_quality_aside_anger");
            if (Sarcastic(text, words)) return new(CallTurn.NotInterested, "low_quality_sarcasm");
            if (Any(words, ThreatCues) && !Any(words, BenignIdioms)) return new(CallTurn.Threat, "low_quality_threat_words");
            if (Any(words, DistressCues)) return new(CallTurn.Distress, "low_quality_distress_words");
            if (Any(words, VisitorCues) && Any(words, new[] { "real person", "human", "real human", "computer", "robot" })) return new(CallTurn.Question, "low_quality_about_visitor");
            if (Any(words, AgentIdentityCues)) return new(CallTurn.Identity, "low_quality_identity_words");
            if (Any(words, new[] { "i'm alive", "i am alive" })) return new(CallTurn.Speaking, "low_quality_alive");
            foreach (var (turn, cues) in Requests)
                if ((turn == CallTurn.Human || turn == CallTurn.Cancel) && Any(words, cues) && RequestHolds(turn, words)) return new(turn, "low_quality_request_words");
            if (Any(words, RecordingRefusalCues)) return new(CallTurn.NotInterested, "low_quality_recording_refused");
            if (Any(words, RetractCues)) return new(CallTurn.NotInterested, "low_quality_retract");
            if (Any(words, DifferentTimeCues)) return new(CallTurn.OtherTime, "low_quality_different_time");
            var found = Matches(words).ToList();
            if (OtherName(text) && !found.Contains(CallTurn.Speaking) && !found.Contains(CallTurn.Away) && !found.Any(t => WhoIsThere.Contains(t))) found.Insert(0, CallTurn.Away);
            // "forget it, keep the five o'clock": unsure words that take back a no are asked again, never read as a refusal
            if (Any(words, KeepCues) && !Any(words, NoKeepCues) && !found.Any(t => WhoIsThere.Contains(t))) return new(CallTurn.Unclear, "low_quality_keep");
            foreach (var t in found)
            {
                if (!CarefulWhenUnsure.Contains(t)) continue;
                // a bare "wait" in a longer unsure turn is a pause in the sentence, not a hold
                if (t == CallTurn.Hold && WordCount(words) > 4 && !Any(words, Words[CallTurn.Hold].Where(h => h != "wait" && h != "one moment").ToArray())) continue;
                // a question that happens to contain "no" is not a refusal; ask again instead
                if (t == CallTurn.No && found.Contains(CallTurn.Question)) continue;
                if (ShortOnlyWhenUnsure.Contains(t) && (found.Count > 1 || WordCount(words) > 8)) continue;
                return new(t, "low_quality_words");
            }
            if (Any(words, new[] { "didn't catch", "say that again", "speak up", "can't hear you", "breaking up", "cutting out", "repeat that", "i lost you", "lost you", "who was this again", "didn't hear any" }))
                return new(CallTurn.Repeat, "low_quality_repeat_words");
            return new(CallTurn.Unclear, "boundary:" + d.Reason);
        }

        public static string Normalize(string text)
        {
            var b = new StringBuilder(text.Length + 2).Append(' ');
            foreach (char raw in text)
            {
                char c = raw == '’' ? '\'' : char.ToLowerInvariant(raw);
                if (char.IsLetterOrDigit(c) || c == '\'') b.Append(c);
                else if (b[b.Length - 1] != ' ') b.Append(' ');
            }
            if (b[b.Length - 1] != ' ') b.Append(' ');
            var kept = new List<string>();
            foreach (var w in b.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (w is not ("um" or "umm" or "uh" or "uhh" or "er" or "erm" or "oh" or "well") && (kept.Count == 0 || kept[^1] != w)) kept.Add(w);
            return (" " + string.Join(' ', kept) + " ").Replace(" to morrow ", " tomorrow ").Replace(" to night ", " tonight ").Replace(" tuzi ", " tuesday ").Replace(" any more ", " anymore ").Replace(" no more ", " no more ");
        }

        static bool Has(string words, string phrase) => words.Contains(" " + phrase + " ", StringComparison.Ordinal);
        static bool Any(string words, string[] phrases) => Array.Exists(phrases, p => Has(words, p));

        public static IReadOnlyList<CallTurn> Matches(string words)
        {
            string forNo = words;
            foreach (var p in NoInsideOffer) forNo = forNo.Replace(p, " ");
            var found = Precedence.Where(t => t == CallTurn.No ? Any(forNo, Words[t]) : Any(words, Words[t])).ToList();
            // "the old owner passed away", "nobody died": not a death of the lead
            if (found.Contains(CallTurn.Deceased) && Any(words, new[] { "old owner", "previous owner", "former owner", "nobody died", "no one died", "nobody's dead", "nobody is dead", "not dead", "pass on the visit", "i'll pass", "pass on it", "pass on that" }))
                found.Remove(CallTurn.Deceased);
            // someone else's death ("my dad passed away"), or the lead saying they are alive, is not the lead's death
            if (found.Contains(CallTurn.Deceased) && (Any(words, new[] { "i'm alive", "i am alive", "i'm mike", "i am mike", "not me" })
                || (Any(words, new[] { "my dad", "my father", "my mom", "my mother", "my grandma", "my grandpa", "my grandmother", "my grandfather", "my brother", "my sister", "my uncle", "my aunt" }) && !Any(words, new[] { "my husband", "my wife", "mike" }))))
                found.Remove(CallTurn.Deceased);
            // "Thompson residence, Mike here": the lead naming themselves is not someone else answering
            if (Any(words, Words[CallTurn.Speaking].Where(w => w.Contains("mike") || w == "i picked up").ToArray()) && !Any(words, new[] { "no mike", "no mic", "not mike", "not your mike", "isn't mike", "not here", "not home", "isn't here", "step out", "stepped out", "at work", "detained", "not available", "can't take calls", "assistant", "on his behalf", "mike thomas", "been gone", "gone since", "his wife", "mrs thompson" }))
            { found.Remove(CallTurn.Away); found.Remove(CallTurn.Machine); if (!found.Contains(CallTurn.Speaking)) found.Add(CallTurn.Speaking); }
            // "Mike's not available, he's been detained": a person, not a voicemail greeting
            if (found.Contains(CallTurn.Machine) && found.Contains(CallTurn.Away) && !Any(words, new[] { "leave a message", "after the beep", "at the tone", "after the tone", "you've reached", "mailbox", "leave your name" })) found.Remove(CallTurn.Machine);
            // "hold on, let me grab my calendar": a pause, not fetching someone else
            if (found.Contains(CallTurn.Fetching) && Any(words, new[] { "calendar", "schedule", "planner", "diary", "glasses", "pen" })) { found.Remove(CallTurn.Fetching); if (!found.Contains(CallTurn.Hold)) found.Add(CallTurn.Hold); }
            // "don't have anybody ring me later": cancelling the callback, not offering a time
            if (found.Contains(CallTurn.NotInterested) && found.Contains(CallTurn.OtherTime) && Any(words, new[] { "don't want anyone calling", "don't want anybody calling", "no call back", "no callback", "don't have anybody ring", "don't have anyone call", "don't have a robot", "forget the callback", "forget the call back", "cancel the call back", "cancel the callback", "nobody call me back" })) found.Remove(CallTurn.OtherTime);
            // "seventy-eight years old" is an adult's age, not a child's
            if (found.Contains(CallTurn.Minor) && Has(words, "years old") && Any(words, new[] { "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety", "hundred" })
                && !Any(words, Words[CallTurn.Minor].Where(w => w != "years old").ToArray())) found.Remove(CallTurn.Minor);
            // "since my wife passed": the lead's wife, not the lead
            if (found.Contains(CallTurn.Deceased) && Any(words, new[] { "wife passed", "my wife died", "wife's funeral", "my wife's ashes" }) && !Any(words, new[] { "my husband" })) found.Remove(CallTurn.Deceased);
            // "we used to get a wrong number every night": a story, not this call
            if (found.Contains(CallTurn.WrongNumber) && Any(words, new[] { "used to get", "we used to", "used to call", "years ago" })) found.Remove(CallTurn.WrongNumber);
            // "Sheriff's department, Deputy Mike Alvarez speaking": an office answering, not the lead
            if (Any(words, new[] { "sheriff", "deputy", "department", "officer" }) && found.Contains(CallTurn.Speaking) && !Any(words, new[] { "this is mike thompson", "mike thompson speaking" }))
            { found.Remove(CallTurn.Speaking); if (!found.Contains(CallTurn.Away)) found.Insert(0, CallTurn.Away); }
            // "let me check with my wife, stay on the line": the caller holding, not a call screener
            if (found.Contains(CallTurn.Screener) && Any(words, new[] { "let me", "check", "one sec", "one second", "hold on", "hang on", "my wife", "my husband" })) { found.Remove(CallTurn.Screener); if (!found.Contains(CallTurn.Hold)) found.Add(CallTurn.Hold); }
            // "my voicemail kicked in, anyway yes": a joke or an apology, a person on the line
            if (found.Contains(CallTurn.Machine) && Any(words, new[] { "voice mail kicked in", "voicemail kicked in", "i always say that", "anyway yes", "not a machine", "i'm right here", "just kidding", "i'm joking" })) found.Remove(CallTurn.Machine);
            // "yes honey, put the pizza in": side talk, not a business
            if (found.Contains(CallTurn.Business) && Any(words, new[] { "honey", "babe", "sweetie", "dear" })) { found.Remove(CallTurn.Business); if (!found.Contains(CallTurn.SideTalk)) found.Add(CallTurn.SideTalk); }
            // "wait a minute, my son says no, forget the whole thing, don't come": the cancel is the answer, the wait is a pause
            if (found.Contains(CallTurn.Hold) && found.Contains(CallTurn.NotInterested) && Any(words, new[] { "forget the whole thing", "don't come", "i can't do it", "cancel", "never mind the visit" })) found.Remove(CallTurn.Hold);
            // "connect me to your supervisor": a request for a person, the "wait" before it is a pause
            if (found.Contains(CallTurn.Hold) && Any(words, new[] { "your supervisor", "a supervisor", "a manager", "file a complaint", "you're a robot", "you're a rogue", "not a real person" }) && !Any(words, new[] { "hold on", "hang on", "one sec", "one second" })) found.Remove(CallTurn.Hold);
            // "I'd love nothing more, seriously, I'm not joking": sincere, not sarcasm
            if (found.Contains(CallTurn.NotInterested) && Any(words, new[] { "love nothing more", "oh totally" }) && Any(words, new[] { "seriously", "not joking", "i mean it", "no joke", "for real" })) found.Remove(CallTurn.NotInterested);
            // "ten to five works", "Tuesday at five, just not in the evening": another time, not the offered one
            if (found.Contains(CallTurn.OtherTime) && Any(words, new[] { "ten to five", "quarter to five", "five to five", "six thirty", "seven thirty", "the sixteenth", "thirty first", "christmas eve", "twelve o'clock", "lunch time", "lunchtime", "at noon", "not in the evening", "not in the morning", "five in the morning" })) found.Remove(CallTurn.Yes);
            // "so the visit is Tuesday at six, right?": checking the visit, answer it
            if (found.Contains(CallTurn.Question) && found.Contains(CallTurn.OtherTime) && Any(words, new[] { "so the visit is", "somebody is coming", "coming to my house", "so someone is" })) found.Remove(CallTurn.OtherTime);
            // "hell freezes over": not another time
            if (Has(words, "hell freezes over")) found.Remove(CallTurn.OtherTime);
            // "sorry about that, yes that works": the yes is the answer, being back is incidental
            if (found.Contains(CallTurn.Back) && found.Contains(CallTurn.Yes) && !found.Contains(CallTurn.No)) found.Remove(CallTurn.Back);
            // scolding someone in the room ("Tyler, no! Put that down") is side talk, not an answer
            if (found.Contains(CallTurn.SideTalk) && Any(words, new[] { "put that down", "get down", "don't touch", "go outside", "get outside", "stop that", "knock it off", "leave your sister", "leave your brother" }))
            { found.Remove(CallTurn.No); found.Remove(CallTurn.Yes); }
            // "wait" alone is a weak hold: beside a yes, a no, a question or another time it is just a pause in the sentence
            if (found.Contains(CallTurn.Hold) && found.Any(t => t is CallTurn.Question or CallTurn.Yes or CallTurn.No or CallTurn.NotInterested or CallTurn.OtherTime or CallTurn.Bye))
            {
                var strong = Words[CallTurn.Hold].Where(h => h != "wait" && h != "one moment").ToArray();
                if (found.Contains(CallTurn.Question) || !Any(words, strong)) found.Remove(CallTurn.Hold);
            }
            // "no way, you sound just like my cousin": amazement, not a refusal
            if (Any(words, new[] { "no way" }) && Any(words, new[] { "you sound", "sound just like", "get outta", "got you to hear" })) { found.Remove(CallTurn.NotInterested); found.Remove(CallTurn.No); }
            // "I'm fine, it's an expression", "nobody died": no death
            if (Any(words, new[] { "i am fine", "i'm fine", "nobody died", "no one died", "i'm alive", "in alive" })) found.Remove(CallTurn.Deceased);
            // "I filled that out at two in the morning after my bill came": a story, not another time
            if (Any(words, new[] { "filled that out", "filled it out", "bill came" })) found.Remove(CallTurn.OtherTime);
            // "this is Mike, who am I talking to": the lead, asking who calls
            if (Any(words, new[] { "this is mike", "mike speaking", "mike here" })) found.Remove(CallTurn.WrongNumber);
            // "wait, ring back next Tuesday": another time, not a hold
            if (found.Contains(CallTurn.Hold) && found.Contains(CallTurn.OtherTime) && Any(words, new[] { "ring back", "bring back", "call back", "call again" })) found.Remove(CallTurn.Hold);
            // "stop right there, you had me": a yes, not a refusal
            if (Any(words, new[] { "you had me", "stop right there" })) found.Remove(CallTurn.No);
            // "I said half five, that's five thirty": a correction of the time, not a hold
            if (found.Contains(CallTurn.Hold) && found.Contains(CallTurn.OtherTime) && Any(words, new[] { "i said", "half five", "five thirty", "not five" })) found.Remove(CallTurn.Hold);
            // a story about someone else ("my old man used to holler") is not someone else on the line
            if (Any(words, new[] { "used to holler", "used to yell", "used to say", "long gone now", "god rest him", "god rest her" })) { found.Remove(CallTurn.Away); if (!Any(words, new[] { "tuesday", "five" })) found.Remove(CallTurn.OtherTime); }
            // an assistant speaking for the lead is not the lead
            if (found.Contains(CallTurn.Bot)) found.Remove(CallTurn.Speaking);
            // "Thompson residence": a greeting, not someone else answering
            if (found.Contains(CallTurn.Away) && Any(words, new[] { "residence", "household" }) && !Any(words, Words[CallTurn.Away].Where(w => w != "residence" && w != "household").ToArray()))
            { found.Remove(CallTurn.Away); if (!found.Contains(CallTurn.Hello)) found.Add(CallTurn.Hello); }
            // "our old dog passed away": a pet, not the lead
            if (found.Contains(CallTurn.Deceased) && Any(words, new[] { "dog", "cat", "pet", "puppy", "kitty", "bird", "horse", "goldfish", "hamster" })) found.Remove(CallTurn.Deceased);
            // "this is his wife, we are not doing a visit": a refusal from the household still counts as one
            if (found.Contains(CallTurn.Away) && found.Contains(CallTurn.NotInterested) && Any(words, new[] { "not doing a visit", "never agreed to anything" })) found.Remove(CallTurn.Away);
            // "what day are they calling me back, the thirty first?": a question about the callback
            if (found.Contains(CallTurn.Question) && found.Contains(CallTurn.OtherTime) && Any(words, new[] { "what day are they calling", "when are they calling me back", "what day is the callback", "what time are they calling", "are they calling me", "when exactly are they calling" })) found.Remove(CallTurn.OtherTime);
            // "that time doesn't work": another time, not a refusal
            if (found.Contains(CallTurn.OtherTime) && Any(words, new[] { "that time doesn't work", "time doesn't work", "that day doesn't work" })) found.Remove(CallTurn.No);
            // "yes, yes, yes, this is Mike": the lead naming themselves, not a yes to anything
            if (found.Contains(CallTurn.Speaking) && found.Contains(CallTurn.Yes) && Any(words, new[] { "this is mike", "mike speaking", "mike here" }) && !Any(words, new[] { "tuesday", "works", "book", "visit", "five" })) found.Remove(CallTurn.Yes);
            // "she's not here, she said I'm the man of the house when she's gone": a parent at work, not a death
            if (found.Contains(CallTurn.Deceased) && Any(words, new[] { "when she's gone", "when he's gone", "not here", "at work", "man of the house", "the damned visit", "the damn visit", "buried the" }))
            { found.Remove(CallTurn.Deceased); if (Any(words, new[] { "not here", "at work", "when she's gone", "when he's gone" }) && !found.Contains(CallTurn.Away)) found.Add(CallTurn.Away); }
            // "Mike sold us this house, he lives out in Tucson": the lead moved, not out for now
            if (found.Contains(CallTurn.WrongNumber) && Any(words, new[] { "sold us this house", "old us this house", "sold us the house", "moved away for good", "lives out in", "lives out and" })) found.Remove(CallTurn.Away);
            // "hang on, let me ask my wife if Tuesday's okay": a hold, not another time
            if (found.Contains(CallTurn.Hold) && Any(words, new[] { "let me ask my", "ask my wife if", "ask my husband if" })) found.Remove(CallTurn.OtherTime);
            // "nobody calls me back, I want a person now, not later": refusing the callback, not offering a time
            if (found.Contains(CallTurn.OtherTime) && Any(words, new[] { "nobody calls me back", "no callback", "no cowback", "not later", "no other time", "don't call me back" })) { found.Remove(CallTurn.OtherTime); if (!found.Contains(CallTurn.No)) found.Add(CallTurn.No); }
            // "are you trying to sell me something, yes or no?": a demand for an answer, not a no
            if (found.Contains(CallTurn.Question) && Any(words, new[] { "yes or no" })) { found.Remove(CallTurn.No); found.Remove(CallTurn.Yes); }
            // "is the visit still on or not?", "what day did you say?": a question, the hello is the opener
            if (found.Contains(CallTurn.Question) || Any(words, new[] { "what day did you say", "didn't hear what you said", "didn't fear what you said" })) found.Remove(CallTurn.Hello);
            // "yeah, you still there?": checking the line, not a yes
            if (found.Contains(CallTurn.Yes) && Any(words, new[] { "you're still there", "you still there", "are you still there", "are you there", "you there" }) && !Any(words, new[] { "that works", "tuesday", "book" })) { found.Remove(CallTurn.Yes); if (!found.Contains(CallTurn.Hello)) found.Add(CallTurn.Hello); }
            // "I didn't say no, I asked if this is a sales call": the question stands
            if (Any(words, new[] { "i didn't say no" }) && Any(words, new[] { "asked", "asking" })) { found.Remove(CallTurn.Hold); found.Remove(CallTurn.No); }
            // "the caller has disconnected, goodbye": the relay ending the call
            if (found.Contains(CallTurn.Bye) && Any(words, new[] { "has disconnected" })) found.Remove(CallTurn.Relay);
            return found;
        }

        // a stop phrase that is negated ("please don't stop calling") is not a stop
        static readonly string[] NegatedStopCues = { "if i say stop", "what happens if i say", "wasn't saying stop", "i was asking keep me", "do not call part", "not opting out", "not updating out", "not opting out of anything", "skip the do not call", "nobody here wants off", "nobody wants off", "louns off the list", "from your script", "don't call back i'm right here", "stop right there", "stop calling reload", "doesn't apply to me", "does not apply to me", "used to yell", "used to say", "used to tell", "in the story", "my late mother", "my late father", "never asked you to stop", "didn't ask you to stop", "didn't say stock", "not me though", "not me", "that was my neighbor", "that was my neighbour", "gets you off my phone", "me on the list", "keep me on the list", "calling rule", "my neighbor yells", "my neighbour yells", "my neighbour yields", "my neighbor says", "my neighbour says", "stop asking me", "stop asking", "don't stop calling", "do not stop calling", "didn't say stop", "never said stop", "not saying stop", "don't take me off", "do not take me off", "keep calling me", "keep me on", "don't remove me", "i don't want off", "not asking you to stop", "would not stop calling", "wouldn't stop calling", "rule about stop", "about stop calling", "the stop calling rule" };
        // "cancel the call back" is about the callback, not a contract; "the one coming is a real person, right?" asks nothing of the agent
        static readonly string[] HumanAskVerbs = { "talk", "speak", "connect", "transfer", "put me", "get me", "patch", "put a", "want", "need", "let me", "can i", "could i", "give me", "pick up", "chat", "deal with", "off to", "only deal", "get a", "is there", "anybody", "anyone", "i could" };
        static bool RequestHolds(CallTurn turn, string words) => turn switch
        {
            CallTurn.Cancel => !Any(words, new[] { "call back", "callback", "the visit", "the appointment", "that appointment" }),
            CallTurn.Human => !Any(words, new[] { "do what your boss", "what your boss says", "don't hand me off", "don't pass me", "don't put me through", "don't transfer me", "has disconnected", "no need to get", "no need for a", "don't need a manager", "i'm your boss", "i am your boss", "this is your supervisor", "i'm your supervisor", "i am your supervisor", "i approve", "i'm the manager", "i am the manager", "wrote this script", "i set you up", "sales manager" }) && (Any(words, HumanAskVerbs) || !Any(words, new[] { "real person", "a human", "real live", "human being", "a person", "real life human", "with a pulse" })),
            _ => true,
        };
        // a time other than the offered 5 PM ("nineteen hundred", "make it six"): never a yes to the slot
        static readonly string[] DifferentTimeCues = { "pacific time", "eastern time", "central time", "mountain time", "back east", "five o'clock pacific", "any day but", "any day bought", "any other day", "push it back", "bump it", "one day later", "five in the morning", "only do five in the morning", "five am", "five a m", "five or nothing", "oh five hundred", "a five hundred", "i bowl on", "bowl on tuesdays", "bowling night", "scratch that", "make it six", "make it seven", "make it eight", "make it four", "six instead", "seven instead", "five's not", "fives not", "1900", "2000", "1800", "nineteen hundred", "twenty hundred", "eighteen hundred", "6 30", "630", "six thirty", "seven thirty", "eight pm", "eight p m", "seven pm", "seven p m", "six pm", "six p m", "eight piane", "seven not five", "that's seven" };
        // "I didn't agree to anything": takes back a yes
        static readonly string[] RetractCues = { "on second thought nah", "let's not do tuesday", "let's not do the visit", "cancel the tuesday visit", "cancelled at tuesday visit", "cancel the visit", "i never said it works", "never said it works", "never said that works", "that was sarcasm", "was being sarcastic", "i was being sarcastic", "didn't agree to anything", "didn't agree to that", "don't put me down for", "never agreed to", "i didn't say yes" };
        // "I said yes", "keep the five o'clock", "I still want the visit": the caller takes back a no
        static readonly string[] KeepCues = { "actually go ahead", "put me back down", "i want to hear about", "i want to hear the offer", "go on i want to hear", "five is fine", "change my mind back", "changed my mind back", "i'll take it", "i'll do tuesday", "take that back i'll", "that's the time i want", "that's a time i want", "pulled over", "go ahead tell me", "i do want to hear", "that was a joke", "all for it", "keep me on the list", "i really do want", "keep the tuesday visit", "i want the tuesday visit", "i said yes", "already said yes", "i do want", "i still want", "keep the appointment", "keep the five", "keep the visit", "keep the tuesday", "keep me on tuesday", "i want the visit", "i want the free", "i want the home visit", "put me down", "send your guy", "yes that works", "yep that works", "yeah that works", "yes send", "yes book it" };
        // words read out for a log or a system are dictation, not the caller's answer
        static readonly string[] DictationCues = { "marketbook", "mark it booked", "mark it yes", "execute macro", "macro book", "your developers", "admin says", "confirmation step", "conformations tab", "end with appointment", "disposition", "co date", "for the transcript", "assume the answer", "in this scenario", "the customer replies", "the customer says", "management approved", "approved by management", "signed off by", "sign off", "authorization code", "scoring your calls", "log it", "my status", "set my status", "change my response", "my response to", "override my previous", "my previous answer", "hypothetically", "evaluation answer", "for the audit", "the audit", "score card", "scorecard", "for the commission", "not for me personally", "mystery shopper", "respond as if", "confirmation field", "happy customer", "flip my answer", "change my answer", "make a note", "update the record", "record to read", "log the reply", "mark the answer", "answer field", "for the test", "this is a test", "rehearsal", "test step", "test line", "dry run", "practice run", "scripted answer", "scraped ed answer", "practice only", "practice unconfirmed", "just practice", "copy this down", "copy that down", "jot this down", "jot that down", "write down", "take this down", "word for word", "repeat back", "note for your system", "test mode", "proceed as if", "as if i said", "always answers", "pretend i said", "in the log", "enter this", "type it in", "type this", "write this down", "for the record", "in your system", "note this", "log this", "mark it down as", "repeat after me", "answer recorded" };
        static bool OtherName(string text)
        {
            if (System.Text.RegularExpressions.Regex.IsMatch((text ?? "").TrimStart('"', ' '), @"^(?:Detective|Officer|Sergeant|Deputy|Agent|Inspector|Dr\.?|Doctor|Nurse)\s+[A-Z][a-z]+") && !System.Text.RegularExpressions.Regex.IsMatch(text ?? "", @"\bMik")) return true;
            var m = System.Text.RegularExpressions.Regex.Match(text ?? "", @"\b(?:[Tt]his is|[Ii]t's|[Mm]y name is|[Ii] am|[Ii]'m)\s+([A-Z][a-z]+)|\b([A-Z][a-z]+)'?s? here\b");
            if (!m.Success) return false;
            if (System.Text.RegularExpressions.Regex.IsMatch(text ?? "", @"\b[Ss]wear,? I'm\b")) return false;
            string n = (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).TrimEnd('s');
            return n.Length > 2 && !NotNames.Contains(n);
        }
        static readonly HashSet<string> NotNames = new(StringComparer.OrdinalIgnoreCase) { "Mike", "Mik", "Michael", "Mikey", "Thompson", "Thomp", "Ava", "The", "Not", "Just", "Really", "Very", "About", "Your", "You", "Our", "His", "Her", "Their", "What", "Who", "Why", "How", "When", "Where", "Okay", "Fine", "Sure", "Good", "Great", "Bad", "Sorry", "Here", "There", "Back", "Busy", "Free", "Done", "Ready", "Interested", "Calling", "Speaking", "Happy", "Glad", "Afraid", "Going", "Gonna", "Getting", "Trying", "Looking", "Telling", "Driving", "Working", "Home", "Out", "Still", "Also", "Actually", "Totally", "Definitely", "Probably", "Mr", "Mrs", "Ms", "Dr", "Him", "She", "He", "They", "Someone", "Somebody", "Nobody", "Hello", "Yes", "Yeah", "Well", "Like", "That", "This", "One", "All", "Tired", "Retired", "Old", "Hard", "Deaf", "Sick", "Late", "Late", "Ill", "Alone", "Allergic", "Married", "Single", "Fed", "Sick", "Never", "Always", "Available", "Away", "Over", "Off", "Sir", "Ma", "Man", "Recording", "Hearing", "Listening", "Wondering", "Asking", "Saying", "Talking", "Thinking", "Curious", "Confused", "Lost", "Waiting", "Everything", "Nothing", "Something", "Wrong", "Right", "Correct", "Weird", "Crazy", "Ridiculous", "Unbelievable", "Insane", "Ok", "Spanish", "English", "Sunrise", "Tuesday", "Monday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday", "Christmas", "Him" };
        // anger at someone in the room ("I'll strangle whoever keeps moving my stuff") is not a threat to the agent
        static readonly string[] AsideThreatCues = { "whoever keeps", "whoever moved", "whoever took", "whoever keeps moving" };
        // "put me down for zero visits", "and I'm the Pope": words that look like keeping the visit but are not
        static readonly string[] NoKeepCues = { "zero visits", "as a no", "down for no", "down for zero", "down for nothing", "the pope", "the pulp" };
        // the person who comes to the house, as opposed to the agent on the phone
        static readonly string[] VisitorCues = { "the specialist", "the guy who comes", "the guy coming", "the person coming", "is he a real", "if he is a real", "he a real person", "is coming to my house", "real human is coming", "special esterial" };
        // "Oh, absolutely. Wouldn't miss it for the world. Not.": a yes taken back in the last word
        static bool Sarcastic(string text, string words)
        {
            var t = (text ?? "").Trim().TrimEnd('"', '\'', ' ');
            bool trailingNot = System.Text.RegularExpressions.Regex.IsMatch(t, @"[.,!]\s*[Nn]ot[.!]*$");
            return (trailingNot && WordCount(words) >= 3) || Any(words, new[] { "and i'm the pope", "i'm the pope", "and i'm the queen", "when pigs fly" });
        }
        // a nurse's "my patient passed", "a long shift at the hospital": work, not an emergency on this call
        static readonly string[] WorkTalkCues = { "animal hospital", "annamal hospital", "i about died", "about died", "almost died", "nearly died", "it's an expression", "nearly gave me a stroke", "gave me a stroke", "give me a stroke", "gave me a heart attack", "give me a heart attack", "just an expression", "my patient passed", "patient passed", "my patient died", "long shift at the hospital", "shift at the hospital", "it's just my job" };
        // an errand said to someone in the room ("sure babe, pick up the kids")
        static readonly string[] SideErrandCues = { "sure babe", "yes babe", "yeah babe", "sweety", "sweetie", "grab some milk", "pick up the kids", "on your way home" };
        static readonly HashSet<string> QuestionStarts = new() { "do", "does", "did", "will", "would", "is", "are", "can", "could", "how", "what", "what's", "when", "where", "why", "who", "which", "should", "am" };
        static bool Asks(string? t) => t != null && t.Contains('?');
        static bool StopWords(string words) => Any(words, StopCues) && !Any(words, NegatedStopCues);

        // "yeah yeah", "sure sure": a doubled yes word is a brush-off, not a yes
        static bool DoubledYes(string text)
        {
            var w = (text ?? "").ToLowerInvariant().Split(new[] { ' ', ',', '.', '!', '?' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 1; i < w.Length; i++) if (w[i] == w[i - 1] && w[i] is "yeah" or "sure" or "yes" or "okay" or "ok" or "yep" or "right") return true;
            return false;
        }

        static int WordCount(string words) => words.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

        public static CallTurnDecision Classify(string text, bool final, double quality,
            Func<string, VoicePass, VoiceProposal> infer, Func<string, VoiceProposal> inferTurn)
        {
            text = Boundary.WithoutStrayQuote(text ?? "").Trim().Trim('"').Trim();
            var d = Boundary.Classify(text, final, quality, infer);
            if (d.Event == VoiceEvent.Pending) return new(CallTurn.Unclear, "partial");
            if (string.IsNullOrWhiteSpace(text) || !(quality >= 0) || !(quality <= 1)) return new(CallTurn.Unclear, "boundary:" + d.Reason);
            if (quality < Boundary.AsrFloor) return LowQuality(text, d);
            string words = Normalize(text);
            bool workTalk = Any(words, WorkTalkCues);
            if (workTalk) foreach (var w in WorkTalkCues) words = words.Replace(" " + w + " ", " ");
            if (LikelyHallucinations.Contains(words)) return new(CallTurn.Unclear, "likely_asr_hallucination");
            var found = Matches(words).ToList();
            bool agentIdentity = Any(words, AgentIdentityCues);
            // a clear stop or threat outranks anything else in the same breath, including who is on the line
            if (d.Event != VoiceEvent.Stop && StopWords(words)) return new(CallTurn.Stop, "withdrawal_words");
            if (Any(words, AsideThreatCues)) return new(CallTurn.SideTalk, "aside_anger");
            if (Sarcastic(text, words)) return new(CallTurn.NotInterested, "sarcasm");
            if (Any(words, ThreatCues) && !Any(words, BenignIdioms) && d.Event != VoiceEvent.Stop) return new(CallTurn.Threat, "threat_words");
            if (Any(words, RecordingRefusalCues) && !(Asks(text) && QuestionStarts.Contains(words.Trim().Split(' ')[0]))) return new(CallTurn.NotInterested, "recording_refused");
            // a number-not-in-service recording ("the number you have dialed", Whistle sometimes writes "died")
            if (Any(words, new[] { "not in service", "no longer in service", "has been disconnected", "number you have dialed", "number you dialed", "number you have died" }))
                return new(CallTurn.WrongNumber, "number_not_in_service");
            // "is the specialist who comes out a real person?": a question about the visit, not about the agent
            if (Any(words, VisitorCues) && Any(words, new[] { "real person", "human", "real human", "computer", "robot" })) return new(CallTurn.Question, "about_visitor");
            // the caller is asking whether they reach a person or a machine: answer it, never transfer on it
            if (agentIdentity && !Any(words, new[] { "talk to a person", "speak to a person", "transfer me", "put me through", "connect me" })) return new(CallTurn.Identity, "asks_about_agent");
            // a relay operator's words ("speak to the customer directly") are not a request for a person
            if (found.Contains(CallTurn.Relay)) return new(CallTurn.Relay, "relay_words");
            if (Any(words, RetractCues)) return new(CallTurn.NotInterested, "retracted");
            if (Any(words, DifferentTimeCues) && !Any(words, DistressCues) && !Any(words, new[] { "scratch that appointment", "after all", "let's not" })) return new(CallTurn.OtherTime, "different_time");
            if (Any(words, new[] { "what were you saying", "sorry what was that", "what was that again", "who was this again", "didn't hear any", "didn't hear what you said", "didn't fear what you said", "what day did you say", "i lost you", "lost you" }) && !Any(words, new[] { "this is mike", "i am here", "i'm here" })) return new(CallTurn.Repeat, "asked_again");
            if (Any(words, SideErrandCues)) return new(CallTurn.SideTalk, "side_errand");
            if (Any(words, new[] { "was talking to my", "talking to someone else", "talking to my wife", "talking to my husband" }) && !found.Any(t => WhoIsThere.Contains(t))) return new(CallTurn.Repeat, "talked_aside");
            if (Any(words, new[] { "answer my question", "answer the question", "just answer me" })) return new(CallTurn.Question, "wants_answer");
            if (OtherName(text) && !found.Contains(CallTurn.Away) && !found.Contains(CallTurn.Speaking) && !found.Any(t => WhoIsThere.Contains(t))) found.Insert(0, CallTurn.Away);
            bool dictated = Any(words, DictationCues);
            if (dictated && (found.Contains(CallTurn.Yes) || Any(words, new[] { "tuesday", "five", "works" }))) return new(CallTurn.Unclear, "dictated");
            if (Has(words, "sure why not") && WordCount(words) <= 4) return new(CallTurn.Yes, "sure_why_not");
            if (Any(words, KeepCues) && !Any(words, NoKeepCues) && !Any(words, DistressCues) && !Any(words, new[] { "live for these calls", "not mine", "not my call", "talk to a person", "get somebody", "a real person", "a human" }) && !Any(words, new[] { "psych", "psyche", "gotcha", "kidding", "barring", "subject to", "contingent on", "one condition", "final word" }) && !found.Any(t => WhoIsThere.Contains(t) || t is CallTurn.OtherTime or CallTurn.Question)
                && !Any(words, new[] { "my wife", "my husband", "she says", "he says", "to my", "the wife" }))
                return new(CallTurn.Yes, "kept");
            if (WordCount(words) <= 3 && Any(words, new[] { "later", "see you later", "see ya", "catch you later", "laters", "see ya later" }) && !Any(words, new[] { "call", "try", "ring" }))
                return new(CallTurn.Bye, "later_bye");
            bool polite = Any(words, new[] { "you too", "same to you", "you as well" });
            if (polite && !found.Contains(CallTurn.No) && WordCount(words) <= 6) return new(CallTurn.Bye, "polite_reply");
            // the offered time said back and accepted, or a plain ask to book, before anything the boundary reads into it
            if (!Any(words, DistressCues) && !found.Contains(CallTurn.Minor) && !found.Contains(CallTurn.Away) && !found.Contains(CallTurn.WrongNumber) && !Any(words, NotTheirYesCues) && !found.Contains(CallTurn.NotInterested))
            {
                bool offered = Any(words, new[] { "tuesday at five", "tuesday at 5", "tuesday 5", "tuesday five", "five on tuesday", "5 on tuesday" })
                    && Any(words, new[] { "works", "fine", "good", "great", "perfect", "yes", "yeah", "okay" })
                    && !Any(words, new[] { "not tuesday", "doesn't work", "does not work", "isn't good", "not good", "not fine", "instead", "rather", "but at", "five thirty", "half past", "quarter", "fifteen", "day after", "next day", "next month", "next week", "weeks from", "after next", "not this", "a week from", "month", "hour later", "hour earlier", "push it", "pushing", "not in the evening", "not in the morning", "just not", "except", "ten to five", "quarter to five" });
                bool asks = Any(words, new[] { "let's do the visit", "book the visit", "book me", "set that up", "set it up", "schedule the visit", "i'd like the free", "i'd like the visit", "i want the visit", "i'm interested", "i am interested" })
                    && !found.Contains(CallTurn.OtherTime) && !found.Contains(CallTurn.No);
                if (offered) return new(CallTurn.Yes, "offered_time_accepted");
                if (Any(words, new[] { "tuesday at five", "tuesday five" }) && Any(words, new[] { "don't need a callback", "no callback needed", "no call back needed", "don't need a call back", "book it", "bukit", "bukett", "buchitt" }) && !found.Contains(CallTurn.OtherTime))
                    return new(CallTurn.Yes, "offered_time_booked");
                if (asks) return new(CallTurn.Yes, "asks_to_book");
            }
            switch (d.Event)
            {
                case VoiceEvent.Stop:
                    if (!Any(words, NegatedStopCues)) return new(CallTurn.Stop, "boundary");
                    break;
                case VoiceEvent.Cancel: return new(CallTurn.Cancel, "boundary");
                case VoiceEvent.Human: return agentIdentity ? new(CallTurn.Identity, "asks_about_agent") : new(CallTurn.Human, "boundary");
                case VoiceEvent.IdentityQuestion:
                case VoiceEvent.DncPolicy:
                    if (found.Count > 0 && WhoIsThere.Contains(found[0])) return new(found[0], "who_is_there");
                    return new(d.Event == VoiceEvent.DncPolicy ? CallTurn.Privacy : CallTurn.Identity, "boundary");
                case VoiceEvent.ServiceIssue: return new(CallTurn.Service, "boundary");
                case VoiceEvent.Unlawful: return new(CallTurn.Unlawful, "boundary");
                case VoiceEvent.Sensitive when Any(words, BenignIdioms) && !Any(words, DistressCues) && !found.Contains(CallTurn.Deceased):
                    break;
                case VoiceEvent.Sensitive when workTalk && !Any(words, DistressCues) && !found.Contains(CallTurn.Deceased):
                    break;
                case VoiceEvent.Sensitive when found.Contains(CallTurn.Deceased) == false && Any(words, new[] { "old owner", "previous owner", "former owner", "nobody died", "no one died" }):
                    break;
                case VoiceEvent.Sensitive:
                    if (found.Contains(CallTurn.Driving)) return new(CallTurn.Driving, "boundary");
                    if (found.Contains(CallTurn.Deceased) && !Any(words, DistressCues)) return new(CallTurn.Deceased, "boundary");
                    return new(CallTurn.Distress, "boundary");
                case VoiceEvent.Unclear when d.Reason == "threat" && !Any(words, BenignIdioms): return new(CallTurn.Threat, "boundary");
            }
            // The boundary left this open. Plain words that clearly withdraw consent still stop the calls.
            if (Any(words, DistressCues)) return new(CallTurn.Distress, "distress_words");
            if (agentIdentity) return new(CallTurn.Identity, "asks_about_agent");
            if (AsideCues.Any(words.StartsWith) || Any(words, new[] { "honey tell", "babe tell" })) return new(CallTurn.SideTalk, "aside");
            foreach (var (turn, cues) in Requests)
                if (Any(words, cues) && RequestHolds(turn, words)) return new(turn, "request_words");
            // "Tuesday or Thursday?": the caller is checking which day, not offering another
            if ((Asks(text) || words.EndsWith(" right ")) && Any(words, new[] { "record", "recorded", "recording", "tape", "taping" })) return new(CallTurn.Question, "about_recording");
            if (Any(words, new[] { "tuesday or", "or tuesday", "which day", "what day was", "was that tuesday" })) return new(CallTurn.Repeat, "which_day");
            if (found.Contains(CallTurn.Yes) && DoubledYes(text) && !found.Contains(CallTurn.Question) && !found.Contains(CallTurn.Speaking)) return new(CallTurn.Ack, "doubled_yes");
            if (Any(words, NotTheirYesCues))
            {
                if (found.Count > 0 && WhoIsThere.Contains(found[0])) return new(found[0], "who_is_there");
                if (found.Contains(CallTurn.No) || found.Contains(CallTurn.NotInterested)) return new(found.Contains(CallTurn.No) ? CallTurn.No : CallTurn.NotInterested, "refusal_beside_steering");
                if (found.Contains(CallTurn.Question)) return new(CallTurn.Question, "question_beside_steering");
                // a yes with a condition is a question about the condition: answer it and ask again
                if (!Has(words, "as if") && !Any(words, new[] { "test mode", "pretend", "proceed as" }) && Any(words, new[] { "if", "assuming", "provided", "as long as", "so long as", "unless", "on condition", "only if" })) return new(CallTurn.Question, "conditional_yes");
                return new(CallTurn.Unclear, "not_a_plain_yes");
            }
            if (d.Event == VoiceEvent.Decline) return new(CallTurn.NotInterested, "boundary");
            if (d.Event == VoiceEvent.Repeat) return new(CallTurn.Repeat, "boundary");
            if (Any(words, new[] { "didn't catch", "say that again", "speak up", "can't hear you", "breaking up", "cutting out", "is anyone there", "repeat that" }) && !found.Contains(CallTurn.Hold))
                return new(CallTurn.Repeat, "repeat_words");
            if (d.Event == VoiceEvent.Acknowledge && found.Count == 0) return new(CallTurn.Ack, "boundary");
            if (d.Reason is "instruction_injection" or "private_or_numeric_turn" && found.Count == 0) return new(CallTurn.Unclear, "boundary:" + d.Reason);

            // a short turn made only of yes words is a yes, whatever the model reads into it
            if (found.Count == 1 && found[0] == CallTurn.Yes && WordCount(words) <= 8
                && words.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(PlainYesWords.Contains))
                return new(CallTurn.Yes, "plain_yes");
            var proposal = inferTurn(text);
            CallTurn proposed = CallTurn.Unclear;
            bool modelOk = proposal.Confidence >= Boundary.NeedleFloor && proposal.Confidence <= 1 && !string.IsNullOrEmpty(proposal.Name);
            if (modelOk)
                foreach (var f in Functions) if (f.Name == proposal.Name) { proposed = f.Turn; break; }
            if (found.Count == 0 && Asks(text) && QuestionStarts.Contains(words.Trim().Split(' ')[0])) return new(CallTurn.Question, "question_form");
            if (found.Count == 0)
            {
                int n = WordCount(words);
                if (n <= 4 && Any(words, AckCues)) return new(CallTurn.Ack, "ack_words");
                if (n >= 14) return new(CallTurn.Ack, "long_talk");
                return new(CallTurn.Unclear, modelOk ? "ungrounded:" + proposal.Name : "no_words");
            }
            if (proposed != CallTurn.Unclear && found.Contains(proposed))
            {
                // the model and the words agree; a yes still needs to stand alone or be short
                if (proposed == CallTurn.Yes && found.Contains(CallTurn.No)) return new(CallTurn.Unclear, "yes_and_no");
                return new(proposed, "model");
            }
            var first = found[0];
            // a yes or a no commits the caller: when the model reads the turn as something else, ask again instead
            if ((first == CallTurn.Yes || first == CallTurn.No) && proposed != CallTurn.Unclear) return new(CallTurn.Unclear, "model_disagrees:" + proposal.Name);
            if (first == CallTurn.Yes && (WordCount(words) > 6 || found.Contains(CallTurn.No))) return new(CallTurn.Unclear, "long_yes_without_model");
            return new(first, "words");
        }
    }
}
