#nullable enable
using SalesScenario;
using SalesVoice;

namespace SalesLive;

public readonly record struct AudioFrame(uint Seq, uint Sample, bool Voiced, byte[] Pcm);

public enum EarEventKind { Ready, Interim, Final, GoAway, Closed, QueueAge, StreamEndSent }

public sealed record EarEvent(int Session, EarEventKind Kind, string? Text = null, int Code = 0, long Ms = 0, bool Fatal = false, long Token = 0);

public enum EarCommandKind { Open, Audio, StreamEnd, Close, Call, Caption, Slow, Resume, Turn, AbortForReview }

public sealed record EarCommand(EarCommandKind Kind, int Session = 0, byte[]? Pcm = null, LiveInput? Input = null, string? Text = null,
    long Token = 0, bool Flag = false, EarTurn? Turn = null);

public sealed record EarTurn(int Number, int Session, string? Text, double Quality, IReadOnlyList<string> Reasons, int Words, int VoicedMs,
    long? FinalAfterEndMs, string Outcome);

public sealed record PlayingPrompt(long Token, string Prompt, bool BargeIn, string Text);

public sealed class EarOptions
{
    public int Rate { get; init; } = 16000;
    public int FrameMs { get; init; } = 20;
    public int StreamEndMs { get; init; } = 300;
    public int CommitMs { get; init; } = 700;
    public int LateFinalMs { get; init; } = 1500;
    public int BargeConfirmMs { get; init; } = 1300;
    public int PrerollMs { get; init; } = 200;
    public int MaxTurnMs { get; init; } = 30000;
    public long RotateFromMs { get; init; } = 510_000;
    public long RotateByMs { get; init; } = 570_000;
    public int RotateRetryMs { get; init; } = 5000;
    public int ReplayLimitMs { get; init; } = 2000;
    public int[] RetryMs { get; init; } = { 250, 500, 1000 };
    public int SlowMs { get; init; } = 250;
    public int InvalidMs { get; init; } = 500;
    public double EchoOverlap { get; init; } = 0.75;
    public int GroupFrames { get; init; } = 5;
    public double MaxWordsPerSecond { get; init; } = 6.5;
    public double QuietRms { get; init; } = 0.003;
    public double ClippedShare { get; init; } = 0.01;
    public int FrameBytes => Rate / 1000 * FrameMs * 2;
}

public sealed class TurnManager
{
    const long Never = long.MaxValue;

    sealed class Turn
    {
        public int Number;
        public readonly List<AudioFrame> Frames = new();
        public int Voiced, Silence;
        public long WriteBy = Never, EndToken, EndQueuedAt;
        public bool StreamEndSent, StreamEndPending, AwaitingFinal, InterimWords, Talking, AwaitingWrite, LateEndpoint, ReplayingHeld, HeldVoice, UnbufferedVoice, FinalAfterWrite;
        public long StreamEndAt = Never, FinalAt = Never, EmptyCommitAt = Never, BargeDeadline = Never, BargeToken, ReplayDeadline = Never;
        public readonly List<string> Finals = new();
        public readonly HashSet<string> Echo = new(StringComparer.Ordinal);
        public readonly SortedSet<string> Reasons = new(StringComparer.Ordinal);
        public string? Invalid;
        public long SquareSum, Samples, Clipped;
        public bool AudioInvalid;

        public void InvalidateAudio(string reason)
        {
            Invalid ??= reason;
            AudioInvalid = true;
        }
    }

    readonly EarOptions o;
    readonly IMind mind;
    readonly List<EarCommand> commands = new();
    readonly Dictionary<int, long> stopOnly = new();
    readonly Queue<AudioFrame> preroll = new();
    readonly List<AudioFrame> outq = new();
    readonly int streamEndFrames, commitFrames, prerollFrames, maxTurnFrames;
    Turn? turn;
    PlayingPrompt? playing;
    int current, opening, rotating, nextSession, turns, attempt;
    bool ready, dead, slow, observeEndpointWrites;
    long openedAt, forcedAt = Never, retryAt = Never, rotateAfter, lossAt = Never, uplinkBase = Never, uplinkLate, sendLate;
    long endToken, interruptedStopBy;
    int isolatedSession;
    uint lastSeq;
    bool anyFrame;

