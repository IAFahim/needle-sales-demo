#nullable enable
using Machines;

namespace SalesLive;

public interface IPromptBook
{
    string Text(string prompt);
    int LengthMs(string prompt);
    bool BargeIn(string prompt);
}

public enum InputKind { StartsTalking, Commit, Receipt, Line, Outage, Tick }

public sealed record LiveInput(InputKind Kind, MindReading? Reading = null, long Token = 0, LineSignal Line = default)
{
    public static readonly LiveInput Talking = new(InputKind.StartsTalking);
    public static readonly LiveInput Tick = new(InputKind.Tick);
    public static readonly LiveInput Lost = new(InputKind.Outage);
    public static LiveInput Turn(MindReading reading) => new(InputKind.Commit, reading);
    public static LiveInput Played(long token) => new(InputKind.Receipt, Token: token);
    public static LiveInput Closed(LineSignal signal) => new(InputKind.Line, Line: signal);
}

public enum OutputKind { Play, Stop, Where, Heard, HangUp, Ended }

public sealed record LiveOutput(OutputKind Kind, long AtMs, long Token = 0, string? Prompt = null, bool BargeIn = true,
    string? Text = null, LiveOutcome? Outcome = null);

public sealed record LiveOutcome(CallOutcome Call, bool ReviewHold, IReadOnlyList<string> HoldReasons, bool Outage, bool Watchdog);

public sealed class LiveCall
{
    public const int WatchdogSlackMs = 2000;
    public const int MiddleGapMs = 1000;
    public const long LineTokenBase = 1L << 40;
    public const string MiddleLine = "Live.middle";
    public const string OutageLine = "Live.outage";
    const long Never = long.MaxValue;

    readonly CallRuntime runtime;
    readonly IPromptBook prompts;
    readonly List<LiveOutput> outbox = new();
    readonly List<string> holdReasons = new();
    readonly HashSet<long> stopped = new();
    int seen, middleSeen, middlePlayed;
    string where = "";
    long now, lineToken, nextLine = LineTokenBase, watchToken, watchDeadline = Never;
    string? linePrompt;
    bool outage, watchdogFired, endedSent;

    public LiveCall(CallSetup setup, IPromptBook prompts)
    {
        this.prompts = prompts;
        var own = new CallSetup
        {
            Inbound = setup.Inbound,
            VoicemailAllowed = setup.VoicemailAllowed,
            AdmtRequired = setup.AdmtRequired,
            TransferAvailable = false,
            Middle = setup.Middle.Length == 0 ? new[] { MiddleOutcome.RanCourse } : (MiddleOutcome[])setup.Middle.Clone(),
            MiddleMs = prompts.LengthMs(MiddleLine) + MiddleGapMs,
        };
        Setup = own;
        runtime = new CallRuntime(own);
    }

    public CallSetup Setup { get; }
    public CallRuntime Runtime => runtime;
    public bool Ended => runtime.Stage == RuntimeStage.Ended && lineToken == 0;
    public bool ReviewHold => holdReasons.Count > 0;
    public long NowMs => now;

    public long? NextWakeMs
    {
        get
        {
            long next = Math.Min(runtime.NextDeadline, watchDeadline);
            return next == Never ? null : next;
        }
    }

    public LiveOutcome Outcome => new(runtime.Outcome(), ReviewHold, holdReasons.ToArray(), outage, watchdogFired);

    internal void HoldFollowUp(string reason)
    {
        runtime.HoldFollowUp();
        if (!holdReasons.Contains(reason)) holdReasons.Add(reason);
    }

    internal IReadOnlyList<LiveOutput> AbortForReview(string reason, long atMs)
    {
        HoldFollowUp(reason);
        Sync(atMs);
        if (lineToken != 0) StopLine();
        runtime.Line(LineSignal.LineDropped);
        return Drain();
    }

    public IReadOnlyList<LiveOutput> Start() => Drain();

    public IReadOnlyList<LiveOutput> Apply(LiveInput input, long atMs)
    {
        Sync(atMs);
        switch (input.Kind)
        {
            case InputKind.StartsTalking:
                if (!outage && !runtime.CallerTalking && runtime.Stage != RuntimeStage.Ended) runtime.Hear(CallerSignal.StartsTalking);
                break;
            case InputKind.Commit:
                Commit(input.Reading ?? MindReading.Silent);
                break;
            case InputKind.Receipt:
                Receipt(input.Token);
                break;
            case InputKind.Line:
                runtime.Line(input.Line);
                break;
            case InputKind.Outage:
                StartOutage();
                break;
        }
        return Drain();
    }

    void Sync(long atMs)
    {
        if (atMs < now) atMs = now;
        while (watchDeadline <= atMs)
        {
            long at = watchDeadline;
            if (at > runtime.Now) runtime.Advance(at - runtime.Now);
            now = at;
            Collect();
            if (watchDeadline != at) continue;
            watchDeadline = Never;
            watchToken = 0;
            watchdogFired = true;
            if (lineToken != 0) StopLine();
            runtime.Line(LineSignal.LineDropped);
            Collect();
        }
        if (atMs > runtime.Now) runtime.Advance(atMs - runtime.Now);
        now = atMs;
    }

