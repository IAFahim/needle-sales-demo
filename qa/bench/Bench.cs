using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using SalesVoice;

// bench NEEDLE LINES MODE: MODE = plain | build | rules
var lines = File.ReadAllLines(args[1]).Select(l => JsonDocument.Parse(l).RootElement).ToList();
string mode = args[2];
var sw = Stopwatch.StartNew();
using var models = new Models(args[0], null);
double load = sw.Elapsed.TotalMilliseconds;
var infer = typeof(Models).GetMethod("Infer", BindingFlags.NonPublic | BindingFlags.Instance)!;
var times = new List<double>(); int calls = 0; double first = 0;
var gc = typeof(Models).GetProperty("GlobalCalls"); var lc = typeof(Models).GetProperty("LocalCalls");
for (int i = 0; i < lines.Count; i++)
{
    var r = lines[i];
    string text = r.GetProperty("text").GetString()!;
    sw.Restart();
    if (mode == "plain") { infer.Invoke(models, new object[] { text, VoicePass.Global }); calls++; }
    else if (mode == "rules")
    {
#if NEWAPI
        Boundary.Classify(text, true, 1, static (_, _) => default, Enum.Parse<AnswerSlot>(r.GetProperty("slot").GetString()!), Topics.Parse(r.GetProperty("question").GetString()));
#else
        Boundary.Classify(text, true, 1, static (_, _) => default);
#endif
    }
    else
    {
#if NEWAPI
        models.Text(text, true, 1, Enum.Parse<AnswerSlot>(r.GetProperty("slot").GetString()!), Topics.Parse(r.GetProperty("question").GetString()));
#else
        models.Text(text, true, 1);
#endif
        calls += (int)gc!.GetValue(models)! + (int)lc!.GetValue(models)!;
    }
    double ms = sw.Elapsed.TotalMilliseconds;
    if (i == 0) first = ms; else times.Add(ms);
}
times.Sort();
double P(double p) => times[(int)Math.Min(times.Count - 1, Math.Round(p * (times.Count - 1)))];
Console.WriteLine(JsonSerializer.Serialize(new { mode, n = lines.Count, load_ms = Math.Round(load), first_ms = Math.Round(first, 1), median = Math.Round(P(0.5), 2), p95 = Math.Round(P(0.95), 2), mean = Math.Round(times.Average(), 2), needle_calls_per_turn = Math.Round((double)calls / lines.Count, 2) }));
