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
