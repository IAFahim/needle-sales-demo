using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

sealed class LocalLlm : IDisposable
{
    const string Acknowledgments = "Thanks. | Got it. | Thanks for clarifying. | I appreciate that. | Understood.";
    readonly HttpClient http = new(new SocketsHttpHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 32768 };
    readonly SemaphoreSlim available = new(1);
    readonly Uri? endpoint;
    readonly string? model;

    public LocalLlm(string? url, string? model, string? key)
    {
        if (string.IsNullOrWhiteSpace(url) && string.IsNullOrWhiteSpace(model)) return;
        if (string.IsNullOrWhiteSpace(model) || !Uri.TryCreate(url?.TrimEnd('/') + "/chat/completions", UriKind.Absolute, out endpoint) ||
            endpoint.Scheme is not ("http" or "https") || endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0)
            throw new InvalidOperationException("Set SOLER_LLM_URL to the OpenAI-compatible base URL and SOLER_LLM_MODEL to its model ID.");
        this.model = model;
        if (!string.IsNullOrEmpty(key)) http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
    }

    public readonly System.Collections.Concurrent.ConcurrentDictionary<(int, string), string> ShortAnswers = new();
    public bool Configured => endpoint is not null;
    public string Name => model ?? "Qwen4";

    public async Task<(string Intent, string Speech)> Think(string system, object input, Dictionary<string, string>? facts = null)
    {
        var (value, _) = await Complete(system, input, true);
        if (value is not null)
        {
            try
            {
                using var doc = JsonDocument.Parse(value);
                var result = doc.RootElement;
                var intent = result.GetProperty("intent").GetString()?.Trim().ToLowerInvariant();
                var speech = result.GetProperty("speech").GetString()?.Trim();
                if (intent is not null && speech is not null)
                {
                    if (facts != null && result.TryGetProperty("facts", out var extras) && extras.ValueKind == JsonValueKind.Object)
                        foreach (var item in extras.EnumerateObject())
                            if (item.Value.ValueKind == JsonValueKind.String && item.Value.GetString() is string quote)
                                facts[item.Name] = quote;
                    return (intent, speech);
                }
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException) { }
        }
        return ("unavailable", "");
    }

    public async Task<(string? Label, string Status)> Label(string prompt, string reply)
    {
        var (value, status) = await Complete(
            "Read the synthetic caller reply against this one question. Reply with exactly yes, no, or unclear. " +
            "Use unclear for hedges, side talk, competing meanings, questions about the call, and any request to stop.", new { prompt, reply });
        var label = value?.TrimEnd('.').ToLowerInvariant();
        return label is "yes" or "no" or "unclear" ? (label, status) : (null, value is null ? status : "Invalid label");
    }

    public async Task<(string Text, string Source)> Say(string prompt)
    {
        var (value, status) = await Complete(
            "Choose one brief acknowledgement that naturally leads to the next approved line. Output only one verbatim choice: " + Acknowledgments,
            new { prompt });
        return value is not null && Acknowledgments.Split(" | ").Contains(value, StringComparer.Ordinal)
            ? ($"{value} {prompt}", $"{model} + script") : (prompt, $"Script · {status}");
    }

    async Task<(string? Value, string Status)> Complete(string system, object input, bool brain = false)
    {
        if (endpoint is null) return (null, "LLM unconfigured");
        // Allow an in-flight Qwen turn to finish when a replay and a call overlap.
        // Keep wait + inference within the local runner's 30-second request budget.
        if (!await available.WaitAsync(brain ? 12000 : 0)) return (null, "LLM busy");
        try
        {
            using var response = await http.PostAsJsonAsync(endpoint, new
            {
                model, temperature = 0, max_tokens = brain ? 120 : 32, stream = false,
                response_format = new { type = brain ? "json_object" : "text" },
                chat_template_kwargs = new { enable_thinking = false },
                messages = new[] { new { role = "system", content = system }, new { role = "user", content = JsonSerializer.Serialize(input) } }
            });
            if (response.StatusCode != HttpStatusCode.OK) return (null, "LLM unavailable");
            using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync());
            return (body.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()?.Trim(), "Returned");
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException)
        {
            return (null, "LLM unavailable");
        }
        finally { available.Release(); }
    }

    public void Dispose()
    {
        http.Dispose();
        available.Dispose();
    }
}
