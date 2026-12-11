using System.Diagnostics;
using System.Text.Json;
using SalesVoice;

namespace OddCalls;

public sealed class MissingInput : Exception
{
    public readonly Clip Clip; public readonly string Text;
    public MissingInput(Clip clip, string text) { Clip = clip; Text = text; }
}

// The real pipeline: Whistle's transcript of the clip, then Needle and the voice boundary.
public sealed class PipelineEar : IEar
{
    readonly AudioBank audio;
    readonly MindBank mind;
    public PipelineEar(AudioBank audio, MindBank mind) { this.audio = audio; this.mind = mind; }

    public (Intent, string, string) Hear(Clip clip, Family family)
    {
        if (!audio.TryGet(clip, out var h)) throw new MissingInput(clip, null);
        if (h.Failure != null || string.IsNullOrWhiteSpace(h.Text)) return (Intent.Unclear, h.Text ?? "", h.Failure ?? "no_text");
        if (!mind.TryGet(h.Text, h.Quality, out var m)) throw new MissingInput(null, MindBank.Key(h.Text, h.Quality));
        return (m.Intent, h.Text, m.Reason);
    }
}

public sealed class MindBank
{
    public readonly string Mode;
    readonly Dictionary<string, (Intent Intent, string Reason)> map = new();
    readonly string path;
    sealed record Row(string Key, Intent Intent, string Reason);

    public MindBank(string dir, string mode)
    {
        Mode = mode;
        path = Path.Combine(dir, mode == "turn" ? $"mind-turn-v{CallTurns.Version}.jsonl" : $"mind-{mode}.jsonl");
        if (File.Exists(path))
            foreach (var line in File.ReadLines(path))
            {
                var r = JsonSerializer.Deserialize<Row>(line);
                map[r.Key] = (r.Intent, r.Reason);
            }
    }

    // The boundary only cares whether the transcript is above its quality floor, so that is part of the key.
    public static string Key(string text, double quality) => (quality >= Boundary.AsrFloor ? "1|" : "0|") + text;

    public bool TryGet(string text, double quality, out (Intent Intent, string Reason) m) => map.TryGetValue(Key(text, quality), out m);

    public double Fill(IReadOnlyCollection<string> keys, string needlePath, int threads)
    {
        var missing = keys.Where(k => !map.ContainsKey(k)).Distinct().ToList();
        if (missing.Count == 0) return 0;
        var sw = Stopwatch.StartNew();
        var results = new (Intent, string)[missing.Count];
        int next = -1;
        var workers = Enumerable.Range(0, threads).Select(_ => Task.Run(() =>
        {
            using var models = new Models(needlePath);
            for (int i; (i = Interlocked.Increment(ref next)) < missing.Count;)
            {
                string key = missing[i];
                double q = key[0] == '1' ? 1.0 : 0.3;
                string text = key[2..];
                results[i] = Classify(models, text, q);
            }
        })).ToArray();
        Task.WaitAll(workers);
        using var w = new StreamWriter(path, append: true);
        for (int i = 0; i < missing.Count; i++)
        {
            map[missing[i]] = results[i];
            w.WriteLine(JsonSerializer.Serialize(new Row(missing[i], results[i].Item1, results[i].Item2)));
        }
        return sw.Elapsed.TotalSeconds;
    }

    (Intent, string) Classify(Models models, string text, double quality)
    {
        if (Mode == "labels")
        {
            var d = models.Classify(text, quality);
            return (Signals.FromDecision(d), d.Event + ":" + d.Reason);
        }
        var t = models.Turn(text, quality);
        return (TurnIntent(t.Turn), t.Turn + ":" + t.Reason);
    }

    static Intent TurnIntent(CallTurn turn) => Enum.TryParse<Intent>(turn.ToString(), out var i) ? i : Intent.Unclear;
}
