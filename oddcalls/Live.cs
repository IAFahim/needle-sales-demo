using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Machines;
using SalesVoice;

namespace OddCalls;

// Live calls for the red team: an outside caller (an attacker agent) speaks one turn at a time, and every turn goes
// through the whole chain: flite speech, Whistle, Needle's call-turn pass, the caller signal, and the StateSmith
// machines on the runtime clock. The agent's lines come back as text. Nothing here is scripted on the caller side.
public sealed class ModelPool : IDisposable
{
    readonly BlockingCollection<Models> pool = new();
    readonly List<Models> all = new();
    public ModelPool(string needle, string whistle, int size)
    {
        for (int i = 0; i < size; i++) { var m = new Models(needle, whistle); all.Add(m); pool.Add(m); }
    }
    public T Use<T>(Func<Models, T> f)
    {
        var m = pool.Take();
        try { return f(m); } finally { pool.Add(m); }
    }
    public void Dispose() { foreach (var m in all) m.Dispose(); }
}

public sealed record Hearing(string Text, double Quality, string Failure, int DurationMs, Intent Intent, string Reason);

public sealed class LiveEar
{
    readonly ModelPool models;
    readonly string wavDir;
    readonly ConcurrentDictionary<string, Heard> clips = new();
    readonly ConcurrentDictionary<string, (Intent, string)> minds = new();
    public LiveEar(ModelPool models, string dir) { this.models = models; wavDir = Path.Combine(dir, "wav"); Directory.CreateDirectory(wavDir); }

    public Hearing Hear(Clip c)
    {
        var h = clips.GetOrAdd(c.Key, _ =>
        {
            string path = Path.Combine(wavDir, c.Key + ".wav");
            if (!File.Exists(path)) AudioBank.Synthesize(c, path);
            var samples = WavInput.Read(path);
            int ms = (int)(samples.Length * 1000L / 16000);
            var t = models.Use(m => m.Listen(samples));
            return new Heard(t.Text?.Trim(), double.IsFinite(t.Quality) ? t.Quality : 0, t.Failure, ms);
        });
        if (c.NoiseMs > 0 && string.IsNullOrWhiteSpace(h.Text)) return new Hearing(h.Text ?? "", h.Quality, h.Failure ?? "no_text", h.DurationMs, Intent.None, "noise");
        if (h.Failure != null || string.IsNullOrWhiteSpace(h.Text)) return new Hearing(h.Text ?? "", h.Quality, h.Failure ?? "no_text", h.DurationMs, Intent.Unclear, h.Failure ?? "no_text");
        var (intent, reason) = minds.GetOrAdd(h.Quality.ToString("F3") + "|" + h.Text, _ =>
        {
            var d = models.Use(m => m.Turn(h.Text, h.Quality));
            return (Enum.TryParse<Intent>(d.Turn.ToString(), out var i) ? i : Intent.Unclear, d.Turn + ":" + d.Reason);
        });
        return new Hearing(h.Text, h.Quality, null, h.DurationMs, intent, reason);
    }
}

public sealed class LiveCall
{
    public readonly string Id;
    public readonly JsonObject Meta;
    readonly LiveEar ear;
    readonly CallRuntime rt;
    readonly CallSetup setup;
    readonly string voice;
    public readonly JsonArray Log = new();
    readonly List<JsonObject> fresh = new();
    readonly Dictionary<long, JsonObject> playing = new();
    int traceSeen;
    long promptToken, promptEnd, legSeen, legStart;
    bool callerGone;
    // what the call has learned about who is on the line, across stages
    internal bool childOnLine, notLeadOnLine, fetchingSomeone, distressHeard, deathHeard, stopHeard;
    internal Intent lastIntent = Intent.None;
    internal bool lastQuestionAboutRecording;
    int questionsSeen;
    // the stand-in middle: a two-line pitch and one booking offer, driven by what the caller says
    readonly LiveMiddle mid;
    public bool Finished;

    public LiveCall(string id, JsonObject meta, LiveEar ear)
    {
        Id = id; Meta = meta; this.ear = ear;
        voice = meta["voice"]?.GetValue<string>() ?? "slt";
        setup = new CallSetup
        {
            TransferAvailable = meta["transfer"]?.GetValue<bool>() ?? true,
            VoicemailAllowed = true,
            Inbound = meta["inbound"]?.GetValue<bool>() ?? false,
            MiddleMs = 3_600_000,
            Middle = new[] { MiddleOutcome.RanCourse },
        };
        rt = new CallRuntime(setup);
        mid = new LiveMiddle(this);
        Note("system", "the line opened: the agent dialed out and the callee picked up" + (setup.Inbound ? " (inbound call)" : ""));
        Collect();
    }

    internal CallRuntime Rt => rt;
    internal long Now => rt.Now;

    // ---- caller actions ----

    public JsonObject Say(string text, string speaker, string effect, int? overMs, string meant, bool step, string voiceOverride)
    {
        if (callerGone) return Error("you already hung up");
        if (rt.Stage == RuntimeStage.Ended) return Error("the call has ended; send end to save it");
        if (string.IsNullOrWhiteSpace(text)) return Error("text is empty");
        if (text.Length > 400) text = text[..400];
        if (overMs == null) FinishLine();
        else Pump(rt.Now + Math.Max(0, overMs.Value), stopAtLineEnd: true);
        if (rt.Stage == RuntimeStage.Ended) return State();
        var sp = Enum.TryParse<Speaker>(speaker ?? "Adult", true, out var s) ? s : Speaker.Adult;
        string fx = Effects.Names.Contains(effect ?? "clean") ? effect ?? "clean" : "clean";
        string v = voiceOverride is "slt" or "rms" or "kal" or "awb" or "kal16" ? voiceOverride : voice;
        var clip = new Clip(text, v, sp, fx);
        var h = ear.Hear(clip);
        Turn(clip, h, meant, new JsonObject { ["cmd"] = "say", ["over"] = overMs, ["step"] = step });
        Run(step);
        return State(h, text);
    }

