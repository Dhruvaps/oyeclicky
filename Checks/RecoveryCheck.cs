using OyeClicky;

static class RecoveryCheck
{
    public static async Task Run()
    {
        var old=Guid.NewGuid().ToString();
        var fresh=Guid.NewGuid().ToString();
        var recovered = new ConversationRecovery(old);
        var saves = new List<string?>();
        int attempts = 0;
        var result=await recovered.Run(Open,Work,saves.Add,CancellationToken.None);
        if(result!="verified" || attempts!=2 || !saves.SequenceEqual([old,null,fresh]))
            throw new Exception("Missing-turn recovery did not replace the session exactly once");

        Task<string> Open(string? id) => Task.FromResult(id ?? fresh);
        Task<string> Work(string id) {
            attempts++;
            if(id==old) throw new MissingCodexThreadException("no rollout found for thread id");
            return Task.FromResult("verified");
        }

        foreach (bool answerStarted in new[]{false,true}) {
            saves.Clear();
            attempts=0;
            var guarded=new ConversationRecovery(old);
            await guarded.Run(Open,Task.FromResult,saves.Add,CancellationToken.None);
            if(answerStarted) guarded.MarkAnswerStarted();
            else guarded.MarkActionStarted();
            try {
                await guarded.Run(Open,Work,saves.Add,CancellationToken.None);
                throw new Exception("An interrupted task was replayed");
            } catch(MissingCodexThreadException) {
                if(attempts!=1 || !saves.SequenceEqual([old,null]))
                    throw new Exception("The stale session was retained or dispatched again");
            }
        }
        Console.WriteLine("Conversation recovery and no replay checks passed");
    }

    public static async Task Probe(CodexClient client, CancellationToken token)
    {
        var unknown=Guid.NewGuid().ToString();
        var recovery=new ConversationRecovery(unknown);
        int opens=0;
        var thread=await recovery.Run(id=>{
            opens++;
            return client.Thread(id);
        },Task.FromResult,_=>{},token);
        if(opens!=2 || !Guid.TryParse(thread,out _) || thread==unknown)
            throw new Exception("The official app-server did not recover from the missing thread");
        Console.WriteLine("Real Codex app-server missing thread recovered");
    }
}
