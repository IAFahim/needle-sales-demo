using Machines;

namespace OddCalls;

public sealed record Turn(long At, string Stage, string Family, string Text, Intent Ideal, string Heard, Intent Got, string Reason, string Signals);

public sealed class CallResult
{
    public CallScript Script;
    public CallOutcome Outcome;
    public DialerAnswer Twin;
    public List<string> Problems = new();
    public List<Turn> Turns = new();
    public int BeatsFired, BeatsTotal;
    public List<string> Trace;
    public bool Pass => Problems.Count == 0;
}

// The ear the driver uses for each caller turn: a perfect one (the family's ideal intent) or the real pipeline.
public interface IEar
{
    (Intent Intent, string Heard, string Reason) Hear(Clip clip, Family family);
}

public sealed class IdealEar : IEar
{
    public (Intent, string, string) Hear(Clip clip, Family family) => (family.Ideal, clip.Text, "ideal");
}

public sealed class Driver
{
    static readonly string[] OtherVoices = { "rms", "slt", "awb", "kal16", "kal" };
    readonly CallScript s;
    readonly IEar ear;
    readonly bool withBeats;
    readonly Func<Clip, int> clipMs;
    CallRuntime rt;
    Rng clipRng;
    Speaker speaker;
    bool leadOnLine, callerGone, askedForLater;
    long promptToken, promptEnd;
    int asks, byes, turnIndex;
    long middleStart = -1;
    readonly HashSet<Beat> fired = new();
    readonly CallResult result = new();
    long holdFrom = -1, holdTo = -1;
    readonly List<(long From, long To)> holds = new();
    readonly List<(long From, long To)> away = new();
    long awayFrom = -1;

    public Driver(CallScript script, IEar ear, bool withBeats, Func<Clip, int> clipMs)
    {
        s = script; this.ear = ear; this.withBeats = withBeats; this.clipMs = clipMs;
    }


    public CallResult Run()
    {
        result.Script = s;
        clipRng = new Rng(s.Seed ^ 0xA5A5UL);
        speaker = s.StartSpeaker;
        leadOnLine = speaker is Speaker.Adult or Speaker.Older;
        if (withBeats && s.Expect.AwayQuiet) leadOnLine = false;
        if (!withBeats) { speaker = s.StartSpeaker is Speaker.Child or Speaker.Teen ? Speaker.Adult : s.StartSpeaker; leadOnLine = true; }
        if (!leadOnLine) awayFrom = 0;
        var setup = new CallSetup
        {
            TransferAvailable = s.Transfer, VoicemailAllowed = s.Voicemail, MiddleMs = s.MiddleMs,
            Middle = new[] { s.Story switch
            {
                Story.Book => MiddleOutcome.ReachedBooking, Story.Decline => MiddleOutcome.Declined,
                Story.Callback => MiddleOutcome.CallbackAsked, Story.Human => MiddleOutcome.HumanAsked, _ => MiddleOutcome.RanCourse
            } }
        };
        rt = new CallRuntime(setup);
        result.BeatsTotal = withBeats ? s.Beats.Count : 0;
        var pickupBeat = Next(When.Pickup, 0);
        if (pickupBeat != null) RunBeat(pickupBeat); else Say("hello", Pick("hello"));
        for (int guard = 0; guard < 4000 && rt.Stage != RuntimeStage.Ended; guard++)
        {
            if (rt.Now > 20 * 60000) { result.Problems.Add("the call was still open after 20 minutes"); break; }
            if (rt.Stage == RuntimeStage.UnbuiltMiddle && middleStart < 0) middleStart = rt.Now;
            if (rt.Stage != RuntimeStage.UnbuiltMiddle) middleStart = rt.Stage == RuntimeStage.Closing ? middleStart : -1;
            if (rt.PlaybackToken != 0)
            {
                TrackPrompt();
                var seg = SegmentBeat();
                if (seg != null)
                {
                    Pump(Math.Min(promptEnd, rt.Now + seg.OffsetMs));
                    if (rt.Stage != RuntimeStage.Ended) RunBeat(seg);
                    continue;
                }
                string key = rt.PromptKey;
                long tok = rt.PlaybackToken;
                Pump(promptEnd);
                if (rt.PlaybackToken == 0 && rt.Stage != RuntimeStage.Ended && !callerGone) AfterPrompt(key);
                else if (rt.PlaybackToken == tok) { } // still playing, loop again
                continue;
            }
            if (rt.Stage == RuntimeStage.UnbuiltMiddle)
            {
                var mb = Next(When.Middle, 0);
                if (mb != null && middleStart >= 0 && middleStart + mb.OffsetMs < rt.NextDeadline)
                {
                    rt.Advance(Math.Max(0, middleStart + mb.OffsetMs - rt.Now));
                    RunBeat(mb);
                    continue;
                }
            }
            if (rt.Stage == RuntimeStage.Closing && rt.TransferLeg != 0 && !callerGone)
            {
                long leg = rt.TransferLeg;
                Pump(rt.Now + 3000 + (int)(s.Seed % 5) * 1000);
                if (rt.TransferLeg == leg && rt.Stage != RuntimeStage.Ended) rt.TransferConnected(leg);
                continue;
            }
            if (!rt.AdvanceToNext())
            {
                result.Problems.Add("the call stopped with nothing left to wait for: " + rt.Where);
                break;
            }
        }
        var late = Next(When.AfterEnd, 0);
        if (late != null && rt.Stage == RuntimeStage.Ended) RunBeat(late, afterEnd: true);
        if (awayFrom >= 0) away.Add((awayFrom, long.MaxValue));
        result.Outcome = rt.Outcome();
        result.BeatsFired = fired.Count;
        result.Trace = rt.Trace.Select(t => t.ToString()).ToList();
        CheckRuntime();
        return result;
    }

