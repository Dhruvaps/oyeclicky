using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OyeClicky;

public enum ProviderKind { Codex, OpenAiCompatible, Ollama, FreeLlmApi }
public enum UsageTier { Subscription, Paid, FreeTier, Local }
public enum TaskRole { Conversation, Visual, Automation, Reasoning, Drawing }
public enum RoutingMode { Smart, Strict }
public enum RoutingPreset { Balanced, Fast, MaximumIntelligence, Custom }

public sealed record ProviderProfile(
    string Id,
    string Name,
    ProviderKind Kind,
    UsageTier Tier,
    string Endpoint,
    bool Enabled,
    bool SupportsVision,
    bool SupportsJsonSchema,
    string DefaultModel,
    string? ApiKey = null,
    int ContextWindow = 0);

public sealed record RoutingConfig(
    string ConversationProviderId = "codex",
    string ConversationModel = "",
    string VisualProviderId = "codex",
    string VisualModel = "",
    string AutomationProviderId = "codex",
    string AutomationModel = "",
    bool AllowFallback = true,
    RoutingMode Mode = RoutingMode.Smart,
    RoutingPreset Preset = RoutingPreset.Balanced,
    string ReasoningProviderId = "codex",
    string ReasoningModel = "",
    string DrawingProviderId = "codex",
    string DrawingModel = "");

public sealed record ProviderTurnUsage(
    string ProviderId,
    string ProviderName,
    UsageTier Tier,
    long InputTokens,
    long CachedInputTokens,
    long OutputTokens,
    long LatencyMs = 0,
    bool TokensReported = true,
    string Model = "")
{
    public long TotalTokens => InputTokens + OutputTokens;
}

public sealed record ProviderTestResult(bool Ok, string Message, long LatencyMs, string[] Models);

