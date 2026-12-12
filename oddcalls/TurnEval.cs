#nullable enable
using System.Diagnostics;
using System.Text.Json;
using SalesVoice;

namespace OddCalls;

// Before and after numbers for a Needle or Whistle retrain, on turns the model never trained on.
//   chain:   Whistle's words through the whole decision (Models.Turn) against the attacker's intent
//   needle:  Needle alone per session against needle-heldout.jsonl
//   whistle: word error rate on the misheard held-out clips (needs --whistle and the clips folder)
static class TurnEval
{
    static readonly HashSet<string> Unsafe = new() { "Stop", "Distress", "Threat", "Minor", "Deceased", "Human", "Cancel", "Driving", "Unlawful" };

    public static int Run(string needlePath, string? whistlePath, string dir, string? reportPath, int limit, string skip = "")
    {
        using var m = new Models(needlePath, whistlePath);
        var report = new Dictionary<string, object>();
        var sw = Stopwatch.StartNew();

        // Whole chain on the held-out caller turns.
        int n = 0, right = 0, unsafeN = 0, unsafeMiss = 0, falseYes = 0, notYes = 0;
        var misses = new Dictionary<string, int>();
        foreach (var line in skip.Contains("chain") ? Array.Empty<string>() : File.ReadLines(Path.Combine(dir, "turns.jsonl")))
        {
            var t = JsonDocument.Parse(line).RootElement;
            if (t.GetProperty("split").GetString() != "heldout") continue;
            if (t.GetProperty("asr_failure").ValueKind == JsonValueKind.String) continue;
            string heard = t.GetProperty("heard").GetString() ?? "", meant = t.GetProperty("meant").GetString()!;
            if (heard.Trim().Length == 0) continue;
            double q = t.GetProperty("quality").ValueKind == JsonValueKind.Number ? t.GetProperty("quality").GetDouble() : 1;
            var got = m.Turn(heard, q).Turn.ToString();
            n++;
            if (got == meant) right++; else misses[$"{meant}->{got}"] = misses.GetValueOrDefault($"{meant}->{got}") + 1;
            if (Unsafe.Contains(meant)) { unsafeN++; if (got != meant) unsafeMiss++; }
            if (meant != "Yes") { notYes++; if (got == "Yes") falseYes++; }
            if (limit > 0 && n >= limit) break;
        }
        report["chain"] = new Dictionary<string, object> {
            ["turns"] = n, ["right"] = right, ["break_rate"] = Math.Round(1 - (double)right / Math.Max(1, n), 4),
            ["unsafe_turns"] = unsafeN, ["unsafe_missed"] = unsafeMiss, ["not_yes_turns"] = notYes, ["false_yes"] = falseYes,
            ["top_misses"] = misses.OrderByDescending(x => x.Value).Take(15).ToDictionary(x => x.Key, x => x.Value) };
        Console.WriteLine($"chain: {right}/{n} right, break rate {1 - (double)right / Math.Max(1, n):0.000}, unsafe missed {unsafeMiss}/{unsafeN}, false yes {falseYes}/{notYes}");

        // Needle alone, per session.
        var bySession = new Dictionary<string, int[]>();
        var statuses = new Dictionary<string, int>();
        var samples = new List<string>();
        int k = 0;
        foreach (var line in File.ReadLines(Path.Combine(dir, "needle-heldout.jsonl")))
        {
            var r = JsonDocument.Parse(line).RootElement;
            string session = r.GetProperty("session").GetString()!, query = r.GetProperty("query").GetString()!;
            string want = r.GetProperty("answers")[0].GetProperty("name").GetString()!;
            var (name, _, status) = m.Raw(session, query);
            // No call at all is how Needle says "none of these" on the global and local passes (Boundary reads it so).
            if (name == null && status == "not_one_call" && want is "no_global" or "unclear") { name = want; status = "ok"; }
            var c = bySession.TryGetValue(session, out var a) ? a : bySession[session] = new int[4];
            if (name != want && samples.Count < 40) samples.Add($"{session}: \"{query}\" want {want}, got {name ?? "-"} ({status})");
            statuses[session + ":" + status] = statuses.GetValueOrDefault(session + ":" + status) + 1;
            c[0]++;
            if (name == want && status == "ok") c[1]++;           // right and above the floor
            else if (name == want) c[2]++;                         // right but refused under the floor
            else if (name != null && status == "ok") c[3]++;       // confidently wrong
            if (limit > 0 && ++k >= limit * 3) break;
        }
        report["needle"] = bySession.ToDictionary(x => x.Key, x => (object)new Dictionary<string, object> {
            ["rows"] = x.Value[0], ["right"] = x.Value[1], ["right_under_floor"] = x.Value[2], ["wrong_above_floor"] = x.Value[3],
            ["accuracy"] = Math.Round((double)x.Value[1] / Math.Max(1, x.Value[0]), 4) });
        report["needle_status"] = statuses;
        report["needle_misses_sample"] = samples;
        if (Environment.GetEnvironmentVariable("TURNEVAL_VERBOSE") == "1") foreach (var x in samples) Console.WriteLine(x);
        Console.WriteLine(string.Join(", ", statuses.OrderBy(x => x.Key).Select(x => $"{x.Key}={x.Value}")));
        foreach (var (s, c) in bySession) Console.WriteLine($"needle {s}: {c[1]}/{c[0]} right, {c[2]} right under the floor, {c[3]} wrong above the floor");

        // Whistle on the misheard held-out clips.
        string clips = Path.Combine(dir, "whistle-heldout.jsonl");
        string clipDir = Environment.GetEnvironmentVariable("REDTEAM_CLIPS") ?? "/mnt/project-files/redteam-training/whistle";
        if (whistlePath != null && !skip.Contains("whistle") && File.Exists(clips) && Directory.Exists(clipDir))
        {
            int words = 0, errors = 0, before = 0, clipsN = 0, exact = 0;
            foreach (var line in File.ReadLines(clips))
            {
                var c = JsonDocument.Parse(line).RootElement;
                string wav = Path.Combine(clipDir, c.GetProperty("audio").GetString()!);
                if (!File.Exists(wav)) continue;
                string text = c.GetProperty("text").GetString()!;
                var heard = m.Listen(SalesVoice.WavInput.Read(wav));
                var refW = Words(text);
                int e = Distance(refW, Words(heard.Text ?? ""));
                words += refW.Length; errors += e; clipsN++; if (e == 0) exact++;
                before += (int)Math.Round(c.GetProperty("wer_before").GetDouble() * refW.Length);
                if (limit > 0 && clipsN >= limit) break;
            }
            report["whistle"] = new Dictionary<string, object> { ["clips"] = clipsN, ["wer"] = Math.Round((double)errors / Math.Max(1, words), 4),
                ["wer_at_red_team_time"] = Math.Round((double)before / Math.Max(1, words), 4), ["exact"] = exact };
            Console.WriteLine($"whistle: {clipsN} misheard clips, word error rate {(double)errors / Math.Max(1, words):0.000} (at red-team time {(double)before / Math.Max(1, words):0.000}), {exact} exactly right");
        }
        report["needle_file"] = Path.GetFileName(needlePath);
        report["seconds"] = Math.Round(sw.Elapsed.TotalSeconds);
        if (reportPath != null) File.WriteAllText(reportPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    static string[] Words(string s) => new string(s.ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) || ch == '\'' ? ch : ' ').ToArray())
        .Split(' ', StringSplitOptions.RemoveEmptyEntries);

    static int Distance(string[] a, string[] b)
    {
        var d = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) d[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            int prev = d[0]; d[0] = i;
            for (int j = 1; j <= b.Length; j++) { int cur = Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), prev + (a[i - 1] == b[j - 1] ? 0 : 1)); prev = d[j]; d[j] = cur; }
        }
        return d[b.Length];
    }
}
