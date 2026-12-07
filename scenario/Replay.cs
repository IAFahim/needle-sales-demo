using SalesVoice;

namespace SalesScenario;

public static class Replay
{
    public static object Run(ScenarioCase input, SeamSet seams, bool showInput, bool records, SeamRecorder recorder = null)
    {
        if (!ScenarioHost.Starts.Contains(input.Start, StringComparer.Ordinal))
            throw new InvalidDataException("Unknown start. Use states for the supported seeds.");
        if (input.Steps.Any(s => s.Type == "event" && !ScenarioHost.Events.Contains(s.Event, StringComparer.Ordinal)))
            throw new InvalidDataException("Unknown event. Use states for the supported events.");

        var host = new ScenarioHost(input.Start, input.Context.AdmtRequired, input.Context.Inbound, input.Context.VoicemailAllowed);
        var initial = host.Snapshot();
        QuestionBinding plan = null;
        var trace = new List<object>(input.Steps.Length);
        CalendarProposal prior = null;
        long? lastAt = null;
        foreach (var (step, index) in input.Steps.Select((step, index) => (step, index)))
        {
            var tick = SeamGate.Check(seams.Clock.Tick(index, step) with { Source = seams.Clock.Name }, index, step, ref lastAt);
            recorder?.Add(tick);
            var before = host.Snapshot();
            if (step.Type is "plan" or "question")
            {
                if (plan == null)
                {
                    plan = new QuestionBinding();
                    prior = null;
                    SyncPlan(plan, before);
                }
                bool ok = step.Type == "plan"
                    ? plan.ApplyCatalog(PlanCatalog.Read(Path.GetFullPath(step.Path, input.Directory)))
                    : CalendarLane(before) && plan.Open(step.Id, Purpose(step.Purpose));
                trace.Add(new { index, step.Type, before, after = before, binding = ok ? (step.Type == "plan" ? "applied" : "opened") : "rejected",
                    plan = plan.Snapshot(), seams = records ? new { clock = SeamWire.Of(tick) } : null });
                continue;
            }
            if (step.Type == "event")
            {
                MouthRecord receipt = null;
                if (step.Event == "PlaybackDone")
                {
                    receipt = seams.Mouth.Receipt(index, step.Token, before.PlaybackToken) with { Source = seams.Mouth.Name };
                    if (!SeamGate.Valid(receipt, index, before.PlaybackToken))
                        receipt = new(index, seams.Mouth.Name, before.PlaybackToken, 0, false);
                    recorder?.Add(receipt);
                    if (receipt.Completed) host.Event(step.Event, receipt.Token);
                }
                else host.Event(step.Event, step.Token);
                var after = host.Snapshot();
                if (!CalendarLane(after)) prior = null;
                SyncPlan(plan, after, before);
                trace.Add(new { index, step.Type, step.Event, token = step.Token, before, after, plan = plan?.Snapshot(),
                    seams = records ? new { clock = SeamWire.Of(tick), mouth = receipt == null ? null : SeamWire.Of(receipt) } : null });
                continue;
            }

            var ear = seams.Ear.Observe(index, step, input.Directory, !before.StopRequested) with { Source = seams.Ear.Name };
            if (!SeamGate.Valid(ear, index, step)) ear = SeamGate.Invalid(ear, index);
            recorder?.Add(ear);
            string observed = ear.Text;
            bool invoked = ear.Final && !before.StopRequested;
            bool scoped = step.QuestionId != null;
            bool planning = plan != null || scoped;
            var scopedPrior = planning ? plan?.Prior(step.QuestionId, step.PlanRevision) : prior;
            VoiceDecision voice;
            MindRecord mind = null;
            string floored = null;
            InquiryReport proposedInquiry = null;
            if (!ear.Final) voice = new(VoiceEvent.Pending, "partial");
            else if (!invoked) voice = new(VoiceEvent.Unclear, "terminal");
            else
            {
                mind = seams.Mind.Propose(index, step, ear, new MindContext(input.Context.CallerDate, scopedPrior, Purpose(plan))) with { Source = seams.Mind.Name };
                if (!SeamGate.Valid(mind, index)) mind = SeamGate.Invalid(index, seams.Mind.Name);
                recorder?.Add(mind);
                voice = mind.Decision;
                string words = SeamGate.Words(ear, step);
                if (SeamGate.Floor(ear, words, voice) is { } floor)
                {
                    voice = floor;
                    floored = floor.Reason;
                }
                if (before.Stage == "ConsentBoundary" && before.Path == "Identity" && voice.Event == VoiceEvent.Acknowledge)
                {
                    voice = new(VoiceEvent.Unclear, "ambiguous_context");
                    floored = "consent_acknowledgment";
                }
                if (SeamGate.HazardFloor(words, voice, mind.Inquiry) is { } hazard)
                {
                    proposedInquiry = hazard;
                    floored = "active_hazard";
                }
                else proposedInquiry = mind.Inquiry;
            }

            CalendarProposal proposal = null;
            var missingPlan = before.StopRequested ? QuestionResult.Stopped : before.ReviewHold ? QuestionResult.Held :
                ear.Final ? QuestionResult.Stale : QuestionResult.Partial;
            QuestionResult? result = !ear.Final && planning
                ? plan?.Observe(step.QuestionId, step.PlanRevision, null, final: false) ?? missingPlan : null;
            bool live = invoked && before.Stage != "Ended";
            string route = before.Stage == "Ended" && voice.Event != VoiceEvent.Stop ? "terminal_observation" : "voice";
            bool clearAudio = step.Type != "wav" || (ear.Language == "en" && ear.Quality >= Boundary.AsrFloor);
            double? turnQuality = step.Type == "wav" ? 1 : ear.Quality;
            bool eligibleText = live && ear.HasText && clearAudio && turnQuality >= Boundary.AsrFloor && voice.Event != VoiceEvent.Stop;
            var inquiry = eligibleText ? proposedInquiry : null;
            if (inquiry?.Urgent == true)
            {
                host.ReviewUrgentInquiry();
                route = "urgent_inquiry";
            }
            else if (live && voice.Event == VoiceEvent.IdentityQuestion && voice.Reason == "exact_identity_question")
            {
                proposal = CalendarProbe.Identity;
                route = "identity";
            }
            else if (eligibleText && CalendarLane(before) && voice.Event == VoiceEvent.Unclear &&
                (!voice.RequiresSafetyReview || voice.Reason == "ambiguous_context"))
            {
                proposal = mind.Calendar ?? SeamGate.Ignored;
                if (proposal.Kind == "Ignored" && plan != null && scopedPrior != null && inquiry?.Facts.Count > 0 &&
                    mind.CalendarLead is { } first && first.Kind is "Clarify" or "Options" or "Preference" or "Corrected")
                    proposal = first;
                string kind = proposal.Kind;
                if (kind == "CallbackRequest" &&
                    plan != null && (!scoped || plan.Matches(step.QuestionId, step.PlanRevision)) &&
                    plan.Open("auto-callback-" + index.ToString(System.Globalization.CultureInfo.InvariantCulture), PlanPurpose.Callback))
                {
                    route = "callback_request";
                }
                else if (kind is "Clarify" or "Options" or "Preference" or "Corrected" or "Withdrawn")
                {
                    if (!planning)
                    {
                        prior = kind == "Withdrawn" ? null : proposal;
                        route = "calendar_proposal_only";
                    }
                    else
                    {
                        result = plan?.Observe(step.QuestionId, step.PlanRevision, proposal) ?? missingPlan;
                        route = "plan_observation";
                        if (result is QuestionResult.Stale or QuestionResult.Held or QuestionResult.Stopped) proposal = null;
                    }
                }
                else if (planning && mind.Time is TimeOnly localTime)
                {
                    result = plan?.ObserveTime(step.QuestionId, step.PlanRevision, localTime) ?? missingPlan;
                    proposal = null;
                    route = "plan_observation";
                }
                else proposal = null;
            }
            if (route == "voice" && voice.Event == VoiceEvent.Unclear && !voice.RequiresSafetyReview &&
                inquiry?.Whole == true && (observed is null || SeamGate.InquiryCovers(observed, inquiry))) route = "inquiry";
            if (invoked && route == "voice" && scoped &&
                voice.Event is (VoiceEvent.Unclear or VoiceEvent.Acknowledge or VoiceEvent.Repeat) &&
                !voice.RequiresSafetyReview && (plan == null || !plan.Matches(step.QuestionId, step.PlanRevision)))
            {
                result = plan?.Observe(step.QuestionId, step.PlanRevision, null) ?? missingPlan;
                if (voice.Event != VoiceEvent.Unclear || CalendarLane(before) && !before.CallBack) route = "plan_observation";
            }
            if (invoked && route is ("voice" or "identity")) host.Hear(voice);
            if (invoked && route == "terminal_observation" && voice.Event is (VoiceEvent.Cancel or VoiceEvent.Unclear))
            {
                host.Hear(voice);
                route = "terminal_review_hold";
            }
            var snapshot = host.Snapshot();
            if (!CalendarLane(snapshot)) prior = null;
            SyncPlan(plan, snapshot, before);
            bool wav = step.Type == "wav";
            var mi = mind?.Inference;
            object inference = invoked
                ? new { GlobalCalls = mi?.GlobalCalls ?? 0, LocalCalls = mi?.LocalCalls ?? 0, GlobalOutcome = mi?.GlobalOutcome,
                        LocalOutcome = mi?.LocalOutcome, GlobalConfidence = mi?.GlobalConfidence, LocalConfidence = mi?.LocalConfidence,
                        AsrLanguage = wav ? ear.Language : null, AsrWords = wav ? ear.Words : null, AsrQuality = wav ? ear.Quality : null }
                : null;
            trace.Add(new { index, step.Type, final = ear.Final, before, after = snapshot,
                decision = new { @event = voice.Event, voice.Reason }, route, inference,
                input = showInput ? observed : null, calendar = proposal, binding = result, plan = plan?.Snapshot(),
                inquiry = inquiry?.Facts.Count > 0 ? new { inquiry.Urgent, inquiry.NeedsSpecialist, inquiry.NeedsVerification,
                    facts = inquiry.Facts.Select(f => new { f.Topic, f.Count, f.Conflicting, evidence = showInput ? f.Evidence : null }) } : null,
                reply = route == "identity" || invoked && voice.Event == VoiceEvent.IdentityQuestion ? snapshot.LastReply : proposal?.Reply,
                seams = records ? new { clock = SeamWire.Of(tick), ear = SeamWire.Of(ear, showInput),
                    mind = mind == null ? null : SeamWire.Of(mind, showInput), floor = floored } : null });
        }
        object header = records ? new { schema = SeamSchema.Header, @case = SeamWire.CaseHash(input), ear = seams.Ear.Name,
            mind = seams.Mind.Name, mouth = seams.Mouth.Name, clock = seams.Clock.Name, brain = SeamSchema.Brain } : null;
        return new { mode = "offline", start = input.Start, seed = host.SeedTrace, initial, trace,
            outcome = host.Snapshot(), calendar = prior, plan = plan?.Snapshot(), effects = Array.Empty<object>(), seams = header };
    }