    public TurnManager(EarOptions options, IMind mind)
    {
        o = options;
        this.mind = mind;
        streamEndFrames = Math.Max(1, o.StreamEndMs / o.FrameMs);
        commitFrames = Math.Max(streamEndFrames + 1, o.CommitMs / o.FrameMs);
        prerollFrames = Math.Max(0, o.PrerollMs / o.FrameMs);
        maxTurnFrames = o.MaxTurnMs / o.FrameMs;
    }

    public int Session => current;
    public int FrameBytes => o.FrameBytes;
    internal int MaxPendingSends => Math.Max(256, maxTurnFrames / o.GroupFrames + 2);
    public bool Dead => dead;
    public bool InTurn => turn != null;
    internal bool LostSpeech { get; private set; }

    internal bool StopWindowOpen(long now)
    {
        if (now < interruptedStopBy) return true;
        foreach (long deadline in stopOnly.Values)
            if (now < deadline) return true;
        return false;
    }

    internal void ObserveEndpointWrites() => observeEndpointWrites = true;

    public long? NextWakeMs
    {
        get
        {
            long next = retryAt;
            foreach (long deadline in stopOnly.Values) next = Math.Min(next, deadline);
            if (turn != null)
            {
                if (turn.AwaitingFinal && turn.StreamEndAt != Never && turn.ReplayDeadline == Never) next = Math.Min(next, turn.StreamEndAt + o.LateFinalMs);
                if (turn.AwaitingFinal && !turn.ReplayingHeld && !turn.StreamEndPending && turn.Silence >= commitFrames && !turn.InterimWords && turn.Finals.Count == 0)
                    next = Math.Min(next, turn.EmptyCommitAt);
                next = Math.Min(Math.Min(next, turn.WriteBy), Math.Min(turn.BargeDeadline, turn.ReplayDeadline));
            }
            if (ready && rotating == 0 && turn == null) next = Math.Min(next, Math.Max(openedAt + o.RotateFromMs, rotateAfter));
            if (ready && rotating == 0 && forcedAt != Never) next = Math.Min(next, Math.Max(forcedAt, rotateAfter));
            return next == Never || dead ? null : next;
        }
    }

    public IReadOnlyList<EarCommand> Start(long now)
    {
        OpenNext(now);
        return Drain();
    }

    public IReadOnlyList<EarCommand> Playback(PlayingPrompt? prompt, long now)
    {
        playing = prompt;
        if (prompt != null && turn != null) foreach (var w in EarText.Words(prompt.Text)) turn.Echo.Add(w);
        return Drain();
    }

    public IReadOnlyList<EarCommand> Frame(AudioFrame f, long now)
    {
        if (dead) return Drain();
        Uplink(f, now);
        if (anyFrame && f.Seq != lastSeq + 1 && turn != null) turn.Reasons.Add("audio_gap");
        anyFrame = true;
        lastSeq = f.Seq;
        outq.Add(f);
        if (turn == null)
        {
            if (f.Voiced) StartTurn(f, now);
            else
            {
                preroll.Enqueue(f);
                while (preroll.Count > prerollFrames) preroll.Dequeue();
            }
        }
        else
        {
            if (turn.Frames.Count < maxTurnFrames) turn.Frames.Add(f);
            else if (f.Voiced) turn.UnbufferedVoice = true;
            if (f.Voiced)
            {
                if (turn.AwaitingFinal) turn.HeldVoice = true;
                turn.Voiced++;
                turn.Silence = 0;
                turn.StreamEndSent = false;
                Measure(turn, f.Pcm);
            }
            else
            {
                turn.Silence++;
                if (turn.Silence == streamEndFrames && !turn.StreamEndSent && !turn.StreamEndPending) EndStream(now);
                if (turn.Silence >= commitFrames) TryCommit(now);
            }
        }
        Pump(now);
        return Drain();
    }

