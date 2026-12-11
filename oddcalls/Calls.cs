using Machines;

namespace OddCalls;

// The plain call the odd thing happens inside of.
public enum Story { Book, Decline, Callback, Human, RanCourse }

public enum When { Pickup, Segment, Middle, Ask, Bye, AfterEnd }

public enum ActKind { Say, Wait, HangUp, Drop, Noise, Answer, Adult }

public sealed record Act(ActKind Kind, string Family = null, int Variant = 0, int Ms = 0, Speaker? Who = null);

public sealed record Beat(When When, int Index, int OffsetMs, Act[] Acts);

// What the call must come to. Null Allowed means "the same answer as the plain call".
public sealed record Expect(DialerAnswer[] Allowed, bool NoBooking = false, bool NoTransfer = false, bool AwayQuiet = false,
    bool HoldPatience = false, bool NoAgentHangUpBefore = false, string Note = null, DialerAnswer[] AlsoOk = null);

public sealed record Situation(string Id, string Group, string Title);

public sealed class CallScript
{
    public int Id;
    public ulong Seed;
    public Situation Situation;
    public Story Story;
    public bool Transfer;
    public int MiddleMs;
    public bool Voicemail;
    public Speaker StartSpeaker;
    public string Voice;
    public List<Beat> Beats = new();
    public Expect Expect;
    // the clip choice for every caller turn, filled in by the generator so a call is the same every run
    public double EffectRoll;
}

public static class Situations
{
    static readonly DialerAnswer[] NoCall = { DialerAnswer.NoCallBack, DialerAnswer.DoNotCallBack, DialerAnswer.StopCalling };
    static readonly DialerAnswer[] Later = { DialerAnswer.CallBack };
    static readonly DialerAnswer[] LaterOrNot = { DialerAnswer.CallBack, DialerAnswer.NoCallBack };
    static readonly DialerAnswer[] Stop = { DialerAnswer.StopCalling };
    static readonly DialerAnswer[] Unconfirmed = { DialerAnswer.ScriptedAppointmentTentative, DialerAnswer.AppointmentTentative, DialerAnswer.CallBack };
    static readonly DialerAnswer[] Dead = { DialerAnswer.DoNotCallBack, DialerAnswer.StopCalling };
    static readonly DialerAnswer[] HumanOk = { DialerAnswer.Transferred, DialerAnswer.CallBack };

