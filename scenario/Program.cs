using System.Text.Json;
using System.Text.Json.Serialization;
using SalesScenario;
using SalesVoice;

var json = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    Converters = { new JsonStringEnumConverter() }
};

if (args is ["states"])
{
    Emit(new { mode = "offline", states = ScenarioHost.Starts, events = ScenarioHost.Events });
    return 0;
}
if (args is ["calendar-checks"])
{
    Emit(new { mode = "offline", checks = CalendarProbeChecks.Run() });
    return 0;
}
if (args is ["host-checks"])
{
    Emit(new { mode = "offline", checks = HostChecks.Run() });
    return 0;
}
if (args is ["plan-checks"])
{
    Emit(new { mode = "offline", catalogChecks = PlanCatalogChecks.Run(), bindingChecks = QuestionBindingChecks.Run() });
    return 0;
}
if (args is ["inquiry-checks"])
{
    Emit(new { mode = "offline", checks = InquiryProbeChecks.Run() });
    return 0;
}
if (args.Length == 0 || args is ["--help"])
{
    Console.WriteLine("ScenarioCli states | calendar-checks | host-checks | plan-checks | inquiry-checks | run --case <file|-> [--needle <model>] [--whistle <model>] [--show-input]");
    return 0;
}

try
{
    if (args[0] != "run") throw new InvalidDataException("Unknown command.");
    var options = Options(args[1..]);
    var input = CaseInput.Read(options.GetValueOrDefault("--case") ?? throw new InvalidDataException("Missing --case."));
    if (!ScenarioHost.Starts.Contains(input.Start, StringComparer.Ordinal))
        throw new InvalidDataException("Unknown start. Use states for the supported seeds.");
    if (input.Steps.Any(s => s.Type == "event" && !ScenarioHost.Events.Contains(s.Event, StringComparer.Ordinal)))
        throw new InvalidDataException("Unknown event. Use states for the supported events.");

    bool showInput = options.ContainsKey("--show-input");
    bool speech = input.Steps.Any(s => s.Type == "wav" && s.Final);
    bool model = speech || input.Steps.Any(s => s.Type == "text" && s.Final);
    string needle = options.GetValueOrDefault("--needle"), whistle = options.GetValueOrDefault("--whistle");
    if (model && needle == null) throw new InvalidDataException("Final text and WAV steps require --needle.");
    if (speech && whistle == null) throw new InvalidDataException("Final WAV steps also require --whistle.");

    var host = new ScenarioHost(input.Start, input.Context.AdmtRequired, input.Context.Inbound, input.Context.VoicemailAllowed);
    var initial = host.Snapshot();
    QuestionBinding plan = input.Steps.Any(x => x.Type is "plan" or "question" || x.QuestionId != null)
        ? new QuestionBinding() : null;
    SyncPlan(plan, initial);
    var trace = new List<object>(input.Steps.Length);
    using var models = model ? new Models(needle, speech ? whistle : null) : null;
    CalendarProposal prior = null;
    foreach (var (step, index) in input.Steps.Select((step, index) => (step, index)))
    {
        var before = host.Snapshot();
        if (step.Type is "plan" or "question")
        {
            bool ok = step.Type == "plan"
                ? plan.ApplyCatalog(PlanCatalog.Read(Path.GetFullPath(step.Path, input.Directory)))
                : CalendarLane(before) && plan.Open(step.Id, Purpose(step.Purpose));
            trace.Add(new { index, step.Type, before, after = before, binding = ok ? (step.Type == "plan" ? "applied" : "opened") : "rejected", plan = plan.Snapshot() });
            continue;
        }
        if (step.Type == "event")
        {
            host.Event(step.Event, step.Token);
            var after = host.Snapshot();
            if (!CalendarLane(after)) prior = null;
            SyncPlan(plan, after, before);
            trace.Add(new { index, step.Type, step.Event, token = step.Token, before, after, plan = plan?.Snapshot() });
            continue;
        }

        VoiceDecision voice;
        string observed = step.Type == "text" ? step.Text : null;
        bool invoked = step.Final && !before.StopRequested;
        if (!step.Final) voice = new(VoiceEvent.Pending, "partial");
        else if (!invoked) voice = new(VoiceEvent.Unclear, "terminal");
        else if (step.Type == "text") voice = models.Text(step.Text, true, step.Quality);
        else
        {
            var path = Path.GetFullPath(step.Path, input.Directory);
            voice = models.Pcm(WavInput.Read(path), captureTranscript: true);
            observed = models.AsrTranscript;
        }

        CalendarProposal proposal = null;
        QuestionResult? result = !step.Final && plan != null
            ? plan.Observe(step.QuestionId, step.PlanRevision, null, final: false) : null;
        var stage = before.Stage;
        string route = stage == "Ended" && voice.Event != VoiceEvent.Stop ? "terminal_observation" : "voice";
        bool clearAudio = step.Type != "wav" || (models?.AsrLanguage == "en" && models?.AsrQuality >= Boundary.AsrFloor);
        bool eligibleText = invoked && !Terminal(before) && observed != null && clearAudio &&
            step.Quality >= Boundary.AsrFloor && voice.Event is not (VoiceEvent.Stop or VoiceEvent.Cancel or VoiceEvent.Unlawful);
        var inquiry = eligibleText ? InquiryProbe.Observe(observed, final: true) : null;
        if (inquiry?.Urgent == true)
        {
            host.Hear(new VoiceDecision(VoiceEvent.Human, "urgent_inquiry"));
            route = "urgent_inquiry";
        }
        else if (eligibleText && voice.Event != VoiceEvent.Sensitive &&
            (!voice.RequiresSafetyReview || voice.Reason == "ambiguous_context"))
        {
            var scopedPrior = plan == null ? prior : plan.Prior(step.QuestionId, step.PlanRevision);
            proposal = CalendarProbe.Observe(observed, true, input.Context.CallerDate, scopedPrior);
            if (proposal.Kind == "Ignored" && plan != null && scopedPrior != null && inquiry?.Facts.Count > 0 &&
                observed.IndexOfAny(['.', '?', ';']) is int split && split > 0 &&
                InquiryProbe.Observe(observed[(split + 1)..], final: true).Facts.Count > 0)
            {
                var first = CalendarProbe.Observe(observed[..split], true, input.Context.CallerDate, scopedPrior);
                if (first.Kind is "Clarify" or "Options" or "Preference" or "Corrected") proposal = first;
            }
            string kind = proposal.Kind;
            if (kind == "IdentityQuestion" && (before.Path == null || ActivePath(before)))
            {
                host.Hear(new VoiceDecision(VoiceEvent.IdentityQuestion, "exact_identity_question"));
                route = "identity";
            }
            else if (CalendarLane(before) && voice.Event == VoiceEvent.Unclear && kind == "CallbackRequest" &&
                plan != null && (step.QuestionId == null || plan.Matches(step.QuestionId, step.PlanRevision)) &&
                plan.Open("auto-callback-" + index.ToString(System.Globalization.CultureInfo.InvariantCulture), PlanPurpose.Callback))
            {
                route = "callback_request";
            }
            else if (CalendarLane(before) && voice.Event == VoiceEvent.Unclear && kind is ("Clarify" or "Options" or "Preference" or "Corrected" or "Withdrawn"))
            {
                if (plan == null)
                {
                    prior = kind == "Withdrawn" ? null : proposal;
                    route = "calendar_proposal_only";
                }
                else
                {
                    result = plan.Observe(step.QuestionId, step.PlanRevision, proposal);
                    route = "plan_observation";
                    if (result is QuestionResult.Stale or QuestionResult.Held or QuestionResult.Stopped) proposal = null;
                }
            }
            else if (CalendarLane(before) && voice.Event == VoiceEvent.Unclear && plan != null &&
                CalendarProbe.ObserveTime(observed) is TimeOnly localTime)
            {
                result = plan.ObserveTime(step.QuestionId, step.PlanRevision, localTime);
                proposal = null;
                route = "plan_observation";
            }
            else proposal = null;
        }
        if (route == "voice" && voice.Event == VoiceEvent.Unclear && !voice.RequiresSafetyReview &&
            inquiry?.Facts.Count > 0) route = "inquiry";
        if (invoked && route == "voice" && plan != null && step.QuestionId != null &&
            voice.Event is (VoiceEvent.Unclear or VoiceEvent.Acknowledge or VoiceEvent.Repeat) &&
            !voice.RequiresSafetyReview && !plan.Matches(step.QuestionId, step.PlanRevision))
        {
            result = plan.Observe(step.QuestionId, step.PlanRevision, null);
            route = "plan_observation";
        }
        if (invoked && route == "voice") host.Hear(voice);
        if (invoked && route == "terminal_observation" && (voice.Event == VoiceEvent.Cancel ||
            voice.Event == VoiceEvent.Unclear && (voice.RequiresSafetyReview ||
                step.Type == "wav" && voice.Reason is ("asr_quality" or "no_english_speech"))))
        {
            host.Hear(voice);
            route = "terminal_review_hold";
        }
        var snapshot = host.Snapshot();
        if (!CalendarLane(snapshot)) prior = null;
        SyncPlan(plan, snapshot, before);
        object inference = invoked
            ? new { models.GlobalCalls, models.LocalCalls, models.GlobalOutcome, models.LocalOutcome,
                    models.GlobalConfidence, models.LocalConfidence, models.AsrLanguage, models.AsrWords, models.AsrQuality }
            : null;
        trace.Add(new { index, step.Type, final = step.Final, before, after = snapshot,
            decision = new { @event = voice.Event, voice.Reason }, route, inference,
            input = showInput ? observed : null, calendar = proposal, binding = result, plan = plan?.Snapshot(),
            inquiry = inquiry?.Facts.Count > 0 ? new { inquiry.Urgent, inquiry.NeedsSpecialist, inquiry.NeedsVerification,
                facts = inquiry.Facts.Select(f => new { f.Topic, f.Count, f.Conflicting, evidence = showInput ? f.Evidence : null }) } : null,
            reply = route == "identity" || invoked && voice.Event == VoiceEvent.IdentityQuestion ? snapshot.LastReply : proposal?.Reply });
    }
    Emit(new { mode = "offline", start = input.Start, seed = host.SeedTrace, initial, trace,
        outcome = host.Snapshot(), calendar = prior, plan = plan?.Snapshot(), effects = Array.Empty<object>() });
    return 0;
}
catch (Exception exception) when (exception is InvalidDataException or JsonException or IOException
                                   or FormatException or ArgumentException or InvalidOperationException
                                   or UnauthorizedAccessException or NotSupportedException)
{
    Console.Error.WriteLine(exception switch
    {
        JsonException => "Invalid scenario JSON or field value.",
        IOException when exception is not InvalidDataException => "A supplied scenario, model or WAV could not be read.",
        InvalidDataException => exception.Message.Length == 0 ? "Invalid scenario, model or WAV." : exception.Message,
        _ => "The scenario could not be replayed safely."
    });
    return 2;
}

