using OyeClicky;

var screen = new MonitorBounds(-3440, -200, 3440, 1440);
var tests = new (string Name, Func<bool> Run)[] {
    ("round trip", () => {
        for (int y = -200; y < 1240; y += 17)
        for (int x = -3440; x < 0; x += 13) {
            var point = screen.Normalize(x, y);
            if (screen.Target(point.X, point.Y) != (x, y)) return false;
        }
        return true;
    }),
    ("single pixel", () => new MonitorBounds(5, 7, 1, 1).Normalize(5, 7) == (0, 0)),
    ("exclusive right", () => Rejects<ArgumentOutOfRangeException>(() => screen.Normalize(0, 0))),
    ("exclusive bottom", () => Rejects<ArgumentOutOfRangeException>(() => screen.Normalize(-1, 1240))),
    ("distant origin", () => Rejects<ArgumentOutOfRangeException>(() => screen.Normalize(int.MaxValue, 0))),
    ("hotkey", () => Diagnostics.TalkKey("v") == 86),
    ("invalid chord", () => Rejects<ArgumentException>(() => Diagnostics.TalkKey("F9"))),
    ("cpu capacity", () => Diagnostics.Cpu(TimeSpan.FromSeconds(1),TimeSpan.FromSeconds(2),4) == 12.5),
    ("portrait", () => { int[] a = [1,2,3,4,5,6]; return Diagnostics.Rotate(a,3,2,1) == (2,3) && a.SequenceEqual([4,1,5,2,6,3]) && Diagnostics.Rotate(a,2,3,3) == (3,2) && a.SequenceEqual([1,2,3,4,5,6]); }),
    ("inverted", () => { int[] a = [1,2]; Diagnostics.Rotate(a,2,1,2); return a.SequenceEqual([2,1]); }),
    ("bad pitch", () => Rejects<ArgumentException>(() => Diagnostics.Rotate([1],2,2,0))),
    ("signed PCM", () => Models.Pcm16([0,128,0,0,255,127],6).SequenceEqual([-1f,0f,32767f/32768])),
    ("partial PCM", () => Rejects<ArgumentException>(() => Models.Pcm16([1],1))),
    ("sentence split", () => Models.Phrases("One. Two?").SequenceEqual(["One.","Two?"])),
    ("phrase bound", () => Models.Phrases(new string('x',321)).Select(s=>s.Length).SequenceEqual([160,160,1])),
    ("stop priority", () => Proposal.Stop(" Stop! ") && !Proposal.Stop("stopwatch")),
    ("screen trigger", () => Proposal.NeedsScreen("What is currently on my screen?") && !Proposal.NeedsScreen("What's a star?")),
    ("no command execution", () => Rejects<InvalidDataException>(() => Proposal.Parse("""{"action":"shell","target":0,"value":"","reply":""}"""))),
    ("no control characters", () => Rejects<InvalidDataException>(() => Proposal.Parse("""{"action":"type","target":2,"value":"a\nb","reply":""}"""))),
    ("encoded search", () => Proposal.SearchUrl("a&b")=="https://www.google.com/search?q=a%26b"),
    ("negative control", () => Rejects<InvalidDataException>(() => Proposal.Parse("""{"action":"point","target":-2,"value":"","reply":""}"""))),
    ("incremental speech", () => {
        var stream=new ReplyStream();
        string spoken="";
        stream.Append("{\"action\":\"answer\",\"target\":0,\"value\":\"\",\"reply\":\"One. Tw",s=>spoken+=s);
        if(spoken!="One.") return false;
        stream.Append("o\"}",s=>spoken+=s);
        return stream.Finish(s=>spoken+=s).Reply==spoken && spoken=="One. Two";
    }),
    ("no speech from tools", () => {
        var stream=new ReplyStream();
        stream.Append("""{"action":"click","target":1,"value":"","reply":"Unsafe."}""",_=>throw new Exception());
        return stream.Finish(_=>throw new Exception()).Action=="click";
    }),
    ("voice release first", () => {
        var turn = new VoiceSubmission();
        return turn.Release()==null && turn.Complete(" open calculator ")=="open calculator" &&
            turn.Release()==null && turn.Complete("again")==null;
    }),
    ("voice endpoint first", () => {
        var turn = new VoiceSubmission();
        return turn.Complete("open calculator")==null && turn.Release()=="open calculator" && turn.Release()==null;
    }),
    ("empty voice command", () => {
        var turn = new VoiceSubmission();
        return turn.Release()==null && turn.Complete("   ")==null;
    }),
    ("local Explorer intent", () => Routine.Parse("Open Windows File Explorer.")==new Routine("open","explorer","")),
    ("local Chrome intent", () => Routine.Parse("Search for cars on new tab in Chrome")==new Routine("search","chrome","cars")),
    ("local Notepad intent", () => Routine.Parse("Open Notepad and type Hello Dhruva.")==new Routine("type","notepad","Hello Dhruva.")),
    ("local switch and scroll", () => Routine.Parse("Switch to Chrome.")==new Routine("switch","chrome","") &&
        Routine.Parse("Scroll down.")==new Routine("scroll","","down")),
    ("review consequential commands", () => {
        var routine = Routine.Parse("Open Calculator");
        return Routine.Parse("Open Explorer and delete my files")==null &&
            DesktopPolicy.Decide(DesktopMode.Guide,routine)==Permission.Denied &&
            DesktopPolicy.Decide(DesktopMode.Review,routine)==Permission.Confirm &&
            DesktopPolicy.Decide(DesktopMode.AssistedDrive,routine)==Permission.Execute &&
            DesktopPolicy.Decide(DesktopMode.AssistedDrive,null)==Permission.Confirm;
    }),
    ("verify displayed address", () => Proposal.IsSearchAddress("www.google.com/search?q=new+cars","new cars") &&
        !Proposal.IsSearchAddress("https://www.google.com.example/search?q=new+cars","new cars") &&
        !Proposal.IsSearchAddress("https://www.google.com/search?q=new+cars&q=wrong","new cars")),
    ("map visual point on secondary display", () => {
        var (x,y)=Proposal.ImagePoint("0.5,0.25");
        return new MonitorBounds(-3440,-900,3440,1440).Target(x,y)==(-1720,-540);
    }),
    ("reject offscreen visual points", () => Rejects<ArgumentException>(() => Proposal.ImagePoint("1.1,0")) &&
        Rejects<ArgumentException>(() => Proposal.ImagePoint("NaN,0"))),
    ("accessibility and image inspection", () => !Proposal.PrefersImage("Show me the close button") &&
        Proposal.PrefersImage("What is currently on my screen?") &&
        Proposal.NeedsImageForControl("Show me the Share button in ChatGPT",["Close","New tab"]) &&
        !Proposal.NeedsImageForControl("Show me the Share button in ChatGPT",["Share conversation"])),
    ("application intent uses bounded name", () => new WindowLabel(1,"chrome","ChatGPT — Google Chrome").IsNamedIn("Show me Share in ChatGPT") &&
        !new WindowLabel(1,"calc","Calculator").IsNamedIn("Recalculate a number")),
    ("direct calculator authorization", () => {
        using var auth=new TaskAuthorization(DesktopMode.AssistedDrive,"Open Calculator and calculate 245 × 36",null,CancellationToken.None);
        var launch=new DesktopTarget(0,0,"calculator","Calculator");
        var window=new DesktopTarget(42,13,"CalculatorApp","Calculator");
        if(auth.Evaluate(new(new("open",0,"calculator",""),launch))!=TaskPermission.Authorized) return false;
        auth.BindLaunch(launch,window);
        return new[]{"Two","Four","Five","Multiply by","Three","Six","Equals"}.All(label=>
            auth.Evaluate(new(new("click",1,"",""),window,label,"Number pad",Grounded:true))==TaskPermission.Authorized);
    }),
    ("dynamic scoped inputs and sensitive actions", () => {
        var target=new DesktopTarget(42,13,"writer","Untitled");
        using var auth=new TaskAuthorization(DesktopMode.AssistedDrive,"Type hello and scroll down",target,CancellationToken.None);
        return auth.Evaluate(new(new("type",1,"hello",""),target,"Document","Editor",Grounded:true))==TaskPermission.Authorized &&
            auth.Evaluate(new(new("key",0,"Ctrl+F",""),target,Grounded:true))==TaskPermission.Authorized &&
            auth.Evaluate(new(new("click",2,"",""),target,"Send message","Dialog",Grounded:true))==TaskPermission.ConfirmAction &&
            auth.Evaluate(new(new("key",0,"Enter",""),target,Grounded:true))==TaskPermission.ConfirmAction &&
            auth.Evaluate(new(new("click",2,"",""),target,"Delete file","Files",Grounded:true))==TaskPermission.ConfirmAction &&
            new TaskAuthorization(DesktopMode.AssistedDrive,"Scroll down",target,CancellationToken.None)
                .Evaluate(new(new("type",2,"unrelated text",""),target,"Document",Grounded:true))==TaskPermission.GrantScope;
    }),
    ("single grant and revoke across browser scopes", () => {
        var page=new DesktopTarget(10,3,"chrome","Dashboard","https://example.test");
        var next=page with {Title="Another site",Site="https://other.test"};
        var step=new Proposal("click",1,"","");
        using var auth=new TaskAuthorization(DesktopMode.AssistedDrive,"Sort the dashboard in Chrome",null,CancellationToken.None);
        var first=new ActionEvidence(step,page,"Sort members",Grounded:true);
        if(auth.Evaluate(first)!=TaskPermission.Authorized ||
            auth.Evaluate(first with {Target=next})!=TaskPermission.GrantScope) return false;
        auth.Grant(next);
        if(auth.Evaluate(first with {Target=next,Control="Sort tasks"})!=TaskPermission.Authorized ||
            auth.Evaluate(first with {Target=next,Control="Publish"})!=TaskPermission.ConfirmAction ||
            auth.Evaluate(first)!=TaskPermission.GrantScope) return false;
        auth.Dispose();
        return auth.Evaluate(first)==TaskPermission.Denied;
    }),
    ("no authorization without verified target or after cancellation", () => {
        using var stop=new CancellationTokenSource();
        var app=new DesktopTarget(42,13,"notes","Untitled");
        var blocked=new DesktopTarget(4,3,"consent","Windows security");
        using var auth=new TaskAuthorization(DesktopMode.AssistedDrive,"Click the label",app,stop.Token);
        var click=new ActionEvidence(new("click",1,"",""),app,"Details",Grounded:true);
        using var guide=new TaskAuthorization(DesktopMode.Guide,"Click the label",app,stop.Token);
        using var review=new TaskAuthorization(DesktopMode.Review,"Click the label",app,stop.Token);
        if(guide.Evaluate(click)!=TaskPermission.Denied || review.Evaluate(click)!=TaskPermission.ConfirmAction ||
            auth.Evaluate(click with {Grounded=false})!=TaskPermission.Denied ||
            auth.Evaluate(click with {Target=blocked})!=TaskPermission.Denied) return false;
        stop.Cancel();
        return auth.Evaluate(click)==TaskPermission.Denied;
    }),
    ("app-server usage event uses real protocol counters", () => {
        using var doc=System.Text.Json.JsonDocument.Parse("""
            {"method":"thread/tokenUsage/updated","params":{"threadId":"t","turnId":"u","tokenUsage":{
               "last":{"inputTokens":426,"cachedInputTokens":120,"outputTokens":31,"reasoningOutputTokens":3,"totalTokens":457},
               "total":{"inputTokens":1500,"cachedInputTokens":600,"outputTokens":120,"reasoningOutputTokens":24,"totalTokens":1620},
               "modelContextWindow":32768}}}
            """);
        var frame=CodexUsage.Read(doc.RootElement,"t");
        return frame?.Last.CachedInputTokens==120 && frame.Total.TotalTokens==1620 &&
            frame.ModelContextWindow==32768 && CodexUsage.Read(doc.RootElement,"other")==null;
    }),
    ("spoken number forms preserved for local routing", () =>
        Calculation.Parse("Open Calculator and calculate two hundred and forty-five times thirty-six")?.Evaluate()==8820 &&
        SpokenNumber.TryParse("one lakh twenty-three thousand and four",out long indian) && indian==123004 &&
        SpokenNumber.TryParse("1,23,004",out long grouped) && grouped==123004 &&
        !SpokenNumber.TryParse("one two",out _)),
    ("calculator exact result and display parsing", () => {
        var calc=Calculation.Parse("Open Calculator and calculate 245 × 36");
        return calc?.Evaluate()==8820 && Routine.Parse("Calculate 245 times 36")?.Action=="calculate" &&
            Calculation.MatchesDisplay("Display is 8,820",8820,System.Globalization.CultureInfo.GetCultureInfo("en-US")) &&
            !Calculation.MatchesDisplay("Display is 8,812",8820,System.Globalization.CultureInfo.GetCultureInfo("en-US"));
    }),
    ("duplicate mutation dispatch", () => {
        var ledger = new TaskActions();
        var proposal = new Proposal("click",1,"","");
        return ledger.TryDispatch(proposal,42,"runtime") &&
            !ledger.TryDispatch(proposal with {Target=3},42,"runtime") &&
            ledger.TryDispatch(proposal,43,"runtime");
    }),
    ("missing rollout classification", () => MissingCodexThreadException.Matches("no rollout found for thread id something") &&
        !MissingCodexThreadException.Matches("connection refused")),
    ("diagnostic rotation and structure", () => {
        var directory=Directory.CreateTempSubdirectory("oye-check-journal");
        try {
            var journal=new DiagnosticJournal(Path.Combine(directory.FullName,"journal"),1);
            journal.Write(JournalEvent.Started);
            journal.Write(JournalEvent.VoiceFinal,48,22,22);
            journal.Write(JournalEvent.ToolVerified,50,1);
            var exported=journal.Export("1.0");
            return !exported.Contains("Started") && exported.Contains("VoiceFinal") && exported.Contains("ToolVerified");
        } finally { directory.Delete(true); }
    }),
    ("physical pointer coordinates across monitors", () => {
        var bounds=new MonitorBounds(-3440,-800,5360,2240);
        foreach (var (screenX,screenY) in new[]{(-3440,-800),(-1,0),(0,0),(1919,1439)}) {
            var (x,y)=bounds.NativePointerPoint(screenX,screenY);
            if((x*bounds.Width>>16)+bounds.Left!=screenX || (y*bounds.Height>>16)+bounds.Top!=screenY) return false;
        }
        return true;
    }),
    ("origin", () => screen.Target(0,0) == (-3440,-200)),
    ("inclusive edge", () => screen.Target(1,1) == (-1,1239)),
    ("center", () => screen.Target(.5,.5) == (-1720,520)),
    ("150% DPI", () => MonitorBounds.Pixels(48,144) == 72),
    ("200% DPI", () => MonitorBounds.Pixels(48,192) == 96),
    ("invalid DPI", () => Rejects<ArgumentOutOfRangeException>(() => MonitorBounds.Pixels(48,0))),
    ("NaN", () => Rejects<ArgumentOutOfRangeException>(() => screen.Target(double.NaN,0))),
    ("outside", () => Rejects<ArgumentOutOfRangeException>(() => screen.Target(0,1.01))),
    ("empty", () => Rejects<InvalidOperationException>(() => default(MonitorBounds).Target(0,0))),
    ("overflow", () => Rejects<OverflowException>(() => (screen with { Left = int.MaxValue }).Target(1,0)))
};
foreach (var test in tests)
    if (!test.Run()) throw new Exception(test.Name);
