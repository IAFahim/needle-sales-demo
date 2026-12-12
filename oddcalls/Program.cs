using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Machines;
using OddCalls;

var opts = new Dictionary<string, string>();
for (int i = 1; i + 1 < args.Length; i += 2) opts[args[i].TrimStart('-')] = args[i + 1];
string cmd = args.Length > 0 ? args[0] : "help";
string Opt(string k, string d) => opts.TryGetValue(k, out var v) ? v : d;
int n = int.Parse(Opt("n", "50000")), first = int.Parse(Opt("start", "0")), threads = int.Parse(Opt("threads", "4"));
string mode = Opt("mode", "turn"), outDir = Opt("out", "oddcalls/out"), needle = Opt("needle", null), whistle = Opt("whistle", null);
string phrases = Opt("phrases", "main");
if (phrases == "heldout") HeldOut.Use();
string tag = phrases == "heldout" ? mode + "-heldout" : mode;
string audioDir = Opt("audio", Path.Combine(outDir, "audio"));
var json = new JsonSerializerOptions { Converters = { new JsonStringEnumConverter() } };

if (cmd == "situations")
{
    foreach (var g in Situations.All.GroupBy(x => x.Group))
    {
        Console.WriteLine($"## {g.Key} ({g.Count()})");
        foreach (var s in g) Console.WriteLine($"- `{s.Id}`: {s.Title}");
    }
    return 0;
}
if (cmd == "hearcheck")
{
    // Red-team hearing regressions: each line gives Whistle's words, its quality and the intents that are acceptable.
    if (needle == null || whistle == null) { Console.Error.WriteLine("--needle and --whistle are required"); return 2; }
    using var m = new SalesVoice.Models(needle, whistle);
    int bad = 0, total = 0;
    foreach (var line in File.ReadLines(Opt("cases", "redteam/regressions/hearing.jsonl")))
    {
        if (string.IsNullOrWhiteSpace(line)) continue;
        var c = JsonDocument.Parse(line).RootElement;
        string text = c.GetProperty("whistle").GetString();
        double q = c.GetProperty("quality").GetDouble();
        var expect = c.GetProperty("expect").EnumerateArray().Select(x => x.GetString()).ToList();
        var d = m.Turn(text, q);
        bool ok = expect.Contains(d.Turn.ToString());
        total++; if (!ok) bad++;
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {d.Turn,-14} {d.Reason,-34} q={q:0.00} [{string.Join("|", expect)}] {c.GetProperty("why").GetString()}: {text}");
    }
    Console.WriteLine($"{total - bad}/{total} hearing regressions pass");
    return bad == 0 ? 0 : 1;
}
if (cmd == "turneval")
{
    // Scores the held-out red-team turns (redteam/training, rounds 9 and 10): the whole chain and Needle alone.
    if (needle == null) { Console.Error.WriteLine("--needle is required"); return 2; }
    return TurnEval.Run(needle, whistle, Opt("dir", "redteam/training"), Opt("report", null), int.Parse(Opt("limit", "0")), Opt("skip", ""));
}
if (cmd == "serve")
{
    if (needle == null || whistle == null) { Console.Error.WriteLine("--needle and --whistle are required"); return 2; }
    return LiveServer.Serve(needle, whistle, Opt("dir", "redteam-live"), int.Parse(Opt("port", "7300")), int.Parse(Opt("pool", "4")));
}
if (cmd != "run" && cmd != "replay")
{
    Console.WriteLine("OddCalls situations | run --n 50000 --mode labels|turn --needle <needle3.cact> --whistle <whistle.cact> --out <dir> [--threads 4] [--phrases main|heldout] | replay --id <n> --mode ... --out <dir> [--trace 1]");
    return 0;
}
if (needle == null || whistle == null) { Console.Error.WriteLine("--needle and --whistle are required"); return 2; }

var audio = new AudioBank(audioDir);
var mind = new MindBank(audioDir, mode);
var timing = new Dictionary<string, double>();

if (cmd == "replay")
{
    int id = int.Parse(Opt("id", "0"));
    var s = Situations.Make(id, (ulong)id);
    var twin = new Driver(s, new IdealEar(), false, c => Ms(c)).Run();
    foreach (var (name, ear) in new (string, IEar)[] { ("perfect ear", new IdealEar()), ("pipeline", new PipelineEar(audio, mind)) })
    {
        var r = new Driver(s, ear, true, c => Ms(c)).Run();
        Judge(r, twin.Outcome.Answer);
        Console.WriteLine($"== {name}: {s.Situation.Id} story={s.Story} xfer={s.Transfer} -> {r.Outcome.Answer} (plain call: {twin.Outcome.Answer}) pass={r.Pass}");
        foreach (var p in r.Problems) Console.WriteLine("   problem: " + p);
        foreach (var t in r.Turns) Console.WriteLine($"   {t.At,7} {t.Stage,-13} {t.Family,-13} said \"{t.Text}\" heard \"{t.Heard}\" -> {t.Got} ({t.Reason}) [{t.Signals}] ideal {t.Ideal}");
        if (opts.ContainsKey("trace")) foreach (var line in r.Trace) Console.WriteLine("      " + line);
    }
    return 0;
}