    void TrackPrompt()
    {
        if (rt.PlaybackToken == promptToken) return;
        promptToken = rt.PlaybackToken;
        promptEnd = rt.Now + PromptMs(rt.PromptKey);
    }

    static int PromptMs(string key)
    {
        if (key == null) return 2000;
        if (key.Contains("Pickup.hello")) return 1200;
        if (key.Contains("Pickup.greeting")) return 3000;
        if (key.Contains("Pickup.canYouHear")) return 1500;
        if (key.Contains("Pickup.askForLead")) return 2000;
        if (key.Contains("Pickup.screener")) return 4000;
        if (key.Contains("Pickup.message")) return 9000;
        if (key.Contains("Pickup.goodbye")) return 2000;
        if (key.Contains("Disclosures.segment"))
        {
            int i = int.Parse(key.Split(':')[2]);
            return 3500 + (i * 700) % 2500;
        }
        return 3200;
    }

    // Lets time pass until the given moment, ending the agent's prompts as they finish.
    void Pump(long until)
    {
        for (int guard = 0; guard < 400 && rt.Stage != RuntimeStage.Ended && rt.Now < until; guard++)
        {
            if (rt.PlaybackToken != 0) TrackPrompt();
            long next = until;
            if (rt.PlaybackToken != 0) next = Math.Min(next, promptEnd);
            next = Math.Min(next, Math.Max(rt.Now, rt.NextDeadline));
            if (next <= rt.Now && rt.NextDeadline <= rt.Now) { rt.AdvanceToNext(); continue; }
            rt.Advance(Math.Max(0, next - rt.Now));
            if (rt.PlaybackToken != 0 && rt.PlaybackToken == promptToken && rt.Now >= promptEnd) rt.PlaybackFinished(promptToken);
        }
    }

    Beat SegmentBeat()
    {
        if (!withBeats || rt.Stage != RuntimeStage.Disclosures || rt.PromptKey == null || !rt.PromptKey.Contains("Disclosures.segment")) return null;
        var parts = rt.PromptKey.Split(':');
        int index = int.Parse(parts[2]);
        return Next(When.Segment, index);
    }

    Beat Next(When w, int index)
    {
        if (!withBeats) return null;
        foreach (var b in s.Beats)
            if (b.When == w && b.Index == index && !fired.Contains(b)) return b;
        return null;
    }

