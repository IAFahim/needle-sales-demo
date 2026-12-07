using Machines;
using SalesVoice;
using P = Machines.PickupSm.EventId;
using C = Machines.ClosingSm.EventId;
using PathFlow = Machines.OfflineSalesPath;

namespace SalesScenario;

public sealed record HostSnapshot(string Stage, string Path, string Disposition, long PlaybackToken,
    int SegmentIndex, int SegmentCount, bool PreambleComplete, bool StopRequested, bool CallBack, bool ReviewHold,
    bool RelayMode, string PickupState, string ClosingState, bool AskedAgain, string LastReply);
public sealed record HostStep(string Event, HostSnapshot Before, HostSnapshot After);

public sealed class ScenarioHost
{
    public static string[] Starts => new[] { "Pickup", "Disclosures", "ConsentBoundary", "Identity", "Qualification",
        "Suitability", "Quote", "ReadBack", "Decision", "SimulatedRequest", "Closing", "Stopped", "Ended",
        "Declined", "Cancelled", "HumanReview", "NoSale" };
    public static string[] Events => Enum.GetNames<P>().Concat(Enum.GetNames<C>()).Select(x => x switch
        { "HANGUP" => "HangUp", _ => string.Concat(x.Split('_').Select(w => w[..1] + w[1..].ToLowerInvariant())) })
        .Concat(new[] { "PlaybackDone", "BargeIn", "FixtureDecline", "FixtureCancel", "FixtureIdentityVerified",
            "FixtureIdentityMismatch", "FixtureQualificationVerified", "FixtureSuitable", "FixtureQuoteOffered",
            "FixtureReadBackComplete", "FixtureDirectYes" }).Distinct().Order(StringComparer.Ordinal).ToArray();

    public IReadOnlyList<HostStep> SeedTrace => seed.AsReadOnly();

    static readonly Dictionary<string, P> pickup = EventMap<P>();
    static readonly Dictionary<string, C> closing = EventMap<C>();
    readonly VoiceFlow flow;
    readonly List<HostStep> seed = new();
    readonly PathFlow.FixtureQuote quote = new("offline-fixture-policy", "offline-fixture-terms",
        PathFlow.QuoteSource.VerifiedCalculatorAndPolicy, DateTimeOffset.MaxValue);
    long lastGlobal, nextLocal, activeLocal;
    string lastReply;

