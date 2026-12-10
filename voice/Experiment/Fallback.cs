using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace SalesVoice.Experiment
{
    // Arm D: a small LLM (MiniCPM5-15B-A2.5B, Q4_K_M, served by llama.cpp's llama-server) asked only when Needle abstains.
    // It sees the open question and the caller's words, and must answer with one label from that question's small set:
    // the reply is constrained by a JSON schema whose only property is an enum of those labels, so it cannot write anything else.
    // Its pick then goes through the same safety and word checks as a Needle pick; the state machine still decides what happens.
    public sealed class Fallback
    {
        readonly HttpClient http;
        readonly string url;
        public double LastMs { get; private set; }

        public Fallback(string baseUrl)
        {
            url = baseUrl.TrimEnd('/') + "/v1/chat/completions";
            http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        }

        // The labels the LLM may choose, by question. Safety labels are always offered so it can flag them; Boundary grounds them.
        static readonly (string Label, string Meaning)[] Common =
        {
            ("unsure", "does not know or has to check"),
            ("callback", "asks to be called back later or says it is a bad time"),
            ("purpose", "asks who is calling, why, what this is about, or how we got their details"),
            ("repeat", "did not hear or asks to repeat"),
            ("decline", "is not interested in the call at all"),
            ("renter", "says they rent or are not the owner of the home"),
            ("stop", "asks us to stop calling or to take them off the list"),
            ("human", "asks for a real person or a manager"),
            ("sensitive", "is in distress, driving, or cannot talk safely"),
            ("cancel", "wants to cancel an existing agreement"),
            ("dnc", "asks for the do not call policy"),
            ("service", "reports a problem with existing equipment or service"),
            ("unlawful", "asks for something illegal"),
            ("unclear", "talks to someone else, only greets, or none of these fit"),
        };

        static (string Label, string Meaning)[] Answers(string q) => q switch
        {
            "roof_type" => new[] { ("shingle", "the roof is shingle or composition"), ("tile", "the roof is tile"), ("other_roof", "the roof is metal, flat, slate or something else") },
            "ownership" => new[] { ("yes", "they own the panels"), ("no", "the panels are leased, rented, or owned by a company") },
            "homeowner" => new[] { ("yes", "they own the home"), ("no", "they rent or are not the owner") },
            _ => new[] { ("yes", "yes to the question"), ("no", "no to the question") },
        };

        // Every answer label from every question, for the arm that gives the LLM one shared set instead of the question's own.
        static readonly (string Label, string Meaning)[] AllAnswers =
        {
            ("yes", "yes to the question, or they own it"), ("no", "no to the question, or it is leased or owned by a company"),
            ("shingle", "the roof is shingle or composition"), ("tile", "the roof is tile"), ("other_roof", "the roof is metal, flat, slate or something else"),
        };

        public VoiceProposal Pick(QuestionSpec q, string text, bool perQuestion = true)
        {
            var labels = perQuestion
                ? Answers(q.Id).Concat(Common.Where(c => !(q.Id == "homeowner" && c.Label == "renter"))).ToArray()
                : AllAnswers.Concat(Common).ToArray();
            var prompt = new StringBuilder()
                .Append("A sales agent on a phone call just asked: \"").Append(q.Line).Append("\"\n")
                .Append("The person answered (speech-to-text, may contain mistakes): \"").Append(text).Append("\"\n")
                .Append("Pick the one label that best describes the answer:\n");
            foreach (var (label, meaning) in labels) prompt.Append("- ").Append(label).Append(": ").Append(meaning).Append('\n');
            prompt.Append("Reply with JSON {\"label\": ...} only.");
            var body = new
            {
                messages = new object[] { new { role = "user", content = prompt.ToString() } },
                temperature = 0, max_tokens = 16, cache_prompt = true,
                chat_template_kwargs = new { enable_thinking = false },
                response_format = new { type = "json_schema", json_schema = new { name = "label", strict = true,
                    schema = new { type = "object", properties = new { label = new { type = "string", @enum = labels.Select(l => l.Label).ToArray() } },
                        required = new[] { "label" }, additionalProperties = false } } }
            };
            var clock = Stopwatch.StartNew();
            try
            {
                using var response = http.PostAsync(url, new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")).GetAwaiter().GetResult();
                string json = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                if (!response.IsSuccessStatusCode) return default;
                using var doc = JsonDocument.Parse(json);
                string content = doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
                using var answer = JsonDocument.Parse(content);
                string label = answer.RootElement.GetProperty("label").GetString() ?? "";
                return labels.Any(l => l.Label == label) ? new VoiceProposal(label, 1.0) : default;
            }
            catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException or KeyNotFoundException or System.Threading.Tasks.TaskCanceledException)
            {
                return default;
            }
            finally { LastMs = clock.Elapsed.TotalMilliseconds; }
        }
    }
}