    static bool Terminal(HostSnapshot state) => state.StopRequested || state.Stage is "Ended" or "Closing";
    static bool ActivePath(HostSnapshot state) => state.Path is "Identity" or "Qualification" or "Suitability" or "Quote" or "ReadBack" or "Decision";
    static bool CalendarLane(HostSnapshot state) => !Terminal(state) &&
        (state.Stage == "BookingBoundary" || state.Stage == "ConsentBoundary" && ActivePath(state));

    static void SyncPlan(QuestionBinding plan, HostSnapshot state, HostSnapshot previous = null)
    {
        if (plan == null) return;
        if (state.StopRequested) plan.Stop();
        else if (state.ReviewHold || state.Disposition is "ManualReview" or "Cancelled" or "Declined") plan.Hold();
        else if (!CalendarLane(state) || previous != null && (state.Stage != previous.Stage || state.Path != previous.Path)) plan.Clear();
    }

    static string Purpose(QuestionBinding plan) => plan?.Snapshot().Question?.Purpose switch
    {
        PlanPurpose.BatteryInspection => "battery_inspection",
        PlanPurpose.FullAssessment => "full_assessment",
        PlanPurpose.Callback => "callback",
        _ => null
    };

    static PlanPurpose Purpose(string text) => text switch
    {
        "battery_inspection" => PlanPurpose.BatteryInspection,
        "full_assessment" => PlanPurpose.FullAssessment,
        "callback" => PlanPurpose.Callback,
        _ => throw new InvalidDataException("Unsupported question purpose.")
    };
}