    public IReadOnlyList<EarCommand> Heard(EarEvent e, long now)
    {
        if (dead) return Drain();
        switch (e.Kind)
        {
            case EarEventKind.Ready:
                OnReady(e.Session, now);
                break;
            case EarEventKind.Closed:
                OnClosed(e, now);
                break;
            case EarEventKind.GoAway:
                if (e.Session == current) forcedAt = Math.Min(forcedAt, now + Math.Max(0, e.Ms - 1000));
                break;
            case EarEventKind.QueueAge:
                if (e.Session == current) sendLate = e.Ms;
                Lateness();
                break;
            case EarEventKind.StreamEndSent:
                if (e.Session == current && turn is { AwaitingFinal: true, AwaitingWrite: true } t && t.StreamEndAt == Never && e.Token == t.EndToken)
                {
                    t.WriteBy = Never;
                    t.StreamEndAt = now;
                    t.EmptyCommitAt = now == t.EndQueuedAt && !t.LateEndpoint
                        ? now
                        : now + Math.Min(o.LateFinalMs, (commitFrames - streamEndFrames) * (long)o.FrameMs);
                }
                break;
            case EarEventKind.Interim:
                if (e.Session == current) OnInterim(e.Text, now);
                break;
            case EarEventKind.Final:
                if (e.Session == current) OnFinal(e.Text, now);
                else if (stopOnly.TryGetValue(e.Session, out long deadline) && now < deadline &&
                    OnUnsolicited(e.Text?.Trim(), e.Session, false))
                {
                    stopOnly.Remove(e.Session);
                    commands.Add(new(EarCommandKind.Close, e.Session));
                }
                break;
        }
        Pump(now);
        return Drain();
    }

    public IReadOnlyList<EarCommand> Tick(long now)
    {
        if (dead) return Drain();
        foreach (var (session, deadline) in stopOnly)
            if (deadline <= now)
            {
                stopOnly.Remove(session);
                commands.Add(new(EarCommandKind.Close, session));
            }
        if (retryAt <= now)
        {
            retryAt = Never;
            OpenNext(now);
        }
        if (turn != null)
        {
            if (turn.BargeDeadline <= now)
            {
                turn.BargeDeadline = Never;
                if (!turn.Talking) commands.Add(new(EarCommandKind.Resume, Token: turn.BargeToken));
            }
            if (turn.WriteBy <= now) RejectFinal(now, "ear_lost");
            if (turn != null && turn.AwaitingFinal && turn.StreamEndAt != Never && turn.ReplayDeadline == Never && turn.StreamEndAt + o.LateFinalMs <= now) LateFinal(now);
            if (turn != null && turn.AwaitingFinal && turn.EmptyCommitAt <= now) TryCommit(now);
            if (turn != null && turn.ReplayDeadline <= now) RejectFinal(now, "ear_lost");
        }
        if (ready && rotating == 0 && now >= rotateAfter && (turn == null && now >= openedAt + o.RotateFromMs || now >= forcedAt)) Rotate(now);
        Pump(now);
        return Drain();
    }

    void Uplink(AudioFrame f, long now)
    {
        long audioMs = (long)f.Sample * 1000 / o.Rate;
        long offset = now - audioMs;
        if (offset < uplinkBase) uplinkBase = offset;
        uplinkLate = offset - uplinkBase;
        Lateness();
    }

    void Lateness()
    {
        long ms = Math.Max(uplinkLate, sendLate);
        bool isSlow = ms > o.SlowMs;
        if (isSlow != slow)
        {
            slow = isSlow;
            commands.Add(new(EarCommandKind.Slow, Flag: isSlow));
        }
        if (ms > o.InvalidMs && turn != null) turn.InvalidateAudio("slow_uplink");
    }

    static void Measure(Turn t, byte[] pcm)
    {
        for (int i = 0; i + 1 < pcm.Length; i += 2)
        {
            int s = (short)(pcm[i] | pcm[i + 1] << 8);
            t.SquareSum += (long)s * s;
            t.Samples++;
            if (s >= 32700 || s <= -32700) t.Clipped++;
        }
    }

