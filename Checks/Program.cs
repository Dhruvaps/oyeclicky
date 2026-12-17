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
    ("spoken Calculator envelopes and local dispatch",()=> {
        string[] requests=["Could you please open Windows Calculator, then multiply 245 by 36?",
            "Calculator: 245x36","Open Calculator and calculate two hundred and forty-five times thirty-six"];
        return requests.All(text=>Calculation.Parse(text)?.Result==8820 &&
            DesktopPolicy.Decide(DesktopMode.AssistedDrive,Routine.Parse(text))==Permission.Execute);
    }),
    ("arithmetic precedence and rounding",()=> Calculation.ReadExpression("[2 + 3] * 4^2")?.Result==80 &&
        Calculation.ReadExpression("-2 squared")?.Result==-4 &&
        Calculation.ReadExpression("2^3^2")?.NativeExpression=="2^(3^2)" &&
        Calculation.ReadExpression("2^(-3)")?.Result==.125m &&
        Calculation.ReadExpression("fifteen per cent")?.Result==.15m &&
        Calculation.ReadExpression("one point two five plus 20 percent of 15")?.Result==4.25m),
    ("arithmetic rejects code, invalid grammar and oversize nesting",()=> {
        return Calculation.ReadExpression("1; Get-Process") is null && Calculation.ReadExpression("x=4") is null &&
            Calculation.ReadExpression(new string('(',100)+"2"+new string(')',100)) is null &&
            Routine.Parse("Calculate 2/0")?.Action=="calculationError" &&
            Routine.Parse("Calculate 2^100")?.Action=="calculationError" &&
            !Calculation.MatchesDisplay("Display is 0",.00000000000001m,System.Globalization.CultureInfo.InvariantCulture);
    }),
    ("capture crop maps negative monitor origins",()=> {
        var display=new MonitorBounds(-3440,-200,3440,1440);
        var crop=new MonitorBounds(-3000,0,2000,1000);
        var mapped=ContextSelection.Map(new(.5,.5),crop,display);
        return display.Target(mapped.X,mapped.Y)==(-2000,500) && ContextSelection.CropToWindow("Find that icon") &&
            !ContextSelection.CropToWindow("What is on my screen?");
    }),
    ("context priority keeps focused references and named targets",()=> {
        var sample=Enumerable.Range(1,160).Select(i=>(Id:i,Name:i==150?"Share conversation":"Item "+i,Kind:50000));
        var selected=ContextSelection.Relevant(sample,"Show the Share button","",c=>c.Name,c=>c.Kind,c=>c.Id,153).ToArray();
        return selected.Length==40 && selected[0].Id==153 && selected[1].Id==150;
    }),
    ("usage accumulates actual turns without double counting notifications",()=> {
        var ledger=new TaskUsage();
        var first=new UsageBreakdown(10,8,2,0,12);
        var second=new UsageBreakdown(20,18,3,1,23);
        ledger.Record("t",new(first,first,100,"a"));
        ledger.Record("t",new(first,first,100,"a"));
        ledger.Record("t",new(second,second,100,"b"));
        bool task=ledger.Task.TotalTokens==35 && ledger.Task.CachedInputTokens==26;
        ledger.ClearTask();
        ledger.Record("new",new(first,first,100,"a"));
        return task && ledger.Task.TotalTokens==12 && ledger.SessionTotal.TotalTokens==47;
    }),
    ("visual scene round trip, automatic layout and safe SVG",()=> {
        var scene=VisualScene.Parse("""{"objects":[],"nodes":[{"id":"a","label":"A < B"},{"id":"b","label":"Second"}],"edges":[{"from":"a","to":"b"}]}""");
        var reopened=VisualScene.Parse(scene.Serialize());
        var svg=SceneExport.Svg(reopened,3440,1440);
        return reopened.Objects.Length==5 && reopened.Objects.Any(o=>o.Kind=="arrow") &&
            svg.Contains("A &lt; B") && !svg.Contains("A < B") && svg.Contains("3440 1440");
    }),
    ("scene schema rejects unknown data and resource-limit violations",()=> {
        var approved=new SceneObject("a","arrow",[new(.1,.1),new(.4,.2)]);
        return Rejects<InvalidDataException>(()=>VisualScene.Parse("""{"objects":[],"evaluate":"anything"}""")) &&
            Rejects<InvalidDataException>(()=>new VisualScene([approved,approved]).Validated()) &&
            Rejects<InvalidDataException>(()=>new VisualScene([approved with {Points=[new(double.NaN,.1),new(.2,.2)]}]).Validated()) &&
            Rejects<InvalidDataException>(()=>new VisualScene([approved with {Color="javascript:1"}]).Validated()) &&
            Rejects<InvalidDataException>(()=>new VisualScene(Enumerable.Repeat(approved,73).ToArray()).Validated());
    }),
    ("3D projection and glTF geometry",()=> {
        var cube=new VisualScene([new("box","cube",[new(.2,.2),new(.8,.8)],Motion:"spin",Axis:"xyz")]);
        using var gltf=System.Text.Json.JsonDocument.Parse(SceneExport.Gltf(cube));
        var vertex=new System.Numerics.Vector3(.5f,.5f,.5f);
        return SceneMesh.Create("cube").Edges.Length==12 &&
            SceneMesh.Project(vertex,true)!=SceneMesh.Project(vertex,false) &&
            gltf.RootElement.GetProperty("asset").GetProperty("version").GetString()=="2.0" &&
            VisualScene.LocalCommand("Draw a rotating 3D cube.")=="spin cube";
    }),
    ("3D OBJ and glTF import normalizes meshes",()=> {
        string obj="v 0 0 0\nv 2 0 0\nv 0 2 0\nf 1 2 3\n";
        var fromObj=SceneImport.FromObj(obj);
        var cube=new VisualScene([new("box","cube",[new(.2,.2),new(.8,.8)])]);
        var fromGltf=SceneImport.FromGltf(SceneExport.Gltf(cube));
        return fromObj.Vertices.Length==3 && fromObj.Faces.Length==1 &&
            fromGltf.Vertices.Length==8 && fromGltf.Edges.Length==12;
    }),
    ("math plot formula evaluator and physics scenes",()=> {
        double? sinVal=SceneImport.EvaluateFormula("sin(pi/2)+x^2",2);
        var proj=PhysicsScene.Evaluate("projectile",0.5);
        var pend=PhysicsScene.Evaluate("pendulum",0.5);
        var orb=PhysicsScene.Evaluate("orbit",0.5);
        return sinVal is > 4.99 and < 5.01 &&
            SceneImport.EvaluateFormula("unknown(1)",1) is null &&
            proj.Bodies.Length==1 && proj.Trail.Length>10 &&
            pend.Links.Length==1 && orb.Bodies.Length==2;
    }),
    ("advanced visual scene kinds, cues and local commands",()=> {
        var scene=VisualScene.Parse("""
        {"objects":[
          {"id":"b1","kind":"badge","points":[{"x":0.2,"y":0.2}],"label":"1","cue":1},
          {"id":"c1","kind":"callout","points":[{"x":0.3,"y":0.3},{"x":0.5,"y":0.2}],"label":"Click here","motion":"bounce"},
          {"id":"p1","kind":"plot","points":[{"x":0.1,"y":0.5},{"x":0.4,"y":0.9}],"formula":"sin(x)","motion":"draw"},
          {"id":"ph1","kind":"physics","points":[{"x":0.5,"y":0.5},{"x":0.9,"y":0.9}],"physics":"spring","motion":"spin"}
        ]}
        """);
        return scene.Objects.Length==4 && scene.Objects[0].Cue==1 &&
            VisualScene.LocalCommand("Zoom in.")=="zoom in" &&
            VisualScene.LocalCommand("Show wireframe")=="wireframe" &&
            VisualScene.LocalCommand("Demonstrate a pendulum")=="physics pendulum" &&
            VisualScene.LocalCommand("Next step")=="next step";
    }),
    ("provider routing, vision capability filtering and usage tracking",()=> {
        var router=new ProviderRouter();
        int idx=router.Profiles.FindIndex(p=>p.Id=="ollama");
        router.Profiles[idx]=router.Profiles[idx] with { Enabled=true, SupportsVision=false };
        int freeIdx=router.Profiles.FindIndex(p=>p.Id=="freellmapi");
        router.Profiles[freeIdx]=router.Profiles[freeIdx] with { Enabled=true, SupportsVision=true };
        router.Routing=new(ConversationProviderId:"ollama",VisualProviderId:"ollama",AllowFallback:true);
        var conv=router.ResolveCandidates(TaskRole.Conversation,requiresVision:false,codexSignedIn:false);
        var vis=router.ResolveCandidates(TaskRole.Visual,requiresVision:true,codexSignedIn:false);
        router.RecordUsage(new("ollama","Ollama (Local)",UsageTier.Local,120,0,35));
        string summary=router.FormatUsageSummary();
        return conv[0].Profile.Id=="ollama" && vis[0].Profile.Id=="freellmapi" &&
            summary.Contains("[Local]") && summary.Contains("120");
    }),
    ("generative notepad routing, paragraph proposals, strict provider and compound 3D",()=> {
        var literal=Routine.Parse("Open Notepad and type Hello Dhruva.");
        var generative=Routine.Parse("Open Notepad and type a 200-word paragraph about artificial intelligence.");
        var paragraph=Proposal.Parse("""{"action":"type","target":1,"value":"Artificial intelligence enables computers to learn from data and reason about complex problems.","reply":""}""");
        var router=new ProviderRouter();
        router.Profiles[1]=router.Profiles[1] with { Enabled=true };
        router.Routing=new(ConversationProviderId:"codex",Mode:RoutingMode.Strict);
        var strictOut=router.ResolveCandidates(TaskRole.Conversation,requiresVision:false,codexSignedIn:false);
        var auth=new TaskAuthorization(DesktopMode.AssistedDrive,"Select the paragraph and convert it to uppercase",
            new(100,1,"notepad","Untitled - Notepad"),CancellationToken.None,new HashSet<string>(StringComparer.OrdinalIgnoreCase){"notepad"});
        var perm=auth.Evaluate(new(new("key",1,"Ctrl+A",""),new(100,1,"notepad","Untitled - Notepad"),"","","",true));
        return literal?.Text=="Hello Dhruva." && generative is null &&
            paragraph.Value.StartsWith("Artificial intelligence",StringComparison.Ordinal) &&
            strictOut.Count==0 &&
            perm==TaskPermission.Authorized &&
            VisualScene.LocalCommand("Rotate the cube 90 degrees and switch to wireframe mode")=="rotate the model 90 degrees;wireframe";
    }),
    ("NaN", () => Rejects<ArgumentOutOfRangeException>(() => screen.Target(double.NaN,0))),
    ("outside", () => Rejects<ArgumentOutOfRangeException>(() => screen.Target(0,1.01))),
    ("empty", () => Rejects<InvalidOperationException>(() => default(MonitorBounds).Target(0,0))),
    ("overflow", () => Rejects<OverflowException>(() => (screen with { Left = int.MaxValue }).Target(1,0)))
};
foreach (var test in tests)
    if (!test.Run()) throw new Exception(test.Name);
