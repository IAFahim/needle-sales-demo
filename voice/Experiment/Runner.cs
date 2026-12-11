using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Needle;

namespace SalesVoice.Experiment
{
    // Runs every arm on newline-delimited test lines ({"id","q","text"}) and prints one JSON result per line and arm.
    // A0  the passes before PR 10: global, then repeat/acknowledge/decline, with no open question.
    // A   PR 10's Needle passes alone (global, then the answer pass), no word rules.
    // B   PR 10 as shipped: word rules, then A.
    // C1  one Needle call with the open question's labels and the safety labels together (the design's "merged" sets). C1W: word rules first.
    // C2  an always-on safety pass, then the question's own labels (the design's "safety" and "local" sets). C2W: word rules first.
    // D   C1 with MiniCPM5 asked only when Needle abstains (needs --llama). DW: word rules first.
    // Bref runs PR 10's own Models class, to check that the A/B sessions here behave the same.
    // --floors 0.3,0.55 re-reads each line at several confidence floors without running Needle again; arms are then named arm@floor.
    public sealed class Runner : IDisposable
    {
        public static readonly string[] AllArms = { "A0", "A", "B", "C1", "C1W", "C2", "C2W" };
        readonly Models models;
        readonly Model needle;
        readonly DesignSpec design;
        readonly NeedleSession global, local, answer;
        readonly Dictionary<string, (NeedleSession Session, ToolSetSpec Spec)> merged = new(), localSets = new();
        readonly (NeedleSession Session, ToolSetSpec Spec)? safety;
        readonly Fallback? fallback;
        readonly HeadDump? headDump;
        // One line's Needle results, by session and text, so every arm and floor reuses the same pick and is timed with its first run.
        readonly Dictionary<(object, string), (VoiceProposal Proposal, object Raw, double Ms)> cache = new();
        readonly Dictionary<string, (VoiceProposal Proposal, double Ms)> fallbackCache = new();

        public Runner(string needlePath, DesignSpec design, Fallback? fallback, string? headDumpPrefix = null, int headRows = 0)
        {
            this.design = design;
            this.fallback = fallback;
            models = new Models(needlePath);
            needle = Model.Open(needlePath);
            if (headDumpPrefix != null) headDump = new HeadDump(headDumpPrefix, headRows, needle.Info.HiddenSize);
            global = new NeedleSession(needle, Models.ToolsJson(Models.GlobalLabels), Models.Options(Models.GlobalLabels.Length, 0));
            local = new NeedleSession(needle, Models.ToolsJson(Models.LocalLabels), Models.Options(Models.LocalLabels.Length, 0));
            answer = new NeedleSession(needle, Models.ToolsJson(Models.AnswerLabels), Models.Options(Models.AnswerLabels.Length, 0));
            if (design.Safety != null) safety = (Create(design.Safety, null), design.Safety);
            foreach (var q in QuestionSets.All)
            {
                if (design.Merged.TryGetValue(q.Id, out var m)) merged[q.Id] = (Create(m, q.Line), m);
                if (design.Local.TryGetValue(q.Id, out var l)) localSets[q.Id] = (Create(l, q.Line), l);
            }
        }

        NeedleSession Create(ToolSetSpec spec, string? question) => new(needle, spec.Tools.GetRawText(),
            new NeedleOptions { Threads = 1, RetrievalTopK = int.MaxValue, MaxCallTokens = 64, ReasoningBudget = design.Reasoning,
                RefuseBelow = 0f, Repair = false, Stateless = true,
                System = design.System.Replace("{question}", question ?? "", StringComparison.Ordinal) });

