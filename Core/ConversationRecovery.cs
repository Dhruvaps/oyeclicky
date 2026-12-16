namespace OyeClicky;

public sealed class MissingCodexThreadException(string message) : InvalidOperationException(message)
{
    public static bool Matches(string? message)
    {
        return message is not null &&
            (message.Contains("no rollout found for thread id", StringComparison.OrdinalIgnoreCase) ||
             message.Contains("thread not found", StringComparison.OrdinalIgnoreCase) ||
             message.Contains("no thread found", StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class ConversationRecovery(string? savedThread)
{
    bool recovered;
    bool answerStarted;
    bool actionStarted;

    public string? Thread { get; private set; } = savedThread;

    public void MarkAnswerStarted() => answerStarted = true;

    // Count dispatch, including an action whose outcome could not be verified.
    public void MarkActionStarted() => actionStarted = true;

    public async Task<T> Run<T>(Func<string?, Task<string>> open, Func<string, Task<T>> work,
        Action<string?> persist, CancellationToken token)
    {
        while (true) {
            token.ThrowIfCancellationRequested();
            try {
                if (Thread == null || !opened) {
                    Thread = await open(Thread);
                    token.ThrowIfCancellationRequested();
                    persist(Thread);
                    opened = true;
                }
                return await work(Thread);
            } catch (MissingCodexThreadException) {
                token.ThrowIfCancellationRequested();
                Thread = null;
                opened = false;
                persist(null);
                if (recovered || actionStarted || answerStarted) throw;
                recovered = true;
            }
        }
    }

    bool opened;
}
