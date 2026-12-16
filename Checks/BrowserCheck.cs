using System.Diagnostics;
using System.Runtime.InteropServices;
using OyeClicky;

static class BrowserCheck
{
    [DllImport("user32")] static extern nint GetForegroundWindow();
    public static async Task Run(string? query)
    {
        if (!OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true")
            throw new InvalidOperationException("Use the disposable Windows CI runner");
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(70));
        var token=limit.Token;
        string folder=Directory.CreateTempSubdirectory("OyeClicky-browser-").FullName;
        string page=Path.Combine(folder,"form.html");
        File.WriteAllText(page,"""
            <!doctype html><title>OyeClicky test form</title>
            <label>Test field <input aria-label="Test field"></label>
            <button onclick="document.title='Accepted input '+document.querySelector('input').value">Accept entry</button>
            <main style="height:3200px">Scrolling content</main>
            """);
        var launch=new ProcessStartInfo(WindowsTools.Program("chrome")) {UseShellExecute=false};
        foreach(var arg in new[]{"--user-data-dir="+folder,"--no-first-run","--no-default-browser-check",
            "--force-renderer-accessibility","--new-window",new Uri(page).AbsoluteUri}) launch.ArgumentList.Add(arg);
        using var proc=Process.Start(launch)!;
        try {
            await Task.Delay(4000,token);
            nint hwnd=GetForegroundWindow();
            WindowView Inspect() => WindowsTools.Inspect(hwnd,token);
            var initial=Inspect();
            if(initial.App!="chrome" || !initial.Title.Contains("OyeClicky test form"))
                throw new InvalidOperationException("Chrome did not focus the test form");
            ControlRef Target(WindowView v,string name,int kind) => v.Controls.FirstOrDefault(x=>x.Name==name && x.Kind==kind)
                ?? throw new Exception($"Missing {name} among {v.Controls.Count} controls");
            var close=Target(initial,"Close",50000);
            WindowsTools.Validate(initial,close,token);
            Console.WriteLine($"Verified Chrome Close at {close.X},{close.Y}");
            var field=Target(initial,"Test field",50004);
            await WindowsTools.Act(initial,field,new Proposal("type",field.Id,"test input",""),token);
            Console.WriteLine("UIA edit verified");
            var next=Inspect();
            var button=Target(next,"Accept entry",50000);
            await WindowsTools.Act(next,button,new Proposal("click",button.Id,"",""),token);
            if (!Inspect().Title.Contains("Accepted input test input")) throw new Exception("Click outcome failed");
            Console.WriteLine("UIA click verified");
            var changed=Inspect();
            var document=changed.Controls.First(x=>x.Kind==50030);
            await WindowsTools.Act(changed,document,new Proposal("scroll",document.Id,"down",""),token);
            Console.WriteLine("UIA scroll verified");
            var opened=await WindowsTools.NewTab(Inspect(),token);
            if(opened!=hwnd) throw new Exception("Unexpected window");
            Console.WriteLine("New Chrome tab verified");
            if(!string.IsNullOrEmpty(query)) {
                await WindowsTools.Search(Inspect(),query,token);
                Console.WriteLine("Google results verified");
            }
        } finally { if(!proc.HasExited) proc.Kill(true); }
    }
}