    void StartTurn(AudioFrame f, long now)
    {
        turn = new Turn { Number = ++turns, Voiced = 1 };
        turn.Frames.AddRange(preroll);
        preroll.Clear();
        turn.Frames.Add(f);
        Measure(turn, f.Pcm);
        if (playing != null)
        {
            foreach (var w in EarText.Words(playing.Text)) turn.Echo.Add(w);
            if (playing.BargeIn)
            {
                turn.BargeDeadline = now + o.BargeConfirmMs;
                turn.BargeToken = playing.Token;
            }
        }
        else Talk();
    }

    void Talk()
    {
        if (turn == null || turn.Talking) return;
        turn.Talking = true;
        turn.BargeDeadline = Never;
        commands.Add(new(EarCommandKind.Call, Input: LiveInput.Talking));
    }

    void EndStream(long now)
    {
        if (turn == null) return;
        if (!ready || current == 0 || turn.AwaitingFinal)
        {
            turn.StreamEndPending = true;
            return;
        }
        Pump(now, flush: true);
        if (!turn.AwaitingFinal) QueueEndpoint(now, current == isolatedSession);
    }

    void QueueEndpoint(long now, bool acknowledge)
    {
        if (turn == null) return;
        acknowledge |= observeEndpointWrites;
        turn.HeldVoice = false;
        turn.EndQueuedAt = now;
        turn.EndToken = acknowledge ? ++endToken : 0;
        commands.Add(new(EarCommandKind.StreamEnd, current, Token: turn.EndToken));
        turn.StreamEndSent = true;
        turn.StreamEndPending = false;
        turn.AwaitingFinal = true;
        turn.FinalAfterWrite = false;
        turn.AwaitingWrite = acknowledge;
        turn.LateEndpoint = turn.Silence > streamEndFrames;
        turn.StreamEndAt = acknowledge ? Never : now;
        turn.WriteBy = acknowledge ? (turn.ReplayDeadline == Never ? now + o.LateFinalMs : turn.ReplayDeadline) : Never;
        turn.EmptyCommitAt = Never;
    }

    void OnInterim(string? text, long now)
    {
        if (turn == null || string.IsNullOrWhiteSpace(text)) return;
        commands.Add(new(EarCommandKind.Caption, Text: text, Flag: false));
        if (EarText.Words(text).Any(w => !turn.Echo.Contains(w)))
        {
            turn.InterimWords = true;
            Talk();
        }
    }

    void OnFinal(string? text, long now)
    {
        text = text?.Trim();
        if (turn == null)
        {
            OnUnsolicited(text, current, true);
            return;
        }
        if (turn.ReplayingHeld && (turn.StreamEndAt == Never || !turn.StreamEndSent))
        {
            if (!string.IsNullOrEmpty(text))
            {
                OnUnsolicited(text, current, false);
                FailHeld();
            }
            return;
        }
        if (!string.IsNullOrEmpty(text))
        {
            turn.Finals.Add(text);
            commands.Add(new(EarCommandKind.Caption, Text: string.Join(" ", turn.Finals), Flag: true));
            if (EarText.Words(text).Any(w => !turn.Echo.Contains(w))) Talk();
        }
        if (turn.AwaitingFinal)
        {
            turn.FinalAfterWrite = turn.AwaitingWrite && turn.StreamEndAt != Never && !string.IsNullOrEmpty(text);
            turn.AwaitingFinal = false;
            turn.WriteBy = Never;
            turn.HeldVoice = false;
            turn.FinalAt = now;
            turn.ReplayDeadline = Never;
        }
        TryCommit(now);
    }

    bool OnUnsolicited(string? text, int session, bool reportDropped)
    {
        if (string.IsNullOrEmpty(text)) return false;
        var reading = CallMind.Read(mind, 0, text, 1);
        if (reading.Decision.Event == VoiceEvent.Stop)
        {
            commands.Add(new(EarCommandKind.Call, Input: LiveInput.Turn(reading)));
            commands.Add(new(EarCommandKind.Turn, Turn: new EarTurn(0, session, text, 1, new[] { "unsolicited" }, EarText.Words(text).Count, 0, null, "stop")));
            return true;
        }
        if (reportDropped) commands.Add(new(EarCommandKind.Turn, Turn: new EarTurn(0, session, text, 1, new[] { "unsolicited" }, EarText.Words(text).Count, 0, null, "dropped")));
        return false;
    }

