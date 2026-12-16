using System.Text.Json;
using System.Text.Json.Serialization;

namespace OyeClicky;

public sealed record UsageBreakdown(long InputTokens,long CachedInputTokens,long OutputTokens,
    long ReasoningOutputTokens,long TotalTokens);

public sealed record CodexUsage(UsageBreakdown Last,UsageBreakdown Total,long? ModelContextWindow)
{
    static readonly JsonSerializerOptions Protocol=new() {
        PropertyNameCaseInsensitive=true, UnmappedMemberHandling=JsonUnmappedMemberHandling.Skip
    };

    public static CodexUsage? Read(JsonElement notification,string thread)
    {
        if(!notification.TryGetProperty("method",out var method) || method.GetString()!="thread/tokenUsage/updated" ||
            !notification.TryGetProperty("params",out var parameters) ||
            !parameters.TryGetProperty("threadId",out var id) || id.GetString()!=thread ||
            !parameters.TryGetProperty("tokenUsage",out var usage)) return null;
        if(!usage.TryGetProperty("last",out _) || !usage.TryGetProperty("total",out _)) return null;
        var parsed=usage.Deserialize<CodexUsage>(Protocol);
        if (parsed?.Last==null || parsed.Total==null) return null;
        return parsed;
    }
}
