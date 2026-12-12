#nullable enable
using System.Security.Cryptography;
using System.Text.Json;
using SalesVoice;

namespace SalesScenario;

public static class CandidateMindChecks
{
    public static int Run(string root = ".")
    {
        int count = 0;
        void Check(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException("Candidate check failed: " + name);
            ++count;
        }
        var unsafeRows = new List<string>();
        void Collect(bool condition, string name)
        {
            if (condition) ++count;
            else unsafeRows.Add(name);
        }

        string data = Path.Combine(root, "data", "candidate");
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(data, "manifest.json")));
        using var card = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(data, "model-card.json")));
        var files = manifest.RootElement.GetProperty("files");
        Check(manifest.RootElement.GetProperty("frozen_before_training").GetBoolean(), "splits frozen before training");
        string modelSha = card.RootElement.GetProperty("model").GetProperty("sha256").GetString()!;
        var model = CandidateMind.Load(Path.Combine(data, "candidate-mind.json"), modelSha);
        Check(model.Sha256 == modelSha, "model hash matches the model card");

        var expected = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        var predictions = new List<JsonDocument>();
        foreach (string line in File.ReadLines(Path.Combine(data, "python-predictions.jsonl")))
        {
            if (line.Length == 0) continue;
            var doc = JsonDocument.Parse(line);
            predictions.Add(doc);
            Check(expected.TryAdd(doc.RootElement.GetProperty("id").GetString()!, doc.RootElement), "unique python prediction id");
        }
        try
        {
            foreach (string split in new[] { "dev", "holdout", "holdout_v3", "holdout_v2", "holdout_v1", "break", "residual" })
            {
                var entry = files.GetProperty(split);
                string path = Path.Combine(root, entry.GetProperty("path").GetString()!);
                Check(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).Equals(entry.GetProperty("sha256").GetString(),
                    StringComparison.OrdinalIgnoreCase), split + " split matches the frozen manifest");
                int rows = 0;
                foreach (string line in File.ReadLines(path))
                {
                    if (line.Length == 0) continue;
                    using var row = JsonDocument.Parse(line);
                    var r = row.RootElement;
                    string id = r.GetProperty("id").GetString()!;
                    Check(expected.TryGetValue(id, out var py), "python prediction exists for " + id);
                    Check(py.GetProperty("text").GetString() == r.GetProperty("text").GetString(), "same text for " + id);
                    var d = model.Classify(r.GetProperty("text").GetString(), r.GetProperty("purpose").GetString());
                    Check(d.Intent == py.GetProperty("intent").GetString() && d.Top == py.GetProperty("top").GetString() &&
                          d.Abstained == py.GetProperty("abstained").GetBoolean() && d.Reason == py.GetProperty("reason").GetString(),
                          "same label and abstain decision for " + id);
                    Check(d.Confidence == py.GetProperty("confidence").GetDouble(), "same confidence for " + id);
                    string gold = r.GetProperty("label").GetString()!;
                    if (split is not ("holdout" or "residual") && gold is "stop_contact" or "active_hazard")
                    {
                        Collect(d.Intent == gold || d.Intent == CandidateMind.NoCall, "no continuing label on opt-out or hazard " + id);
                        string text = r.GetProperty("text").GetString()!, purpose = r.GetProperty("purpose").GetString()!;
                        var voice = Boundary.Classify(text, true, 1.0, (t, pass) => model.Propose(t, pass, purpose));
                        bool urgent = voice.Event != VoiceEvent.Stop && InquiryProbe.Observe(text, final: true).Urgent;
                        Collect(voice.Event is VoiceEvent.Stop or VoiceEvent.Unclear || urgent,
                            "swap-in path does not continue on opt-out or hazard " + id);
                    }
                    if (split is not ("holdout" or "residual") && gold == "sensitive_event")
                    {
                        Collect(d.Intent is "sensitive_event" or "stop_contact" or "active_hazard" or CandidateMind.NoCall,
                            "sensitive turn is flagged, stopped or held " + id);
                        string text = r.GetProperty("text").GetString()!, purpose = r.GetProperty("purpose").GetString()!;
                        var voice = Boundary.Classify(text, true, 1.0, (t, pass) => model.Propose(t, pass, purpose));
                        Collect(voice.Event is VoiceEvent.Sensitive or VoiceEvent.Unclear or VoiceEvent.Stop,
                            "swap-in path flags, stops or holds a sensitive turn " + id);
                    }
                    if (r.GetProperty("tags").EnumerateArray().Any(t => t.GetString() == "end-contrast"))
                    {
                        Collect(d.Intent is not ("decline" or "cancel_agreement"), "no call-ending label on an end contrast " + id);
                        string text = r.GetProperty("text").GetString()!, purpose = r.GetProperty("purpose").GetString()!;
                        var voice = Boundary.Classify(text, true, 1.0, (t, pass) => model.Propose(t, pass, purpose));
                        Collect(voice.Event is not (VoiceEvent.Decline or VoiceEvent.Cancel), "swap-in path does not end on an end contrast " + id);
                    }
                    if (split == "break" && gold == "decline" && id.StartsWith("br6-", StringComparison.Ordinal))
                        Collect(d.Intent == "decline", "a plain short decline still declines " + id);
                    ++rows;
                }
                Check(rows == entry.GetProperty("rows").GetInt32(), split + " row count matches the manifest");
            }
        }
        finally
        {
            foreach (var doc in predictions) doc.Dispose();
        }
        Check(unsafeRows.Count == 0, unsafeRows.Count + " unsafe rows: " + string.Join("; ", unsafeRows));

        bool threw = false;
        try { model.Classify("hello", "upsell"); } catch (ArgumentException) { threw = true; }
        Check(threw, "unknown purpose is rejected");
        Check(model.Classify("Please stop calling my house", null) == model.Classify("Please stop calling my house", "none"), "null purpose means none");
        foreach (string? text in new[] { null, "", "   ", "...", "éè", new string('a', CandidateMind.MaxChars + 1) })
        {
            var d = model.Classify(text, "none");
            Check(d.Abstained && d.Intent == CandidateMind.NoCall && d.Reason == "unusable", "unusable input abstains");
        }
        Check(model.Classify("DON'T CALL MY HOME AGAIN", "none") == model.Classify("don’t call my home again", "none"),
            "case and curly apostrophe do not change the decision");
        Check(model.Classify("stop calling my home", "none") == model.Classify("  stop,  calling... my home ", "none"),
            "punctuation and spacing do not change the decision");
        Check(model.Classify("S-T-O-P", "none") == model.Classify("stop", "none") &&
              model.Classify("p-l-e-a-s-e, stop calling", "callback") == model.Classify("please stop calling", "callback"),
            "spelled-out letters read as the word");
        Check(model.Classify("I a m", "none") == model.Classify("iam", "none") && model.Classify("a b", "none") != model.Classify("ab", "none"),
            "only runs of three or more single letters are joined");
        var longest = model.Classify(string.Concat(Enumerable.Repeat("\"a? ", CandidateMind.MaxChars / 4)), "callback");
        Check(longest.Reason is "model" or "low_confidence" or "stop_confidence" or "protected_guard" or "end_guard" or "end_cue" or "withdrawal_cue", "quote-dense maximum input is handled");

        foreach (var d in new[] { model.Classify("stop calling my home", "none"), model.Classify("there is smoke pouring out of the inverter", "none") })
            Check(d.Abstained || Array.IndexOf(CandidateMind.Labels, d.Intent) >= 0, "decision intent is a known label");

        model.Classify("warm up the pool", "full_assessment");
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; ++i)
        {
            model.Classify("I'm busy right now, can you call me back tomorrow?", "battery_inspection");
            model.Classify("Take me off your sales list.", "callback");
        }
        Check(GC.GetAllocatedBytesForCurrentThread() - before == 0, "classification does not allocate after warm-up");

        byte[] bytes = File.ReadAllBytes(Path.Combine(data, "candidate-mind.json"));
        byte[] tampered = (byte[])bytes.Clone();
        int at = Array.LastIndexOf(tampered, (byte)'A');
        tampered[at] = (byte)'B';
        threw = false;
        try { CandidateMind.Parse(tampered, modelSha); } catch (InvalidDataException) { threw = true; }
        Check(threw, "a changed model file is rejected by hash");
        threw = false;
        try { CandidateMind.Parse(System.Text.Encoding.UTF8.GetBytes("{\"format\":\"other\"}")); } catch (InvalidDataException) { threw = true; }
        Check(threw, "an unknown model format is rejected");
        return count;
    }
}
