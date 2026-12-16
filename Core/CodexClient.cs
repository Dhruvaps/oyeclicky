using System.Diagnostics;
using System.Text.Json;

namespace OyeClicky;

// One sequential request stream per app-server process. Codex owns auth and thread storage.
public sealed class CodexClient : IDisposable, IAsyncDisposable
{
    readonly Process server;
    readonly CancellationToken token;
    readonly CancellationTokenRegistration cancel;
    int serial;
    static readonly JsonSerializerOptions json=new() { MaxDepth=100 };

    public CodexClient(string exe,string folder,CancellationToken token,bool isolated=true)
    {
        this.token=token;
        Directory.CreateDirectory(folder);
        var start=new ProcessStartInfo(exe) {
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Directory.CreateDirectory(Path.Combine(folder,"empty-workspace")).FullName,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardInputEncoding=new System.Text.UTF8Encoding(false),StandardOutputEncoding=System.Text.Encoding.UTF8
        };
        if(isolated) {
            start.Environment["CODEX_HOME"]=Directory.CreateDirectory(Path.Combine(folder,"codex")).FullName;
            foreach(var key in new[]{"OPENAI_API_KEY","CODEX_API_KEY","CODEX_THREAD_ID"}) start.Environment.Remove(key);
        }
        foreach(var flag in new[]{"features.shell_tool=false","features.unified_exec=false","features.multi_agent=false",
            "features.apps=false","web_search=\"disabled\"","sandbox_mode=\"read-only\"","approval_policy=\"never\""}) {
            start.ArgumentList.Add("-c"); start.ArgumentList.Add(flag);
        }
        start.ArgumentList.Add("app-server");
        server=Process.Start(start) ?? throw new InvalidOperationException("Codex launch failed");
        server.BeginErrorReadLine();
        cancel=token.Register(Kill);
    }
    void Kill() { try { if(!server.HasExited) server.Kill(true); } catch(InvalidOperationException){} }
    public void Dispose() { cancel.Dispose(); Kill(); server.Dispose(); }

    public async ValueTask DisposeAsync()
    {
        try {
            // Allow app-server to flush the just-completed rollout on a normal exit.
            server.StandardInput.Close();
            using var limit=new CancellationTokenSource(TimeSpan.FromMilliseconds(900));
            await server.WaitForExitAsync(limit.Token).ConfigureAwait(false);
        } catch(OperationCanceledException) {
        } catch(IOException) {
        } finally { Dispose(); }
    }
    async Task Send(object msg) {
        await server.StandardInput.WriteLineAsync(JsonSerializer.Serialize(msg,json).AsMemory(),token);
        await server.StandardInput.FlushAsync(token);
    }
    async Task<JsonElement> Next()
    {
        var line=await server.StandardOutput.ReadLineAsync(token) ?? throw new IOException("Codex closed the connection");
        using var doc=JsonDocument.Parse(line);
        var x=doc.RootElement.Clone();
        if(x.TryGetProperty("method",out _) && x.TryGetProperty("id",out var id)) {
            await Send(new {id,error=new{code=-32601,message="External tools disabled"}});
            throw new InvalidOperationException("Codex requested an unsupported tool");
        }
        return x;
    }
    async Task<JsonElement> Call(string method,object args,Action<JsonElement>? notification=null)
    {
        int id=++serial;
        await Send(new {id,method,@params=args});
        while(true) {
            var x=await Next();
            if(!x.TryGetProperty("id",out var n)||n.GetInt32()!=id) { notification?.Invoke(x); continue; }
            if(x.TryGetProperty("error",out var e)) throw Failure(e.GetProperty("message").GetString());
            return x.GetProperty("result");
        }
    }
    static Exception Failure(string? message) => MissingCodexThreadException.Matches(message)
        ? new MissingCodexThreadException("The saved Codex conversation is no longer available.")
        : new InvalidOperationException(message);