    void CommitPendingSilence(long now)
    {
        int old = current;
        if (turn is { HeldVoice: true })
        {
            if (turn.ReplayingHeld || turn.ReplayDeadline != Never || turn.Invalid != null || turn.Frames.Count >= maxTurnFrames)
            {
                FailHeld();
                return;
            }
            turn.ReplayingHeld = true;
            Lose(now);
        }
        else
        {
            Commit(now, MindReading.Silent, "no_words");
            outq.Clear();
        }
        if (old == 0) return;
        stopOnly.Add(old, now + o.LateFinalMs);
        ready = false;
        sendLate = 0;
        current = 0;
        attempt = 0;
        if (!AdoptRotation()) OpenNext(now);
        isolatedSession = opening;
    }

    void LateFinal(long now)
    {
        if (turn == null) return;
        if (turn.InterimWords || turn.Finals.Count > 0) RejectFinal(now, "late_final");
        else CommitPendingSilence(now);
    }

    void RejectFinal(long now, string reason)
    {
        if (turn == null) return;
        if (turn.ReplayingHeld || turn.HeldVoice)
        {
            FailHeld();
            return;
        }
        turn.Reasons.Add(reason);
        outq.Clear();
        Commit(now, MindReading.Unusable(reason), reason, quality: 0);
        Retire(current, now);
    }

    double Quality(Turn turn, int words)
    {
        double voicedSeconds = Math.Max(0.2, turn.Voiced * o.FrameMs / 1000.0);
        if (words / voicedSeconds > o.MaxWordsPerSecond) turn.Reasons.Add("too_fast");
        if (turn.Samples > 0)
        {
            double rms = Math.Sqrt((double)turn.SquareSum / turn.Samples) / 32768.0;
            if (rms < o.QuietRms) turn.Reasons.Add("too_quiet");
            if ((double)turn.Clipped / turn.Samples > o.ClippedShare) turn.Reasons.Add("clipping");
        }
        return turn.Reasons.Count == 0 ? 1 : 0.3;
    }

    void TryCommit(long now)
    {
        if (turn == null || turn.Silence < commitFrames || turn.StreamEndPending) return;
        if (turn.AwaitingFinal)
        {
            if (turn.ReplayingHeld || turn.InterimWords || turn.Finals.Count > 0 || turn.AwaitingWrite && now < turn.EmptyCommitAt) return;
            CommitPendingSilence(now);
            return;
        }
        if (!turn.StreamEndSent && turn.Finals.Count == 0 && !turn.InterimWords)
        {
            Commit(now, MindReading.Silent, "no_words");
            return;
        }
        if (!turn.StreamEndSent) return;
        string text = string.Join(" ", turn.Finals);
        if (turn.ReplayingHeld && (turn.Invalid != null || !turn.Finals.Any(text => EarText.Words(text).Count > 0)))
        {
            FailHeld();
            return;
        }
        if (turn.Invalid != null)
        {
            if (turn.Invalid == "turn_too_long_to_replay" && !turn.AudioInvalid && turn.FinalAfterWrite && turn.Finals.Count == 1 &&
                text.Length is > 0 and <= Boundary.MaxChars &&
                Boundary.Classify(text, true, Quality(turn, EarText.Words(text).Count), static (_, _) => default) is { Event: VoiceEvent.Stop } stop)
            {
                turn.Reasons.Add(turn.Invalid);
                Commit(now, new(stop, true, false, ClosingAnswer.None, null, null), "stop", text);
                return;
            }
            turn.Reasons.Add(turn.Invalid);
            Commit(now, MindReading.Unusable(turn.Invalid), turn.Invalid);
            return;
        }
        var words = EarText.Words(text);
        if (words.Count == 0)
        {
            Commit(now, MindReading.Silent, "no_words");
            return;
        }
        bool echo = turn.Echo.Count > 0 && words.Count(w => turn.Echo.Contains(w)) >= o.EchoOverlap * words.Count;
        double quality = Quality(turn, words.Count);
        var reading = CallMind.Read(mind, turn.Number, text, quality);
        if (echo && reading.Decision.Event != VoiceEvent.Stop)
        {
            turn.Reasons.Add("echo");
            Commit(now, MindReading.Silent with { Decision = new VoiceDecision(VoiceEvent.Unclear, "echo") }, "echo", text);
            return;
        }
        Commit(now, reading, "heard", text, quality);
    }