    public ScenarioHost(string start = "Pickup", bool admtRequired = false, bool inbound = false, bool voicemailAllowed = false)
    {
        flow = new(admtRequired, inbound, voicemailAllowed);
        string target = Array.Find(Starts, x => x.Equals(start, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException("Unknown scenario start: " + start);
        switch (target)
        {
            case "Pickup": return;
            case "Ended": Seed("HangUp"); return;
            case "Stopped": Seed("Stop"); return;
            case "Closing": Seed("NotInService"); return;
        }
        Seed("PersonSpeaks");
        if (target == "Disclosures") return;
        for (int i = 0, count = flow.SegmentCount; i < count; ++i) Seed("PlaybackDone");
        if (flow.Path?.Current != PathFlow.Stage.Identity) throw new InvalidOperationException("Fixture failed to reach Identity.");
        if (target is "ConsentBoundary" or "Identity") return;
        switch (target)
        {
            case "Declined": Seed("FixtureDecline"); return;
            case "Cancelled": Seed("FixtureCancel"); return;
            case "HumanReview": Seed("FixtureIdentityMismatch"); return;
            case "NoSale": Seed("HangUp"); return;
        }
        foreach (string ev in new[] { "FixtureIdentityVerified", "FixtureQualificationVerified", "FixtureSuitable",
            "FixtureQuoteOffered", "FixtureReadBackComplete", "FixtureDirectYes" })
        {
            Seed(ev);
            if (flow.Path.Current.ToString() == target) return;
        }
        throw new InvalidOperationException("Fixture failed to reach " + target + ".");
    }

    public HostSnapshot Snapshot() => new(flow.Stage.ToString(), flow.Path?.Current.ToString(),
        flow.Disposition.ToString(), activeLocal, flow.SegmentIndex, flow.SegmentCount, flow.PreambleComplete,
        flow.StopRequested, flow.CallBack, flow.ReviewHold, flow.RelayMode, flow.PickupState.ToString(),
        flow.Stage == CallStage.Closing ? flow.ClosingState.ToString() : null, flow.Path?.AskedAgain ?? false, lastReply);

    void Seed(string name)
    {
        var before = Snapshot();
        Event(name);
        seed.Add(new(name, before, Snapshot()));
    }

    static string Key(string raw) => raw.Replace("_", "").ToUpperInvariant();

    static Dictionary<string, T> EventMap<T>() where T : struct, Enum =>
        Enum.GetValues<T>().ToDictionary(x => Key(x.ToString()), x => x, StringComparer.Ordinal);

    void SyncToken()
    {
        if (flow.PlaybackToken == lastGlobal) return;
        lastGlobal = flow.PlaybackToken;
        activeLocal = lastGlobal == 0 ? 0 : ++nextLocal;
    }

    public void Hear(VoiceDecision decision)
    {
        if (flow.Stage != CallStage.Ended && !flow.StopRequested && decision.Event == VoiceEvent.IdentityQuestion)
        {
            lastReply = CalendarProbe.IdentityReply;
            return;
        }
        lastReply = null;
        flow.Hear(decision);
        SyncToken();
    }

    internal void ReviewUrgentInquiry()
    {
        lastReply = null;
        flow.ReviewUrgentInquiry();
        SyncToken();
    }

    public void Event(string name, long? token = null)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("An event name is required.");
        string key = Key(name);
        if (token.HasValue && key != "PLAYBACKDONE") throw new ArgumentException("Only PlaybackDone accepts a token.");
        if (token < 0) throw new ArgumentOutOfRangeException(nameof(token));
        lastReply = null;
        switch (key)
        {
            case "PLAYBACKDONE":
                if (!token.HasValue || token == activeLocal) flow.PlaybackDone(flow.PlaybackToken);
                break;
            case "BARGEIN": flow.BargeIn(); break;
            case "CALLERDONE" when flow.Stage != CallStage.Pickup: flow.CallerDone(); break;
            case "STOP": flow.Hear(VoiceEvent.Stop); break;
            case "HANGUP": flow.HangUp(); break;
            case "FIXTUREDECLINE": flow.Hear(VoiceEvent.Decline); break;
            case "FIXTURECANCEL": flow.Hear(VoiceEvent.Cancel); break;
            default:
                if (!Fixture(key)) Dispatch(key, name);
                break;
        }
        SyncToken();
    }

    bool Fixture(string key)
    {
        var path = flow.Path;
        switch (key)
        {
            case "FIXTUREIDENTITYVERIFIED": path?.Identity(path.Prompt, PathFlow.IdentityResult.IndependentlyVerified); break;
            case "FIXTUREIDENTITYMISMATCH": path?.Identity(path.Prompt, PathFlow.IdentityResult.Mismatch); break;
            case "FIXTUREQUALIFICATIONVERIFIED": path?.Qualify(path.Prompt, PathFlow.QualificationResult.VerifiedRecordsComplete); break;
            case "FIXTURESUITABLE": path?.Suitability(path.Prompt, PathFlow.FitResult.Suitable); break;
            case "FIXTUREQUOTEOFFERED": path?.Offer(path.Prompt, quote); break;
            case "FIXTUREREADBACKCOMPLETE": path?.ReadBack(path.Prompt, quote, PathFlow.Delivery.FarEndComplete); break;
            case "FIXTUREDIRECTYES":
                if (!flow.ReviewHold) path?.Hear(path.Prompt, PathFlow.Signal.Affirm, true, "yes", PathFlow.SpeechForm.Direct);
                break;
            default: return false;
        }
        return true;
    }

    void Dispatch(string key, string name)
    {
        bool isPickup = pickup.TryGetValue(key, out var p), isClosing = closing.TryGetValue(key, out var c);
        if (!isPickup && !isClosing) throw new ArgumentException("Unknown scenario event: " + name);
        if (isPickup && flow.Stage == CallStage.Pickup) flow.PickupEvent(p);
        else if (isClosing && flow.Stage == CallStage.Closing) flow.ClosingEvent(c);
    }
}