Console.WriteLine($"{tests.Length} regression checks passed");
await RecoveryCheck.Run();

static bool Rejects<T>(Action action) where T : Exception
{
    try { action(); return false; }
    catch (T) { return true; }
}

if (args is ["--voice",var root]) await AudioCheck.Run(root);

if (args is ["--codex",var exe,var path]) {
    using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(85));
    using var client=new CodexClient(exe,path,limit.Token,false);
    if(!await client.Connect()) throw new InvalidOperationException("Not signed in");
    Console.WriteLine("Codex account found");
    string id=await client.Thread(null);
    Console.WriteLine("Thread started");
    var result=await client.Ask(id,"What is the square root of 81? Reply briefly in digits.",null,Console.Write);
    if(result.Action!="answer"||!result.Reply.Contains('9')) throw new Exception("Unexpected response");
    Console.WriteLine(" • live turn passed");
    using var resumed=new CodexClient(exe,path,limit.Token,false);
    await resumed.Connect();
    if(await resumed.Thread(id)!=id) throw new Exception("Wrong session");
    var next=await resumed.Ask(id,"Double your last numeric answer. Use digits.",null,Console.Write);
    if(!next.Reply.Contains("18")) throw new Exception("Conversation recall failed");
    Console.WriteLine(" • live recall passed");
}
if(args is ["--protocol",var binary,var folder]) {
    using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(30));
    using var client=new CodexClient(binary,folder,timeout.Token);
    if(await client.Connect()) throw new Exception("Unexpected authentication in isolated home");
    await RecoveryCheck.Probe(client,timeout.Token);
    bool authorizationReady=false;
    try {
        await client.Login(uri=>{
            authorizationReady=uri.Host=="auth.openai.com" && uri.Scheme=="https";
            timeout.Cancel(); // Do not launch a browser or complete sign-in on CI.
        });
    } catch(Exception ex) when(authorizationReady && ex is OperationCanceledException or IOException) {}
    if(!authorizationReady) throw new Exception("Official sign-in URL unavailable");
    Console.WriteLine("Codex sign-in handoff and protocol checks passed");
}
if(args is ["--browser", ..]) await BrowserCheck.Run(args.ElementAtOrDefault(1));
if(args is ["--desktop",var calculator]) await DesktopCheck.Run(bool.Parse(calculator));
if(args is ["--voice-benchmark",var modelRoot,..]) await VoiceBenchmark.Run(modelRoot,args.ElementAtOrDefault(2));
