using Interop.UIAutomationClient;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using OyeClicky;

internal sealed record ControlRef(int Id,string Name,int Kind,string Identity,int X,int Y,int Width,int Height,string Parent)
{
    public object Describe() => new {id=Id,label=Name,parent=Parent,role=Kind switch {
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
    [DllImport("user32")] static extern bool EnumWindows(WindowCallback callback,nint parameter);
    delegate bool WindowCallback(nint window,nint parameter);
    [DllImport("user32")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32")] static extern nint GetAncestor(nint window,uint flags);
    [DllImport("user32")] static extern nint WindowFromPoint(System.Drawing.Point point);
    [DllImport("user32",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int GetClassNameW(nint window,StringBuilder value,int capacity);

    internal static bool VisiblePoint(nint window, int x, int y) =>
        GetAncestor(WindowFromPoint(new(x,y)),2)==window;

    static string WindowClass(nint window)
    {
        var value=new StringBuilder(128);
        GetClassNameW(window,value,value.Capacity);
        return value.ToString();
    }

    [StructLayout(LayoutKind.Sequential)]
    struct GuiThreadInfo {
        public int Size,Flags;
        public nint Active,Focus,Capture,MenuOwner,MoveSize,Caret;
        public int Left,Top,Right,Bottom;
    }

    [DllImport("user32")] static extern bool GetGUIThreadInfo(uint thread,ref GuiThreadInfo info);
    [DllImport("user32",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern nint SendMessageTimeoutW(
        nint window,uint message,nuint capacity,StringBuilder output,uint flags,uint timeout,out nuint result);

    static Func<string>? NotepadEditor(WindowView document, CancellationToken token)
    {
        RequireFocus(document.Handle,token);
        if (!IsApp(document.Handle,"notepad")) return null;
        var ui=Client();
        var editor=ui.GetFocusedElement();
        if (editor.CurrentProcessId==document.Pid && editor.CurrentIsPassword==0 &&
            editor.CurrentControlType is 50004 or 50030) {
            Func<string>? read=editor.GetCurrentPattern(10014) is IUIAutomationTextPattern text
                ? ()=>text.DocumentRange.GetText(1024)
                : editor.GetCurrentPattern(10002) is IUIAutomationValuePattern value && value.CurrentIsReadOnly==0
                    ? ()=>value.CurrentValue : null;
            if (read!=null) {
                string identity=Id(editor);
                return ()=>{
                    RequireFocus(document.Handle,token);
                    if (Id(ui.GetFocusedElement())!=identity) throw new InvalidOperationException("Notepad editor focus changed");
                    return read();
                };
            }
        }
        // Classic Notepad exposes its document through the Win32 edit control.
        nint edit=FocusedEdit(document);
        if(edit==0) return null;
        return ()=>{
            RequireFocus(document.Handle,token);
            if(FocusedEdit(document)!=edit) throw new InvalidOperationException("Notepad editor focus changed");
            var text=new StringBuilder(1024);
            if (SendMessageTimeoutW(edit,0x000D,(nuint)text.Capacity,text,2,500,out _)==0)
                throw new IOException("Could not read the Notepad document");
            return text.ToString();
        };
    }

    static nint FocusedEdit(WindowView document)
    {
        var info=new GuiThreadInfo{Size=Marshal.SizeOf<GuiThreadInfo>()};
        var thread=GetWindowThreadProcessId(document.Handle,out _);
        if (thread==0 || !GetGUIThreadInfo(thread,ref info) || info.Focus==0 ||
            GetAncestor(info.Focus,2)!=document.Handle || WindowClass(info.Focus)!="Edit") return 0;
        return info.Focus;
    }

    static IUIAutomation Client() => new CUIAutomation();
    internal static string Name(nint hwnd) {
        var b=new StringBuilder(256);
        GetWindowTextW(hwnd,b,b.Capacity);
        return b.ToString();
    }
    static int Pid(nint h) { GetWindowThreadProcessId(h,out int pid); return pid; }
    static string Id(IUIAutomationElement e) => string.Join(".",e.GetRuntimeId());
    static ControlRef? Describe(IUIAutomationElement e,int number,IUIAutomationTreeWalker walker)
    {
        if(e.CurrentIsPassword!=0 || e.CurrentIsOffscreen!=0 || e.CurrentIsEnabled==0) return null;
        int kind=e.CurrentControlType;
        var r=e.CurrentBoundingRectangle;
        if(r.right<=r.left || r.bottom<=r.top) return null;
        string label=e.CurrentName??"";
        if(label.Length==0 && kind is not (50004 or 50030 or 50033)) return null;
        var parent=walker.GetParentElement(e);
        string container=parent?.CurrentControlType==50037?"window title bar":parent?.CurrentName??"";
        if (container.Length>80) container=container[..80];
        return new(number,label[..Math.Min(100,label.Length)],kind,Id(e),
            r.left+(r.right-r.left)/2,r.top+(r.bottom-r.top)/2,r.right-r.left,r.bottom-r.top,container);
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
        var client=Client();
        var walker=client.ControlViewWalker;
        foreach(var e in Elements(client,hwnd,token)) {
            var item=Describe(e,controls.Count+1,walker);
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
        var client=Client();
        var e=Elements(client,view.Handle,token).FirstOrDefault(x=>Id(x)==item.Identity);
        if(e==null || Describe(e,item.Id,client.ControlViewWalker)!=item) throw new InvalidOperationException("Target moved or changed.");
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
    public static Task WaitForTitle(nint window,string title,CancellationToken token)
    {
        if (window==0 || string.IsNullOrWhiteSpace(title)) throw new ArgumentException("Window and title required");
        int pid=Pid(window);
        return Wait(()=>pid>0 && Pid(window)==pid && Name(window).Contains(title,StringComparison.OrdinalIgnoreCase),token);
    }

    static async Task Wait(Func<bool> check,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(check()) return;
        for(int i=0;i<24;i++) {
            await Task.Delay(200,token);
            if(check()) return;
        }
        throw new InvalidOperationException("Outcome unverified. No automatic retry.");
    }
    public static string Program(string value) => value.ToLowerInvariant() switch {
        "explorer"=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),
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
        try {
            await Wait(()=>{
                handle=GetForegroundWindow();
                return IsApp(handle,value);
            },token);
        } catch(InvalidOperationException ex) {
            throw new InvalidOperationException($"Could not verify an open {value} window. Check that the application is installed and visible.",ex);
        }
        return handle;
    }

    static bool IsApp(nint window,string app)
    {
        var pid=Pid(window);
        if (pid<=0 || !IsWindowVisible(window)) return false;
        try {
            using var process=Process.GetProcessById(pid);
            return app.ToLowerInvariant() switch {
                "calculator"=>process.ProcessName is "CalculatorApp" or "Calculator" or "calc"
                    || (process.ProcessName=="ApplicationFrameHost" && Name(window)=="Calculator"),
                "explorer"=>process.ProcessName=="explorer" && WindowClass(window) is "CabinetWClass" or "ExploreWClass",
                _=>process.ProcessName.Equals(app,StringComparison.OrdinalIgnoreCase)
            };
        } catch (ArgumentException) { return false; }
    }

    static List<nint> AppWindows(string app)
    {
        var windows=new List<nint>();
        EnumWindows((window,_)=>{
            if (IsApp(window,app) && !string.IsNullOrWhiteSpace(Name(window))) windows.Add(window);
            return true;
        },0);
        return windows;
    }

    internal static nint FindApp(string app)
    {
        nint foreground=GetForegroundWindow();
        return IsApp(foreground,app)?foreground:AppWindows(app).FirstOrDefault();
    }

    public static async Task<nint> Switch(string app,CancellationToken token)
    {
        nint window=FindApp(app);
        if (window==0) throw new InvalidOperationException($"No open {app} window. Open it first.");
        await Focus(Inspect(window,token),token);
        return window;
    }

    internal static async Task<string> RunRoutine(Routine routine,nint target,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        switch(routine.Action) {
            case "open":
                await Open(routine.App,token);
                return $"Opened {routine.App}.";
            case "switch":
                await Switch(routine.App,token);
                return $"Switched to {routine.App}.";
            case "search":
                nint chrome=FindApp("chrome");
                var existing=chrome==0?null:Inspect(chrome,token);
                nint tab=await NewTab(existing,token);
                await Search(Inspect(tab,token),routine.Text,token);
                return "Opened a new Chrome tab and verified the search results.";
            case "type":
                nint notepad=await Open("notepad",token);
                var document=Inspect(notepad,token);
                await Focus(document,token);
                var previousWindows=AppWindows("notepad").ToHashSet();
                Keys(notepad,token,17,78); // Ctrl+N may open a separate window or a document in place.
                Func<string>? read=null;
                nint destination=0;
                await Wait(()=>{
                    var current=GetForegroundWindow();
                    if (current!=notepad && (previousWindows.Contains(current) || !IsApp(current,"notepad"))) return false;
                    var active=current==notepad?document:Inspect(current,token);
                    read=NotepadEditor(active,token);
                    if(read==null || read().TrimEnd('\r','\n').Length!=0) return false;
                    destination=current;
                    return true;
                },token);
                RequireFocus(destination,token);
                if (read!().TrimEnd('\r','\n').Length!=0) throw new InvalidOperationException("Notepad document is no longer blank");
                TextInput(destination,routine.Text,token);
                await Wait(()=>read().TrimEnd('\r','\n')==routine.Text,token);
                return "Typed and verified the text in a new Notepad document.";
            case "scroll":
                var view=Inspect(target,token);
                await Focus(view,token);
                foreach(var item in view.Controls.Where(c=>c.Kind is 50030 or 50033)) {
                    var element=Resolve(view,item,token);
                    if (element.GetCurrentPattern(10004) is not IUIAutomationScrollPattern scroll ||
                        scroll.CurrentVerticallyScrollable==0) continue;
                    await Act(view,item,new("scroll",item.Id,routine.Text,""),token);
                    return $"Scrolled {routine.Text}.";
                }
                throw new InvalidOperationException("No accessible scrollable document in this window.");
            default: throw new InvalidOperationException("Unsupported routine");
        }
    }

    static void TextInput(nint window,string text,CancellationToken token)
    {
        var events=text.SelectMany(character=>new[]{
            new Input{type=1,code=character,flags=4},new Input{type=1,code=character,flags=6}
        }).ToArray();
        RequireFocus(window,token);
        if (SendInput((uint)events.Length,events,40)!=events.Length) throw new IOException("Text input was blocked");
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
        var ui=Client();
        IUIAutomationElement? address=null;
        await Wait(()=>{
            RequireFocus(blank.Handle,token);
            var focused=ui.GetFocusedElement();
            if (focused.CurrentProcessId!=blank.Pid || focused.CurrentControlType!=50004 ||
                focused.CurrentIsPassword!=0 || !focused.CurrentName.Contains("address",StringComparison.OrdinalIgnoreCase))
                return false;
            address=focused;
            return true;
        },token);
        string addressId=Id(address!);
        TextInput(blank.Handle,url,token);
        bool AddressMatches()
        {
            RequireFocus(blank.Handle,token);
            var focused=ui.GetFocusedElement();
            if (Id(focused)!=addressId || focused.CurrentIsPassword!=0 ||
                focused.GetCurrentPattern(10002) is not IUIAutomationValuePattern pattern) return false;
            return Proposal.IsSearchAddress(pattern.CurrentValue,query);
        }
        await Wait(AddressMatches,token);
        if (!AddressMatches()) throw new IOException("Address or focus changed before Enter");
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
