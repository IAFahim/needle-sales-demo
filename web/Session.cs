sealed record Turn(string Caller, string Reply, VoiceTrace Voice, string Slot, string Applied, string Before, string After, string Fallback, string ReplySource);
sealed record ChatState(long Revision, string Opening, string State, bool Ended, bool Audio, bool Llm, IReadOnlyList<Turn> Turns, bool StateSmith = true);

sealed class Session(DateTimeOffset expires)
{
    const int TurnLimit = 80;
    readonly SemaphoreSlim gate = new(1);
    Call? call, prior;
    int attempts;
    ChatState snapshot = new(0, Call.Opening, "Opening.CONFIRMINGNAME", false, false, false, []);
    public DateTimeOffset Expires { get; } = expires;

    public ChatState Snapshot(bool audio, bool llm) => Volatile.Read(ref snapshot) with { Audio = audio, Llm = llm };

    public IResult Reset(bool audio, bool llm, bool? statesmith = null)
    {
        if (!gate.Wait(0)) return Conflict("A turn is still running.");
        try
        {
            call = prior = null;
            attempts = 0;
            bool guided = statesmith ?? snapshot.StateSmith;
            var next = new ChatState(snapshot.Revision + 1, Call.Opening, guided ? "Opening.CONFIRMINGNAME" : Call.DirectState,
                false, audio, llm, [], guided);
            Volatile.Write(ref snapshot, next);
            return Results.Ok(next);
        }
        finally { gate.Release(); }
    }

    public async Task<IResult> Send(long revision, string? text, float[]? audio, VoiceReader reader, LocalLlm llm, CancellationToken aborted, string? recognizer = null)
    {
        if (!gate.Wait(0)) return Conflict("A turn is still running.");
        try
        {
            if (snapshot.Revision != revision) return Conflict("This call changed. The latest transcript has been loaded.");
            if (snapshot.Ended || attempts >= TurnLimit) return Conflict("Start a new call to continue.");
            aborted.ThrowIfCancellationRequested();
            var correction = reader.Qwen && snapshot.Turns.Count > 0 ? Natural.Replacement(text) : null;
            var history = correction == null ? snapshot.Turns : snapshot.Turns.SkipLast(1).ToArray();
            Turn turn;
            if (!snapshot.StateSmith)
            {
                turn = await Call.DirectTurn(correction ?? text, audio, reader, llm, recognizer, history);
            }
            else if (reader.Qwen)
            {
                var baseline = (correction == null ? call : prior) ?? new Call();
                var current = baseline.ForkGuided();
                turn = await current.QwenTurn(correction ?? text, audio, reader, llm, recognizer, history);
                prior = baseline;
                call = current;
            }
            else
            {
                call ??= new Call();
                turn = await call.Run(text, audio, reader, llm, recognizer);
            }
            if (correction != null)
                turn = turn with { Caller = text!, Voice = turn.Voice with {
                    Corrected = true, Interpreted = turn.Voice.Interpreted ?? correction
                } };
            var turns = new List<Turn>(history) { turn };
            var next = new ChatState(revision + 1, Call.Opening, call?.State ?? turn.After,
                (call?.Ended ?? (turn.After == "Ended")) || attempts >= TurnLimit - 1,
                reader.HasAudio, llm.Configured, turns.AsReadOnly(), snapshot.StateSmith);
            attempts++;
            Volatile.Write(ref snapshot, next);
            return Results.Ok(next);
        }
        finally { gate.Release(); }
    }

    static IResult Conflict(string error) => Results.Conflict(new { error });
}