Console.WriteLine($"{tests.Length} regression checks passed");
await RecoveryCheck.Run();

if(args is ["--performance"]) {
    string request="Open Calculator, then multiply two hundred and forty-five by thirty-six";
    var samples=new double[250];
    for(int i=0;i<samples.Length;i++) {
        var stopwatch=System.Diagnostics.Stopwatch.StartNew();
        if(Calculation.Parse(request)?.Result!=8820) throw new InvalidOperationException("Calculator benchmark result changed.");
        samples[i]=stopwatch.Elapsed.TotalMilliseconds;
    }
    double first=samples[0];
    Array.Sort(samples,1,samples.Length-1);
    Console.WriteLine($"Performance arithmetic cold {first:F3} ms, median {samples[125]:F3} ms, p95 {samples[237]:F3} ms");
    var controls=Enumerable.Range(1,160).Select(i=>new {id=i,
        label=i==144?"Share conversation":$"Ordinary fixture control {i}",role="button",parent="Test navigation",center=new[]{i*10,i*5}}).ToArray();
    var selected=ContextSelection.Relevant(controls,"Show me the Share button","",c=>c.label,_=>50000,c=>c.id,null).ToArray();
    int before=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(controls).Length;
    int after=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(selected).Length;
    Console.WriteLine($"Performance context bytes {before} before, {after} after, {selected.Length}/{controls.Length} controls, target {selected[0].id}");
}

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