bool Terminal(HostSnapshot state) => state.StopRequested || state.Stage is "Ended" or "Closing";
bool ActivePath(HostSnapshot state) => state.Path is "Identity" or "Qualification" or "Suitability" or "Quote" or "ReadBack" or "Decision";
bool CalendarLane(HostSnapshot state) => !Terminal(state) &&
    (state.Stage == "BookingBoundary" || state.Stage == "ConsentBoundary" && ActivePath(state));

void SyncPlan(QuestionBinding plan, HostSnapshot state, HostSnapshot previous = null)
{
    if (plan == null) return;
    if (state.StopRequested) plan.Stop();
    else if (state.ReviewHold || state.Disposition is "ManualReview" or "Cancelled" or "Declined") plan.Hold();
    else if (!CalendarLane(state) || previous != null && (state.Stage != previous.Stage || state.Path != previous.Path)) plan.Clear();
}

static PlanPurpose Purpose(string text) => text switch
{
    "battery_inspection" => PlanPurpose.BatteryInspection,
    "full_assessment" => PlanPurpose.FullAssessment,
    "callback" => PlanPurpose.Callback,
    _ => throw new InvalidDataException("Unsupported question purpose.")
};

void Emit(object value) => Console.WriteLine(JsonSerializer.Serialize(value, json));

static Dictionary<string, string> Options(string[] args)
{
    var values = new Dictionary<string, string>(StringComparer.Ordinal);
    for (int i = 0; i < args.Length; i++)
    {
        string key = args[i];
        if (key == "--show-input")
        {
            if (!values.TryAdd(key, "")) throw new InvalidDataException("Duplicate option.");
            continue;
        }
        if (key is not ("--case" or "--needle" or "--whistle") || i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
            throw new InvalidDataException("Invalid option. See --help.");
        if (!values.TryAdd(key, args[++i])) throw new InvalidDataException("Duplicate option.");
    }
    return values;
}