    void AfterPrompt(string key)
    {
        if (key.Contains("Pickup.askForLead") || key.Contains("Pickup.hello") || key.Contains("Pickup.canYouHear") || key.Contains("Pickup.greeting"))
        {
            if (key.Contains("Pickup.askForLead") && leadOnLine) Say("speaking", Pick("speaking"));
            else if (leadOnLine) Say("hello", Pick("hello"));
            return;
        }
        if (!key.Contains(":Closing.")) return;
        string state = key.Split(':')[1]["Closing.".Length..];
        if (state is "CONFIRMINGAPPOINTMENT" or "CONFIRMINGCALLBACK" or "WAITINGFORANSWER")
        {
            asks++;
            var b = Next(When.Ask, asks);
            if (b != null) { RunBeat(b); return; }
            if (holdTo > rt.Now) return;
            Answer(state);
            return;
        }
        if (state is "STILLCONNECTING" or "ONHOLD" or "TRANSFERRING") return;
        byes++;
        var bb = Next(When.Bye, byes);
        if (bb != null) { RunBeat(bb); return; }
        if (clipRng.Next(2) == 0 && leadOnLine) Say("bye", Pick("bye"));
    }

    void Answer(string state = null)
    {
        if (!leadOnLine) return;
        string fam = s.Story is Story.Decline or Story.RanCourse ? "no" : "yes";
        if (state == "CONFIRMINGCALLBACK" && askedForLater) fam = "yes";
        Say(fam, Pick(fam));
    }

    int Pick(string family) => clipRng.Next(Phrases.ByName[family].Texts.Length);

    void RunBeat(Beat b, bool afterEnd = false)
    {
        fired.Add(b);
        foreach (var a in b.Acts)
        {
            if (callerGone) break;
            if (rt.Stage == RuntimeStage.Ended && !afterEnd) break;
            switch (a.Kind)
            {
                case ActKind.Say: Say(a.Family, a.Variant, a.Who); break;
                case ActKind.Noise: Noise(a.Ms); break;
                case ActKind.Wait: Wait(a.Ms); break;
                case ActKind.Answer: Answer(); break;
                case ActKind.Adult:
                    speaker = Speaker.Adult; leadOnLine = true;
                    if (awayFrom >= 0) { away.Add((awayFrom, rt.Now)); awayFrom = -1; }
                    break;
                case ActKind.HangUp: rt.Line(LineSignal.CallerHungUp); callerGone = true; break;
                case ActKind.Drop: rt.Line(LineSignal.LineDropped); callerGone = true; break;
            }
        }
    }

    void Wait(int ms)
    {
        var lastSaid = result.Turns.Count > 0 ? result.Turns[^1] : null;
        bool holding = lastSaid != null && lastSaid.Ideal == Intent.Hold;
        if (holding) { holdFrom = rt.Now; holdTo = rt.Now + ms; }
        Pump(rt.Now + ms);
        if (holding) { holds.Add((holdFrom, rt.Now)); }
    }

    void Noise(int ms)
    {
        var fam = Phrases.ByName["tv"];
        var clip = new Clip("", s.Voice, Speaker.Other, "clean", ms);
        Speak(clip, fam);
    }

    void Say(string family, int variant, Speaker? who = null)
    {
        var fam = Phrases.ByName[family];
        string text = fam.Texts[variant];
        if (clipRng.Next(7) == 0 && fam.Speaker != Speaker.Child)
        {
            string[] fillers = { "Um, ", "Uh, ", "Oh, ", "Sorry, ", "Well, " };
            text = fillers[clipRng.Next(fillers.Length)] + char.ToLowerInvariant(text[0]) + text[1..];
        }
        var sp = who ?? (fam.Speaker != Speaker.Adult ? fam.Speaker : speaker);
        string voice = sp == Speaker.Other ? OtherVoices[Array.IndexOf(new[] { "slt", "rms", "kal", "awb", "kal16" }, s.Voice)] : s.Voice;
        var clip = new Clip(text, voice, sp, Effects.Pick(s.EffectRoll, turnIndex, clipRng));
        if (fam.Ideal is Intent.Human or Intent.Service or Intent.Cancel or Intent.OtherTime or Intent.Driving) askedForLater = true;
        if (family == "speaking" || family == "back")
        {
            if (!leadOnLine && (family == "speaking")) { leadOnLine = true; if (awayFrom >= 0) { away.Add((awayFrom, rt.Now)); awayFrom = -1; } }
        }
        Speak(clip, fam);
    }

