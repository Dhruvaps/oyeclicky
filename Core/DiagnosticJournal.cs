using System.Text.Json;

namespace OyeClicky;

public enum JournalEvent
{
    Started, Display, VoiceStarted, VoicePartial, VoiceFinal, VoiceFailed, TaskStarted, ThreadRecovered,
    ToolProposed, ControlLocated, ToolStarted, ToolVerified, TaskVerified, TaskFailed, Cancelled, FirstReply, Exported, AuthorizationDecision, AuthorizationGranted, AuthorizationRevoked, TokenUsage
}

// Deliberately accepts only enumerated events, numbers and timing.
public sealed class DiagnosticJournal(string path, long maxBytes = 256 * 1024)
{
    readonly object sync = new();

    public static int Operation(string action) => Array.IndexOf(Proposal.Operations, action);

    public void Write(JournalEvent kind, long elapsedMs = 0, int detail = 0, int extra = 0)
    {
        lock (sync) {
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (File.Exists(path) && new FileInfo(path).Length >= maxBytes) File.Move(path, path+".previous", true);
                var entry = JsonSerializer.Serialize(new {
                    time=DateTimeOffset.UtcNow, kind=kind.ToString(), elapsedMs, detail, extra
                });
                File.AppendAllText(path,entry+Environment.NewLine);
            } catch (IOException) { }
              catch (UnauthorizedAccessException) { }
        }
    }

    public string Export(string version)
    {
        lock (sync) {
            string Read(string file) => File.Exists(file)?File.ReadAllText(file):"";
            return $"OyeClicky {version}\nOS {Environment.OSVersion.VersionString}\n"+
                $"Uptime {Environment.TickCount64} ms, processors {Environment.ProcessorCount}\n"+
                $"Tool IDs {string.Join(", ",Proposal.Operations.Select((name,id)=>$"{id}={name}"))}\n"+
                Read(path+".previous")+Read(path);
        }
    }
}
