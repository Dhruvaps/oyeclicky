using Interop.UIAutomationClient;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using OyeClicky;

internal sealed record ControlRef(int Id,string Name,int Kind,string Identity,int X,int Y,int Width,int Height)
{
    public object Describe() => new {id=Id,label=Name,role=Kind switch {
        50000=>"button",50004=>"edit",50019=>"tab",50030=>"document",50037=>"title bar",50033=>"pane",_=>Kind.ToString()
    },center=new[]{X,Y}};
}

internal sealed record WindowView(nint Handle,int Pid,string App,string Title,List<ControlRef> Controls)
{
    public string Description => $"{App} ({Pid}) — {Title}";
    public ControlRef Find(int id) => Controls.SingleOrDefault(x=>x.Id==id) ??
        throw new InvalidOperationException("Missing or stale control. Inspect again.");
}

internal static class WindowsTools
{
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint h, out int pid);
    [DllImport("user32",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int GetWindowTextW(nint h, StringBuilder b,int length);
    [DllImport("user32")] static extern uint SendInput(uint count,Input[] inputs,int size);
    [StructLayout(LayoutKind.Explicit,Size=40)]
    struct Input {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public ushort key;
        [FieldOffset(10)] public ushort code;
        [FieldOffset(12)] public uint flags;
    }
    static IUIAutomation Client() => new CUIAutomation();
    static string Name(nint hwnd) {
        var b=new StringBuilder(256);
        GetWindowTextW(hwnd,b,b.Capacity);
        return b.ToString();
    }
    static int Pid(nint h) { GetWindowThreadProcessId(h,out int pid); return pid; }
    static string Id(IUIAutomationElement e) => string.Join(".",e.GetRuntimeId());
    static ControlRef? Describe(IUIAutomationElement e,int number)
    {
        if(e.CurrentIsPassword!=0 || e.CurrentIsOffscreen!=0 || e.CurrentIsEnabled==0) return null;
        int kind=e.CurrentControlType;
        var r=e.CurrentBoundingRectangle;
        if(r.right<=r.left || r.bottom<=r.top) return null;
        string label=e.CurrentName??"";
        if(label.Length==0 && kind is not (50004 or 50030 or 50033)) return null;
        return new(number,label[..Math.Min(100,label.Length)],kind,Id(e),
            r.left+(r.right-r.left)/2,r.top+(r.bottom-r.top)/2,r.right-r.left,r.bottom-r.top);
    }
    static IEnumerable<IUIAutomationElement> Elements(IUIAutomation ui,nint handle,CancellationToken token)
    {
        var walker=ui.ControlViewWalker;
        var queue=new Queue<IUIAutomationElement>();
        queue.Enqueue(ui.ElementFromHandle(handle));
        int remaining=500;
        while(queue.TryDequeue(out var parent) && remaining>0) {
            token.ThrowIfCancellationRequested();
            for(var e=walker.GetFirstChildElement(parent);e!=null && remaining-->0;e=walker.GetNextSiblingElement(e)) {
                token.ThrowIfCancellationRequested();
                if(e.CurrentIsPassword!=0 || e.CurrentIsOffscreen!=0) continue;
                yield return e;
                queue.Enqueue(e);
            }
        }
    }
    public static WindowView Inspect(nint hwnd,CancellationToken token)
    {
        int pid=Pid(hwnd);
        if(pid<=0) throw new InvalidOperationException("Switch to the target app first.");
        using var process=Process.GetProcessById(pid);
        var controls=new List<ControlRef>();
        foreach(var e in Elements(Client(),hwnd,token)) {
            var item=Describe(e,controls.Count+1);
            if(item!=null) controls.Add(item);
            if(controls.Count==160) break;
        }
        return new(hwnd,pid,process.ProcessName,Name(hwnd),controls);
    }
    static void VerifyWindow(WindowView view)
    {
        if(Pid(view.Handle)!=view.Pid || Name(view.Handle)!=view.Title)
            throw new InvalidOperationException("Target changed. Request a fresh inspection.");
    }
    static IUIAutomationElement Resolve(WindowView view,ControlRef item,CancellationToken token)
    {
        VerifyWindow(view);
        var e=Elements(Client(),view.Handle,token).FirstOrDefault(x=>Id(x)==item.Identity);
        if(e==null || Describe(e,item.Id)!=item) throw new InvalidOperationException("Target moved or changed.");
        return e;
    }
    public static void Validate(WindowView view,ControlRef item,CancellationToken token) => Resolve(view,item,token);

    static void RequireFocus(nint h,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(GetForegroundWindow()!=h) throw new InvalidOperationException("Focus changed. Input blocked.");
    }
    static async Task Focus(WindowView view,CancellationToken token) {
        VerifyWindow(view);
        token.ThrowIfCancellationRequested();
        SetForegroundWindow(view.Handle);
        await Task.Delay(180,token);
        RequireFocus(view.Handle,token);
    }
    static void Keys(nint h,CancellationToken token,params ushort[] keys)
    {
        var events=keys.Select(k=>new Input{type=1,key=k})
            .Concat(keys.Reverse().Select(k=>new Input{type=1,key=k,flags=2})).ToArray();
        RequireFocus(h,token);
        if(SendInput((uint)events.Length,events,40)!=events.Length) throw new IOException("Key input was blocked");
    }
    static async Task Wait(Func<bool> check,CancellationToken token)
    {
        for(int i=0;i<24;i++) {
            await Task.Delay(200,token);
            if(check()) return;
        }
        throw new InvalidOperationException("Outcome unverified. No automatic retry.");
    }
    public static string Program(string value) => value.ToLowerInvariant() switch {
        "notepad"=>Path.Combine(Environment.SystemDirectory,"notepad.exe"),
        "calculator"=>Path.Combine(Environment.SystemDirectory,"calc.exe"),
        "chrome"=>new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86,
            Environment.SpecialFolder.LocalApplicationData}.Select(f=>Path.Combine(Environment.GetFolderPath(f),
                @"Google\Chrome\Application\chrome.exe")).FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException("Chrome is not installed at a standard path."),
        _=>throw new InvalidOperationException("Application is not allowed")
    };
    public static async Task<nint> Open(string value,CancellationToken token)
    {
        string exe=Program(value);
        token.ThrowIfCancellationRequested();
        using var started=Process.Start(new ProcessStartInfo(exe){UseShellExecute=false});
        nint handle=0;
        await Wait(()=>{
            handle=GetForegroundWindow();
            if(Pid(handle)<=0) return false;
            using var proc=Process.GetProcessById(Pid(handle));
            return value.ToLowerInvariant() switch {
                "calculator"=>proc.ProcessName is "CalculatorApp" or "Calculator",
                _=>proc.ProcessName.Equals(value,StringComparison.OrdinalIgnoreCase)
            };
        },token);
        return handle;
    }
    static int Tabs(WindowView view) => view.Controls.Count(x=>x.Kind==50019);
    static bool Blank(WindowView view) => view.App.Equals("chrome",StringComparison.OrdinalIgnoreCase)
        && view.Title.StartsWith("New Tab",StringComparison.OrdinalIgnoreCase);

    public static async Task<nint> NewTab(WindowView? current,CancellationToken token)
    {
        var chrome=current?.App=="chrome"?current:Inspect(await Open("chrome",token),token);
        await Focus(chrome,token);
        Keys(chrome.Handle,token,17,84);
        await Wait(()=>{
            RequireFocus(chrome.Handle,token);
            var after=Inspect(chrome.Handle,token);
            return Blank(after) && (Tabs(after)>Tabs(chrome) || !Blank(chrome));
        },token);
        return chrome.Handle;
    }
    public static async Task Search(WindowView blank,string query,CancellationToken token)
    {
        if(!Blank(blank)) throw new InvalidOperationException("Expected a verified new Chrome tab");
        await Focus(blank,token);
        string url=Proposal.SearchUrl(query);
        Keys(blank.Handle,token,17,76);
        await Task.Delay(180,token);
        var ui=Client();
        var address=ui.GetFocusedElement();
        if(address.CurrentProcessId!=blank.Pid || address.CurrentControlType!=50004 ||
            address.CurrentIsPassword!=0 || !address.CurrentName.Contains("address",StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Cannot verify Chrome address bar");
        var input=url.SelectMany(c=>new[]{new Input{type=1,code=c,flags=4},new Input{type=1,code=c,flags=6}}).ToArray();
        RequireFocus(blank.Handle,token);
        if(SendInput((uint)input.Length,input,40)!=input.Length) throw new IOException("Incomplete address");
        await Task.Delay(180,token);
        var pattern=(IUIAutomationValuePattern)address.GetCurrentPattern(10002);
        if(address.CurrentHasKeyboardFocus==0 || pattern.CurrentValue!=url) throw new IOException("Address verification failed");
        Keys(blank.Handle,token,13);
        await Wait(()=>{
            RequireFocus(blank.Handle,token);
            var title=Name(blank.Handle);
            if(!title.Contains(query,StringComparison.OrdinalIgnoreCase) ||
                !title.Contains("Google Search",StringComparison.OrdinalIgnoreCase)) return false;
            return Elements(ui,blank.Handle,token).Any(e=>e.CurrentControlType==50030 && e.CurrentName.Contains(query,StringComparison.OrdinalIgnoreCase));
        },token);
    }

    public static async Task Act(WindowView view,ControlRef item,Proposal proposal,CancellationToken token)
    {
        await Focus(view,token);
        var e=Resolve(view,item,token);
        RequireFocus(view.Handle,token);
        switch(proposal.Action) {
            case "type":
                if(item.Kind!=50004) throw new InvalidOperationException("Choose an editable field");
                var value=(IUIAutomationValuePattern)e.GetCurrentPattern(10002);
                if(value.CurrentIsReadOnly!=0) throw new InvalidOperationException("Read only");
                RequireFocus(view.Handle,token);
                value.SetValue(proposal.Value);
                await Wait(()=>value.CurrentValue==proposal.Value,token);
                break;
            case "scroll":
                var scroll=(IUIAutomationScrollPattern)e.GetCurrentPattern(10004);
                double start=scroll.CurrentVerticalScrollPercent;
                bool up=proposal.Value=="up";
                if(!up && proposal.Value!="down") throw new ArgumentException("Invalid direction");
                RequireFocus(view.Handle,token);
                scroll.Scroll(ScrollAmount.ScrollAmount_NoAmount,up?ScrollAmount.ScrollAmount_LargeDecrement:ScrollAmount.ScrollAmount_LargeIncrement);
                await Wait(()=>up?scroll.CurrentVerticalScrollPercent<start:scroll.CurrentVerticalScrollPercent>start,token);
                break;
            case "click":
                var invoke=(IUIAutomationInvokePattern)e.GetCurrentPattern(10000);
                RequireFocus(view.Handle,token);
                invoke.Invoke();
                await Wait(()=>Pid(view.Handle)==0 || (Pid(view.Handle)==view.Pid &&
                    (Name(view.Handle)!=view.Title || Inspect(view.Handle,token).Controls.All(x=>x.Identity!=item.Identity))),token);
                break;
            default: throw new InvalidOperationException("Unsupported operation");
        }
    }
}
