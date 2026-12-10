using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace SalesVoice.Experiment
{
    // A label design: the Needle tools for each question and what each call means.
    // map keys are a tool name, or "tool=value" for a tool whose one argument is an enum; values are outcomes.
    public sealed class ToolSetSpec
    {
        public JsonElement Tools { get; init; }
        public Dictionary<string, string> Map { get; init; } = new();

        public string? Outcome(string name, string argumentsJson)
        {
            using var args = JsonDocument.Parse(argumentsJson);
            if (args.RootElement.ValueKind != JsonValueKind.Object) return null;
            foreach (var p in args.RootElement.EnumerateObject())
            {
                if (p.Value.ValueKind != JsonValueKind.String) return null;
                return Map.TryGetValue(name + "=" + p.Value.GetString(), out var o) ? o : null;
            }
            return Map.TryGetValue(name, out var plain) ? plain : null;
        }
    }

    public sealed class DesignSpec
    {
        public string Name { get; init; } = "";
        public string System { get; init; } = "";
        public int Reasoning { get; init; } = 32;
        // What Needle reads: {text} is the caller's words (digits masked), {question} the open question.
        public string Query { get; init; } = "{text}";
        public double Floor { get; init; } = Boundary.NeedleFloor;
        public ToolSetSpec? Safety { get; init; }
        public Dictionary<string, ToolSetSpec> Merged { get; init; } = new();
        public Dictionary<string, ToolSetSpec> Local { get; init; } = new();

        public static DesignSpec Load(string path) =>
            JsonSerializer.Deserialize<DesignSpec>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException("Empty design.");
    }
}
