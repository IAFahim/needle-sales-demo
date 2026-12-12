using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SalesVoice;

namespace OddCalls;

// One caller turn as sound: the words, the synthetic voice, who is speaking and how the line sounds.
public sealed record Clip(string Text, string Voice, Speaker Speaker, string Effect, int NoiseMs = 0)
{
    public string Key => Hex($"{Text}|{Voice}|{Speaker}|{Effect}|{NoiseMs}")[..20];
    static string Hex(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();
}

// What Whistle heard in one clip.
public sealed record Heard(string Text, double Quality, string Failure, int DurationMs);

public static class Effects
{
    public static readonly string[] Names = { "clean", "phone", "noisy", "far", "fast", "slow" };

    public static string Pick(double roll, int turn, Rng r)
    {
        // the call's line has one usual sound, with some turns worse than others
        int baseIndex = roll < 0.40 ? 0 : roll < 0.65 ? 1 : roll < 0.80 ? 2 : roll < 0.90 ? 3 : roll < 0.95 ? 4 : 5;
        return r.Next(4) == 0 ? Names[r.Next(Names.Length)] : Names[baseIndex];
    }
}

public sealed class AudioBank
{
    readonly string dir;
    readonly Dictionary<string, Heard> heard = new();
    readonly string cachePath;

    public AudioBank(string dir)
    {
        this.dir = dir;
        Directory.CreateDirectory(Path.Combine(dir, "wav"));
        cachePath = Path.Combine(dir, "heard.jsonl");
        if (File.Exists(cachePath))
            foreach (var line in File.ReadLines(cachePath))
            {
                var row = JsonSerializer.Deserialize<Row>(line);
                heard[row.Key] = new Heard(row.Text, row.Quality, row.Failure, row.DurationMs);
            }
    }

    sealed record Row(string Key, string Text, double Quality, string Failure, int DurationMs);

    public int Count => heard.Count;
    public bool TryGet(Clip c, out Heard h) => heard.TryGetValue(c.Key, out h);

    public string WavPath(Clip c) => Path.Combine(dir, "wav", c.Key + ".wav");

    // Makes every missing clip with ffmpeg's flite voices, then has Whistle transcribe it. Returns seconds spent.
    public (double Tts, double Whistle, int Made) Fill(IReadOnlyCollection<Clip> clips, string whistlePath, int threads)
    {
        var missing = clips.Where(c => !heard.ContainsKey(c.Key)).DistinctBy(c => c.Key).ToList();
        if (missing.Count == 0) return (0, 0, 0);
        var sw = Stopwatch.StartNew();
        int done = 0;
        Parallel.ForEach(missing, new ParallelOptions { MaxDegreeOfParallelism = threads }, c =>
        {
            if (!File.Exists(WavPath(c))) Synthesize(c, WavPath(c));
            int n = Interlocked.Increment(ref done);
            if (n % 2000 == 0) Console.Error.WriteLine($"tts {n}/{missing.Count} {sw.Elapsed.TotalSeconds:F0}s");
        });
        double tts = sw.Elapsed.TotalSeconds;
        sw.Restart();
        var results = new Heard[missing.Count];
        int next = -1;
        done = 0;
        var workers = Enumerable.Range(0, threads).Select(_ => Task.Run(() =>
        {
            using var models = new Models(null, whistlePath);
            for (int i; (i = Interlocked.Increment(ref next)) < missing.Count;)
            {
                var samples = WavInput.Read(WavPath(missing[i]));
                int ms = (int)(samples.Length * 1000L / 16000);
                var t = models.Listen(samples);
                results[i] = new Heard(t.Text?.Trim(), double.IsFinite(t.Quality) ? t.Quality : 0, t.Failure, ms);
                int n = Interlocked.Increment(ref done);
                if (n % 2000 == 0) Console.Error.WriteLine($"whistle {n}/{missing.Count} {sw.Elapsed.TotalSeconds:F0}s");
            }
        })).ToArray();
        Task.WaitAll(workers);
        using (var w = new StreamWriter(cachePath, append: true))
            for (int i = 0; i < missing.Count; i++)
            {
                heard[missing[i].Key] = results[i];
                w.WriteLine(JsonSerializer.Serialize(new Row(missing[i].Key, results[i].Text, results[i].Quality, results[i].Failure, results[i].DurationMs)));
            }
        return (tts, sw.Elapsed.TotalSeconds, missing.Count);
    }

    public static void Synthesize(Clip c, string path)
    {
        string tmp = path + ".tmp.wav";
        var args = new List<string> { "-hide_banner", "-loglevel", "error", "-y" };
        string voiceChain = c.Speaker switch
        {
            Speaker.Child => "aresample=16000,asetrate=23200,aresample=16000,atempo=0.8",
            Speaker.Teen => "aresample=16000,asetrate=19200,aresample=16000,atempo=0.9",
            Speaker.Older => "aresample=16000,atempo=0.82",
            Speaker.Other => "aresample=16000,asetrate=14720,aresample=16000,atempo=1.05",
            _ => "aresample=16000",
        };
        string lineChain = c.Effect switch
        {
            "phone" => ",highpass=f=300,lowpass=f=3400,aresample=8000,aresample=16000",
            "far" => ",volume=0.35,aecho=0.8:0.6:45:0.35",
            "fast" => ",atempo=1.2",
            "slow" => ",atempo=0.85",
            _ => "",
        };
        if (c.NoiseMs > 0)
        {
            double sec = c.NoiseMs / 1000.0;
            args.AddRange(new[] { "-f", "lavfi", "-i", $"anoisesrc=color=brown:amplitude=0.25:duration={sec:F2}:sample_rate=16000",
                "-f", "lavfi", "-i", $"sine=frequency=220:duration={sec:F2}:sample_rate=16000",
                "-filter_complex", "[1]volume=0.15[s];[0][s]amix=inputs=2:duration=first", "-ar", "16000", "-ac", "1", path });
            Run(args);
            return;
        }
        string textFile = path + ".txt";
        File.WriteAllText(textFile, c.Text);
        args.AddRange(new[] { "-f", "lavfi", "-i", $"flite=textfile={textFile}:voice={c.Voice}" });
        if (c.Effect == "noisy")
        {
            args.AddRange(new[] { "-f", "lavfi", "-i", "anoisesrc=color=pink:amplitude=0.06:sample_rate=16000",
                "-filter_complex", $"[0]{voiceChain}[v];[v][1]amix=inputs=2:duration=first:normalize=0", "-ar", "16000", "-ac", "1", tmp });
        }
        else args.AddRange(new[] { "-af", voiceChain + lineChain, "-ar", "16000", "-ac", "1", tmp });
        Run(args);
        // Pad a short lead-in and tail of quiet, as a phone stream has
        Run(new List<string> { "-hide_banner", "-loglevel", "error", "-y", "-i", tmp, "-af", "adelay=150:all=1,apad=pad_dur=0.25", "-ar", "16000", "-ac", "1", "-c:a", "pcm_s16le", path });
        File.Delete(tmp);
        File.Delete(textFile);
    }

    static void Run(List<string> args)
    {
        var psi = new ProcessStartInfo("ffmpeg") { RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi);
        string err = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException("ffmpeg failed: " + err);
    }
}