    void Commit(long now, MindReading reading, string outcome, string? text = null, double quality = 1)
    {
        if (turn == null) return;
        var t = turn;
        turn = null;
        if (!t.Talking && !reading.HasWords && t.BargeToken != 0 && t.BargeDeadline != Never)
            commands.Add(new(EarCommandKind.Resume, Token: t.BargeToken));
        commands.Add(new(EarCommandKind.Call, Input: LiveInput.Turn(reading)));
        long? finalAfter = t.FinalAt != Never && t.StreamEndAt != Never ? t.FinalAt - t.StreamEndAt : null;
        commands.Add(new(EarCommandKind.Turn, Turn: new EarTurn(t.Number, current, text ?? (t.Finals.Count > 0 ? string.Join(" ", t.Finals) : null),
            reading.HasWords ? quality : 0, t.Reasons.ToArray(), text == null ? 0 : EarText.Words(text).Count, t.Voiced * o.FrameMs, finalAfter, outcome)));
    }

    void Pump(long now, bool flush = false)
    {
        if (!ready || current == 0 || dead || turn is { AwaitingFinal: true })
        {
            int limit = turn == null ? prerollFrames : maxTurnFrames;
            if (outq.Count > limit)
            {
                int drop = outq.Count - limit;
                if (turn != null)
                {
                    bool droppedVoice = false;
                    for (int i = 0; i < drop && !droppedVoice; i++) droppedVoice = outq[i].Voiced;
                    LostSpeech |= droppedVoice;
                    if (turn.AwaitingFinal || droppedVoice) turn.InvalidateAudio("held_audio_limit");
                }
                outq.RemoveRange(0, drop);
            }
            return;
        }
        bool all = flush || turn != null && turn.StreamEndPending;
        int frames = all ? outq.Count : outq.Count / o.GroupFrames * o.GroupFrames;
        int sent = 0;
        while (sent < frames)
        {
            int take = Math.Min(o.GroupFrames, frames - sent);
            var pcm = new byte[outq.Skip(sent).Take(take).Sum(x => x.Pcm.Length)];
            int at = 0;
            foreach (var f in outq.Skip(sent).Take(take))
            {
                Buffer.BlockCopy(f.Pcm, 0, pcm, at, f.Pcm.Length);
                at += f.Pcm.Length;
            }
            commands.Add(new(EarCommandKind.Audio, current, pcm));
            sent += take;
        }
        outq.RemoveRange(0, sent);
        if (turn != null && turn.StreamEndPending && outq.Count == 0)
        {
            QueueEndpoint(now, current == isolatedSession || turn.Silence > streamEndFrames);
        }
        if (outq.Count > maxTurnFrames) outq.RemoveRange(0, outq.Count - maxTurnFrames);
    }

    IReadOnlyList<EarCommand> Drain()
    {
        var result = commands.ToArray();
        commands.Clear();
        return result;
    }

    void OpenNext(long now)
    {
        opening = ++nextSession;
        commands.Add(new(EarCommandKind.Open, opening));
    }

    void OnReady(int session, long now)
    {
        if (session == rotating)
        {
            int old = current;
            current = rotating;
            rotating = 0;
            openedAt = now;
            forcedAt = now + o.RotateByMs;
            rotateAfter = 0;
            if (old != 0)
            {
                if (turn != null) Replay(now);
                commands.Add(new(EarCommandKind.Close, old));
            }
            return;
        }
        if (session != opening) return;
        opening = 0;
        current = session;
        ready = true;
        attempt = 0;
        openedAt = now;
        forcedAt = now + o.RotateByMs;
        rotateAfter = 0;
        lossAt = Never;
    }