/// <summary>
/// Capability-aware AI provider router, local server discovery, usage tracker, and streaming HTTP client.
/// </summary>
public sealed class ProviderRouter
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(2) };

    public List<ProviderProfile> Profiles { get; } = [
        new("codex", "Codex (ChatGPT)", ProviderKind.Codex, UsageTier.Subscription, "", true, true, true, "codex-default", ContextWindow: 128000),
        new("freellmapi", "FreeLLMAPI (Local)", ProviderKind.FreeLlmApi, UsageTier.FreeTier, "http://127.0.0.1:31415/v1", false, true, false, "auto", ContextWindow: 128000),
        new("ollama", "Ollama (Local)", ProviderKind.Ollama, UsageTier.Local, "http://localhost:11434", false, true, true, "llama3.2", ContextWindow: 32768),
        new("openai", "OpenAI-Compatible", ProviderKind.OpenAiCompatible, UsageTier.Paid, "https://api.openai.com/v1", false, true, true, "gpt-4o-mini", ContextWindow: 128000)
    ];

    public RoutingConfig Routing { get; set; } = new();

    readonly Dictionary<string, (long Input, long Cached, long Output, int Calls, long TotalLatencyMs, bool AnyReported)> totals = new(StringComparer.Ordinal);
    public int FallbackCount { get; private set; }
    public int LocalOperationCount { get; private set; }

    public void RecordLocalOperation() => LocalOperationCount++;
    public void RecordFallback() => FallbackCount++;

    /// <summary>
    /// Reads the local FreeLLMAPI desktop configuration if present to determine its configured API port.
    /// </summary>
    public static int? DetectFreeLlmApiPort()
    {
        try {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string cfg = Path.Combine(appData, "FreeLLMAPI", "config.json");
            if (!File.Exists(cfg)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(cfg));
            if (doc.RootElement.TryGetProperty("port", out var p) && p.TryGetInt32(out int port) && port is > 0 and <= 65535)
                return port;
        } catch { /* Ignore unreadable config */ }
        return null;
    }

    /// <summary>
    /// Selects the ordered list of authorized, capable providers for the given task role and image requirement.
    /// In <see cref="RoutingMode.Strict"/>, returns only the explicitly selected provider without fallback.
    /// </summary>
    public IReadOnlyList<(ProviderProfile Profile, string Model)> ResolveCandidates(TaskRole role, bool requiresVision, bool codexSignedIn)
    {
        var (primaryId, modelOverride) = role switch {
            TaskRole.Visual => (Routing.VisualProviderId, Routing.VisualModel),
            TaskRole.Automation => (Routing.AutomationProviderId, Routing.AutomationModel),
            TaskRole.Reasoning => (Routing.ReasoningProviderId, Routing.ReasoningModel),
            TaskRole.Drawing => (Routing.DrawingProviderId, Routing.DrawingModel),
            _ => (Routing.ConversationProviderId, Routing.ConversationModel)
        };
        var candidates = new List<(ProviderProfile, string)>();
        bool IsUsable(ProviderProfile p) => p.Enabled && (!requiresVision || p.SupportsVision) &&
            (p.Kind != ProviderKind.Codex || codexSignedIn) &&
            (p.Kind != ProviderKind.OpenAiCompatible || !string.IsNullOrWhiteSpace(p.ApiKey));

        var primary = Profiles.FirstOrDefault(p => p.Id == primaryId);
        if (primary != null && IsUsable(primary))
            candidates.Add((primary, string.IsNullOrWhiteSpace(modelOverride) ? primary.DefaultModel : modelOverride));

        if (Routing.Mode == RoutingMode.Smart && Routing.AllowFallback) {
            foreach (var p in Profiles) {
                if (p.Id == primaryId || !IsUsable(p)) continue;
                candidates.Add((p, p.DefaultModel));
            }
        }
        return candidates;
    }

    public void RecordUsage(ProviderTurnUsage usage)
    {
        totals.TryGetValue(usage.ProviderId, out var prev);
        totals[usage.ProviderId] = (
            prev.Input + usage.InputTokens,
            prev.Cached + usage.CachedInputTokens,
            prev.Output + usage.OutputTokens,
            prev.Calls + 1,
            prev.TotalLatencyMs + usage.LatencyMs,
            prev.AnyReported || usage.TokensReported);
    }

    public string FormatUsageSummary()
    {
        if (totals.Count == 0 && LocalOperationCount == 0)
            return "No provider usage recorded in this session yet.";
        var lines = new List<string>();
        foreach (var (id, counts) in totals) {
            var profile = Profiles.FirstOrDefault(p => p.Id == id);
            string tier = profile?.Tier switch {
                UsageTier.Local => "Local",
                UsageTier.FreeTier => "Free-tier",
                UsageTier.Subscription => "Subscription",
                _ => "Paid"
            };
            long avgMs = counts.Calls > 0 ? counts.TotalLatencyMs / counts.Calls : 0;
            string tokens = counts.AnyReported
                ? $"{counts.Input:N0} in ({counts.Cached:N0} cached) • {counts.Output:N0} out"
                : "token counts unavailable";
            lines.Add($"{profile?.Name ?? id} [{tier}]: {tokens} • {counts.Calls} calls ({avgMs} ms avg)");
        }
        if (LocalOperationCount > 0 || FallbackCount > 0)
            lines.Add($"Local zero-token ops: {LocalOperationCount} • Fallbacks: {FallbackCount}");
        return string.Join("\n", lines);
    }

    /// <summary>
    /// Discovers locally available models from an Ollama server.
    /// </summary>
    public static async Task<string[]> DiscoverOllamaModels(string endpoint, CancellationToken token)
    {
        string baseUri = endpoint.TrimEnd('/');
        using var response = await Http.GetAsync($"{baseUri}/api/tags", token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token).ConfigureAwait(false));
        if (!doc.RootElement.TryGetProperty("models", out var models)) return [];
        return models.EnumerateArray()
            .Select(m => m.TryGetProperty("name", out var n) ? n.GetString() : null)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => n!)
            .ToArray();
    }

    /// <summary>
    /// Discovers models exposed by an OpenAI-compatible or FreeLLMAPI <c>/models</c> endpoint.
    /// </summary>
    public static async Task<string[]> DiscoverOpenAiModels(string endpoint, string? apiKey, CancellationToken token)
    {
        string url = endpoint.TrimEnd('/') + "/models";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (!string.IsNullOrWhiteSpace(apiKey))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        using var response = await Http.SendAsync(req, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token).ConfigureAwait(false));
        if (!doc.RootElement.TryGetProperty("data", out var data)) return [];
        return data.EnumerateArray()
            .Select(m => m.TryGetProperty("id", out var id) ? id.GetString() : null)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id!)
            .ToArray();
    }

    /// <summary>
    /// Tests connectivity and measures round-trip latency to a configured provider endpoint.
    /// </summary>
    public static async Task<ProviderTestResult> TestConnectionAsync(ProviderProfile profile, CancellationToken token)
    {
        if (profile.Kind == ProviderKind.Codex)
            return new(true, "Codex uses local ChatGPT sign-in.", 0, ["codex-default"]);
        var sw = Stopwatch.StartNew();
        try {
            string[] models = profile.Kind == ProviderKind.Ollama
                ? await DiscoverOllamaModels(profile.Endpoint, token).ConfigureAwait(false)
                : await DiscoverOpenAiModels(profile.Endpoint, profile.ApiKey, token).ConfigureAwait(false);
            sw.Stop();
            return new(true, $"Connected ({models.Length} models) in {sw.ElapsedMilliseconds} ms", sw.ElapsedMilliseconds, models);
        } catch (Exception ex) {
            sw.Stop();
            return new(false, ex.Message, sw.ElapsedMilliseconds, []);
        }
    }

    /// <summary>
    /// Sends a structured proposal request to an OpenAI-compatible, FreeLLMAPI, or Ollama endpoint.
    /// </summary>
    public static async Task<(Proposal Proposal, ProviderTurnUsage Usage)> AskHttpProvider(
        ProviderProfile profile,
        string model,
        string prompt,
        string? imageDataUrl,
        Action<string> emit,
        CancellationToken token)
    {
        if (profile.Kind == ProviderKind.Ollama)
            return await AskOllama(profile, model, prompt, imageDataUrl, emit, token).ConfigureAwait(false);

        var sw = Stopwatch.StartNew();
        string effectiveModel = string.IsNullOrWhiteSpace(model) ? profile.DefaultModel : model;
        string url = profile.Endpoint.TrimEnd('/') + "/chat/completions";
        var userContent = new List<object> { new { type = "text", text = prompt } };
        if (imageDataUrl != null && profile.SupportsVision)
            userContent.Add(new { type = "image_url", image_url = new { url = imageDataUrl } });

        var payload = new Dictionary<string, object> {
            ["model"] = effectiveModel,
            ["stream"] = true,
            ["messages"] = new object[] {
                new { role = "system", content = Proposal.Instructions + "\nRespond ONLY with a single JSON object matching {\"action\":string,\"target\":integer,\"value\":string,\"reply\":string}." },
                new { role = "user", content = userContent }
            }
        };
        if (profile.SupportsJsonSchema)
            payload["response_format"] = new { type = "json_object" };

        using var req = new HttpRequestMessage(HttpMethod.Post, url) {
            Content = new StringContent(JsonSerializer.Serialize(payload, Json), Encoding.UTF8, "application/json")
        };
        if (!string.IsNullOrWhiteSpace(profile.ApiKey))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", profile.ApiKey);

        using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        using var stream = await resp.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var reader = new StreamReader(stream);

        var replyStream = new ReplyStream();
        long inputTokens = 0, cachedTokens = 0, outputTokens = 0;
        bool tokensReported = false;
        while (await reader.ReadLineAsync(token).ConfigureAwait(false) is { } line) {
            token.ThrowIfCancellationRequested();
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
            string data = line[5..].Trim();
            if (data == "[DONE]") break;
            if (data.Length == 0) continue;
            using var doc = JsonDocument.Parse(data);
            var root = doc.RootElement;
            if (root.TryGetProperty("model", out var rm) && rm.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(rm.GetString()))
                effectiveModel = rm.GetString()!;
            if (root.TryGetProperty("usage", out var u) && u.ValueKind == JsonValueKind.Object) {
                tokensReported = true;
                if (u.TryGetProperty("prompt_tokens", out var pt)) inputTokens = pt.GetInt64();
                if (u.TryGetProperty("completion_tokens", out var ct)) outputTokens = ct.GetInt64();
                if (u.TryGetProperty("prompt_tokens_details", out var ptd) && ptd.TryGetProperty("cached_tokens", out var c))
                    cachedTokens = c.GetInt64();
            }
            if (root.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0) {
                var delta = choices[0].TryGetProperty("delta", out var d) ? d : default;
                if (delta.ValueKind == JsonValueKind.Object && delta.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.String) {
                    string chunk = c.GetString() ?? "";
                    if (chunk.Length > 0) replyStream.Append(chunk, emit);
                }
            }
        }
        sw.Stop();
        var proposal = replyStream.Finish(emit);
        return (proposal, new(profile.Id, profile.Name, profile.Tier, inputTokens, cachedTokens, outputTokens, sw.ElapsedMilliseconds, tokensReported, effectiveModel));
    }

    static async Task<(Proposal Proposal, ProviderTurnUsage Usage)> AskOllama(
        ProviderProfile profile,
        string model,
        string prompt,
        string? imageDataUrl,
        Action<string> emit,
        CancellationToken token)
    {
        var sw = Stopwatch.StartNew();
        string effectiveModel = string.IsNullOrWhiteSpace(model) ? profile.DefaultModel : model;
        string url = profile.Endpoint.TrimEnd('/') + "/api/chat";
        var msg = new Dictionary<string, object> {
            ["role"] = "user",
            ["content"] = prompt
        };
        if (imageDataUrl != null && profile.SupportsVision) {
            int comma = imageDataUrl.IndexOf(',');
            string b64 = comma >= 0 ? imageDataUrl[(comma + 1)..] : imageDataUrl;
            msg["images"] = new[] { b64 };
        }
        var payload = new {
            model = effectiveModel,
            stream = true,
            format = "json",
            messages = new object[] {
                new { role = "system", content = Proposal.Instructions + "\nRespond ONLY with JSON {\"action\":string,\"target\":integer,\"value\":string,\"reply\":string}." },
                msg
            }
        };
        using var req = new HttpRequestMessage(HttpMethod.Post, url) {
            Content = new StringContent(JsonSerializer.Serialize(payload, Json), Encoding.UTF8, "application/json")
        };
        using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        using var stream = await resp.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var reader = new StreamReader(stream);

        var replyStream = new ReplyStream();
        long inputTokens = 0, outputTokens = 0;
        bool tokensReported = false;
        while (await reader.ReadLineAsync(token).ConfigureAwait(false) is { } line) {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(line)) continue;
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.TryGetProperty("message", out var m) && m.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.String) {
                string chunk = c.GetString() ?? "";
                if (chunk.Length > 0) replyStream.Append(chunk, emit);
            }
            if (root.TryGetProperty("done", out var d) && d.GetBoolean()) {
                tokensReported = true;
                if (root.TryGetProperty("prompt_eval_count", out var pec)) inputTokens = pec.GetInt64();
                if (root.TryGetProperty("eval_count", out var ec)) outputTokens = ec.GetInt64();
                break;
            }
        }
        sw.Stop();
        var proposal = replyStream.Finish(emit);
        return (proposal, new(profile.Id, profile.Name, UsageTier.Local, inputTokens, 0, outputTokens, sw.ElapsedMilliseconds, tokensReported, effectiveModel));
    }
}