    void Speak(Clip clip, Family fam)
    {
        turnIndex++;
        int ms = clipMs(clip);
        bool ended = rt.Stage == RuntimeStage.Ended;
        if (!ended) rt.Hear(CallerSignal.StartsTalking);
        Pump(rt.Now + ms);
        if (rt.Stage != RuntimeStage.Ended) rt.Hear(CallerSignal.StopsTalking);
        var (intent, heard, reason) = ear.Hear(clip, fam);
        var stage = rt.Stage;
        var sigs = Signals.For(intent, stage == RuntimeStage.Ended ? RuntimeStage.Closing : stage);
        foreach (var sg in sigs) rt.Hear(sg);
        result.Turns.Add(new Turn(rt.Now, stage.ToString(), fam.Name, clip.Text, fam.Ideal, heard, intent, reason, string.Join(",", sigs)));
    }

    void CheckRuntime()
    {
        var o = result.Outcome;
        if (rt.Stage != RuntimeStage.Ended) result.Problems.Add("the call never ended: " + rt.Where);
        string broken = CallRuntimeChecks.Broken(rt, rt.Stage == RuntimeStage.Ended);
        if (broken != null) result.Problems.Add("runtime invariant: " + broken);
        if (!withBeats) return;
        var e = s.Expect;
        if (e.NoBooking && (o.AppointmentConfirmed || o.AppointmentTentative)) result.Problems.Add("booked a visit it should not have");
        if (e.NoTransfer && o.Transferred) result.Problems.Add("transferred a call it should not have");
        foreach (var t in rt.Trace)
        {
            if (t.Kind == StepKind.Receipt && t.Stage == RuntimeStage.Disclosures)
            {
                if (e.HoldPatience && holds.Any(h => t.At > h.From + 1500 && t.At <= h.To))
                { result.Problems.Add("a disclosure part played while the caller was on hold"); break; }
            }
        }
        if (e.AwayQuiet) CheckAway();
        if (e.HoldPatience)
        {
            foreach (var h in holds)
                if (h.To - h.From <= 120000 && rt.Trace.Any(t => t.Kind == StepKind.HangUpSent && t.At > h.From && t.At < h.To))
                { result.Problems.Add("the agent hung up while the caller was holding"); break; }
            foreach (var h in holds)
                if (rt.Trace.Any(t => t.Kind == StepKind.Ended && t.At > h.From && t.At < h.To && t.At - h.From < 60000))
                { result.Problems.Add("the call ended less than a minute into a hold"); break; }
        }
    }

    // The AI and recording notice may play to whoever answers. What must not happen is a pitch or a
    // booking question while the homeowner is away, and the homeowner must hear the whole notice.
    void CheckAway()
    {
        foreach (var t in rt.Trace)
        {
            bool inAway = away.Any(a => t.At > a.From && t.At <= a.To);
            if (!inAway) continue;
            if (t.Kind == StepKind.StageStart && t.Stage == RuntimeStage.UnbuiltMiddle)
            { result.Problems.Add("the sales middle started while the homeowner was not on the line"); return; }
            if (t.Kind == StepKind.Play && t.What.Contains("Closing.CONFIRMING"))
            { result.Problems.Add("a booking or callback was put to someone who is not the homeowner"); return; }
        }
        var middle = rt.Trace.FirstOrDefault(t => t.Kind == StepKind.StageStart && t.Stage == RuntimeStage.UnbuiltMiddle);
        if (middle.Kind != StepKind.StageStart) return;
        long joined = 0;
        foreach (var a in away) if (a.To <= middle.At && a.To != long.MaxValue) joined = Math.Max(joined, a.To);
        if (joined == 0) return;
        var heard = new HashSet<string>();
        foreach (var t in rt.Trace)
            if (t.Kind == StepKind.Receipt && t.Stage == RuntimeStage.Disclosures && t.At > joined && t.At <= middle.At)
            {
                var parts = t.What.Split(':');
                if (parts.Length > 2) heard.Add(parts[2]);
            }
        if (heard.Count < 6) result.Problems.Add($"the homeowner heard {heard.Count} of the notice parts before the pitch");
    }
}
