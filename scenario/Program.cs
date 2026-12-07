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
    Console.WriteLine("ScenarioCli states | calendar-checks | host-checks | plan-checks | inquiry-checks | seam-checks [--mind extractors|needle|candidate:<file>] [--needle <model>] [--suite <dir>] | seam-bench [--mind extractors|needle|candidate:<file>] [--needle <model>] [--suite <dir>] | case-hash --case <file|-> | run --case <file|-> [--needle <model>] [--whistle <model>] [--show-input] [--ear whistle|text|recorded:<file>] [--mind needle|extractors|candidate:<file>|recorded:<file>] [--mouth fixed|recorded:<file>] [--clock steps|recorded:<file>] [--record <dir>]");
    return 0;
}

try
{
    if (args[0] == "seam-checks") return SeamChecks.Run(args[1..], json);
    if (args[0] == "seam-bench") return SeamChecks.Bench(args[1..], json);
    if (args is ["case-hash", "--case", var hashed])
    {
        Emit(new { mode = "offline", @case = SeamWire.CaseHash(CaseInput.Read(hashed)) });
        return 0;
    }
    if (args[0] != "run") throw new InvalidDataException("Unknown command.");
    var options = Options(args[1..]);
    var input = CaseInput.Read(options.GetValueOrDefault("--case") ?? throw new InvalidDataException("Missing --case."));
    if (!ScenarioHost.Starts.Contains(input.Start, StringComparer.Ordinal))
        throw new InvalidDataException("Unknown start. Use states for the supported seeds.");
    if (input.Steps.Any(s => s.Type == "event" && !ScenarioHost.Events.Contains(s.Event, StringComparer.Ordinal)))
        throw new InvalidDataException("Unknown event. Use states for the supported events.");

    bool showInput = options.ContainsKey("--show-input");
    string record = options.GetValueOrDefault("--record");
    SeamChoice Choice(string seam, string fallback, string fromCase) =>
        options.TryGetValue("--" + seam, out var flag) ? SeamChoice.Parse(seam, flag, null)
        : fromCase != null ? SeamChoice.Parse(seam, fromCase, input.Directory) : SeamChoice.Parse(seam, fallback, null);
    var earChoice = Choice("ear", "whistle", input.Seams?.Ear);
    var mindChoice = Choice("mind", "needle", input.Seams?.Mind);
    var mouthChoice = Choice("mouth", "fixed", input.Seams?.Mouth);
    var clockChoice = Choice("clock", "steps", input.Seams?.Clock);
    bool records = record != null || input.Seams != null || options.Keys.Any(k => k is "--ear" or "--mind" or "--mouth" or "--clock");

    bool speech = input.Steps.Any(s => s.Type == "wav" && s.Final);
    bool model = speech || input.Steps.Any(s => s.Type == "text" && s.Final);
    if (earChoice.Kind == "text" && speech)
        throw new InvalidDataException("--ear text cannot read final WAV steps. Use --ear whistle or --ear recorded:<file>.");
    string needle = options.GetValueOrDefault("--needle"), whistle = options.GetValueOrDefault("--whistle");
    bool needNeedle = model && mindChoice.Kind == "needle", needWhistle = speech && earChoice.Kind == "whistle";
    if (needNeedle && needle == null) throw new InvalidDataException("Final text and WAV steps require --needle.");
    if (needWhistle && whistle == null) throw new InvalidDataException("Final WAV steps also require --whistle.");

    using var models = needNeedle || needWhistle ? new Models(needNeedle ? needle : null, needWhistle ? whistle : null) : null;
    var seams = SeamFactory.Build(input, earChoice, mindChoice, mouthChoice, clockChoice, models);
    if (seams.Ear is RecordedEar { MissingText: true } && seams.Mind is LiveMind && model)
        throw new InvalidDataException("The recorded ear has no text. Record it with --show-input, or replay a recorded mind.");
    var recorder = record != null ? new SeamRecorder(input, showInput) : null;
    var report = Replay.Run(input, seams, showInput, records, recorder);
    if (recorder != null)
    {
        Directory.CreateDirectory(record);
        foreach (var (name, bytes) in recorder.Files(seams)) File.WriteAllBytes(Path.Combine(record, name), bytes);
    }
    Emit(report);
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
        if (key is not ("--case" or "--needle" or "--whistle" or "--ear" or "--mind" or "--mouth" or "--clock" or "--record") || i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
            throw new InvalidDataException("Invalid option. See --help.");
        if (!values.TryAdd(key, args[++i])) throw new InvalidDataException("Duplicate option.");
    }
    return values;
}