        // RefuseBelow is 0 so every pick and its confidence is kept; each arm applies its own floor afterwards.
        (VoiceProposal Proposal, object Raw, double Ms, bool Fresh) Run(NeedleSession session, ToolSetSpec? spec, string text, string pass)
        {
            if (cache.TryGetValue((session, text), out var hit)) return (hit.Proposal, hit.Raw, hit.Ms, false);
            var clock = Stopwatch.StartNew();
            session.Reset();
            var r = session.Complete(spec == null ? text : design.Query.Replace("{question}", currentQuestion, StringComparison.Ordinal).Replace("{text}", text, StringComparison.Ordinal));
            double ms = clock.Elapsed.TotalMilliseconds;
            double? score = r.Confidence is float c && float.IsFinite(c) ? c : null;
            var calls = r.FunctionCalls.Count != 0 ? r.FunctionCalls : r.SuppressedCalls;
            string status = !r.Success ? "inference_failed" : calls.Count != 1 ? "not_one_call" : !r.Validation.IsClean ? "invalid" : score == null ? "no_confidence" : "candidate";
            string? name = calls.Count == 1 ? calls[0].Name : null, args = calls.Count == 1 ? calls[0].ArgumentsJson : null;
            string? label = null;
            if (status == "candidate")
            {
                if (spec != null) label = spec.Outcome(name!, args!);
                else
                {
                    using var parsed = JsonDocument.Parse(args!);
                    label = parsed.RootElement.ValueKind == JsonValueKind.Object && !parsed.RootElement.EnumerateObject().Any() ? name : null;
                }
                if (label == null) status = spec != null ? "unmapped" : "unexpected_arguments";
            }
            if (headDump != null && status == "candidate") headDump.Write(session, currentId, pass, name, args, label, r);
            var result = (status == "candidate" ? new VoiceProposal(label!, score.GetValueOrDefault()) : default,
                (object)new { pass, name, args, label, conf = score, status, ms = Math.Round(ms, 1) }, ms);
            cache[(session, text)] = result;
            return (result.Item1, result.Item2, ms, true);
        }

        string currentQuestion = "";
        string currentId = "";

        public IEnumerable<object> RunLine(string[] arms, double[]? floors, QuestionSpec q, string text)
        {
            currentQuestion = q.Line;
            cache.Clear();
            fallbackCache.Clear();
            foreach (string arm in arms)
            {
                bool pr10 = arm.Split('+')[0] is "A0" or "A" or "B" or "Bref";
                var list = floors == null || arm == "Bref" ? new[] { pr10 ? Boundary.NeedleFloor : design.Floor } : floors;
                foreach (double floor in list)
                {
                    string label = floors == null || arm == "Bref" ? arm : arm + "@" + floor.ToString("0.##", CultureInfo.InvariantCulture);
                    yield return Decide(arm, label, floor, q, text);
                }
            }
        }