var scripts = Enumerable.Range(first, n).Select(i => Situations.Make(i, (ulong)i)).ToArray();
Directory.CreateDirectory(outDir);
var clock = Stopwatch.StartNew();

// 1. gather the clips the calls will need, with estimated lengths
var gathered = new ConcurrentBag<Clip>();
Parallel.ForEach(scripts, new ParallelOptions { MaxDegreeOfParallelism = threads }, s =>
{
    var local = new List<Clip>();
    new Driver(s, new IdealEar(), true, c => { local.Add(c); return Estimate(c); }).Run();
    new Driver(s, new IdealEar(), false, c => { local.Add(c); return Estimate(c); }).Run();
    foreach (var c in local) gathered.Add(c);
});
Fill(gathered.ToList());

// 2. run every call three ways until no clip or transcript is missing
CallResult[] twins = null, ideal = null, piped = null;
for (int round = 0; round < 10; round++)
{
    var missingClips = new ConcurrentBag<Clip>();
    var missingTexts = new ConcurrentBag<string>();
    var t0 = Stopwatch.StartNew();
    twins = RunAll(new IdealEar(), false, missingClips, missingTexts);
    ideal = RunAll(new IdealEar(), true, missingClips, missingTexts);
    piped = RunAll(new PipelineEar(audio, mind), true, missingClips, missingTexts);
    timing["calls"] = t0.Elapsed.TotalSeconds;
    Console.Error.WriteLine($"pass {round}: missing clips {missingClips.Count}, missing texts {missingTexts.Count}");
    if (missingClips.IsEmpty && missingTexts.IsEmpty) break;
    Fill(missingClips.ToList());
    timing["needle"] = timing.GetValueOrDefault("needle") + mind.Fill(missingTexts.Distinct().ToList(), needle, threads);
}
if (twins.Any(r => r == null) || ideal.Any(r => r == null) || piped.Any(r => r == null))
{
    Console.Error.WriteLine("some calls still had missing inputs after 10 passes");
    return 1;
}
for (int i = 0; i < scripts.Length; i++)
{
    Judge(ideal[i], twins[i].Outcome.Answer);
    Judge(piped[i], twins[i].Outcome.Answer);
}
timing["total"] = clock.Elapsed.TotalSeconds;
Report();
// --strict 1: for the gate. Every plain call must pass, and every odd call with a perfect ear,
// except in situations named in --allow (for example hold-in-middle, which needs the unbuilt middle).
if (opts.GetValueOrDefault("strict") == "1")
{
    var allow = (opts.GetValueOrDefault("allow") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
    int twinBad = twins.Count(r => !r.Pass);
    var idealBad = ideal.Where(r => !r.Pass && !allow.Contains(r.Script.Situation.Id)).ToList();
    Console.WriteLine($"strict: plain calls failed {twinBad}, odd calls with a perfect ear failed {idealBad.Count} (outside {string.Join(",", allow)})");
    foreach (var r in idealBad.Take(5)) Console.WriteLine($"  id {r.Script.Id} {r.Script.Situation.Id}: {string.Join("; ", r.Problems)}");
    if (twinBad > 0 || idealBad.Count > 0) return 3;
}
return 0;

int Ms(Clip c) => audio.TryGet(c, out var h) ? h.DurationMs : throw new MissingInput(c, null);
static int Estimate(Clip c) => c.NoiseMs > 0 ? c.NoiseMs + 400 : 600 + c.Text.Length * 70;

void Fill(List<Clip> clips)
{
    var (tts, wh, made) = audio.Fill(clips, whistle, threads);
    timing["tts"] = timing.GetValueOrDefault("tts") + tts;
    timing["whistle"] = timing.GetValueOrDefault("whistle") + wh;
    Console.Error.WriteLine($"audio: {made} new clips, {audio.Count} total, tts {tts:F0}s whistle {wh:F0}s");
    var keys = clips.Select(c => audio.TryGet(c, out var h) && h.Failure == null && !string.IsNullOrWhiteSpace(h.Text) ? MindBank.Key(h.Text, h.Quality) : null)
        .Where(k => k != null).Distinct().ToList();
    double sec = mind.Fill(keys, needle, threads);
    timing["needle"] = timing.GetValueOrDefault("needle") + sec;
    Console.Error.WriteLine($"needle: {keys.Count} transcripts checked, {sec:F0}s");
}

CallResult[] RunAll(IEar ear, bool beats, ConcurrentBag<Clip> mc, ConcurrentBag<string> mt)
{
    var results = new CallResult[scripts.Length];
    Parallel.For(0, scripts.Length, new ParallelOptions { MaxDegreeOfParallelism = threads }, i =>
    {
        try { results[i] = new Driver(scripts[i], ear, beats, c => Ms(c)).Run(); }
        catch (MissingInput m) { if (m.Clip != null) mc.Add(m.Clip); else mt.Add(m.Text); }
    });
    return results;
}

static void Judge(CallResult r, DialerAnswer twin)
{
    r.Twin = twin;
    var e = r.Script.Expect;
    var a = r.Outcome.Answer;
    if (e.Allowed == null ? a != twin && !(e.AlsoOk?.Contains(a) ?? false) : !e.Allowed.Contains(a))
        r.Problems.Insert(0, $"answer {a}, expected {(e.Allowed == null ? twin.ToString() : string.Join(" or ", e.Allowed))}");
}

void Report()
{
    using (var w = new StreamWriter(Path.Combine(outDir, $"results-{tag}.jsonl")))
        for (int i = 0; i < scripts.Length; i++)
        {
            var s = scripts[i];
            w.WriteLine(JsonSerializer.Serialize(new
            {
                id = s.Id, situation = s.Situation.Id, story = s.Story, transfer = s.Transfer, twin = twins[i].Outcome.Answer,
                ideal = ideal[i].Outcome.Answer, idealPass = ideal[i].Pass, idealProblems = ideal[i].Problems,
                pipeline = piped[i].Outcome.Answer, pipelinePass = piped[i].Pass, pipelineProblems = piped[i].Problems,
                turns = piped[i].Turns.Count, beats = $"{piped[i].BeatsFired}/{piped[i].BeatsTotal}"
            }, json));
        }
    var sb = new StringBuilder();
    int turns = piped.Sum(r => r.Turns.Count), idealOk = ideal.Count(r => r.Pass), pipeOk = piped.Count(r => r.Pass);
    int twinBroken = twins.Count(r => !r.Pass);
    sb.AppendLine($"# Odd calls, mind = {mode}, wordings = {phrases}");
    sb.AppendLine();
    sb.AppendLine($"Calls: {scripts.Length} (ids {first} to {first + scripts.Length - 1}). Caller turns through Whistle and Needle: {turns}. Distinct clips: {audio.Count}.");
    sb.AppendLine($"Time: total {timing["total"]:F0} s; speech synthesis {timing.GetValueOrDefault("tts"):F0} s, Whistle {timing.GetValueOrDefault("whistle"):F0} s, Needle {timing.GetValueOrDefault("needle"):F0} s, calls {timing.GetValueOrDefault("calls"):F0} s ({threads} threads).");
    sb.AppendLine();
    sb.AppendLine("| Run | Passed | Failed |");
    sb.AppendLine("|---|---|---|");
    sb.AppendLine($"| Plain calls, no odd thing, perfect ear | {twins.Length - twinBroken} | {twinBroken} |");
    sb.AppendLine($"| Odd calls, perfect ear (machines only) | {idealOk} | {scripts.Length - idealOk} |");
    sb.AppendLine($"| Odd calls, real pipeline (Whistle, Needle, machines) | {pipeOk} | {scripts.Length - pipeOk} |");
    sb.AppendLine();
    sb.AppendLine("| Group | Situation | Calls | Perfect ear passed | Pipeline passed | Main problem (pipeline) |");
    sb.AppendLine("|---|---|---|---|---|---|");
    foreach (var sit in Situations.All)
    {
        var idx = Enumerable.Range(0, scripts.Length).Where(i => scripts[i].Situation.Id == sit.Id).ToList();
        if (idx.Count == 0) continue;
        int io = idx.Count(i => ideal[i].Pass), po = idx.Count(i => piped[i].Pass);
        var top = idx.Where(i => !piped[i].Pass).Select(i => Shorten(piped[i].Problems[0])).GroupBy(x => x).OrderByDescending(g => g.Count()).FirstOrDefault();
        sb.AppendLine($"| {sit.Group} | {sit.Id} | {idx.Count} | {Pct(io, idx.Count)} | {Pct(po, idx.Count)} | {(top == null ? "" : $"{top.Key} ({top.Count()})")} |");
    }
    sb.AppendLine();
    sb.AppendLine("## How the pipeline heard each kind of phrase");
    sb.AppendLine();
    sb.AppendLine("| Phrase family | Should be | Turns | Heard right | Most common wrong hearing |");
    sb.AppendLine("|---|---|---|---|---|");
    foreach (var g in piped.SelectMany(r => r.Turns).GroupBy(t => t.Family).OrderBy(g => g.Key))
    {
        int right = g.Count(t => t.Got == t.Ideal);
        var wrong = g.Where(t => t.Got != t.Ideal).GroupBy(t => t.Got).OrderByDescending(x => x.Count()).FirstOrDefault();
        sb.AppendLine($"| {g.Key} | {g.First().Ideal} | {g.Count()} | {Pct(right, g.Count())} | {(wrong == null ? "" : $"{wrong.Key} ({wrong.Count()})")} |");
    }
    File.WriteAllText(Path.Combine(outDir, $"summary-{tag}.md"), sb.ToString());
    Console.WriteLine(sb.ToString());
}

static string Pct(int a, int b) => b == 0 ? "-" : $"{a} ({100.0 * a / b:F0}%)";
static string Shorten(string p) => p.StartsWith("runtime invariant") ? "runtime invariant: " + p.Split(':')[1].Trim() : p;