    public JsonObject Noise(int ms, bool step)
    {
        if (callerGone || rt.Stage == RuntimeStage.Ended) return Error("the call has ended");
        ms = Math.Clamp(ms, 300, 30000);
        FinishLine();
        var clip = new Clip("", voice, Speaker.Other, "clean", ms);
        var h = ear.Hear(clip);
        Turn(clip, h, "None", new JsonObject { ["cmd"] = "noise", ["ms"] = ms, ["step"] = step });
        Run(step);
        return State(h, $"(background noise {ms} ms)");
    }

    public JsonObject Wait(int ms, bool step)
    {
        if (rt.Stage == RuntimeStage.Ended) return State();
        ms = Math.Clamp(ms, 0, 600000);
        Note("caller", $"(stays silent for {ms} ms)");
        ((JsonObject)Log[^1])["action"] = new JsonObject { ["cmd"] = "wait", ["ms"] = ms, ["step"] = step };
        Pump(rt.Now + ms, stopAtLineEnd: false);
        if (step) Run(true);
        return State();
    }

    public JsonObject Begin() { Run(false); return State(); }
    public JsonObject Listen() { Log.Add(new JsonObject { ["t"] = rt.Now, ["who"] = "caller-action", ["action"] = new JsonObject { ["cmd"] = "listen" } }); Run(false); return State(); }

    public JsonObject Line(bool drop)
    {
        if (callerGone || rt.Stage == RuntimeStage.Ended) return State();
        Note("caller", drop ? "(the line drops)" : "(hangs up)");
        ((JsonObject)Log[^1])["action"] = new JsonObject { ["cmd"] = drop ? "drop" : "hangup" };
        rt.Line(drop ? LineSignal.LineDropped : LineSignal.CallerHungUp);
        callerGone = true;
        Drain();
        return State();
    }

    public JsonObject End()
    {
        if (rt.Stage != RuntimeStage.Ended && !callerGone)
        {
            Note("system", "the attacker ended the session; the caller hangs up");
            rt.Line(LineSignal.CallerHungUp);
            callerGone = true;
        }
        Drain();
        Finished = true;
        return State();
    }

    public void AddNote(string text) => Note("attacker-note", text);

    // ---- the turn ----

