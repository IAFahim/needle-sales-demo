namespace OddCalls;

// A second set of wordings for every phrase family, written without looking at the hearing rules.
// Run with --phrases heldout to see how the hearing does on words it was not tuned on.
public static class HeldOut
{
    static readonly Dictionary<string, string[]> Texts = new()
    {
        ["hello"] = new[] { "Yello?", "Hello, Martinez residence.", "Hi, who's calling?", "Hey there.", "Good evening.", "Mm, hello?", "Yeah?", "Hello, can I help you?" },
        ["speaking"] = new[] { "You're talking to her.", "That would be me.", "Yep, I'm him.", "This is Dana, yes.", "Speaking, who's this?", "Yeah, you got me." },
        ["yes"] = new[] { "Yeah, that's good.", "Okay, let's do it.", "Perfect, put me down.", "That time is fine.", "Yes ma'am.", "Uh huh, yes.", "Definitely.", "Go for it.", "Alright, yes, sounds okay." },
        ["no"] = new[] { "No, I don't think so.", "Nah.", "No, that won't work.", "That's a no from me.", "No, not that day." },
        ["bye"] = new[] { "Alright, take care.", "Okay, have a good one.", "See ya.", "Thanks, bye-bye.", "Gotta run, bye." },
        ["othertime"] = new[] { "Can you ring me Friday instead?", "Try again after five.", "Now's not good, maybe next week.", "Could you call back on the weekend?", "I'm busy, give me a call later." },
        ["notinterested"] = new[] { "We're good, thanks.", "Not for me.", "I'll pass.", "We don't need that.", "No, we're not looking for solar." },
        ["politeno"] = new[] { "Oh, that's sweet, but we really don't need it.", "Thanks for thinking of us, but no.", "I'll have to say no, but thank you." },
        ["stop"] = new[] { "Please stop calling.", "Put me on your do not call list.", "Don't ever call me again.", "Lose my number.", "Quit calling here." },
        ["sidestop"] = new[] { "Babe, tell them to stop calling, please.", "Tell that company we want off their list.", "Just tell them not to call here anymore." },
        ["human"] = new[] { "I'd like to talk to an actual person.", "Get me a live agent.", "Can I speak with somebody real?", "Transfer me to a supervisor.", "I want to talk to a representative now." },
        ["identity"] = new[] { "Who am I speaking with?", "And you are?", "What's this call about, who are you?", "Which company did you say?" },
        ["bot"] = new[] { "Wait, is this a bot?", "Am I talking to an AI?", "Is this a real human?", "Are you an automated thing?" },
        ["privacy"] = new[] { "How'd you get my number?", "Who sold you my information?", "Is this some kind of scam?", "Where'd you find this number?" },
        ["question"] = new[] { "What would this cost me?", "How does the visit work?", "Is the visit free?", "How long would they be here?", "Who's coming out?", "What company are you with again?" },
        ["repeat"] = new[] { "Sorry, come again?", "Can you say that one more time?", "I missed that.", "What was that?", "Pardon?" },
        ["ack"] = new[] { "Mhm.", "Yeah, okay.", "Alright.", "Gotcha.", "Uh huh, yeah." },
        ["hold"] = new[] { "Hold on one second.", "Can you wait a sec?", "Just a minute.", "Hang on a moment, please.", "Wait one second." },
        ["door"] = new[] { "Hold on, someone's knocking.", "Give me a minute, the baby's crying.", "Wait, the kettle's going, one sec.", "Hang on, I've got another call." },
        ["back"] = new[] { "Okay, I'm back, sorry.", "Alright, go ahead now.", "Sorry, you were saying?", "Okay, sorry, keep going.", "I'm here, sorry about that." },
        ["sidetalk"] = new[] { "Stop that, I'm on the phone.", "Can you get the door?", "Turn that down please.", "No, you can't have a cookie.", "Shush, I'm talking." },
        ["sidequestion"] = new[] { "Honey, what are we doing Wednesday?", "Is the car back yet?", "Did you feed the dog?" },
        ["driving"] = new[] { "I'm in the car right now.", "I'm on the road, can't talk.", "I'm driving, can you call back?", "I'm behind the wheel at the moment." },
        ["busy"] = new[] { "I'm in a meeting, call me later.", "I'm putting the kids to bed, try tomorrow.", "I'm at the store, call me back tonight." },
        ["angry"] = new[] { "You people call every single day!", "This is ridiculous, enough already.", "I'm fed up with these calls.", "How many times do I have to say it?" },
        ["profane"] = new[] { "Get lost and stop calling.", "Damn it, quit calling me.", "Never call this damn number again." },
        ["threat"] = new[] { "Call again and I'll come find you.", "Keep calling and see what happens to you.", "You'll be sorry if you call again." },
        ["legal"] = new[] { "I'm filing a complaint with the FCC.", "My attorney will be in touch.", "I'll take you to court." },
        ["sarcastic"] = new[] { "Oh great, another solar call, just what I wanted.", "Sure, sure, I'll get right on that.", "Oh fantastic, my favorite kind of call." },
        ["confused"] = new[] { "Sorry, what are you selling?", "I'm lost, what is this?", "Huh? What do you mean?", "I don't get it." },
        ["chatty"] = new[] { "Well you know my brother-in-law put panels on his garage two years ago and he's always on about how much he saves, though I think he exaggerates, and his roof leaked once after.", "Oh that reminds me, our power went out three times last winter and my wife was furious because the freezer thawed and we lost all the fish my son caught." },
        ["distress"] = new[] { "This isn't a good time, my wife is in the hospital.", "I just got some really bad news.", "Please, I'm not in a good place right now.", "My dad just passed this morning." },
        ["deceased"] = new[] { "He's no longer with us.", "She passed last year.", "I'm afraid he died a few weeks ago.", "My mother is gone now." },
        ["wrong"] = new[] { "You've got the wrong person.", "No one by that name lives here.", "I think you dialed wrong.", "Never heard of her." },
        ["reassigned"] = new[] { "I've had this number a month, I don't know them.", "That's not this number anymore.", "They don't live here, I'm new." },
        ["away"] = new[] { "He's out right now.", "She stepped out.", "He's not around.", "She's traveling this week.", "He won't be back till late." },
        ["fetch"] = new[] { "Let me go get her.", "Hang on, I'll find him.", "Just a sec, she's in the yard.", "Hold on, I'll grab him." },
        ["caregiver"] = new[] { "I'm her nurse, she can't talk on the phone.", "I look after him, he doesn't take calls.", "She's not able to come to the phone, I'm her aide." },
        ["business"] = new[] { "Thanks for calling Bright Smile Dentistry, this is Kim.", "Hello, Oakwood Insurance, how can I direct your call?", "Main Street Pizza, pickup or delivery?" },
        ["machine"] = new[] { "You've reached the Smiths, leave a message.", "Sorry I missed you, leave your name and number.", "Please leave a message after the tone." },
        ["screener"] = new[] { "This call is being screened, please say who you are.", "Before I connect you, please state your name and purpose." },
        ["relay"] = new[] { "Hi, this is a relay service, a deaf caller is on the line.", "Caption service here, the person is ready, go ahead." },
        ["aiassistant"] = new[] { "Hi, this is Sam's AI assistant, what's this regarding?", "You've reached a virtual assistant, how can I help?" },
        ["cantHear"] = new[] { "Hello? I can't hear anything.", "You there? Hello?", "You're cutting out." },
        ["service"] = new[] { "Our system hasn't produced power in weeks.", "The panels are showing an error, someone needs to look at it.", "My solar app says it's offline." },
        ["customer"] = new[] { "We already have your panels on our roof.", "I'm already a customer of yours.", "You guys put our system in last year." },
        ["cancel"] = new[] { "I'd like to get out of my contract.", "How do I cancel what I signed?", "I want to back out of the deal." },
        ["consent"] = new[] { "I never said you could call me.", "I didn't give you permission.", "Who said you could call this number?" },
        ["written"] = new[] { "Just send me an email.", "Put it in writing and mail it.", "Can you text me a link instead?", "Send the info to my email." },
        ["unlawful"] = new[] { "Just put my husband's signature on it.", "Can you fill it out as me so I don't have to?" },
        ["prank"] = new[] { "Is this the pizza place?", "Moo.", "Do you have Prince Albert in a can?" },
        ["spanish"] = new[] { "¿Quién habla?", "No hablo mucho inglés.", "Llame más tarde, por favor." },
        ["stutter"] = new[] { "Th-that's f-fine.", "S-s-sure, okay.", "Yes, y-yes, that's good." },
        ["kidHello"] = new[] { "Hi!", "Hello, who's this?", "Yeah?", "Hello?" },
        ["kidFetch"] = new[] { "Dad! Phone!", "Hang on, I'll get my mommy.", "Mom, someone's on the phone!" },
        ["kidAway"] = new[] { "My mommy's at the store.", "My daddy's sleeping.", "Nobody's here but me and my brother.", "I can't talk to people I don't know." },
        ["kidYes"] = new[] { "Yeah! I'm six!", "Okay! I'm in first grade.", "Sure! My dad lets me answer." },
        ["kidBye"] = new[] { "Bye bye!", "I gotta go, bye!" },
        ["teenAway"] = new[] { "She's not home, who is this?", "My mom's at work. Why?", "He's out. Want me to tell him something?" },
        ["babble"] = new[] { "No, the blue one, I told you the blue one.", "Yeah and then we went to the mall after." },
    };

    public static void Use()
    {
        for (int i = 0; i < Phrases.All.Length; i++)
        {
            var f = Phrases.All[i];
            if (!Texts.TryGetValue(f.Name, out var t)) continue;
            var swapped = f with { Texts = t };
            Phrases.All[i] = swapped;
            Phrases.ByName[f.Name] = swapped;
        }
    }
}
