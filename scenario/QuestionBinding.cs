#nullable enable
using System.Globalization;

namespace SalesScenario;

public enum QuestionStage { PlanRequired, QuestionRequired, AwaitingPreference, Clarifying, Requested, Proposed, Selected, ReviewHold, Stopped }
public enum QuestionResult { Ignored, Partial, Stale, Clarify, Proposed, Selected, Withdrawn, Held, Stopped }

public sealed record BoundQuestion(string Id, PlanPurpose Purpose);

public sealed record QuestionSnapshot(QuestionStage Stage, string? Revision, BoundQuestion? Question,
    CalendarProposal? Pending, IReadOnlyList<PlanSlot> Offered, PlanSlot? Selected, bool ReviewHold, bool StopRequested)
{
    public bool Authorized => false;
}

public sealed class QuestionBinding
{
    static readonly CalendarProposal Fresh = new("Clarify", [], [], null);
    readonly HashSet<string> revisions = new(StringComparer.Ordinal);
    readonly HashSet<string> questions = new(StringComparer.Ordinal);
    PlanCatalog? catalog;
    BoundQuestion? question;
    CalendarProposal? pending;
    PlanSlot? selected;
    IReadOnlyList<PlanSlot> offered = Array.Empty<PlanSlot>();
    bool held, stopped;
    bool Blocked => held || stopped;

    public bool ApplyCatalog(PlanCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (Blocked || (this.catalog is not null &&
            !string.Equals(this.catalog.CallerTimeZone, catalog.CallerTimeZone, StringComparison.Ordinal)) ||
            !revisions.Add(catalog.Revision)) return false;
        this.catalog = catalog;
        questions.Clear();
        Clear();
        return true;
    }

    public bool Open(string questionId, PlanPurpose purpose)
    {
        if (Blocked || catalog is null || !ValidId(questionId) || !Enum.IsDefined(purpose) ||
            !questions.Add(questionId)) return false;
        question = new(questionId, purpose);
        ClearProposal();
        return true;
    }

    static bool ValidId(string? value) => value is { Length: > 0 and <= 96 } &&
        value.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '.' or '-' or '_');

    public bool Matches(string? questionId = null, string? planRevision = null) =>
        !Blocked && catalog is not null && question is not null &&
        (questionId is null && planRevision is null ||
         string.Equals(questionId, question.Id, StringComparison.Ordinal) &&
         string.Equals(planRevision, catalog.Revision, StringComparison.Ordinal));

    public CalendarProposal? Prior(string? questionId = null, string? planRevision = null) =>
        Matches(questionId, planRevision) ? pending ?? Fresh : null;

    QuestionResult? Rejection(string? questionId, string? planRevision, bool final) =>
        stopped ? QuestionResult.Stopped : held ? QuestionResult.Held : !final ? QuestionResult.Partial :
        !Matches(questionId, planRevision) ? QuestionResult.Stale : null;

    public QuestionResult Observe(string? questionId, string? planRevision, CalendarProposal? proposal, bool final = true)
    {
        if (Rejection(questionId, planRevision, final) is { } rejected) return rejected;
        switch (proposal?.Kind)
        {
            case "Withdrawn" when pending is not null:
                ClearProposal();
                return QuestionResult.Withdrawn;
            case "Clarify":
                pending = proposal;
                offered = Array.Empty<PlanSlot>();
                selected = null;
                return QuestionResult.Clarify;
            case "Preference":
            case "Corrected":
            case "Options":
                var raw = proposal.Dates;
                Span<DateOnly> dates = stackalloc DateOnly[2];
                int count = proposal.Kind == "Options" ? 2 : 1;
                if (raw.Length != count) return QuestionResult.Ignored;
                for (int i = 0; i < count; i++)
                    if (!DateOnly.TryParseExact(raw[i], "yyyy-MM-dd", CultureInfo.InvariantCulture,
                            DateTimeStyles.None, out dates[i]) || i > 0 && dates[0] == dates[i])
                        return QuestionResult.Ignored;
                var eligible = new List<PlanSlot>();
                for (int i = 0; i < count; i++) eligible.AddRange(catalog!.OnDate(dates[i], question!.Purpose));
                pending = proposal;
                offered = eligible.AsReadOnly();
                selected = null;
                return QuestionResult.Proposed;
            default:
                return QuestionResult.Ignored;
        }
    }

    public QuestionResult ObserveTime(string? questionId, string? planRevision, TimeOnly time, bool final = true)
    {
        if (Rejection(questionId, planRevision, final) is { } rejected) return rejected;
        PlanSlot? match = null;
        foreach (var slot in offered)
        {
            if (TimeOnly.FromDateTime(slot.StartsAt.DateTime) != time) continue;
            if (match is not null)
            {
                selected = null;
                return QuestionResult.Clarify;
            }
            match = slot;
        }
        selected = match;
        return match is null ? QuestionResult.Clarify : QuestionResult.Selected;
    }

    public void Clear()
    {
        question = null;
        ClearProposal();
    }

    void ClearProposal()
    {
        pending = null;
        selected = null;
        offered = Array.Empty<PlanSlot>();
    }

    public void Hold()
    {
        held = true;
        Clear();
    }

    public void Stop()
    {
        stopped = true;
        Clear();
    }

    public QuestionSnapshot Snapshot() => new(stopped ? QuestionStage.Stopped : held ? QuestionStage.ReviewHold :
        catalog is null ? QuestionStage.PlanRequired : question is null ? QuestionStage.QuestionRequired :
        pending is null ? QuestionStage.AwaitingPreference : pending.Kind == "Clarify" ? QuestionStage.Clarifying :
        offered.Count == 0 ? QuestionStage.Requested : selected is null ? QuestionStage.Proposed : QuestionStage.Selected,
        catalog?.Revision, question, pending, offered, selected, held, stopped);
}