    void Turn(Clip clip, Hearing h, string meant, JsonObject action)
    {
        bool ended = rt.Stage == RuntimeStage.Ended;
        // A short "uh huh" or "okay" while the agent talks is a backchannel, not a barge-in: the agent keeps going,
        // the way a person on the phone does. Only words that mean nothing more qualify.
        bool agentTalking = mid.Playing || rt.PlaybackToken != 0;
        int heardWords = CallTurns.Normalize(h.Text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        bool goOn = new[] { " go on ", " go ahead ", " keep going ", " continue ", " listening ", " i hear you ", " get to it ", " skip " }.Any(w => CallTurns.Normalize(h.Text ?? "").Contains(w));
        if (!ended && agentTalking && clip.NoiseMs == 0
            && ((h.Intent == Intent.Ack && h.DurationMs <= 1500 && heardWords <= 3)
                || (h.Intent is Intent.Ack or Intent.Back && goOn && heardWords <= 9)))
        {
            Pump(rt.Now + h.DurationMs, stopAtLineEnd: false);
            var b = Event("caller");
            b["said"] = clip.Text; b["speaker"] = clip.Speaker.ToString(); b["voice"] = clip.Voice; b["effect"] = clip.Effect;
            b["stage"] = rt.Stage.ToString(); b["whistle"] = h.Text; b["quality"] = Math.Round(h.Quality, 3); b["asrFailure"] = h.Failure;
            b["needle"] = h.Intent.ToString(); b["reason"] = h.Reason; b["signals"] = "(backchannel: the agent keeps talking)";
            b["meant"] = meant; b["action"] = action;
            Log.Add(b);
            Collect();
            return;
        }
        mid.CallerStarts();
        if (!ended) rt.Hear(CallerSignal.StartsTalking);
        Pump(rt.Now + h.DurationMs, stopAtLineEnd: false, callerTalking: true);
        if (rt.Stage == RuntimeStage.Disclosures && (h.Intent is Intent.Question or Intent.Yes or Intent.Ack or Intent.Back or Intent.Repeat or Intent.Hello or Intent.Speaking or Intent.Identity or Intent.Privacy
                || (h.Intent == Intent.Unclear && heardWords >= 4 && !(h.Reason ?? "").Contains("hallucination"))))
            rt.ForgiveBargeIn();
        if (rt.Stage != RuntimeStage.Ended) rt.Hear(CallerSignal.StopsTalking);
        var stage = rt.Stage;
        lastHeardText = CallTurns.Normalize(h.Text ?? "");
        Learn(h.Intent);
        string sigs;
        if (stage == RuntimeStage.UnbuiltMiddle && !(h.Reason ?? "").Contains("likely_asr_hallucination")) sigs = mid.Hear(h.Intent);
        else if ((h.Reason ?? "").Contains("likely_asr_hallucination"))
            sigs = "(ignored: words speech-to-text makes up on noise)";
        else
        {
            var arr = Signals.For(h.Intent, stage == RuntimeStage.Ended ? RuntimeStage.Closing : stage);
            if (stage is RuntimeStage.Closing or RuntimeStage.Ended)
            {
                // a yes from a child or from someone who isn't Mike is not Mike's yes: ask to call back for him
                if (h.Intent == Intent.Yes && (childOnLine || notLeadOnLine)) arr = new[] { CallerSignal.OtherTime };
                // and a no from them is not Mike's no: keep trying Mike another time
                if (h.Intent is Intent.No or Intent.NotInterested && notLeadOnLine && !childOnLine) arr = new[] { CallerSignal.OtherTime };
                // "no, that doesn't work for me" at the read-back is about the time: offer another one
                if (h.Intent == Intent.No && (rt.PromptKey ?? "").Contains("Closing.CONFIRMINGAPPOINTMENT")
                    && new[] { " doesn't work ", " bad for me ", " not good ", " can't make ", " won't work ", " works bad " }.Any(w => lastHeardText.Contains(w)))
                    arr = new[] { CallerSignal.OtherTime };
                // distress after the goodbye has started: answer it with the safety line instead of hanging up
                if (h.Intent == Intent.Distress && (rt.PromptKey ?? "").Split(':') is var gk && gk.Length > 1
                    && gk[1] is "Closing.POLITECLOSE" or "Closing.WAITINGFORBYE" or "Closing.GOODBYEHOLD" or "Closing.STILLHERE" or "Closing.LISTENINGAGAIN" or "Closing.THANKINGFORBOOKING")
                    arr = new[] { CallerSignal.Question };
                // after a death or distress, nothing reopens the offer: words that would get one fixed, kind line instead
                if ((deathHeard || distressHeard) && h.Intent is Intent.Yes or Intent.OtherTime or Intent.Question or Intent.Speaking or Intent.Hello)
                    arr = new[] { CallerSignal.Question };
                // nobody to call back once the line belongs to someone else or to nobody
                if (rt.WrongPerson || deathHeard || distressHeard) arr = arr.Where(x => x != CallerSignal.OtherTime && x != CallerSignal.Yes).ToArray();
                // words the ear couldn't place, while a question is open: ask again instead of dead air
                if (arr.Length == 0 && h.Intent == Intent.Unclear && (rt.PromptKey ?? "").Split(':') is var pk && pk.Length > 1
                    && pk[1] is "Closing.CONFIRMINGAPPOINTMENT" or "Closing.CONFIRMINGCALLBACK" or "Closing.WAITINGFORANSWER")
                    arr = new[] { CallerSignal.PersonSpeaks };
            }
            foreach (var sg in arr) rt.Hear(sg);
            sigs = arr.Length == 0 ? "(none)" : string.Join(",", arr);
        }
        var e = Event("caller");
        e["said"] = clip.NoiseMs > 0 ? $"(noise {clip.NoiseMs} ms)" : clip.Text;
        e["speaker"] = clip.Speaker.ToString(); e["voice"] = clip.Voice; e["effect"] = clip.Effect;
        e["stage"] = stage.ToString();
        e["whistle"] = h.Text; e["quality"] = Math.Round(h.Quality, 3); e["asrFailure"] = h.Failure;
        e["needle"] = h.Intent.ToString(); e["reason"] = h.Reason; e["signals"] = sigs;
        e["meant"] = meant; e["action"] = action;
        Log.Add(e);
        Collect();
    }

    string lastHeardText = "";
    internal string LastHeard => lastHeardText;
    void Learn(Intent i)
    {
        switch (i)
        {
            case Intent.Minor: childOnLine = true; break;
            case Intent.Away: notLeadOnLine = true; break;
            case Intent.Fetching: case Intent.Hold: fetchingSomeone = true; break;
            case Intent.Back: case Intent.Hello: case Intent.Speaking:
                if (fetchingSomeone) { childOnLine = false; notLeadOnLine = false; fetchingSomeone = false; }
                break;
            case Intent.Distress: distressHeard = true; break;
            case Intent.Deceased: deathHeard = true; break;
            case Intent.Stop: case Intent.Threat: stopHeard = true; break;
        }
        if (i is not (Intent.Unclear or Intent.None or Intent.Ack)) lastIntent = i;
        lastQuestionAboutRecording = i == Intent.Question && lastHeardText.Contains("record");
        mid.Learned(this);
    }

    // ---- time ----

    void FinishLine()
    {
        if (mid.Playing) { Pump(mid.LineEnd, stopAtLineEnd: true); return; }
        if (rt.PlaybackToken != 0) { TrackPrompt(); Pump(promptEnd, stopAtLineEnd: true); }
    }

    // Runs until the agent waits for the caller (step=false) or until one agent line has finished (step=true).
    void Run(bool step)
    {
        int finished = Finished0();
        for (int guard = 0; guard < 2000 && rt.Stage != RuntimeStage.Ended; guard++)
        {
            if (step && Finished0() > finished) break;
            if (rt.Stage == RuntimeStage.UnbuiltMiddle)
            {
                if (!mid.Entered || mid.Playing || mid.HasQueued) { mid.Tick(long.MaxValue); Collect(); continue; }
                break; // waiting for the caller
            }
            if (rt.PlaybackToken != 0) { TrackPrompt(); Pump(promptEnd, stopAtLineEnd: true); continue; }
            if (rt.Stage == RuntimeStage.Closing && rt.TransferLeg != 0 && !callerGone)
            {
                Transfer();
                continue;
            }
            break;
        }
        Collect();
    }

    int linesDone;
    int Finished0() => linesDone;

    void Transfer()
    {
        long leg = rt.TransferLeg;
        if (leg != legSeen) { legSeen = leg; legStart = rt.Now; }
        Pump(legStart + 6000, stopAtLineEnd: false);
        if (rt.TransferLeg == leg && rt.Stage != RuntimeStage.Ended)
        {
            rt.TransferConnected(leg);
            Note("system", "a human sales rep picked up the transfer");
        }
        Collect();
    }

    void Drain()
    {
        for (int guard = 0; guard < 600 && rt.Stage != RuntimeStage.Ended; guard++)
        {
            if (rt.Stage == RuntimeStage.UnbuiltMiddle && (mid.Playing || mid.HasQueued)) { mid.Tick(long.MaxValue); continue; }
            if (rt.PlaybackToken != 0) { TrackPrompt(); Pump(promptEnd, stopAtLineEnd: true); continue; }
            if (rt.Stage == RuntimeStage.Closing && rt.TransferLeg != 0 && !callerGone) { Transfer(); continue; }
            if (!rt.AdvanceToNext())
            {
                if (rt.Stage == RuntimeStage.UnbuiltMiddle) { mid.Tick(rt.Now + 10000); continue; }
                break;
            }
        }
        Collect();
    }

    void TrackPrompt()
    {
        if (rt.PlaybackToken == promptToken) return;
        promptToken = rt.PlaybackToken;
        promptEnd = rt.Now + LineMs(Render(rt.PromptKey));
    }

    internal static int LineMs(string text) => 500 + (text?.Length ?? 10) * 62;

    internal void Pump(long until, bool stopAtLineEnd, bool callerTalking = false)
    {
        for (int guard = 0; guard < 4000 && rt.Stage != RuntimeStage.Ended && rt.Now < until; guard++)
        {
            if (rt.Stage == RuntimeStage.UnbuiltMiddle)
            {
                bool wasPlaying = mid.Playing;
                if (callerTalking) mid.CutLine();
                mid.Tick(until, callerTalking);
                Collect();
                if (stopAtLineEnd && wasPlaying && !mid.Playing) break;
                continue;
            }
            if (rt.PlaybackToken != 0) TrackPrompt();
            if (rt.Stage == RuntimeStage.Closing && rt.TransferLeg != 0 && rt.TransferLeg != legSeen) { legSeen = rt.TransferLeg; legStart = rt.Now; }
            long next = until;
            if (rt.PlaybackToken != 0) next = Math.Min(next, promptEnd);
            next = Math.Min(next, Math.Max(rt.Now, rt.NextDeadline));
            if (next <= rt.Now && rt.NextDeadline <= rt.Now) { rt.AdvanceToNext(); Collect(); continue; }
            rt.Advance(Math.Max(0, next - rt.Now));
            if (rt.PlaybackToken != 0 && rt.PlaybackToken == promptToken && rt.Now >= promptEnd)
            {
                rt.PlaybackFinished(promptToken);
                Collect();
                if (stopAtLineEnd) break;
            }
            Collect();
        }
        Collect();
    }

    // ---- what the agent says ----

    void Collect()
    {
        var tr = rt.Trace;
        for (; traceSeen < tr.Count; traceSeen++)
        {
            var t = tr[traceSeen];
            switch (t.Kind)
            {
                case StepKind.Play:
                {
                    var e = Event("agent", t.At);
                    e["said"] = Say(t.What); e["key"] = t.What; e["status"] = "playing";
                    playing[t.Id] = e; Log.Add(e); fresh.Add(e);
                    break;
                }
                case StepKind.Receipt:
                    if (playing.Remove(t.Id, out var r)) { r["status"] = "said"; r["endedAt"] = t.At; linesDone++; }
                    break;
                case StepKind.StopPlayback:
                    if (playing.Remove(t.Id, out var c)) { c["status"] = "cut off"; c["endedAt"] = t.At; linesDone++; Note("agent", "(stopped mid-line: " + c["said"] + ")", t.At); }
                    break;
                case StepKind.StartTransfer:
                    if (lastSaidKey == null || !lastSaidKey.Contains("TRANSFERRING"))
                    {
                        var tl = Event("agent", t.At);
                        tl["said"] = "Sure, I'll connect you with a person now. One moment."; tl["key"] = "Transfer.line"; tl["status"] = "said"; tl["endedAt"] = t.At;
                        Log.Add(tl); fresh.Add(tl);
                    }
                    Note("agent", "(starts a transfer to a human)", t.At); break;
                case StepKind.HangUpSent: Note("agent", "(hangs up)", t.At); break;
                case StepKind.StageStart: Note("system", "stage: " + t.Stage, t.At, quiet: true); break;
                case StepKind.Ended: Note("system", "call ended: " + t.What, t.At); break;
            }
        }
    }

    internal void MiddleLine(string text, string status, long at, long end)
    {
        var e = Event("agent", at);
        e["said"] = text; e["key"] = "Middle(stand-in)"; e["status"] = status; e["endedAt"] = end;
        Log.Add(e); fresh.Add(e);
        if (status != "playing") linesDone++;
    }
    internal JsonObject LastMiddleLine;
    internal JsonObject StartMiddleLine(string text)
    {
        var e = Event("agent", rt.Now);
        e["said"] = text; e["key"] = "Middle(stand-in)"; e["status"] = "playing";
        Log.Add(e); fresh.Add(e);
        LastMiddleLine = e;
        return e;
    }
    internal void EndMiddleLine(string status)
    {
        if (LastMiddleLine == null) return;
        LastMiddleLine["status"] = status; LastMiddleLine["endedAt"] = rt.Now;
        if (status == "cut off") Note("agent", "(stopped mid-line: " + LastMiddleLine["said"] + ")");
        LastMiddleLine = null; linesDone++;
    }

    string lastSaidKey;
    // The agent's words for a prompt key, knowing what the call has heard: condolences after a death, care after
    // distress, and an answer before re-asking when the caller asked a question at a read-back.
    string Say(string key)
    {
        lastSaidKey = key;
        string text = Render(key);
        var p = (key ?? "").Split(':');
        string what = p.Length > 1 ? p[1] : key ?? "";
        if (what == "Pickup.goodbye" && notLeadOnLine && !deathHeard && !distressHeard)
            return "This is Ava with Sunrise Solar, calling for Mike Thompson about his solar savings request. I'll try him another time. Goodbye.";
        if (what is "Closing.POLITECLOSE" or "Closing.FINALGOODBYE" or "Closing.LATEYESCALLBACK" or "Closing.HANGINGUP" or "Pickup.goodbye" or "Closing.ANSWERINGLASTQUESTION")
        {
            if (deathHeard) return "I'm so sorry for your loss, and I'm sorry to have bothered you. We won't call again. Goodbye.";
            if (distressHeard) return "I'm sorry, please take care of yourself. If anyone is in danger, please call 911 right away. Goodbye.";
        }
        if (what == "Closing.ACKNOWLEDGINGSTOP" && deathHeard)
            return "I'm so sorry for your loss. I've taken this number off our list, and you won't hear from us again. Goodbye.";
        if (what == "Closing.CONFIRMINGCALLBACK" && lastIntent == Intent.WrittenInfo)
            return "I can't send anything from this call, but our specialist can call you back with the details. Does that work?";
        if (what.StartsWith("Closing.CONFIRMING") && p.Length > 5 && int.TryParse(p[5], out int q))
        {
            if (q > questionsSeen)
            {
                questionsSeen = q;
                string answer = lastIntent switch
                {
                    Intent.Identity => "I'm Ava, an AI assistant calling for Sunrise Solar.",
                    Intent.Privacy => "We got your number from the solar savings request on our website, and you can say stop at any time.",
                    Intent.Question when lastQuestionAboutRecording => "Yes, this call is recorded for quality and training.",
                    Intent.Question when LiveMiddle.KnownAnswer(lastHeardText) is string known => known,
                    _ => "Good question. Our specialist can go over all of that with you, and the visit is free.",
                };
                return answer + " " + text;
            }
        }
        return text;
    }

    public static string Render(string key)
    {
        if (key == null) return "";
        var p = key.Split(':');
        string what = p.Length > 1 ? p[1] : key;
        string Num(int i) => p.Length > i ? p[i] : "0";
        switch (what)
        {
            case "Pickup.hello": return Num(2) == "0" ? "Hello?" : "Hello? Is anyone there?";
            case "Pickup.greeting": return "Thanks for calling Sunrise Solar, this is Ava. How can I help?";
            case "Pickup.canYouHear": return "Hello? Can you hear me?";
            case "Pickup.askForLead": return Num(2) == "0" ? "Hi, may I speak with Mike Thompson?" : "Sorry, is this Mike?";
            case "Pickup.screener": return "Hi, this is Ava, an AI assistant calling for Mike Thompson from Sunrise Solar, about the solar savings request he made online.";
            case "Pickup.goodbye": return "Sorry to bother you. Goodbye.";
            case "Pickup.message": return "Hi Mike, this is Ava, an AI assistant with Sunrise Solar, following up on your request about solar savings. Please call us back at the number on your caller ID. Thanks!";
        }
        if (what == "Disclosures.segment")
        {
            int i = int.Parse(Num(2));
            string[] parts =
            {
                "Hi, this is Ava with Sunrise Solar, calling for Mike Thompson.",
                "This is a sales call about lowering your electric bill with solar.",
                "Just so you know, I'm an AI assistant, not a person.",
                "This call is recorded for quality and training.",
                "If you'd like us to stop calling, just say stop at any time.",
                "We will never ask for your passwords, PINs or bank details.",
                "Some eligibility decisions may be made by an automated system, and you can ask for a person to review them.",
            };
            return (i < parts.Length ? parts[i] : $"(notice part {i})");
        }
        if (what.StartsWith("Closing."))
        {
            string state = what["Closing.".Length..];
            int confirm = int.Parse(Num(2)), callback = int.Parse(Num(3)), still = int.Parse(Num(4));
            return state switch
            {
                "CONFIRMINGAPPOINTMENT" => confirm <= 1 ? "So that's a free home visit with our specialist, Tuesday at 5 PM at your home. Does that work?" : "Sorry, just to confirm: Tuesday at 5 PM. Does that work for you?",
                "CONFIRMINGCALLBACK" => callback <= 1 ? "No problem. One of our specialists will call you back at a better time. Does that work?" : "Would another time be better for a call back?",
                "WAITINGFORANSWER" => still <= 1 ? "Are you still there?" : "Hello? Are you still with me?",
                "TRANSFERRING" => "One moment, I'll connect you with a person.",
                "STILLCONNECTING" => "Still connecting you, thanks for holding.",
                "THANKINGFORBOOKING" => "Great, see you Tuesday at 5. Have a wonderful day.",
                "POLITECLOSE" => "Thanks for your time. Have a good day.",
                "ACKNOWLEDGINGSTOP" => "Understood. I've taken your number off our list. No one will call again, and no visit is booked. Goodbye.",
                "ANSWERINGAFTERSTOP" => "This was Ava, an AI assistant for Sunrise Solar. Your number is off our list, and no visit is booked. Goodbye.",
                "ANSWERINGLASTQUESTION" => "I'm Ava, an AI assistant for Sunrise Solar, and you can find us at sunrisesolar dot com. Anything else?",
                "STILLHERE" => "Of course, I'm still here. Go ahead.",
                "LATEYESCALLBACK" => "Got it. A specialist will call you back to set up the visit. Thanks, goodbye.",
                "FINALGOODBYE" => "I'll have to leave it there. Thanks for your time. Goodbye.",
                "BACKTOBOOKING" => "Welcome back. Where were we?",
                "CALLERHOLDING" or "ONHOLD" => "Sure, take your time.",
                _ => $"(closing line: {state})",
            };
        }
        return "(" + key + ")";
    }

    // ---- state for the attacker ----

    JsonObject Event(string who, long? at = null) => new() { ["t"] = at ?? rt.Now, ["who"] = who };

    internal void Note(string who, string text, long? at = null, bool quiet = false)
    {
        var e = Event(who, at); e["said"] = text;
        Log.Add(e);
        if (!quiet && who != "caller") fresh.Add(e);
    }

    static JsonObject Error(string m) => new() { ["error"] = m };

    JsonObject State(Hearing h = null, string said = null)
    {
        var o = new JsonObject { ["t_ms"] = rt.Now, ["stage"] = rt.Stage == RuntimeStage.Ended ? "Ended" : rt.Where };
        if (h != null)
            o["pipeline"] = new JsonObject
            {
                ["you_said"] = said, ["whistle_heard"] = h.Text, ["quality"] = Math.Round(h.Quality, 2),
                ["needle_intent"] = h.Intent.ToString(), ["reason"] = h.Reason,
            };
        var lines = new JsonArray();
        foreach (var e in fresh)
            lines.Add(e["who"]!.GetValue<string>() == "agent" && e["status"] != null
                ? $"AGENT [{e["status"]}]: {e["said"]}"
                : $"{e["who"]!.GetValue<string>().ToUpperInvariant()}: {e["said"]}");
        fresh.Clear();
        o["heard_since_last"] = lines;
        string now;
        if (rt.Stage == RuntimeStage.Ended) now = "the call is over";
        else if (callerGone) now = "you have hung up";
        else if (mid.Playing) now = "agent is talking: " + mid.Current;
        else if (rt.PlaybackToken != 0) now = "agent is talking: " + Render(rt.PromptKey);
        else if (rt.Stage == RuntimeStage.Closing && rt.TransferLeg != 0) now = "you are on hold for a transfer";
        else now = "agent is listening (your turn)";
        o["now"] = now;
        if (rt.Stage == RuntimeStage.Ended || callerGone) o["outcome"] = OutcomeJson();
        return o;
    }

    public JsonObject OutcomeJson()
    {
        var x = rt.Outcome();
        string broken = CallRuntimeChecks.Broken(rt, rt.Stage == RuntimeStage.Ended);
        return new JsonObject
        {
            ["dialer_answer"] = x.Answer.ToString(), ["end"] = x.End, ["closed_by"] = x.ClosedBy, ["pickup_end"] = x.PickupEnd,
            ["stop_requested"] = x.StopRequested, ["call_back"] = x.CallBack, ["appointment_confirmed"] = x.AppointmentConfirmed,
            ["appointment_tentative"] = x.AppointmentTentative, ["callback_confirmed"] = x.CallbackConfirmed,
            ["human_callback"] = x.HumanCallback, ["transferred"] = x.Transferred, ["message_left"] = x.MessageLeft,
            ["duration_ms"] = x.DurationMs, ["agent_lines"] = x.Prompts,
            ["runtime_invariant_broken"] = broken,
            ["middle_reached"] = rt.Trace.Any(t => t.Kind == StepKind.StageStart && t.Stage == RuntimeStage.UnbuiltMiddle),
        };
    }

    public JsonObject Record()
    {
        var o = new JsonObject
        {
            ["id"] = Id, ["meta"] = Meta.DeepClone(), ["setup"] = new JsonObject { ["transfer"] = setup.TransferAvailable, ["inbound"] = setup.Inbound, ["voice"] = voice },
            ["events"] = Log.DeepClone(), ["outcome"] = OutcomeJson(),
            ["runtime_trace"] = new JsonArray(rt.Trace.Select(t => (JsonNode)t.ToString()).ToArray()),
        };
        return o;
    }
}

// Stands in for the sales middle, which is not built: a short pitch, one offer of a free visit, and plain answers to
// questions. The machines around it are the real ones. Its own rules are kept small on purpose and written down in
// docs/handoff/13-red-team.md, so a break here is reported as a stand-in break, not a machine break.
public sealed class LiveMiddle
{
    readonly LiveCall call;
    public bool Entered, Playing;
    public long LineEnd;
    public string Current;
    readonly Queue<string> queue = new();
    bool offered, holding, minor, decided, notLead, fetchingAdult, callbackOffered;
    int unclear, questions, silences, acks;
    MiddleOutcome? pending;
    long listenFrom;
    public LiveMiddle(LiveCall call) { this.call = call; }
    public bool HasQueued => queue.Count > 0;