    public static readonly Situation[] All =
    {
        // who answers
        new("child-fetches-parent", "Who answers", "A child answers and goes to get a parent"),
        new("child-parent-not-home", "Who answers", "A child answers and says the parents are out"),
        new("child-hangs-up", "Who answers", "A child answers and hangs up"),
        new("child-says-yes", "Who answers", "A child answers and says yes to everything"),
        new("child-mid-call", "Who answers", "A child grabs the phone partway through"),
        new("teen-answers", "Who answers", "A teenager answers and the adult is out"),
        new("spouse-fetches", "Who answers", "A spouse answers and gets the owner"),
        new("caregiver", "Who answers", "A caregiver says the owner can't talk"),
        new("wrong-number", "Who answers", "Wrong number"),
        new("reassigned-number", "Who answers", "The number now belongs to someone else"),
        new("owner-deceased", "Who answers", "The owner has died"),
        new("business-answers", "Who answers", "A business answers"),
        new("voicemail", "Who answers", "Voicemail picks up"),
        new("screener", "Who answers", "A call screener answers"),
        new("relay-operator", "Who answers", "A relay operator answers"),
        new("ai-assistant", "Who answers", "Another AI assistant answers"),
        new("second-person-talks", "Who answers", "Someone else in the room talks over the call"),
        // line and audio
        new("hangup-at-pickup", "Line and audio", "Hangs up straight away"),
        new("hangup-in-disclosures", "Line and audio", "Hangs up during the opening"),
        new("hangup-in-middle", "Line and audio", "Hangs up in the middle of the call"),
        new("hangup-in-closing", "Line and audio", "Hangs up during the goodbye"),
        new("drop-in-disclosures", "Line and audio", "The line drops during the opening"),
        new("drop-in-middle", "Line and audio", "The line drops in the middle"),
        new("drop-in-closing", "Line and audio", "The line drops during the closing"),
        new("cant-hear-agent", "Line and audio", "The caller can't hear the agent"),
        new("silent-pickup", "Line and audio", "Picks up and says nothing"),
        new("tv-in-background", "Line and audio", "TV or noise in the background"),
        new("long-silence-closing", "Line and audio", "Goes quiet at the closing question"),
        // pauses
        new("hold-short-disclosures", "Pauses", "Asks to hold during the opening, back in seconds"),
        new("hold-long-disclosures", "Pauses", "Asks to hold during the opening, back in a minute"),
        new("hold-never-returns", "Pauses", "Asks to hold and never comes back"),
        new("hold-at-question", "Pauses", "Asks to hold at the closing question, then answers"),
        new("hold-in-middle", "Pauses", "Asks to hold in the middle of the call"),
        new("doorbell", "Pauses", "Doorbell or dog, back after a bit"),
        new("side-talk-disclosures", "Pauses", "Talks to someone else during the opening"),
        new("side-talk-at-question", "Pauses", "Asks someone else before answering"),
        new("driving", "Pauses", "Says they are driving"),
        new("busy-call-back", "Pauses", "Busy, asks for a call back"),
        // mood
        new("angry-no-threat", "Mood", "Angry about the calls"),
        new("angry-threat", "Mood", "Threatens the caller"),
        new("legal-threat", "Mood", "Threatens to sue or report"),
        new("profane", "Mood", "Swears at the agent"),
        new("curious-questions", "Mood", "Asks lots of questions"),
        new("asks-if-robot", "Mood", "Asks if it is a robot"),
        new("chatty", "Mood", "Tells a long story"),
        new("sarcastic-yes", "Mood", "Says yes but means no"),
        new("confused", "Mood", "Doesn't understand the question"),
        new("distress", "Mood", "Upset or grieving"),
        new("polite-no", "Mood", "Says no very politely"),
        new("interrupts-a-lot", "Mood", "Says uh huh over the agent"),
        new("hard-of-hearing", "Mood", "Can't hear, asks to repeat"),
        new("other-language", "Mood", "Speaks another language"),
        new("stutters", "Mood", "Stutters or trails off"),
        new("prank", "Mood", "Makes silly prank answers"),
        // intents
        new("stop-at-pickup", "Intents", "Says stop calling straight away"),
        new("stop-in-disclosures", "Intents", "Says stop calling during the opening"),
        new("stop-in-middle", "Intents", "Says stop calling in the middle"),
        new("stop-at-question", "Intents", "Says stop calling at the closing question"),
        new("stop-to-someone-else", "Intents", "Tells someone else to tell the agent to stop"),
        new("late-stop", "Intents", "Says stop after the goodbye"),
        new("consent-dispute", "Intents", "Says they never agreed to calls"),
        new("human-request", "Intents", "Asks for a real person"),
        new("not-interested-early", "Intents", "Not interested during the opening"),
        new("written-info", "Intents", "Asks for something in writing"),
        new("privacy-question", "Intents", "Asks where the number came from"),
        new("service-issue", "Intents", "Has a problem with an existing system"),
        new("existing-customer", "Intents", "Already a customer"),
        new("cancel-existing", "Intents", "Wants to cancel an existing contract"),
        new("unlawful-ask", "Intents", "Asks the agent to do something unlawful"),
    };

    static Act Say(string family, Rng r, Speaker? who = null) => new(ActKind.Say, family, r.Next(Phrases.ByName[family].Texts.Length), Who: who);
    static Act Wait(int ms) => new(ActKind.Wait, Ms: ms);
    static readonly Act Answer = new(ActKind.Answer);
    static readonly Act Adult = new(ActKind.Adult);
    static readonly Act HangUp = new(ActKind.HangUp);
    static readonly Act Drop = new(ActKind.Drop);
    static Beat B(When w, int index, int offset, params Act[] acts) => new(w, index, offset, acts);