    public async Task<bool> Connect()
    {
        await Call("initialize",new{clientInfo=new{name="oyeclicky",title="OyeClicky",version="0.3.0"}});
        await Send(new{method="initialized"});
        return (await Call("account/read",new{refreshToken=false})).GetProperty("account").ValueKind==JsonValueKind.Object;
    }
    public async Task Login(Action<Uri> open)
    {
        var login=await Call("account/login/start",new{type="chatgpt"});
        var uri=new Uri(login.GetProperty("authUrl").GetString()!);
        if(uri.Scheme!="https" || uri.Host!="auth.openai.com") throw new InvalidOperationException("Unexpected login destination");
        open(uri);
        while(true) {
            var msg=await Next();
            if(msg.GetProperty("method").GetString()!="account/login/completed") continue;
            var p=msg.GetProperty("params");
            if(!p.GetProperty("success").GetBoolean()) throw new InvalidOperationException("Sign-in failed");
            return;
        }
    }
    public async Task Logout() => await Call("account/logout",new{});
    public async Task<string> Thread(string? existing)
    {
        var args=new Dictionary<string,object> {
            ["sandbox"]="read-only",["approvalPolicy"]="never",["baseInstructions"]=Proposal.Instructions
        };
        if(existing!=null) args["threadId"]=existing;
        var result=await Call(existing==null?"thread/start":"thread/resume",args);
        return result.GetProperty("thread").GetProperty("id").GetString()!;
    }
    public async Task<Proposal> Ask(string thread,string message,string? image,Action<string> emit,
        Action<CodexUsage>? usage=null)
    {
        var input=new List<object>{new{type="text",text=message}};
        if(image!=null) input.Add(new{type="image",url=image});
        var pending=new Queue<JsonElement>();
        var result=await Call("turn/start",new{threadId=thread,input,outputSchema=Proposal.Schema}, note=>{
            if (pending.Count>=1024) throw new InvalidDataException("Too many events before turn start");
            pending.Enqueue(note);
        });
        var id=result.GetProperty("turn").GetProperty("id").GetString();
        var replies=new Dictionary<string,ReplyStream>();
        var commentary=new HashSet<string>();
        string? lastComplete=null;
        string? streamingItem=null;
        void Emit(string item,string phrase) {
            streamingItem??=item;
            if(streamingItem==item) emit(phrase);
        }
        while(true) {
            var x=pending.TryDequeue(out var note)?note:await Next();
            if(usage!=null && CodexUsage.Read(x,thread) is { } update && (update.TurnId==null || update.TurnId==id))
                usage(update with {TurnId=id});
            string? method=x.TryGetProperty("method",out var name)?name.GetString():null;
            if (method=="error" && x.TryGetProperty("params",out var notification) &&
                notification.TryGetProperty("threadId",out var failedThread) && failedThread.GetString()==thread &&
                notification.TryGetProperty("turnId",out var failedTurn) && failedTurn.GetString()==id &&
                notification.TryGetProperty("error",out var reported) && reported.TryGetProperty("message",out var error) &&
                MissingCodexThreadException.Matches(error.GetString()))
                throw Failure(error.GetString());
            if(method is not ("item/started" or "item/agentMessage/delta" or "item/completed" or "turn/completed")) continue;
            var p=x.GetProperty("params");
            if(p.GetProperty("threadId").GetString()!=thread) continue;
            if(method=="turn/completed") {
                var turn=p.GetProperty("turn");
                if(turn.GetProperty("id").GetString()!=id) continue;
                if(turn.GetProperty("status").GetString()!="completed")
                    throw Failure(turn.TryGetProperty("error",out var err) && err.ValueKind==JsonValueKind.Object ?
                        err.GetProperty("message").GetString() : "Codex turn interrupted");
                string selected=lastComplete ?? streamingItem ?? throw new InvalidDataException("Codex returned no answer");
                var proposal=replies[selected].Finish(phrase=>{
                    if(streamingItem==null||streamingItem==selected) Emit(selected,phrase);
                });
                if(streamingItem!=null && streamingItem!=selected) {
                    if(proposal.Action!="answer") throw new InvalidDataException("Codex changed from an answer to an action");
                    emit(proposal.Reply);
                }
                return proposal;
            }
            if(p.GetProperty("turnId").GetString()!=id) continue;
            if(method=="item/agentMessage/delta") {
                string itemId=p.GetProperty("itemId").GetString()!;
                if(commentary.Contains(itemId)) continue;
                if(!replies.TryGetValue(itemId,out var reply)) replies[itemId]=reply=new ReplyStream();
                reply.Append(p.GetProperty("delta").GetString()!,phrase=>Emit(itemId,phrase));
                continue;
            }
            var item=p.GetProperty("item");
            if(item.GetProperty("type").GetString()!="agentMessage") continue;
            string key=item.GetProperty("id").GetString()!;
            if(item.TryGetProperty("phase",out var phase) && phase.GetString()=="commentary") {
                commentary.Add(key);
                continue;
            }
            if(method!="item/completed") continue;
            string? final=item.GetProperty("text").GetString();
            if(string.IsNullOrWhiteSpace(final)) continue;
            if(!replies.TryGetValue(key,out var completed)) replies[key]=completed=new ReplyStream();
            if(completed.Json.Length==0) completed.Append(final,phrase=>Emit(key,phrase));
            lastComplete=key;

        }
    }
}