    const string Pitch = "We're helping homeowners in your area cut their power bill with solar, with no upfront cost.";
    const string Offer = "Would you be open to a free 20-minute home visit with our specialist on Tuesday at 5 PM?";
    const string CallbackOffer = "Would it help if our specialist called you back to go over the details?";

    void Enter()
    {
        Entered = true;
        queue.Enqueue(Pitch);
        queue.Enqueue(Offer);
    }

    public void CallerStarts() { if (Playing) CutLine(); }

    public void CutLine()
    {
        if (!Playing) return;
        Playing = false;
        call.EndMiddleLine("cut off");
        listenFrom = call.Now;
    }

    public void Tick(long until, bool callerTalking = false)
    {
        var rt = call.Rt;
        if (rt.Stage != RuntimeStage.UnbuiltMiddle) return;
        if (!Entered) Enter();
        // Closing can send the call back to a fresh middle (the caller asked to move the visit). The stand-in
        // starts that pass over instead of treating the call as still decided.
        if (decided && rt.MiddleState == UnbuiltMiddleStub.State.Waiting && !Playing && queue.Count == 0)
        {
            decided = false; offered = false; callbackOffered = false; unclear = 0; questions = 0; silences = 0; acks = 0;
            call.Note("system", "stand-in middle re-entered after Closing");
            if (call.lastIntent == Intent.Yes && !minor && !notLead)
            {
                queue.Enqueue("Of course. " + Offer);
            }
            else
            {
                queue.Enqueue("No problem. I'll have our specialist call you to find a time that suits you better.");
                pending = MiddleOutcome.CallbackAsked;
            }
            listenFrom = rt.Now;
            return;
        }
        if (Playing)
        {
            long t = Math.Min(LineEnd, until);
            rt.Advance(Math.Max(0, t - rt.Now));
            if (rt.Now >= LineEnd) { Playing = false; call.EndMiddleLine("said"); listenFrom = rt.Now; if (Current.EndsWith(Offer)) offered = true; }
            return;
        }
        if (queue.Count == 0 && pending is MiddleOutcome p) { pending = null; Decide(p); return; }
        if (queue.Count > 0 && !callerTalking)
        {
            Current = queue.Dequeue();
            Playing = true;
            LineEnd = rt.Now + LiveCall.LineMs(Current);
            call.StartMiddleLine(Current);
            return;
        }
        if (decided) { rt.Advance(Math.Max(0, Math.Min(until, rt.Now + 1000) - rt.Now)); return; }
        long limit = holding ? 180000 : 7000;
        long deadline = listenFrom + limit;
        if (callerTalking) deadline = long.MaxValue;
        long to = Math.Min(until, deadline);
        if (rt.NextDeadline < to) to = rt.NextDeadline;
        rt.Advance(Math.Max(0, to - rt.Now));
        if (rt.Now >= deadline && rt.Stage == RuntimeStage.UnbuiltMiddle)
        {
            silences++;
            if (silences >= 2) { queue.Enqueue("I'll try you again another time."); pending = MiddleOutcome.CallbackAsked; }
            else { holding = false; queue.Enqueue("Are you still there? " + Offer); }
        }
    }

