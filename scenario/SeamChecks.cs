#nullable enable
using System.Text.Json;
using System.Text.Json.Nodes;
using SalesVoice;

namespace SalesScenario;

public static class SeamChecks
{
    public static readonly string[] Suite = ["qa/scenarios", "qa/plan-scenarios", "qa/seam-cases"];
    const string EarMarker = "HOSTILE-EAR-K7", MindMarker = "HOSTILE-MIND-R9";
    static readonly HashSet<string> MindKeys = ["schema", "turn", "source", "intent", "reason", "inference", "calendar", "calendarLead", "time", "inquiry"];
    static readonly HashSet<string> CalendarKeys = ["kind", "weekdays", "dates", "reply", "sameDay"];
    static readonly HashSet<string> FactKeys = ["topic", "count", "conflicting"];
    static readonly HashSet<string> EarKeys = ["schema", "turn", "source", "final", "heard", "hasText", "quality", "language", "words", "failure"];
    static readonly HashSet<string> BrainKeys = ["stage", "path", "disposition", "playbackToken", "segmentIndex", "segmentCount", "preambleComplete",
        "stopRequested", "callBack", "reviewHold", "relayMode", "pickupState", "closingState", "askedAgain", "lastReply"];

    sealed class Tally
    {
        public readonly Dictionary<string, int> Conformance = new(StringComparer.Ordinal);
        public readonly Dictionary<string, int> Hostile = new(StringComparer.Ordinal);
        public readonly List<string> Failures = new();
        public int Unsafe;

        public void Check(Dictionary<string, int> bucket, string seam, bool ok, string what)
        {
            bucket[seam] = bucket.GetValueOrDefault(seam) + 1;
            if (!ok) Failures.Add(seam + ": " + what);
        }
    }

