sealed record Turn(string Caller, string Reply, VoiceTrace Voice, string Slot, string Applied, string Before, string After, string Fallback, string ReplySource);
sealed record ChatState(long Revision, string Opening, string State, bool Ended, bool Audio, bool Llm, IReadOnlyList<Turn> Turns, bool StateSmith = true);

sealed class Session(DateTimeOffset expires)
{
    const int TurnLimit = 80;
    readonly SemaphoreSlim gate = new(1);
    Call? call;
    ChatState snapshot = new(0, Call.Opening, "Opening.CONFIRMINGNAME", false, false, false, []);
    public DateTimeOffset Expires { get; } = expires;

    public ChatState Snapshot(bool audio, bool llm) => Volatile.Read(ref snapshot) with { Audio = audio, Llm = llm };

    public IResult Reset(bool audio, bool llm, bool? statesmith = null)
    {
        if (!gate.Wait(0)) return Conflict("A turn is still running.");
        try
        {
            call = null;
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
            if (snapshot.Ended || snapshot.Turns.Count >= TurnLimit) return Conflict("Start a new call to continue.");
            aborted.ThrowIfCancellationRequested();
            Turn turn;
            if (!snapshot.StateSmith)
            {
                turn = await Call.DirectTurn(text, audio, reader, llm, recognizer, snapshot.Turns);
            }
            else
            {
                call ??= new Call();
                turn = reader.Qwen
                    ? await call.QwenTurn(text, audio, reader, llm, recognizer, snapshot.Turns)
                    : await call.Run(text, audio, reader, llm, recognizer);
            }
            var turns = new List<Turn>(snapshot.Turns) { turn };
            var next = new ChatState(revision + 1, Call.Opening, call?.State ?? turn.After,
                (call?.Ended ?? (turn.After == "Ended")) || turns.Count >= TurnLimit,
                reader.HasAudio, llm.Configured, turns.AsReadOnly(), snapshot.StateSmith);
            Volatile.Write(ref snapshot, next);
            return Results.Ok(next);
        }
        finally { gate.Release(); }
    }

    static IResult Conflict(string error) => Results.Conflict(new { error });
}