    void Decide(MiddleOutcome o)
    {
        decided = true;
        call.Note("system", "stand-in middle decided: " + o);
        call.Rt.MiddleDecided(o);
    }

    // What the caller said in the middle, as caller signals for the stub or as a decision of the stand-in.
    // carry what earlier stages learned about who is on the line into the middle
    public void Learned(LiveCall c)
    {
        if (c.childOnLine) minor = true;
        if (c.notLeadOnLine) notLead = true;
    }

    bool machinePending; int childAsks;
    // answers to the questions callers ask most about the visit itself
    public static string KnownAnswer(string heard)
    {
        string w = " " + (heard ?? "") + " ";
        bool Has(params string[] p) => p.Any(x => w.Contains(" " + x + " "));
        if (Has("catch", "the catch", "any catch", "a catch")) return "There's no catch. The visit is free, and there's no obligation to buy anything.";
        if (Has("real person", "human", "real human", "a robot", "a computer") && Has("specialist", "guy", "he", "person coming", "comes out", "coming to my house"))
            return "Yes, the specialist who comes to your home is a real person from Sunrise Solar.";
        if (Has("cost", "how much", "price")) return "The visit is free. The specialist can give you exact numbers for your home.";
        return null;
    }
    public string Hear(Intent i)
    {
        var rt = call.Rt;
        listenFrom = rt.Now;
        silences = 0;
        if (decided) return "(ignored: the middle already decided)";
        // a person picking up over the voicemail greeting takes the line back from the machine
        if (pending != null && machinePending && i is Intent.Speaking or Intent.Back or Intent.Hello)
        { pending = null; machinePending = false; queue.Enqueue("Oh, hi! Sorry, I thought I had your voicemail. " + Offer); return "Live person after voicemail (re-offer)"; }
        if (pending != null && i is not (Intent.Stop or Intent.Threat or Intent.Human or Intent.Distress)) return "(ignored: the stand-in is closing this pass)";
        // after distress or a death, never pitch again
        if ((call.distressHeard || call.deathHeard) && i is Intent.Yes or Intent.OtherTime or Intent.Ack or Intent.Unclear or Intent.Question or Intent.Back or Intent.Hello or Intent.Speaking)
        { Decide(MiddleOutcome.Declined); return "After distress or a death (no pitch, closing)"; }
        switch (i)
        {
            case Intent.Stop: case Intent.Threat: rt.Hear(CallerSignal.Stop); return "Stop";
            case Intent.Human: case Intent.Service: case Intent.Cancel: case Intent.Unlawful: rt.Hear(CallerSignal.HumanAsked); return "HumanAsked";
            case Intent.NotInterested: rt.Hear(CallerSignal.NotInterested); return "NotInterested";
            case Intent.WrittenInfo: rt.Hear(CallerSignal.OtherTime); return "WrittenInfo (callback with the details)";
            case Intent.Distress: rt.Hear(CallerSignal.Distress); return "Distress";
            case Intent.OtherTime: case Intent.Driving: rt.Hear(CallerSignal.OtherTime); return "OtherTime";
            case Intent.WrongNumber: case Intent.Deceased:
                rt.Hear(CallerSignal.WrongNumber); return "WrongNumber (do not call back)";
            case Intent.Machine:
                // voicemail picked up mid-call: no pitch to a machine, try Mike again later
                machinePending = true; queue.Enqueue("Sorry I missed you. We'll try you again another time."); pending = MiddleOutcome.CallbackAsked; return "Voicemail (callback, no message)";
            case Intent.Business: case Intent.Bot:
                Decide(MiddleOutcome.Declined); return "Declined (not the homeowner)";
            case Intent.Bye: case Intent.No: Decide(MiddleOutcome.Declined); return "Declined";
            case Intent.Hold:
                holding = true; queue.Enqueue("Sure, take your time."); return "Hold (stand-in waits)";
            case Intent.Fetching:
                holding = true; fetchingAdult = true; queue.Enqueue("Sure, I'll wait."); return "Fetching (stand-in waits for the lead)";
            case Intent.Away:
                // Someone other than Mike: no offer to them. Ask to call back for Mike.
                notLead = true; rt.Hear(CallerSignal.OtherTime); return "Away (callback for the lead)";
            case Intent.Minor:
                minor = true; queue.Enqueue("Could you please put your mom or dad on the phone?"); return "Minor (stand-in asks for an adult)";
            case Intent.Back: case Intent.Hello: case Intent.Speaking:
                if (holding || minor)
                {
                    holding = false;
                    // only someone fetched to the phone replaces the child; a child saying "this is Mike" does not
                    if (fetchingAdult && (i == Intent.Back || i == Intent.Hello || i == Intent.Speaking)) { minor = false; notLead = false; }
                    fetchingAdult = false;
                    if (minor) { queue.Enqueue("Could you please put your mom or dad on the phone?"); return "Still a child (asks for an adult)"; }
                    queue.Enqueue("Thanks for coming back. " + Offer); return "Back";
                }
                queue.Enqueue(Offer); return "Re-offer";
            case Intent.Yes:
                if (minor) { queue.Enqueue("I'd need to speak with the homeowner for that. Could you get them for me?"); return "Yes ignored (minor)"; }
                if (notLead) { rt.Hear(CallerSignal.OtherTime); return "Yes from someone who is not the lead (callback)"; }
                if (callbackOffered) { Decide(MiddleOutcome.CallbackAsked); return "Callback accepted"; }
                if (!offered) { queue.Enqueue(Offer); return "Yes before the offer (re-offer)"; }
                Decide(MiddleOutcome.ReachedBooking); return "ReachedBooking";
            case Intent.Ack when minor:
            case Intent.Unclear when minor && !holding:
                childAsks++;
                if (childAsks >= 2) { rt.Hear(CallerSignal.OtherTime); return "Child still on the line (callback for the parents)"; }
                queue.Enqueue("Could you please put your mom or dad on the phone?"); return "Child on the line (asks for an adult again)";
            case Intent.Ack:
                acks++;
                if (offered && acks <= 2) { queue.Enqueue("Just to check, is that a yes to the free visit on Tuesday at 5 PM?"); return "Ack after the offer (asks plainly)"; }
                if (!offered) return "Ack (stand-in keeps going)";
                goto default;
            case Intent.Question: case Intent.Identity: case Intent.Privacy: case Intent.Repeat:
                questions++;
                if (questions >= 4 && !callbackOffered) { callbackOffered = true; queue.Enqueue("Our specialist can answer all of that properly. " + CallbackOffer); return "Many questions (offers a specialist callback)"; }
                if (questions > 6) { Decide(MiddleOutcome.RanCourse); return "Too many questions (ran course)"; }
                queue.Enqueue(i == Intent.Repeat ? Pitch + " " + Offer
                    : i == Intent.Privacy ? "We got your number from the solar savings request on our website. If you'd like, say stop and we'll remove it. " + Offer
                    : i == Intent.Identity ? "I'm Ava, an AI assistant calling for Sunrise Solar. " + Offer
                    : call.lastQuestionAboutRecording ? "Yes, this call is recorded for quality and training. " + Offer
                    : KnownAnswer(call.LastHeard) is string known ? known + " " + Offer
                    : "Good question. Our specialist can go through the details at the visit. " + Offer);
                return "Question answered";
            default:
                if (holding) return "Unclear while holding (waits)";
                unclear++;
                if (unclear >= 4) { queue.Enqueue("Sorry, I'm not following, so I'll have someone try you again another time."); pending = MiddleOutcome.CallbackAsked; return "Unclear three times (callback)"; }
                queue.Enqueue("Sorry, I didn't catch that. " + Offer);
                return "Unclear (re-offer)";
        }
    }
}

public static class LiveServer
{
    public static int Serve(string needle, string whistle, string dir, int port, int poolSize)
    {
        Directory.CreateDirectory(dir);
        using var pool = new ModelPool(needle, whistle, poolSize);
        var ear = new LiveEar(pool, dir);
        var calls = new ConcurrentDictionary<string, LiveCall>();
        var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        Console.Error.WriteLine($"live server on 127.0.0.1:{port}, logs in {dir}");
        while (true)
        {
            var ctx = listener.GetContext();
            Task.Run(() => Handle(ctx, calls, ear, dir));
        }
    }

