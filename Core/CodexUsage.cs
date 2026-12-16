using System.Text.Json;
using System.Text.Json.Serialization;

namespace OyeClicky;

public sealed record UsageBreakdown(long InputTokens,long CachedInputTokens,long OutputTokens,
    long ReasoningOutputTokens,long TotalTokens);

public sealed record CodexUsage(UsageBreakdown Last,UsageBreakdown Total,long? ModelContextWindow,string? TurnId=null)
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
        return parsed with {TurnId=parameters.TryGetProperty("turnId",out var turn)?turn.GetString():null};
    }
}

public sealed class TaskUsage
{
    readonly Dictionary<(string Thread,string Turn),UsageBreakdown> session=new();
    readonly HashSet<(string Thread,string Turn)> task=[];
    public UsageBreakdown Task=>Sum(task.Select(key=>session[key]));
    public UsageBreakdown SessionTotal=>Sum(session.Values);
    public void ClearTask()=>task.Clear();
    public void Record(string thread,CodexUsage update)
    {
        if(string.IsNullOrEmpty(update.TurnId)) return;
        var key=(thread,update.TurnId);
        session[key]=update.Last;
        task.Add(key);
    }
    static UsageBreakdown Sum(IEnumerable<UsageBreakdown> events)
    {
        long input=0,cached=0,output=0,reasoning=0,total=0;
        foreach(var entry in events) {
            input+=entry.InputTokens; cached+=entry.CachedInputTokens; output+=entry.OutputTokens;
            reasoning+=entry.ReasoningOutputTokens; total+=entry.TotalTokens;
        }
        return new(input,cached,output,reasoning,total);
    }
}