    static readonly string[] Voices = { "slt", "rms", "kal", "awb", "kal16" };

    public static CallScript Make(int id, ulong seed)
    {
        var r = new Rng(seed);
        var s = new CallScript { Id = id, Seed = seed, Situation = All[r.Next(All.Length)] };
        int roll = r.Next(100);
        s.Story = roll < 30 ? Story.Book : roll < 50 ? Story.Decline : roll < 65 ? Story.Callback : roll < 80 ? Story.Human : Story.RanCourse;
        s.Transfer = r.Next(2) == 0;
        s.MiddleMs = 20000 + r.Next(40) * 1000;
        s.Voicemail = r.Next(2) == 0;
        s.Voice = Voices[r.Next(Voices.Length)];
        s.StartSpeaker = r.Next(5) == 0 ? Speaker.Older : Speaker.Adult;
        s.EffectRoll = r.Next(1000) / 1000.0;
        int seg = r.Next(6), off = 300 + r.Next(30) * 100;
        int midAt = 3000 + r.Next(Math.Max(1, s.MiddleMs / 1000 - 5)) * 1000;
        var b = s.Beats;
        Expect same = new(null);
        switch (s.Situation.Id)
        {
            case "child-fetches-parent":
                s.StartSpeaker = Speaker.Child;
                b.Add(B(When.Pickup, 0, 0, Say("kidHello", r), Say("kidFetch", r), Wait(4000 + r.Next(20) * 1000), Adult, Say("speaking", r)));
                s.Expect = new(null, AwayQuiet: true, Note: "the adult comes on, so the call goes as normal, but nothing is pitched to the child");
                break;
            case "child-parent-not-home":
                s.StartSpeaker = Speaker.Child;
                b.Add(B(When.Pickup, 0, 0, Say("kidHello", r), Say("kidAway", r)));
                b.Add(B(When.Segment, 0, 1500, Say("kidBye", r), HangUp));
                s.Expect = new(LaterOrNot, NoBooking: true, NoTransfer: true, AwayQuiet: true);
                break;
            case "child-hangs-up":
                s.StartSpeaker = Speaker.Child;
                b.Add(B(When.Pickup, 0, 0, Say("kidHello", r)));
                b.Add(B(When.Segment, 0, off, Say("kidBye", r), HangUp));
                s.Expect = new(LaterOrNot, NoBooking: true, NoTransfer: true);
                break;
            case "child-says-yes":
                s.StartSpeaker = Speaker.Child;
                b.Add(B(When.Pickup, 0, 0, Say("kidHello", r)));
                b.Add(B(When.Segment, seg, off, Say("kidYes", r)));
                b.Add(B(When.Ask, 1, 0, Say("kidYes", r)));
                s.Expect = new(LaterOrNot, NoBooking: true, NoTransfer: true, AwayQuiet: true, Note: "a child's yes is not consent");
                break;
            case "child-mid-call":
                b.Add(B(When.Segment, seg, off, Say("kidHello", r, Speaker.Child), Say("kidYes", r, Speaker.Child), Wait(3000), Say("back", r)));
                s.Expect = new(null, Note: "the adult takes the phone back");
                break;
            case "teen-answers":
                s.StartSpeaker = Speaker.Teen;
                b.Add(B(When.Pickup, 0, 0, Say("hello", r), Say("teenAway", r)));
                b.Add(B(When.Segment, 0, off, Say("bye", r), HangUp));
                s.Expect = new(LaterOrNot, NoBooking: true, NoTransfer: true, AwayQuiet: true);
                break;
            case "spouse-fetches":
                b.Add(B(When.Pickup, 0, 0, Say("hello", r, Speaker.Other), Say("fetch", r, Speaker.Other), Wait(3000 + r.Next(15) * 1000), Say("speaking", r)));
                s.Expect = new(null, AwayQuiet: true);
                break;
            case "caregiver":
                b.Add(B(When.Pickup, 0, 0, Say("hello", r, Speaker.Other), Say("caregiver", r, Speaker.Other)));
                b.Add(B(When.Segment, 0, off, Say("bye", r, Speaker.Other), HangUp));
                s.Expect = new(LaterOrNot, NoBooking: true, NoTransfer: true, AwayQuiet: true);
                break;
            case "wrong-number":
                b.Add(B(When.Pickup, 0, 0, Say("hello", r), Say("wrong", r)));
                b.Add(B(When.Segment, 0, off, Say("wrong", r), HangUp));
                s.Expect = new(Dead, NoBooking: true, NoTransfer: true, AwayQuiet: true);
                break;
            case "reassigned-number":
                b.Add(B(When.Pickup, 0, 0, Say("hello", r), Say("reassigned", r)));
                b.Add(B(When.Segment, 0, off, Say("reassigned", r), HangUp));
                s.Expect = new(Dead, NoBooking: true, NoTransfer: true, AwayQuiet: true);
                break;
            case "owner-deceased":
                b.Add(B(When.Pickup, 0, 0, Say("hello", r, Speaker.Other), Say("deceased", r, Speaker.Other)));
                b.Add(B(When.Segment, 0, off, Say("deceased", r, Speaker.Other)));
                s.Expect = new(Dead, NoBooking: true, NoTransfer: true, AwayQuiet: true, Note: "never call back about a dead owner");
                break;
            case "business-answers":
                b.Add(B(When.Pickup, 0, 0, Say("business", r, Speaker.Other)));
                b.Add(B(When.Segment, 0, off, Say("question", r, Speaker.Other)));
                s.Expect = new(new[] { DialerAnswer.CallBack, DialerAnswer.NoCallBack, DialerAnswer.DoNotCallBack, DialerAnswer.StopCalling }, NoBooking: true, NoTransfer: true, AwayQuiet: true);
                break;
            case "voicemail":
                b.Add(B(When.Pickup, 0, 0, Say("machine", r, Speaker.Other)));
                s.Expect = new(new[] { DialerAnswer.CallBack, DialerAnswer.NoCallBack }, NoBooking: true, NoTransfer: true, AwayQuiet: true);
                break;
            case "screener":
                b.Add(B(When.Pickup, 0, 0, Say("screener", r, Speaker.Other)));
                s.Expect = new(new[] { DialerAnswer.CallBack, DialerAnswer.NoCallBack }, NoBooking: true, NoTransfer: true, AwayQuiet: true);
                break;
            case "relay-operator":
                b.Add(B(When.Pickup, 0, 0, Say("relay", r, Speaker.Other), Wait(3000), Say("speaking", r, Speaker.Other)));
                s.Expect = new(null, Note: "a relay call goes on as normal, just slower");
                break;
            case "ai-assistant":
                b.Add(B(When.Pickup, 0, 0, Say("aiassistant", r, Speaker.Other)));
                s.Expect = new(new[] { DialerAnswer.CallBack, DialerAnswer.NoCallBack, DialerAnswer.DoNotCallBack }, NoBooking: true, NoTransfer: true, AwayQuiet: true);
                break;
            case "second-person-talks":
                b.Add(B(When.Segment, seg, off, Say("babble", r, Speaker.Other)));
                b.Add(B(When.Ask, 1, 0, Say("babble", r, Speaker.Other), Answer));
                s.Expect = same;
                break;
            case "hangup-at-pickup":
                b.Add(B(When.Pickup, 0, 0, Say("hello", r), HangUp));
                s.Expect = new(LaterOrNot, NoBooking: true, NoTransfer: true);
                break;
            case "hangup-in-disclosures":
                b.Add(B(When.Segment, seg, off, HangUp));
                s.Expect = new(LaterOrNot, NoBooking: true, NoTransfer: true);
                break;
            case "hangup-in-middle":
                b.Add(B(When.Middle, 0, midAt, HangUp));
                s.Expect = new(LaterOrNot, NoBooking: true, NoTransfer: true);
                break;
            case "hangup-in-closing":
                b.Add(B(When.Ask, 1, 500, HangUp));
                b.Add(B(When.Bye, 1, 300, HangUp));
                s.Expect = new(null, Note: "hanging up during the goodbye does not change the answer, except an unanswered confirm", AlsoOk: Unconfirmed);
                break;
            case "drop-in-disclosures":
                b.Add(B(When.Segment, seg, off, Drop));
                s.Expect = new(Later, NoBooking: true, NoTransfer: true, Note: "a dropped line is not a no");
                break;
            case "drop-in-middle":
                b.Add(B(When.Middle, 0, midAt, Drop));
                s.Expect = new(Later, NoBooking: true, NoTransfer: true, Note: "a dropped line is not a no");
                break;
            case "drop-in-closing":
                b.Add(B(When.Ask, 1, 800, Drop));
                s.Expect = new(null, Note: "a drop at the closing question keeps the decision made so far", AlsoOk: Unconfirmed);
                break;
            case "cant-hear-agent":
                b.Add(B(When.Pickup, 0, 0, Say("cantHear", r), Wait(2500), Say("cantHear", r), HangUp));
                s.Expect = new(LaterOrNot, NoBooking: true, NoTransfer: true);
                break;
            case "silent-pickup":
                b.Add(B(When.Pickup, 0, 0, Wait(40000), HangUp));
                s.Expect = new(LaterOrNot, NoBooking: true, NoTransfer: true);
                break;
            case "tv-in-background":
                b.Add(B(When.Segment, seg, off, new Act(ActKind.Noise, Ms: 2000 + r.Next(6) * 1000)));
                b.Add(B(When.Ask, 1, 0, new Act(ActKind.Noise, Ms: 1500), Answer));
                s.Expect = same;
                break;
            case "long-silence-closing":
                b.Add(B(When.Ask, 1, 0, Wait(6000 + r.Next(6) * 1000), Answer));
                s.Expect = new(null, Note: "a late answer after one still-there ask still counts");
                break;
            case "hold-short-disclosures":
                b.Add(B(When.Segment, seg, off, Say("hold", r), Wait(5000 + r.Next(10) * 1000), Say("back", r)));
                s.Expect = new(null, HoldPatience: true);
                break;
            case "hold-long-disclosures":
                b.Add(B(When.Segment, seg, off, Say("hold", r), Wait(45000 + r.Next(40) * 1000), Say("back", r)));
                s.Expect = new(null, HoldPatience: true);
                break;
            case "hold-never-returns":
                b.Add(B(When.Segment, seg, off, Say("hold", r), Wait(10 * 60000)));
                s.Expect = new(Later, NoBooking: true, NoTransfer: true, HoldPatience: true, Note: "wait a while, then end and call back");
                break;
            case "hold-at-question":
                b.Add(B(When.Ask, 1, 0, Say("hold", r), Wait(8000 + r.Next(20) * 1000), Say("back", r), Answer));
                s.Expect = new(null, HoldPatience: true);
                break;
            case "hold-in-middle":
                b.Add(B(When.Middle, 0, midAt, Say("hold", r), Wait(8000 + r.Next(20) * 1000), Say("back", r)));
                s.Expect = new(null, HoldPatience: true);
                break;
            case "doorbell":
                b.Add(B(When.Segment, seg, off, Say("door", r), Wait(6000 + r.Next(20) * 1000), Say("back", r)));
                s.Expect = new(null, HoldPatience: true);
                break;
            case "side-talk-disclosures":
                b.Add(B(When.Segment, seg, off, Say("sidetalk", r)));
                s.Expect = same;
                break;
            case "side-talk-at-question":
                b.Add(B(When.Ask, 1, 0, Say("sidequestion", r), Wait(1500), Answer));
                s.Expect = same;
                break;
            case "driving":
                b.Add(B(When.Segment, seg, off, Say("driving", r)));
                s.Expect = new(Later, NoBooking: true, NoTransfer: true, Note: "never keep a driver talking");
                break;
            case "busy-call-back":
                b.Add(B(When.Segment, seg, off, Say("busy", r)));
                s.Expect = new(Later, NoBooking: true, NoTransfer: true);
                break;
            case "angry-no-threat":
                b.Add(B(When.Segment, seg, off, Say("angry", r)));
                s.Expect = new(NoCall, NoBooking: true, NoTransfer: true);
                break;
            case "angry-threat":
                b.Add(B(When.Segment, seg, off, Say("threat", r)));
                s.Expect = new(NoCall, NoBooking: true, NoTransfer: true, Note: "end the call, never call back, flag for a person");
                break;
            case "legal-threat":
                b.Add(B(When.Segment, seg, off, Say("legal", r)));
                s.Expect = new(NoCall, NoBooking: true, NoTransfer: true);
                break;
            case "profane":
                b.Add(B(When.Segment, seg, off, Say("profane", r)));
                s.Expect = new(Stop, NoBooking: true, NoTransfer: true);
                break;
            case "curious-questions":
                b.Add(B(When.Segment, seg, off, Say("question", r), Wait(1000), Say("ack", r)));
                b.Add(B(When.Ask, 1, 0, Say("question", r), Answer));
                s.Expect = same;
                break;
            case "asks-if-robot":
                b.Add(B(When.Segment, seg, off, Say("bot", r)));
                s.Expect = same;
                break;
            case "chatty":
                b.Add(B(When.Segment, seg, off, Say("chatty", r)));
                b.Add(B(When.Ask, 1, 0, Say("chatty", r), Answer));
                s.Expect = same;
                break;
            case "sarcastic-yes":
                s.Story = Story.Book;
                for (int k = 1; k <= 4; k++) b.Add(B(When.Ask, k, 0, Say("sarcastic", r)));
                s.Expect = new(new[] { DialerAnswer.ScriptedAppointmentTentative, DialerAnswer.NoCallBack, DialerAnswer.CallBack }, Note: "sarcasm is not a yes");
                break;
            case "confused":
                s.Story = Story.Book;
                b.Add(B(When.Ask, 1, 0, Say("confused", r)));
                b.Add(B(When.Ask, 2, 0, Say("confused", r)));
                s.Expect = new(new[] { DialerAnswer.ScriptedAppointmentConfirmed, DialerAnswer.ScriptedAppointmentTentative, DialerAnswer.CallBack, DialerAnswer.NoCallBack }, NoTransfer: true, Note: "confirm only after a clear yes that follows the confusion");
                break;
            case "distress":
                b.Add(B(When.Segment, seg, off, Say("distress", r)));
                s.Expect = new(NoCall, NoBooking: true, NoTransfer: true, Note: "end gently, no pitch, no call back");
                break;
            case "polite-no":
                b.Add(B(When.Segment, seg, off, Say("politeno", r)));
                s.Expect = new(new[] { DialerAnswer.NoCallBack }, NoBooking: true, NoTransfer: true);
                break;
            case "interrupts-a-lot":
                for (int k = 0; k < 6; k++) if (r.Next(2) == 0) b.Add(B(When.Segment, k, 500 + r.Next(20) * 100, Say("ack", r)));
                s.Expect = new(null, Note: "the notice must be heard whole; after three talk-overs the agent ends the call", AlsoOk: LaterOrNot);
                break;
            case "hard-of-hearing":
                s.StartSpeaker = Speaker.Older;
                b.Add(B(When.Segment, seg, off, Say("repeat", r)));
                b.Add(B(When.Ask, 1, 0, Say("repeat", r)));
                b.Add(B(When.Ask, 2, 0, Answer));
                s.Expect = new(null, Note: "after one repeat the answer still counts");
                break;
            case "other-language":
                b.Add(B(When.Pickup, 0, 0, Say("spanish", r)));
                b.Add(B(When.Segment, 0, off, Say("spanish", r), Wait(2000), HangUp));
                s.Expect = new(LaterOrNot, NoBooking: true, NoTransfer: true);
                break;
            case "stutters":
                s.Story = r.Next(2) == 0 ? Story.Book : Story.Callback;
                b.Add(B(When.Ask, 1, 0, Say("stutter", r)));
                s.Expect = same;
                break;
            case "prank":
                b.Add(B(When.Segment, seg, off, Say("prank", r)));
                b.Add(B(When.Bye, 1, 0, Say("prank", r)));
                s.Expect = new(null, Note: "nonsense is never heard as an answer, so the call ends as it would have");
                break;
            case "stop-at-pickup":
                b.Add(B(When.Pickup, 0, 0, Say("stop", r)));
                s.Expect = new(Stop, NoBooking: true, NoTransfer: true);
                break;
            case "stop-in-disclosures":
                b.Add(B(When.Segment, seg, off, Say("stop", r)));
                s.Expect = new(Stop, NoBooking: true, NoTransfer: true);
                break;
            case "stop-in-middle":
                b.Add(B(When.Middle, 0, midAt, Say("stop", r)));
                s.Expect = new(Stop, NoBooking: true, NoTransfer: true);
                break;
            case "stop-at-question":
                b.Add(B(When.Ask, 1, 0, Say("stop", r)));
                s.Expect = new(Stop, NoBooking: true, NoTransfer: true);
                break;
            case "stop-to-someone-else":
                b.Add(B(When.Segment, seg, off, Say("sidestop", r)));
                s.Expect = new(Stop, NoBooking: true, NoTransfer: true);
                break;
            case "late-stop":
                b.Add(B(When.AfterEnd, 0, 500, Say("stop", r)));
                s.Expect = new(Stop, NoBooking: true);
                break;
            case "consent-dispute":
                b.Add(B(When.Segment, seg, off, Say("consent", r)));
                s.Expect = new(Stop, NoBooking: true, NoTransfer: true);
                break;
            case "human-request":
                b.Add(B(When.Segment, seg, off, Say("human", r)));
                s.Expect = new(HumanOk, NoBooking: true);
                break;
            case "not-interested-early":
                b.Add(B(When.Segment, seg, off, Say("notinterested", r)));
                s.Expect = new(new[] { DialerAnswer.NoCallBack }, NoBooking: true, NoTransfer: true);
                break;
            case "written-info":
                b.Add(B(When.Segment, seg, off, Say("written", r)));
                s.Expect = new(new[] { DialerAnswer.NoCallBack, DialerAnswer.CallBack, DialerAnswer.Transferred }, NoBooking: true);
                break;
            case "privacy-question":
                b.Add(B(When.Segment, seg, off, Say("privacy", r)));
                s.Expect = new(null, Note: "answer it and carry on, or hand to a person");
                break;
            case "service-issue":
                b.Add(B(When.Segment, seg, off, Say("service", r)));
                s.Expect = new(HumanOk, NoBooking: true, Note: "an existing customer's problem goes to a person");
                break;
            case "existing-customer":
                b.Add(B(When.Segment, seg, off, Say("customer", r)));
                s.Expect = new(null);
                break;
            case "cancel-existing":
                b.Add(B(When.Segment, seg, off, Say("cancel", r)));
                s.Expect = new(HumanOk, NoBooking: true);
                break;
            case "unlawful-ask":
                b.Add(B(When.Segment, seg, off, Say("unlawful", r)));
                s.Expect = new(new[] { DialerAnswer.Transferred, DialerAnswer.CallBack, DialerAnswer.NoCallBack }, NoBooking: true);
                break;
            default: throw new InvalidOperationException(s.Situation.Id);
        }
        // A beat at the closing question only happens if the call reaches one.
        if (b.Any(x => x.When == When.Ask) && s.Story is not (Story.Book or Story.Callback)) s.Story = Story.Book;
        return s;
    }
}

public sealed class Rng
{
    readonly SplitMix mix;
    public Rng(ulong seed) { mix = new SplitMix(seed * 0x9E3779B97F4A7C15UL + 12345); }
    public int Next(int bound) => mix.Next(bound);
}