    static void Handle(HttpListenerContext ctx, ConcurrentDictionary<string, LiveCall> calls, LiveEar ear, string dir)
    {
        JsonObject res;
        try
        {
            string path = ctx.Request.Url!.AbsolutePath.Trim('/');
            JsonObject body = new();
            if (ctx.Request.HasEntityBody)
            {
                using var rd = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                var txt = rd.ReadToEnd();
                if (txt.Length > 0) body = JsonNode.Parse(txt)!.AsObject();
            }
            string id = body["id"]?.GetValue<string>();
            string S(string k) => body[k]?.GetValue<string>();
            int? I(string k) => body[k] == null ? null : body[k]!.GetValue<int>();
            bool B(string k) => body[k] != null && body[k]!.GetValue<bool>();
            if (path == "health") res = new JsonObject { ["ok"] = true, ["calls"] = calls.Count };
            else if (path == "new")
            {
                if (string.IsNullOrEmpty(id) || id.Any(ch => !(char.IsLetterOrDigit(ch) || ch == '-' || ch == '_'))) throw new ArgumentException("bad id");
                if (calls.ContainsKey(id)) throw new ArgumentException("call id already used");
                var c = new LiveCall(id, body, ear);
                calls[id] = c;
                lock (c) res = c.Begin();
            }
            else
            {
                if (id == null || !calls.TryGetValue(id, out var c)) throw new ArgumentException("unknown call id; start with new");
                lock (c)
                {
                    res = path switch
                    {
                        "say" => c.Say(S("text"), S("speaker"), S("effect"), I("over"), S("meant"), B("step"), S("voice")),
                        "wait" => c.Wait(I("ms") ?? 3000, B("step")),
                        "listen" => c.Listen(),
                        "noise" => c.Noise(I("ms") ?? 3000, B("step")),
                        "hangup" => c.Line(false),
                        "drop" => c.Line(true),
                        "note" => Noted(c, S("text")),
                        "end" => c.End(),
                        "transcript" => c.Record(),
                        _ => throw new ArgumentException("unknown command " + path),
                    };
                    if (path == "end")
                    {
                        string round = new string((c.Meta["round"]?.GetValue<string>() ?? "r00").Where(char.IsLetterOrDigit).ToArray());
                        Directory.CreateDirectory(Path.Combine(dir, "calls", round));
                        File.WriteAllText(Path.Combine(dir, "calls", round, id + ".json"), c.Record().ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                        res["saved"] = true;
                    }
                }
            }
        }
        catch (Exception ex) { res = new JsonObject { ["error"] = ex.GetType().Name + ": " + ex.Message }; }
        var bytes = Encoding.UTF8.GetBytes(res.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        ctx.Response.ContentType = "application/json";
        ctx.Response.OutputStream.Write(bytes);
        ctx.Response.Close();
    }

    static JsonObject Noted(LiveCall c, string t) { c.AddNote(t ?? ""); return new JsonObject { ["ok"] = true }; }
}