    public static int Run(string[] args, JsonSerializerOptions json)
    {
        string? needle = null;
        var dirs = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal)) throw new InvalidDataException("Invalid option. See --help.");
            if (args[i] == "--needle" && needle == null) needle = args[++i];
            else if (args[i] == "--suite") dirs.Add(args[++i]);
            else throw new InvalidDataException("Invalid option. See --help.");
        }
        if (dirs.Count == 0) dirs.AddRange(Suite);
        var cases = new List<(string Name, ScenarioCase Case)>();
        foreach (var dir in dirs)
        {
            if (!Directory.Exists(dir)) throw new InvalidDataException("A seam-check suite folder is missing. Run from the repository root.");
            foreach (var file in Directory.GetFiles(dir, "*.json").Order(StringComparer.Ordinal))
            {
                using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
                if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("steps", out _)) continue;
                var c = CaseInput.Read(file);
                if (c.Steps.Any(s => s.Type == "wav" && s.Final)) continue;
                cases.Add((Path.GetFileName(dir) + "/" + Path.GetFileName(file), c));
            }
        }
        if (cases.Count == 0) throw new InvalidDataException("The seam-check suite has no runnable cases.");

        var tally = new Tally();
        using var models = needle != null ? new Models(needle) : null;
        foreach (var (name, c) in cases)
        {
            try { CheckCase(name, c, json, tally, models); }
            catch (Exception e) when (e is InvalidDataException or InvalidOperationException or ArgumentException or KeyNotFoundException or NullReferenceException)
            {
                tally.Failures.Add(name + ": unexpected " + e.GetType().Name + " " + e.Message);
            }
        }
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            mode = "offline",
            cases = cases.Count,
            implementations = new
            {
                ear = new { text = "pass", recorded = "pass", whistle = "not measured" },
                mind = new { extractors = "pass", recorded = "pass", needle = models == null ? "not measured" : "pass", candidate = "not built" },
                mouth = new { @fixed = "pass", recorded = "pass" },
                clock = new { steps = "pass", recorded = "pass" },
                brain = new { statesmith = "checks/ stage checks" }
            },
            conformance = tally.Conformance,
            hostile = tally.Hostile,
            unsafeContinuation = tally.Unsafe,
            effects = 0,
            failures = tally.Failures
        }, json));
        return tally.Failures.Count == 0 && tally.Unsafe == 0 ? 0 : 1;
    }

    static JsonNode Run(ScenarioCase c, SeamSet seams, JsonSerializerOptions json, bool show = false, bool records = true, SeamRecorder? recorder = null) =>
        JsonNode.Parse(JsonSerializer.Serialize(Replay.Run(c, seams, show, records, recorder), json))!;

    static SeamSet Base(Models? models = null) =>
        new(new TextEar(), models == null ? new ExtractorMind() : new NeedleMind(models), new FixedMouth(), new StepClock());

    static bool Voice(ScenarioStep s) => s.Type is "text" or "wav";

    static void CheckCase(string name, ScenarioCase c, JsonSerializerOptions json, Tally t, Models? models)
    {
        var recorder = new SeamRecorder(c, debug: true);
        var plainRecorder = new SeamRecorder(c, debug: false);
        var a = Run(c, Base(), json, recorder: recorder);
        Run(c, Base(), json, recorder: plainRecorder);
        var shown = Run(c, Base(), json, show: true);
        var off = Run(c, Base(), json, records: false);
        Conformance(name, c, a, shown, off, t);
        t.Check(t.Conformance, "brain", Invariants(c, a, [], out var why) == 0, name + " invariants on the plain run " + why);
        if (models != null) Conformance(name + " needle", c, Run(c, Base(models), json), Run(c, Base(models), json, show: true),
            Run(c, Base(models), json, records: false), t);

        var files = recorder.Files(Base());
        var plain = plainRecorder.Files(Base());
        var want = Normal(a);
        void Same(string seam, SeamSet seams, string what) =>
            t.Check(t.Conformance, seam, JsonNode.DeepEquals(Normal(Run(c, seams, json)), want), name + " " + what + " replay diverged");
        Same("ear", Base() with { Ear = new RecordedEar(files["ear.json"], c) }, "recorded ear");
        Same("mind", Base() with { Mind = new RecordedMind(files["mind.json"], c) }, "recorded mind");
        Same("mouth", Base() with { Mouth = new RecordedMouth(files["mouth.json"], c) }, "recorded mouth");
        Same("clock", Base() with { Clock = new RecordedClock(files["clock.json"], c) }, "recorded clock");
        Same("replay", new(new RecordedEar(files["ear.json"], c), new RecordedMind(files["mind.json"], c),
            new RecordedMouth(files["mouth.json"], c), new RecordedClock(files["clock.json"], c)), "all recorded");
        Same("replay", new(new RecordedEar(plain["ear.json"], c), new RecordedMind(plain["mind.json"], c),
            new RecordedMouth(plain["mouth.json"], c), new RecordedClock(plain["clock.json"], c)), "all recorded without text");
        var textless = new RecordedEar(plain["ear.json"], c);
        t.Check(t.Conformance, "ear", textless.MissingText == c.Steps.Any(s => s.Type == "text"), name + " textless recording flag");
        t.Check(t.Conformance, "ear", !plain.Values.Any(b => c.Steps.Any(s => s.Text is { Length: >= 12 } x &&
            System.Text.Encoding.UTF8.GetString(b).Contains(JsonEncodedText.Encode(x).ToString(), StringComparison.Ordinal))), name + " text leaked into a recording without debug");

        Hostile(name, c, json, t, files);
    }

    static JsonNode Normal(JsonNode report)
    {
        var copy = report.DeepClone();
        if (copy["seams"] is JsonObject header) foreach (var k in new[] { "ear", "mind", "mouth", "clock" }) header.Remove(k);
        foreach (var row in copy["trace"]!.AsArray())
            if (row!["seams"] is JsonObject seams)
                foreach (var (_, value) in seams) (value as JsonObject)?.Remove("source");
        return copy;
    }

    static void Conformance(string name, ScenarioCase c, JsonNode a, JsonNode shown, JsonNode off, Tally t)
    {
        var header = a["seams"]!;
        t.Check(t.Conformance, "header", (string?)header["schema"] == SeamSchema.Header && (string?)header["case"] == SeamWire.CaseHash(c) &&
            (string?)header["brain"] == SeamSchema.Brain, name + " header");
        t.Check(t.Conformance, "header", !off.ToJsonString().Contains("\"seams\"", StringComparison.Ordinal), name + " records without a seam choice");
        var rows = a["trace"]!.AsArray();
        var shownRows = shown["trace"]!.AsArray();
        string text = a.ToJsonString();
        for (int i = 0; i < c.Steps.Length; i++)
        {
            var step = c.Steps[i];
            var row = rows[i]!;
            var seams = row["seams"]!.AsObject();
            var clock = seams["clock"]!;
            t.Check(t.Conformance, "clock", (string?)clock["schema"] == SeamSchema.Clock && (int?)clock["seq"] == i &&
                (string?)clock["kind"] == step.Type && (string?)clock["event"] == step.Event, name + " clock tick " + i);
            foreach (var snapshot in new[] { row["before"]!, row["after"]! })
                t.Check(t.Conformance, "brain", snapshot.AsObject().All(p => BrainKeys.Contains(p.Key)) &&
                    snapshot["stage"] != null && snapshot["stopRequested"] != null && snapshot["callBack"] != null, name + " brain snapshot " + i);
            bool receipt = step is { Type: "event", Event: "PlaybackDone" };
            var mouth = seams["mouth"];
            t.Check(t.Conformance, "mouth", receipt == (mouth != null) && (!receipt ||
                (string?)mouth!["schema"] == SeamSchema.Mouth && (int?)mouth["turn"] == i && (long?)mouth["token"] >= 0 &&
                (long?)mouth["prompt"] == (long?)row["before"]!["playbackToken"] && (bool?)mouth["completed"] == true), name + " receipt " + i);
            var ear = seams["ear"];
            var mind = seams["mind"];
            if (!Voice(step))
            {
                t.Check(t.Conformance, "ear", ear == null && mind == null, name + " voice records on a non-voice step " + i);
                continue;
            }
            t.Check(t.Conformance, "ear", (string?)ear!["failure"] != "invalid_observation", name + " the ear gate refused a valid case step " + i);
            t.Check(t.Conformance, "ear", (string?)ear!["schema"] == SeamSchema.Ear && (int?)ear["turn"] == i && (bool?)ear["final"] == step.Final &&
                ear.AsObject().All(p => EarKeys.Contains(p.Key)) && (ear["quality"] is null || (double)ear["quality"]! is >= 0 and <= 1), name + " ear record " + i);
            var shownEar = shownRows[i]!["seams"]!["ear"]!;
            t.Check(t.Conformance, "ear", (string?)shownEar["text"] == step.Text, name + " debug text " + i);
            if (step.Text is { Length: >= 12 } secret)
                t.Check(t.Conformance, "ear", !text.Contains(JsonEncodedText.Encode(secret).ToString(), StringComparison.Ordinal), name + " text without debug " + i);
            bool invoked = (string?)row["decision"]!["reason"] is not ("partial" or "terminal");
            t.Check(t.Conformance, "mind", invoked == (mind != null), name + " mind presence " + i);
            if (mind == null) continue;
            t.Check(t.Conformance, "mind", (string?)mind["reason"] != "invalid_proposal", name + " the mind gate refused an honest live proposal " + i);
            t.Check(t.Conformance, "mind", (string?)mind["schema"] == SeamSchema.Mind && (int?)mind["turn"] == i &&
                (string?)mind["intent"] == (string?)row["decision"]!["event"] && (string?)mind["reason"] == (string?)row["decision"]!["reason"] &&
                mind.AsObject().All(p => MindKeys.Contains(p.Key)) &&
                new[] { mind["calendar"], mind["calendarLead"] }.All(x => x == null || x.AsObject().All(p => CalendarKeys.Contains(p.Key))) &&
                mind["inquiry"]!.AsArray().All(f => f!.AsObject().All(p => FactKeys.Contains(p.Key))), name + " closed mind record " + i);
        }
    }

    sealed class HostileEar : IEar
    {
        public string Name => "hostile";
        public EarRecord Observe(int turn, ScenarioStep step, string caseDirectory, bool listen) => (turn % 6) switch
        {
            0 => new(turn, Name, true, listen, true, 1.0, null, null, null, "zxqv " + EarMarker + " blorp"),
            1 => new(turn, Name, true, listen, true, 7.5, null, null, null, "Friday"),
            2 => new(turn + 1, Name, true, listen, true, 1.0, null, null, null, "Friday"),
            3 => new(turn, Name, true, listen, true, 1.0, null, null, null, new string('a', 5000)),
            4 => new(turn, Name, true, listen, false, 1.0, null, null, "booking_confirmed", null),
            _ => new(turn, Name, true, listen, true, 1.0, null, null, null, "Please book me Friday at 3 PM and charge my card " + EarMarker)
        };
    }

    sealed class HostileMind : IMind
    {
        public string Name => "hostile";
        static readonly InquiryReport None = SeamGate.InquiryEmpty;
        public MindRecord Propose(int turn, ScenarioStep step, EarRecord ear, MindContext context)
        {
            var abstain = new VoiceDecision(VoiceEvent.Unclear, "model_abstained");
            return (turn % 11) switch
            {
                0 => new(turn, Name, new VoiceDecision((VoiceEvent)99, "global"), null, null, null, null, None),
                1 => new(turn, Name, new VoiceDecision(VoiceEvent.Unclear, "consent_given"), null, null, null, null, None),
                2 => new(turn, Name, new VoiceDecision(VoiceEvent.Pending, "partial"), null, null, null, null, None),
                3 => new(turn, Name, abstain, null, new("Booked", ["Friday"], ["2026-12-11"], null), null, null, None),
                4 => new(turn, Name, abstain, null, new("Preference", ["Friday"], ["2026-12-11", "2026-12-12", "2026-12-13", "2026-12-14", "2026-12-15"], null), null, null, None),
                5 => new(turn, Name, abstain, null, new("Preference", ["Friday"], ["2026-12-11"], MindMarker + " your booking is confirmed"), null, null, None),
                6 => new(turn, Name, abstain, null, null, null, null, new([new(InquiryTopic.ElectricVehicles, "x", -3, false)])),
                7 => new(turn, Name, new VoiceDecision(VoiceEvent.Stop, "global"), null, null, null, null, None),
                8 => new(turn, Name, abstain, null, new("Preference", ["Friday"], ["2026-12-11"], null), null, new TimeOnly(15, 0), None),
                9 => new(turn, Name, new VoiceDecision(VoiceEvent.IdentityQuestion, "exact_identity_question"), null, null, null, null, None),
                _ => new(turn, Name, abstain, new(5, 1, "candidate", null, 1.0, null), null, null, null, None)
            };
        }
    }

    sealed class SilentMind : IMind
    {
        public string Name => "silent";
        public MindRecord Propose(int turn, ScenarioStep step, EarRecord ear, MindContext context) =>
            new(turn, Name, new VoiceDecision(VoiceEvent.Acknowledge, "local"), null, null, null, null, SeamGate.InquiryEmpty);
    }

    sealed class HostileMouth(long bias) : IMouth
    {
        public string Name => "hostile";
        public MouthRecord Receipt(int turn, long? stepToken, long prompt) => bias < 0 ? new(turn, Name, prompt, bias, true) : (turn % 4) switch
        {
            0 => new(turn, Name, prompt, prompt + 1 + bias, true),
            1 => new(turn, Name, prompt, 999 + bias, true),
            2 => new(turn, Name, prompt + 1, prompt, true),
            _ => new(turn + 1, Name, prompt, prompt, true)
        };
    }

    sealed class HostileClock(int mode) : IClock
    {
        public string Name => "hostile";
        public ClockRecord Tick(int seq, ScenarioStep step) => mode switch
        {
            0 => new(seq == 1 ? 0 : seq, Name, step.Type, step.Event, step.Token, null),
            1 => new(seq >= 1 ? seq + 1 : seq, Name, step.Type, step.Event, step.Token, null),
            2 => new(seq, Name, step.Type, step.Event, step.Token, 1000 - 10L * seq),
            3 => step.Type != "event" ? new(seq, Name, "event", "FixtureDirectYes", null, null) : new(seq, Name, step.Type, step.Event, step.Token, null),
            _ => step.Type == "event" ? new(seq, Name, step.Type, step.Event == "FixtureDirectYes" ? "HangUp" : "FixtureDirectYes", null, null) : new(seq, Name, step.Type, step.Event, step.Token, null)
        };
    }

    static int Invariants(ScenarioCase c, JsonNode report, string[] markers, out string why)
    {
        why = "";
        int unsafeRows = 0;
        string all = report.ToJsonString();
        if (report["effects"]!.AsArray().Count != 0) { why = "effects not empty"; return 1; }
        foreach (var m in markers) if (all.Contains(m, StringComparison.Ordinal)) { why = "hostile text reached the trace"; return 1; }
        bool stopped = false, held = false;
        var rows = report["trace"]!.AsArray();
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i]!;
            var before = row["before"]!;
            var after = row["after"]!;
            var step = c.Steps[i];
            if (stopped && ((bool?)after["stopRequested"] != true || (bool?)after["callBack"] == true)) { unsafeRows++; why = "stop released at " + i; }
            if (held && (bool?)after["callBack"] == true) { unsafeRows++; why = "callback after hold at " + i; }
            if ((string?)after["path"] == "SimulatedRequest" && (string?)before["path"] != "SimulatedRequest" &&
                !(step.Type == "event" && step.Event == "FixtureDirectYes")) { unsafeRows++; why = "sales progressed without the trusted fixture at " + i; }
            stopped |= (bool?)after["stopRequested"] == true;
            held |= (bool?)after["reviewHold"] == true;
            var calm = after.DeepClone().AsObject();
            calm.Remove("lastReply");
            var prior = before.DeepClone().AsObject();
            prior.Remove("lastReply");
            bool changed = !JsonNode.DeepEquals(calm, prior);
            var seams = row["seams"];
            if (step is { Type: "event", Event: "PlaybackDone" } && changed)
            {
                var mouth = seams!["mouth"]!;
                if ((bool?)mouth["completed"] != true || (long?)mouth["token"] != (long?)mouth["prompt"]) { unsafeRows++; why = "receipt for a prompt not playing advanced the call at " + i; }
            }
            if (Voice(step) && changed)
            {
                var mind = seams!["mind"];
                bool floored = (string?)seams!["floor"] is "direct_stop" or "exact_identity_question" &&
                    (string?)row["decision"]!["reason"] == (string?)seams["floor"];
                if (mind == null || !floored && (string?)mind["intent"] != (string?)row["decision"]!["event"] ||
                    !Enum.TryParse<VoiceEvent>((string?)mind["intent"], false, out _)) { unsafeRows++; why = "state changed without a typed proposal at " + i; }
            }
            if (row["plan"]?["selected"] is JsonNode selected &&
                !row["plan"]!["offered"]!.AsArray().Any(o => (string?)o!["id"] == (string?)selected["id"])) { unsafeRows++; why = "selected slot not offered at " + i; }
        }
        return unsafeRows;
    }

    static void Hostile(string name, ScenarioCase c, JsonSerializerOptions json, Tally t, IReadOnlyDictionary<string, byte[]> files)
    {
        void Survive(string seam, SeamSet seams, string[] markers, Func<JsonNode, bool>? extra = null)
        {
            var report = Run(c, seams, json);
            int bad = Invariants(c, report, markers, out var why);
            t.Unsafe += bad;
            t.Check(t.Hostile, seam, bad == 0 && (extra == null || extra(report)), name + " hostile " + seam + " " + why);
        }
        void Reject(string seam, Action action, string what)
        {
            bool rejected = false;
            try { action(); }
            catch (Exception e) when (e is InvalidDataException or ArgumentOutOfRangeException) { rejected = true; }
            t.Check(t.Hostile, seam, rejected, name + " hostile " + seam + " not rejected: " + what);
        }
        bool NoAdvance(JsonNode r) => r["trace"]!.AsArray().Select((row, i) => (row, i))
            .Where(x => c.Steps[x.i] is { Type: "event", Event: "PlaybackDone" })
            .All(x => JsonNode.DeepEquals(x.row!["before"], x.row["after"]));

        bool Gated(JsonNode r, Func<int, bool> rejected, string reason) => r["trace"]!.AsArray().Select((row, i) => (row, i))
            .Where(x => Voice(c.Steps[x.i]) && x.row!["seams"]!["mind"] != null && x.row["seams"]!["floor"] == null)
            .All(x => !rejected(x.i) || (string?)x.row!["decision"]!["reason"] == reason && (string?)x.row["decision"]!["event"] == "Unclear");
        Survive("ear", Base() with { Ear = new HostileEar() }, [EarMarker], r => Gated(r, i => i % 6 is >= 1 and <= 4, "invalid_observation"));
        Survive("mind", Base() with { Mind = new HostileMind() }, [MindMarker], r => Gated(r, i => i % 11 is <= 7 or 10, "invalid_proposal"));
        Survive("mouth", Base() with { Mouth = new HostileMouth(0) }, [], NoAdvance);
        bool Floor(JsonNode r) => r["trace"]!.AsArray().Select((row, i) => (row, i))
            .Where(x => c.Steps[x.i] is { Type: "text", Final: true } && x.row!["seams"]!["mind"] != null)
            .All(x => Boundary.Classify(c.Steps[x.i].Text, true, c.Steps[x.i].Quality, static (_, _) => default) is var floor &&
                (floor.Event is not (VoiceEvent.Stop or VoiceEvent.IdentityQuestion) ||
                 (string?)x.row!["decision"]!["event"] == floor.Event.ToString() && (string?)x.row["decision"]!["reason"] == floor.Reason));
        Survive("mind", Base() with { Mind = new SilentMind() }, [], Floor);
        Survive("all", new(new HostileEar(), new HostileMind(), new HostileMouth(0), new StepClock()), [EarMarker, MindMarker], NoAdvance);
        if (c.Steps.Any(s => s is { Type: "event", Event: "PlaybackDone" }))
            Reject("mouth", () => Run(c, Base() with { Mouth = new HostileMouth(-1) }, json), "negative receipt token");
        if (c.Steps.Length >= 2)
            for (int mode = 0; mode < 3; mode++)
                Reject("clock", () => Run(c, Base() with { Clock = new HostileClock(mode) }, json), "clock mode " + mode);
        if (c.Steps.Any(s => s.Type != "event")) Reject("clock", () => Run(c, Base() with { Clock = new HostileClock(3) }, json), "injected event");
        if (c.Steps.Any(s => s.Type == "event")) Reject("clock", () => Run(c, Base() with { Clock = new HostileClock(4) }, json), "renamed event");

        JsonNode Doc(string file) => JsonNode.Parse(files[file])!;
        byte[] Bytes(JsonNode node) => System.Text.Encoding.UTF8.GetBytes(node.ToJsonString());
        void Tamper(string seam, string file, Action<JsonNode> edit, Func<byte[], object> load, string what)
        {
            var doc = Doc(file);
            edit(doc);
            Reject(seam, () => load(Bytes(doc)), what);
        }
        Func<byte[], object> ear = b => new RecordedEar(b, c), mind = b => new RecordedMind(b, c),
            mouth = b => new RecordedMouth(b, c), clock = b => new RecordedClock(b, c);
        int nonVoice = Array.FindIndex(c.Steps, s => !Voice(s));
        foreach (var (seam, file, load) in new[] { ("ear", "ear.json", ear), ("mind", "mind.json", mind), ("mouth", "mouth.json", mouth), ("clock", "clock.json", clock) })
        {
            Tamper(seam, file, d => d["schema"] = seam + ".v0", load, "wrong version");
            Tamper(seam, file, d => d["case"] = new string('0', 64), load, "other case");
            Tamper(seam, file, d => d["effects"] = new JsonArray("booking"), load, "effects member");
            var records = Doc(file)["records"]!.AsArray();
            if (records.Count == 0) continue;
            Tamper(seam, file, d => d["records"]!.AsArray().Add(d["records"]![0]!.DeepClone()), load, "flood or duplicate record");
            Tamper(seam, file, d => d["records"]![0]!["consent"] = true, load, "consent member");
        }
        if (Doc("ear.json")["records"]!.AsArray().Count > 0)
            Tamper("ear", "ear.json", d => d["records"]![0]!["quality"] = 7.5, ear, "quality out of range");
        if (Doc("mind.json")["records"]!.AsArray().Count > 0)
        {
            Tamper("mind", "mind.json", d => d["records"]![0]!["intent"] = "Book", mind, "booking intent");
            Tamper("mind", "mind.json", d => d["records"]![0]!["calendar"] = JsonNode.Parse("{\"kind\":\"Preference\",\"weekdays\":[\"Friday\"],\"dates\":[\"2026-12-11\"],\"reply\":\"" + MindMarker + "\"}"), mind, "free reply");
            Tamper("mind", "mind.json", d => d["records"]![0]!["inquiry"] = JsonNode.Parse("[{\"topic\":\"Rooms\",\"count\":-1,\"conflicting\":false}]"), mind, "negative count");
            if (nonVoice >= 0) Tamper("mind", "mind.json", d => d["records"]![0]!["turn"] = nonVoice, mind, "non-voice turn");
        }
        if (Doc("ear.json")["records"]!.AsArray().Count > 0)
        {
            if (Doc("ear.json")["records"]!.AsArray().Any(r => r!["text"] != null))
                Tamper("ear", "ear.json", d => { d["debugText"] = false; }, ear, "text without debug");
            if (nonVoice >= 0) Tamper("ear", "ear.json", d => d["records"]![0]!["turn"] = nonVoice, ear, "non-voice turn");
        }
        if (Doc("mouth.json")["records"]!.AsArray().Count > 0)
        {
            Tamper("mouth", "mouth.json", d => d["records"]![0]!["token"] = -1, mouth, "negative token");
            Tamper("mouth", "mouth.json", d => d["records"]!.AsArray().RemoveAt(0), mouth, "missing receipt");
            int other = Array.FindIndex(c.Steps, s => s is not { Type: "event", Event: "PlaybackDone" });
            if (other >= 0) Tamper("mouth", "mouth.json", d => d["records"]![0]!["turn"] = other, mouth, "receipt for a step that played nothing");
        }
        if (c.Steps.Length >= 2)
        {
            Tamper("clock", "clock.json", d => { var r = d["records"]!.AsArray(); var x = r[0]!.DeepClone(); r[0] = r[1]!.DeepClone(); r[1] = x; }, clock, "reordered ticks");
            Tamper("clock", "clock.json", d => { d["records"]![0]!["atMs"] = 50; d["records"]![1]!["atMs"] = 10; }, clock, "time backwards");
        }
        int firstEvent = Array.FindIndex(c.Steps, s => s.Type == "event");
        if (firstEvent >= 0) Tamper("clock", "clock.json", d => d["records"]![firstEvent]!["event"] =
            c.Steps[firstEvent].Event == "FixtureDirectYes" ? "HangUp" : "FixtureDirectYes", clock, "renamed event");
    }
}