    void Commit(MindReading reading)
    {
        if (outage && reading.Decision.Event != SalesVoice.VoiceEvent.Stop) return;
        bool open = runtime.Stage != RuntimeStage.Ended && !runtime.LineClosed;
        if (open && reading.HasWords && !runtime.CallerTalking) runtime.Hear(CallerSignal.StartsTalking);
        if (runtime.CallerTalking) runtime.Hear(CallerSignal.StopsTalking);
        var map = CallMind.Map(runtime.Stage, runtime.ClosingState, reading);
        if (map.Hold && !holdReasons.Contains(map.Rule)) holdReasons.Add(map.Rule);
        if (map.Signal is { } signal)
        {
            runtime.Hear(signal);
            outbox.Add(new(OutputKind.Heard, now, Text: signal + " " + map.Rule));
        }
        else if (reading.HasWords) outbox.Add(new(OutputKind.Heard, now, Text: "none " + map.Rule));
    }

    void Receipt(long token)
    {
        if (token == 0) return;
        if (token == watchToken)
        {
            watchToken = 0;
            watchDeadline = Never;
        }
        if (token >= LineTokenBase)
        {
            if (token != lineToken) return;
            string? done = linePrompt;
            lineToken = 0;
            linePrompt = null;
            if (done == OutageLine) runtime.Line(LineSignal.LineDropped);
            return;
        }
        runtime.PlaybackFinished(token);
    }

    void StartOutage()
    {
        if (outage || runtime.Stage == RuntimeStage.Ended) return;
        outage = true;
        if (runtime.PlaybackToken != 0 && stopped.Add(runtime.PlaybackToken))
        {
            outbox.Add(new(OutputKind.Stop, now, runtime.PlaybackToken));
            if (watchToken == runtime.PlaybackToken) { watchToken = 0; watchDeadline = Never; }
        }
        if (lineToken != 0) StopLine();
        PlayLine(OutageLine);
    }

    void PlayLine(string prompt)
    {
        lineToken = ++nextLine;
        linePrompt = prompt;
        bool bargeIn = prompts.BargeIn(prompt);
        outbox.Add(new(OutputKind.Play, now, lineToken, prompt, bargeIn, prompts.Text(prompt)));
        Watch(lineToken, prompt);
    }

    void StopLine()
    {
        if (lineToken == 0) return;
        outbox.Add(new(OutputKind.Stop, now, lineToken));
        if (watchToken == lineToken) { watchToken = 0; watchDeadline = Never; }
        lineToken = 0;
        linePrompt = null;
    }

    void Watch(long token, string prompt)
    {
        watchToken = token;
        watchDeadline = now + prompts.LengthMs(prompt) + WatchdogSlackMs;
    }

    IReadOnlyList<LiveOutput> Drain()
    {
        Collect();
        var cut = new HashSet<long>();
        foreach (var o in outbox)
            if (o.Kind == OutputKind.Stop && outbox.Exists(p => p.Kind == OutputKind.Play && p.Token == o.Token)) cut.Add(o.Token);
        var result = outbox.Where(o => !(o.Kind is OutputKind.Play or OutputKind.Stop && cut.Contains(o.Token))).ToArray();
        outbox.Clear();
        return result;
    }

    void Collect()
    {
        var trace = runtime.Trace;
        for (; seen < trace.Count; seen++)
        {
            var s = trace[seen];
            switch (s.Kind)
            {
                case StepKind.Play:
                    string prompt = PromptOf(s.What);
                    if (outage) break;
                    outbox.Add(new(OutputKind.Play, now, s.Id, prompt, prompts.BargeIn(prompt), prompts.Text(prompt)));
                    Watch(s.Id, prompt);
                    break;
                case StepKind.StopPlayback:
                    if (s.Id == watchToken) { watchToken = 0; watchDeadline = Never; }
                    if (stopped.Add(s.Id)) outbox.Add(new(OutputKind.Stop, now, s.Id));
                    break;
                case StepKind.HangUpSent:
                    outbox.Add(new(OutputKind.HangUp, now));
                    break;
                case StepKind.StageStart when s.Stage == RuntimeStage.UnbuiltMiddle:
                    middleSeen = s.Instance;
                    break;
            }
        }
        if (linePrompt == MiddleLine && runtime.Stage != RuntimeStage.UnbuiltMiddle) StopLine();
        if (!outage && runtime.Stage == RuntimeStage.UnbuiltMiddle && middleSeen != middlePlayed && !runtime.LineClosed)
        {
            middlePlayed = middleSeen;
            if (lineToken != 0) StopLine();
            PlayLine(MiddleLine);
        }
        if (runtime.Stage == RuntimeStage.Ended && linePrompt != OutageLine && lineToken != 0) StopLine();
        string w = runtime.Where;
        if (w != where)
        {
            where = w;
            outbox.Add(new(OutputKind.Where, now, Text: w));
        }
        if (runtime.Stage == RuntimeStage.Ended && lineToken == 0 && !endedSent)
        {
            endedSent = true;
            outbox.Add(new(OutputKind.Ended, now, Outcome: Outcome));
        }
    }

    public static string PromptOf(string key)
    {
        int colon = key.IndexOf(':');
        return colon < 0 ? key : key[(colon + 1)..];
    }
}