        object Decide(string arm, string label, double floor, QuestionSpec q, string text)
        {
            // "+s" on any arm turns on the shared safety word scan (Experiment/SafetyScan.cs); "+r" adds the question-aware word
            // reading (Experiment/QuestionWords.cs) after the scan and before the arm's own steps. The arm is otherwise the same.
            int plus = arm.IndexOf('+');
            string extras = plus < 0 ? "" : arm[(plus + 1)..];
            if (plus >= 0) arm = arm[..plus];
            bool rules = extras.Contains('r'), scan = rules || extras.Contains('s');
            var used = new List<object>();
            double ms = 0, llm = 0, fresh = 0;
            int calls = 0;
            VoiceProposal Use(NeedleSession s, ToolSetSpec? spec, string t, string pass)
            {
                var (p, raw, took, isFresh) = Run(s, spec, t, pass);
                used.Add(raw); ms += took; calls++;
                if (isFresh) fresh += took;
                return p;
            }
            var clock = Stopwatch.StartNew();
            Boundary.QuestionDecision d;
            Boundary.QuestionDecision? early = null;
            if (rules)
            {
                var guarded = Boundary.Guard(text, true, 1, q.Slot, out _, out string words, out _, out int? number, true);
                early = guarded.HasValue ? Boundary.Outcome(guarded.Value) : Boundary.ReadQuestionWords(words, text, number, q);
            }
            if (early.HasValue) d = early.Value;
            else if (arm == "R") d = new("unclear", "rules_none");   // rules alone, no Needle: what the words layer reaches by itself
            else if (arm == "Bref")
            {
                d = Boundary.Outcome(models.Text(text, true, 1, q.Slot));
                calls = models.GlobalCalls + models.LocalCalls;
            }
            else if (arm is "A0" or "A" or "B")
            {
                var slot = arm == "A0" ? AnswerSlot.None : q.Slot;
                var v = Boundary.Classify(text, true, 1, (t, pass) => Use(pass == VoicePass.Global ? global : pass == VoicePass.Answer ? answer : local, null, t, pass.ToString().ToLowerInvariant()),
                    slot, wordRules: arm == "B", floor: floor, scan: scan);
                d = Boundary.Outcome(v);
            }
            else
            {
                bool split = arm.StartsWith("C2", StringComparison.Ordinal), words = arm.EndsWith("W", StringComparison.Ordinal);
                bool useFallback = arm.StartsWith("D", StringComparison.Ordinal);
                if (useFallback && fallback == null) throw new InvalidOperationException("Arm D needs --llama URL.");
                var sets = split ? localSets : merged;
                if (!sets.ContainsKey(q.Id) || split && safety == null) throw new InvalidOperationException($"Design {design.Name} has no {(split ? "local/safety" : "merged")} set for {q.Id}.");
                Func<string, VoiceProposal>? ask = null;
                if (useFallback)
                    ask = t =>
                    {
                        bool perQuestion = !arm.StartsWith("DG", StringComparison.Ordinal);
                        string key = (perQuestion ? "q:" : "g:") + t;
                        bool now = !fallbackCache.TryGetValue(key, out var f);
                        if (now) fallbackCache[key] = f = (fallback!.Pick(q, t, perQuestion), fallback.LastMs);
                        used.Add(new { pass = "fallback", label = f.Proposal.Name, ms = Math.Round(f.Ms, 1) });
                        llm += f.Ms;
                        if (now) fresh += f.Ms;
                        return f.Proposal;
                    };
                d = Boundary.ClassifyQuestion(text, 1, q, (t, safe) => safe ? Use(safety!.Value.Session, safety.Value.Spec, t, "safety") : Use(sets[q.Id].Session, sets[q.Id].Spec, t, "question"),
                    words, split, ask, floor, scan);
            }
            // Model time counts every pass the arm needs, even one another arm ran first; the rest is the word and guard code.
            double code = Math.Max(0, clock.Elapsed.TotalMilliseconds - fresh);
            double total = arm == "Bref" ? clock.Elapsed.TotalMilliseconds : ms + llm + code;
            return new { arm = label, outcome = d.Outcome, reason = d.Reason, number = d.Number, passes = calls, needleMs = Math.Round(ms, 1), llmMs = Math.Round(llm, 1),
                ms = Math.Round(total, 1), raw = used.ToArray() };
        }

        public static int RunAll(string needlePath, string[] arms, string designPath, string? llama, double[]? floors, string? headDumpPrefix = null, int headRows = 0)
        {
            using var runner = new Runner(needlePath, DesignSpec.Load(designPath), llama == null ? null : new Fallback(llama), headDumpPrefix, headRows);
            string? line;
            while ((line = Console.ReadLine()) != null)
            {
                if (line.Trim().Length == 0) continue;
                using var doc = JsonDocument.Parse(line);
                var row = doc.RootElement;
                string id = row.GetProperty("id").GetString() ?? "";
                var q = QuestionSets.Get(row.GetProperty("q").GetString() ?? "");
                string text = row.GetProperty("text").GetString() ?? "";
                runner.currentId = id;
                foreach (var result in runner.RunLine(arms, floors, q, text))
                    Console.WriteLine(JsonSerializer.Serialize(new { id, result }));
                Console.Out.Flush();
            }
            return 0;
        }

        public void Dispose()
        {
            foreach (var s in merged.Values) s.Session.Dispose();
            foreach (var s in localSets.Values) s.Session.Dispose();
            safety?.Session.Dispose();
            global.Dispose();
            local.Dispose();
            answer.Dispose();
            headDump?.Dispose();
            needle.Dispose();
            models.Dispose();
        }
    }
}
