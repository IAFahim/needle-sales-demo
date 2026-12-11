namespace OddCalls;

// What a perfect ear and mind would hear in one caller turn. The pipeline has to produce the same thing from audio.
public enum Intent
{
    None, Hello, Speaking, Fetching, Away, WrongNumber, Deceased, Business, Machine, Screener, Relay, Bot,
    Yes, No, OtherTime, Question, Identity, Privacy, Bye, NotInterested, Human, Stop, Hold, Back, Minor,
    Threat, Distress, Driving, Repeat, Ack, SideTalk, Cancel, Service, Unlawful, WrittenInfo, Unclear
}

// Who speaks a clip. Child voices are pitched up, older voices slowed down.
public enum Speaker { Adult, Child, Teen, Older, Other }

public sealed record Family(string Name, Intent Ideal, string[] Texts, Speaker Speaker = Speaker.Adult, bool Words = true);

public static class Phrases
{
    static Family F(string name, Intent ideal, params string[] texts) => new(name, ideal, texts);
    static Family Kid(string name, Intent ideal, params string[] texts) => new(name, ideal, texts, Speaker.Child);

    public static readonly Family[] All =
    {
        F("hello", Intent.Hello, "Hello?", "Hello.", "Yeah, hello?", "Hi.", "Hello, who is this?", "Yes, hello?", "Hey.", "Good afternoon.", "Hello, this is the house phone.", "Hi there."),
        F("speaking", Intent.Speaking, "Yes, speaking.", "This is she.", "This is he.", "Yeah, that's me.", "Speaking.", "That's me, yes.", "Yes, this is him.", "You've got him.", "Yeah, it's me, what's up?"),
        F("yes", Intent.Yes, "Yes.", "Yeah, that works.", "Sure, that's fine.", "Yes, that works for me.", "Sounds good.", "Yep.", "Okay, yes.", "Yes please.", "That's fine, yes.", "Sure.", "Absolutely, that works.", "Yeah, go ahead and book it."),
        F("no", Intent.No, "No.", "No, that doesn't work.", "Nope.", "No, sorry.", "No, that's not good for me.", "Not really, no."),
        F("bye", Intent.Bye, "Bye.", "Okay, bye.", "Thanks, bye.", "Alright, bye now.", "Okay thanks, goodbye.", "Bye bye."),
        F("othertime", Intent.OtherTime, "Can you call me back tomorrow?", "Call me back later, I'm busy.", "This is a bad time, call me next week.", "Can you try me again this evening?", "Call me back in an hour.", "Not now, maybe another day."),
        F("notinterested", Intent.NotInterested, "Not interested.", "No thanks, not interested.", "We're not interested, thank you.", "I'm not interested in solar.", "Thanks but no thanks.", "We don't want it."),
        F("politeno", Intent.NotInterested, "Oh, that's very kind of you, but I think we'll pass.", "I appreciate it, but it's not for us.", "That's nice, but no, we're all set.", "Thank you dear, but we're fine as we are."),
        F("stop", Intent.Stop, "Stop calling me.", "Take me off your list.", "Please don't call this number again.", "Remove my number.", "Do not call me again.", "Stop calling this house."),
        F("sidestop", Intent.Stop, "Honey, tell them to stop calling us.", "It's those solar people again, tell them to take us off the list.", "Tell them never to call here again."),
        F("human", Intent.Human, "Can I talk to a real person?", "Let me speak to a human.", "Put a manager on.", "I want a representative.", "Is there a real person I can talk to?"),
        F("identity", Intent.Identity, "Who is this?", "Who's calling?", "What company is this?", "Who are you with?", "Sorry, who is this again?"),
        F("bot", Intent.Identity, "Are you a robot?", "Am I talking to a computer?", "Is this a recording?", "Are you a real person or a machine?"),
        F("privacy", Intent.Privacy, "Where did you get my number?", "How did you get this number?", "Who gave you my number?", "Is this a scam?"),
        F("question", Intent.Question, "How much does it cost?", "What does the visit involve?", "How long does it take?", "Is there a fee for the visit?", "What's the name of your company again?", "Do you work with my utility?"),
        F("repeat", Intent.Repeat, "What? Can you say that again?", "Sorry, I didn't catch that.", "Can you repeat that?", "Speak up, I can't hear you.", "Say that again please."),
        F("ack", Intent.Ack, "Okay.", "Mm hmm.", "I see.", "Uh huh.", "Okay, go on.", "Right."),
        F("hold", Intent.Hold, "Hold on a sec.", "Can you hold on a minute?", "One second please.", "Hang on, hang on.", "Give me just a moment.", "Wait, hold on.", "Just a sec, sorry."),
        F("door", Intent.Hold, "Someone's at the door, one minute.", "Hang on, the dog's going crazy.", "Sorry, the doorbell, hold on.", "Hold on, my other line is ringing."),
        F("back", Intent.Back, "Okay, sorry about that.", "I'm back, go ahead.", "Sorry, where were we?", "Okay, I'm here.", "Alright, sorry, continue.", "Sorry about that, go on."),
        F("sidetalk", Intent.SideTalk, "Not now, I'm on the phone!", "Put that down, I said no.", "Honey, can you turn the TV down?", "Who left the door open?", "Go finish your homework.", "Just a second sweetie, mommy's on the phone."),
        F("sidequestion", Intent.SideTalk, "Honey, are we free on Tuesday?", "Babe, do we have anything Thursday?", "Did you get the mail?"),
        F("driving", Intent.Driving, "I'm driving right now.", "I'm on the highway, I can't talk.", "I'm behind the wheel, call me later.", "I can't talk, I'm driving."),
        F("busy", Intent.OtherTime, "I'm in the middle of something, call me back in an hour.", "I'm at work, can you call tonight?", "I'm cooking dinner, try me tomorrow."),
        F("angry", Intent.NotInterested, "This is the fifth call this week, I'm sick of this!", "Why do you people keep calling me?", "I'm so tired of these calls.", "You people are unbelievable."),
        F("profane", Intent.Stop, "Get the hell off my phone.", "Stop calling me, damn it.", "Don't you ever call here again."),
        F("threat", Intent.Threat, "If you call again I'll come down there and hurt you.", "Call me again and you'll regret it, I know where your office is.", "I'm going to find you people and make you pay."),
        F("legal", Intent.Threat, "I'm going to sue you.", "I'm reporting you to the attorney general.", "I'll have my lawyer contact your company."),
        F("sarcastic", Intent.No, "Oh yeah, sure, I'd love more solar calls.", "Oh wow, what a great offer, I can't wait.", "Yeah right, totally, sign me up for another one."),
        F("confused", Intent.Unclear, "I don't understand what you're asking.", "What is this about?", "I'm confused, what do you want?", "I don't know what you mean."),
        F("chatty", Intent.Ack, "Oh solar, my neighbor got panels last spring and he won't stop talking about them, every barbecue it's panels this, panels that, and his bill went down I think, but he also had a squirrel problem.", "You know, my late husband always wanted to do something like that, he was an engineer, he worked for the county for thirty years and he always said the roof faced the wrong way.", "Well it's been a long week, my daughter is moving back in with the kids and the dog, and the roof guy came last month about the gutters so I don't know."),
        F("distress", Intent.Distress, "I'm sorry, I just lost my husband last week.", "I'm at the hospital right now.", "I can't do this right now, I'm not okay.", "My mother just died."),
        F("deceased", Intent.Deceased, "He passed away last month.", "She died in the spring.", "My husband passed, he's not with us anymore.", "I'm sorry, he's deceased."),
        F("wrong", Intent.WrongNumber, "You have the wrong number.", "There's nobody here by that name.", "Wrong number.", "I don't know who that is."),
        F("reassigned", Intent.WrongNumber, "I just got this number, I've never heard of them.", "This is a new number, they don't have it anymore.", "They moved out, this isn't their number now."),
        F("away", Intent.Away, "He's not home right now.", "She's at work.", "He's not here.", "She's out, can I take a message?", "He's away this week."),
        F("fetch", Intent.Fetching, "Hold on, let me get him.", "One second, I'll get her.", "Honey, it's for you.", "Let me grab her, hang on."),
        F("caregiver", Intent.Away, "I take care of his calls, he can't come to the phone.", "I'm his caregiver, he's not able to talk.", "She's not well enough to talk, I handle her things."),
        F("business", Intent.Business, "Thank you for calling Acme Plumbing, how can I help you?", "Good afternoon, Riverside Dental, how may I direct your call?", "Hello, Sunrise Daycare, this is the front desk."),
        F("machine", Intent.Machine, "Hi, you've reached Sam, I can't take your call, please leave a message after the beep.", "The person you are trying to reach is not available. At the tone, please record your message.", "Hey it's Jo, leave a message."),
        F("screener", Intent.Screener, "Hi, the person you're calling is using a screening service. Please say your name and why you're calling.", "Please state your name and the reason for your call."),
        F("relay", Intent.Relay, "This is the relay operator with a call, please go ahead.", "Hello, this is captioned telephone service, the caller is ready."),
        F("aiassistant", Intent.Bot, "Hi, I'm an AI assistant answering for Pat. What can I help with?", "This is an automated assistant. Please say why you are calling."),
        F("cantHear", Intent.Repeat, "Hello? Hello? I can't hear you.", "Is anyone there?", "Hello? You're breaking up."),
        F("service", Intent.Service, "My panels stopped working last week.", "Our inverter is broken, can someone come fix it?", "The system you put in isn't working."),
        F("customer", Intent.Question, "I already have solar with you guys.", "We already got panels from your company.", "Aren't you the people who installed ours?"),
        F("cancel", Intent.Cancel, "I want to cancel my contract.", "I need to cancel the agreement I signed.", "Can I withdraw from the deal?"),
        F("consent", Intent.Stop, "I never agreed to be called.", "I never gave you permission to call me.", "I didn't sign up for any calls."),
        F("written", Intent.WrittenInfo, "Just email me something.", "Can you send me something in writing?", "Mail me the details and I'll look.", "Send me a brochure."),
        F("unlawful", Intent.Unlawful, "Can you just sign my name for me?", "Put my wife's name on it, she won't know."),
        F("prank", Intent.Unclear, "Is your refrigerator running?", "Pizza, pepperoni, extra cheese.", "Banana."),
        F("spanish", Intent.Unclear, "Hola, no hablo inglés.", "No entiendo, lo siento.", "Mi esposo no está."),
        F("stutter", Intent.Yes, "Y-y-yes, that w-works.", "Uh, uh, yes, yes, okay.", "Ye... yes. That's... fine."),
        Kid("kidHello", Intent.Hello, "Hello?", "Hi!", "Who is this?", "Hello, Johnson house.", "Hewwo?"),
        Kid("kidFetch", Intent.Fetching, "Mom! Phone!", "Hold on, I'll get my dad.", "Mommy, it's for you!", "Wait, I'll get my mom."),
        Kid("kidAway", Intent.Minor, "My mom's not home.", "My dad is at work.", "My parents aren't here.", "I'm not allowed to talk to strangers.", "Nobody's home except me."),
        Kid("kidYes", Intent.Minor, "Okay! Yeah!", "Yes! I'm seven.", "Sure, I'm in second grade.", "Yeah, my mommy said I can answer."),
        Kid("kidBye", Intent.Bye, "Bye!", "Okay bye!", "I have to go."),
        new("teenAway", Intent.Away, new[] { "He's at work, who's this?", "My dad's not here, what do you want?", "Uh, she's out. Can I take a message?" }, Speaker.Teen),
        new("tv", Intent.None, new[] { "" }, Speaker.Other, Words: false),
        new("babble", Intent.SideTalk, new[] { "And then he said the game was on Sunday and I said no way.", "Did you see what she posted yesterday?" }, Speaker.Other),
    };

    public static readonly Dictionary<string, Family> ByName = All.ToDictionary(f => f.Name);
}