    void OnClosed(EarEvent e, long now)
    {
        if (stopOnly.Remove(e.Session, out long stopBy))
        {
            interruptedStopBy = Math.Max(interruptedStopBy, stopBy);
            return;
        }
        if (e.Session == rotating)
        {
            rotating = 0;
            rotateAfter = now + o.RotateRetryMs;
            if (e.Fatal) Outage(now);
            return;
        }
        if (e.Session != current && e.Session != opening) return;
        if (turn is { ReplayingHeld: true })
        {
            FailHeld();
            return;
        }
        if (e.Fatal)
        {
            Outage(now);
            return;
        }
        bool wasOpening = e.Session == opening;
        if (e.Session == current)
        {
            ready = false;
            current = 0;
            if (lossAt == Never) lossAt = now;
            if (turn != null) Lose(now);
            if (AdoptRotation()) return;
        }
        opening = 0;
        if (wasOpening) attempt++;
        if (attempt >= o.RetryMs.Length)
        {
            Outage(now);
            return;
        }
        retryAt = now + o.RetryMs[attempt];
    }

    void Lose(long now)
    {
        if (turn == null) return;
        Replay(now);
        if (turn.ReplayDeadline == Never) turn.ReplayDeadline = now + o.ReplayLimitMs;
    }

    void Replay(long now)
    {
        if (turn == null) return;
        LostSpeech |= turn.UnbufferedVoice || turn.Finals.Count > 0;
        turn.Finals.Clear();
        bool ended = turn.StreamEndSent || turn.StreamEndPending;
        turn.StreamEndSent = false;
        turn.AwaitingFinal = false;
        turn.StreamEndPending = ended;
        turn.AwaitingWrite = false;
        turn.HeldVoice = false;
        turn.StreamEndAt = turn.EmptyCommitAt = turn.WriteBy = Never;
        outq.Clear();
        outq.AddRange(turn.Frames);
        if (turn.Frames.Count >= maxTurnFrames) turn.Invalid ??= "turn_too_long_to_replay";
    }

    void Retire(int session, long now)
    {
        if (session == 0 || session != current) return;
        commands.Add(new(EarCommandKind.Close, session));
        ready = false;
        current = 0;
        attempt = 0;
        if (!AdoptRotation()) OpenNext(now);
    }

    bool AdoptRotation()
    {
        if (rotating == 0) return false;
        opening = rotating;
        rotating = 0;
        retryAt = Never;
        return true;
    }

    void Rotate(long now)
    {
        if (turn is { ReplayingHeld: true })
        {
            FailHeld();
            return;
        }
        rotating = ++nextSession;
        commands.Add(new(EarCommandKind.Open, rotating));
    }

    void FailHeld() => Shutdown(new(EarCommandKind.AbortForReview, Text: "held_speech_lost"));

    void Outage(long now) => Shutdown(new(EarCommandKind.Call, Input: LiveInput.Lost, Flag: turn != null || StopWindowOpen(now)));

    void Shutdown(EarCommand terminal)
    {
        if (dead) return;
        dead = true;
        commands.Add(terminal);
        outq.Clear();
        foreach (int s in new[] { current, opening, rotating })
            if (s != 0) commands.Add(new(EarCommandKind.Close, s));
        foreach (int s in stopOnly.Keys) commands.Add(new(EarCommandKind.Close, s));
        stopOnly.Clear();
        current = opening = rotating = 0;
        ready = false;
        turn = null;
    }
}

public static class EarText
{
    public static List<string> Words(string? text)
    {
        var words = new List<string>();
        if (string.IsNullOrEmpty(text)) return words;
        var b = new System.Text.StringBuilder();
        foreach (char raw in text + " ")
        {
            char c = raw is '’' or '‘' ? '\'' : char.ToLowerInvariant(raw);
            if (char.IsLetterOrDigit(c) || c == '\'' && b.Length > 0) { b.Append(c); continue; }
            if (b.Length == 0) continue;
            string w = b.ToString().TrimEnd('\'');
            b.Clear();
            if (w.Length > 0) words.Add(w);
        }
        return words;
    }
}
