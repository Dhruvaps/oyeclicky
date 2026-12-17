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

internal sealed record WindowView(nint Handle,int Pid,string App,string Title,List<ControlRef> Controls,string? DocumentText=null)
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
        [FieldOffset(8)] public int mouseX;
        [FieldOffset(12)] public int mouseY;
        [FieldOffset(16)] public int mouseData;
        [FieldOffset(20)] public uint mouseFlags;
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
                ? ()=>text.DocumentRange.GetText(12002)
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
            var text=new StringBuilder(12002);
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

    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(nint window,int attribute,out int value,int size);
    [DllImport("user32")] static extern int GetSystemMetrics(int index);
    [DllImport("user32")] static extern bool GetCursorPos(out System.Drawing.Point point);
    [DllImport("user32")] static extern bool IsIconic(nint window);
    [DllImport("user32")] static extern bool ShowWindowAsync(nint window,int command);

    internal sealed record WindowCandidate(nint Handle,int Pid,WindowLabel Label);

    internal static List<WindowCandidate> ListWindows(nint preferred)
    {
        var windows=new List<WindowCandidate>();
        EnumWindows((window,_)=>{
            if (windows.Count>=30) return false;
            if (!IsWindowVisible(window) || DwmGetWindowAttribute(window,14,out int cloaked,4)==0 && cloaked!=0) return true;
            int pid=Pid(window);
            if (pid<=0 || pid==Environment.ProcessId) return true;
            string title=Name(window).Trim();
            if (title.Length==0) return true;
            try {
                using var process=Process.GetProcessById(pid);
                windows.Add(new(window,pid,new(0,process.ProcessName,title)));
            } catch(ArgumentException) { }
            return true;
        },0);
        return windows.OrderByDescending(w=>w.Handle==preferred)
            .Select((w,i)=>w with {Label=w.Label with {Id=i+1}}).ToList();
    }

    internal static bool Matches(WindowCandidate candidate) =>
        IsWindowVisible(candidate.Handle) && Pid(candidate.Handle)==candidate.Pid &&
        Name(candidate.Handle).Trim()==candidate.Label.Title;

    internal static async Task<nint> Activate(WindowCandidate candidate, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(!Matches(candidate)) throw new InvalidOperationException("The window changed. List windows again.");
        if(IsIconic(candidate.Handle)) ShowWindowAsync(candidate.Handle,9);
        SetForegroundWindow(candidate.Handle);
        await Wait(()=>{
            token.ThrowIfCancellationRequested();
            return Pid(candidate.Handle)==candidate.Pid && GetForegroundWindow()==candidate.Handle;
        },token);
        return candidate.Handle;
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
        string? docText=null;
        foreach(var e in Elements(client,hwnd,token)) {
            var item=Describe(e,controls.Count+1,walker);
            if(item!=null) {
                controls.Add(item);
                if(docText==null && item.Kind is 50004 or 50030 && e.CurrentIsPassword==0 &&
                    e.GetCurrentPattern(10014) is IUIAutomationTextPattern tp) {
                    string raw=tp.DocumentRange.GetText(2000).TrimEnd('\r','\n');
                    if(raw.Length>0) docText=raw;
                }
            }
            if(controls.Count==160) break;
        }
        return new(hwnd,pid,process.ProcessName,Name(hwnd),controls,docText);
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

    internal static ControlRef? RefreshControl(WindowView view,ControlRef item,CancellationToken token)
    {
        if(Pid(view.Handle)!=view.Pid || !IsWindowVisible(view.Handle)) return null;
        var client=Client();
        var walker=client.ControlViewWalker;
        var element=Elements(client,view.Handle,token).FirstOrDefault(candidate=>Id(candidate)==item.Identity);
        return element==null?null:Describe(element,item.Id,walker);
    }

    static void RequireFocus(nint h,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(GetForegroundWindow()!=h) throw new InvalidOperationException("Focus changed. Input blocked.");
    }
    static Task Focus(WindowView view,CancellationToken token)
    {
        VerifyWindow(view);
        return Focus(view.Handle,token);
    }

    static async Task Focus(nint handle,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(GetForegroundWindow()!=handle) {
            SetForegroundWindow(handle);
            await Wait(()=>GetForegroundWindow()==handle,token,5);
        }
        RequireFocus(handle,token);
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

    public static Task Watch(nint window,string expected,CancellationToken token)
    {
        if(window==0 || string.IsNullOrWhiteSpace(expected) || expected.Length>200)
            throw new ArgumentException("A visible window and expected title or control are required.");
        int pid=Pid(window);
        const string prefix="control:";
        if(!expected.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))
            return Wait(()=>pid>0 && Pid(window)==pid && Name(window).Contains(expected,StringComparison.OrdinalIgnoreCase),token,100);

        string label=expected[prefix.Length..].Trim();
        if(label.Length==0) throw new ArgumentException("Expected control name is empty.");
        var ui=Client();
        var condition=ui.CreatePropertyCondition(30005,label);
        return Wait(()=>{
            if(pid<=0 || Pid(window)!=pid) throw new InvalidOperationException("The guide window closed.");
            var element=ui.ElementFromHandle(window).FindFirst(TreeScope.TreeScope_Descendants,condition);
            return element!=null && element.CurrentIsOffscreen==0;
        },token,100);
    }

    static async Task Wait(Func<bool> check,CancellationToken token,int attempts=24)
    {
        var clock=Stopwatch.StartNew();
        int deadline=attempts*200;
        do {
            token.ThrowIfCancellationRequested();
            var changed=DesktopChanges.Next();
            if(check()) return;
            try { await changed.WaitAsync(TimeSpan.FromMilliseconds(55),token); }
            catch(TimeoutException) { }
        } while(clock.ElapsedMilliseconds<deadline);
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
    public static DesktopTarget TaskTarget(nint handle,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        int pid=Pid(handle);
        if(pid<=0 || pid==Environment.ProcessId || !IsWindowVisible(handle))
            throw new InvalidOperationException("The target window is no longer available.");
        using var process=Process.GetProcessById(pid);
        string app=process.ProcessName;
        string title=Name(handle);
        string? site = app.Equals("chrome",StringComparison.OrdinalIgnoreCase) ||
            app.Equals("msedge",StringComparison.OrdinalIgnoreCase) || app.Equals("firefox",StringComparison.OrdinalIgnoreCase)
            ? BrowserSite(app,handle,title,token) : null;
        return new(handle,pid,app,title,site);
    }

    static string BrowserSite(string app,nint handle,string title,CancellationToken token)
    {
        var client=Client();
        foreach(var element in Elements(client,handle,token).Take(45)) {
            if(element.CurrentControlType!=50004 ||
                !(element.CurrentName.Contains("address",StringComparison.OrdinalIgnoreCase) ||
                  element.CurrentAutomationId=="urlbar-input")) continue;
            if(element.GetCurrentPattern(10002) is not IUIAutomationValuePattern pattern) continue;
            string address=pattern.CurrentValue ?? "";
            if(address.Length==0) return "blank";
            if(address.StartsWith("file:",StringComparison.OrdinalIgnoreCase)) return "file";
            if(address.StartsWith(app+":",StringComparison.OrdinalIgnoreCase) ||
                address.StartsWith("about:",StringComparison.OrdinalIgnoreCase)) return "internal:"+title;
            if(!address.Contains("://",StringComparison.Ordinal)) address="https://"+address;
            if(Uri.TryCreate(address,UriKind.Absolute,out var url) && url.Scheme is "http" or "https")
                return $"{url.Scheme}://{url.IdnHost}:{url.Port}";
        }
        return "unconfirmed:"+title;
    }

    public static void VerifyTaskTarget(DesktopTarget approved,CancellationToken token)
    {
        if(!approved.IsWindow) return;
        var current=TaskTarget(approved.Handle,token);
        if(!approved.SameScope(current) || approved.Title!=current.Title)
            throw new InvalidOperationException("The approved window or page changed. Inspect it again before continuing.");
    }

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
            },token,75);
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

    internal static async Task<string> RunRoutine(Routine routine,nint target,CancellationToken token,nint clipboardOwner=0,Action<string,double>? measure=null)
    {
        token.ThrowIfCancellationRequested();
        switch(routine.Action) {
            case "calculationError": throw new ArgumentException(routine.Text);
            case "calculate":
                var computation=Stopwatch.StartNew();
                var calculation=Calculation.ReadExpression(routine.Text)
                    ?? throw new InvalidOperationException("Unsupported Calculator expression.");
                measure?.Invoke("arithmetic",computation.Elapsed.TotalMilliseconds);
                return await Calculate(calculation,token,measure);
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
                var typing=Stopwatch.StartNew();
                nint notepad=FindApp("notepad");
                if(notepad==0) notepad=await Open("notepad",token);
                var document=Inspect(notepad,token);
                await Focus(document,token);
                var previousWindows=AppWindows("notepad").ToHashSet();
                // Tabbed Notepad uses Ctrl+T. Classic Notepad uses Ctrl+N.
                bool tabbed=document.Controls.Any(control=>control.Kind is 50018 or 50019);
                Keys(notepad,token,17,tabbed?(ushort)84:(ushort)78);
                Func<string>? read=null;
                nint destination=0;
                await Wait(()=>{
                    var current=GetForegroundWindow();
                    if (current!=notepad && (previousWindows.Contains(current) || !IsApp(current,"notepad"))) return false;
                    var active=current==notepad?document:Inspect(current,token);
                    if (tabbed && current==notepad) {
                        var now=Inspect(current,token);
                        int priorTabs=document.Controls.Count(control=>control.Kind==50019);
                        if (now.Controls.Count(control=>control.Kind==50019)<=priorTabs) return false;
                    }
                    read=NotepadEditor(active,token);
                    if(read==null || read().TrimEnd('\r','\n').Length!=0) return false;
                    destination=current;
                    return true;
                },token);
                RequireFocus(destination,token);
                if (read!().TrimEnd('\r','\n').Length!=0) throw new InvalidOperationException("Notepad document is no longer blank");
                measure?.Invoke("editor ready",typing.Elapsed.TotalMilliseconds);
                typing.Restart();
                using(var paste=routine.Text.Length>=64 || routine.Text.Contains('\n')?ClipboardPaste.TrySet(clipboardOwner,routine.Text):null) {
                    if(paste==null) TextInput(destination,routine.Text,token);
                    else {
                        if(!paste.StillCurrent || read().TrimEnd('\r','\n').Length!=0)
                            throw new InvalidOperationException("The editor or clipboard changed before paste.");
                        Keys(destination,token,17,86);
                    }
                    measure?.Invoke("dispatch",typing.Elapsed.TotalMilliseconds);
                    typing.Restart();
                    await Wait(()=>read().TrimEnd('\r','\n')==routine.Text,token);
                    measure?.Invoke("verify",typing.Elapsed.TotalMilliseconds);
                }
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

    public static async Task<string> Calculate(Calculation calculation,CancellationToken token,Action<string,double>? measure=null)
    {
        var clock=Stopwatch.StartNew();
        nint handle=FindApp("calculator");
        if(handle==0) handle=await Open("calculator",token);
        int pid=Pid(handle);
        await Focus(handle,token);
        measure?.Invoke("activation",clock.Elapsed.TotalMilliseconds);

        // Microsoft Calculator uses Alt+1 for Standard and Alt+2 for Scientific.
        var inspection=Client();
        var result=inspection.CreateOrCondition(
            inspection.CreatePropertyCondition(30011,"CalculatorResults"),
            inspection.CreatePropertyCondition(30011,"CalculatorAlwaysOnTopResults"));
        var expression=inspection.CreatePropertyCondition(30011,"CalculatorExpression");
        IUIAutomationElement? Find(IUIAutomationCondition condition)
        {
            if(Pid(handle)!=pid || !IsApp(handle,"calculator"))
                throw new InvalidOperationException("Calculator changed during the operation.");
            return inspection.ElementFromHandle(handle).FindFirst(TreeScope.TreeScope_Descendants,condition);
        }

        return await EnterCalculation(handle,calculation,()=>Find(result)?.CurrentName,"Calculator",token,
            modeKey:calculation.Scientific?(ushort)50:(ushort)49,measure:measure,
            readExpression:()=>Find(expression)?.CurrentName);
    }

    internal static async Task<string> EnterCalculation(nint handle,Calculation calculation,Func<string?> readDisplay,
        string app,CancellationToken token,ushort modeKey=0,Action<string,double>? measure=null,Func<string?>? readExpression=null)
    {
        var clock=Stopwatch.StartNew();
        decimal expected=calculation.Evaluate();
        bool DisplayMatches(decimal number) {
            RequireFocus(handle,token);
            var label=readDisplay();
            return Calculation.MatchesDisplay(label,number,System.Globalization.CultureInfo.CurrentCulture) ||
                Calculation.MatchesDisplay(label,number,System.Globalization.CultureInfo.GetCultureInfo("en-US"));
        }

        await Wait(()=>ModifiersReleased(handle,token),token,3);
        if(modeKey!=0) Keys(handle,token,18,modeKey);
        // Clear is a separate verified boundary. Calculator must process the mode and clear before the batch.
        Keys(handle,token,27);
        await Wait(()=>DisplayMatches(0) && string.IsNullOrWhiteSpace(readExpression?.Invoke()),token);
        measure?.Invoke("ready",clock.Elapsed.TotalMilliseconds);
        clock.Restart();
        var entries=new List<Input>(calculation.NativeExpression.Length*2+2);
        foreach(char key in calculation.NativeExpression) {
            if(key is '(' or ')' or '^') AppendUnicode(entries,key);
            else AppendKey(entries,key switch {
                '*' => 106,'+' => 107,'-' => 109,'/' => 111,'.' => 110,
                >= '0' and <= '9'=>(ushort)key,
                _=>throw new InvalidOperationException("Unsupported Calculator key.")
            });
        }
        AppendKey(entries,13);
        Dispatch(handle,entries.ToArray(),token);
        measure?.Invoke("dispatch",clock.Elapsed.TotalMilliseconds);
        clock.Restart();
        await Wait(()=>DisplayMatches(expected) && (readExpression==null ||
            readExpression()?.Contains('=')==true || calculation.NativeExpression.All(char.IsAsciiDigit)),token);
        measure?.Invoke("verify",clock.Elapsed.TotalMilliseconds);
        return $"{calculation.Expression} = {expected:G29}. Verified on the {app} display.";
    }

    static void AppendKey(List<Input> entries,ushort key)
    {
        entries.Add(new Input{type=1,key=key});
        entries.Add(new Input{type=1,key=key,flags=2});
    }

    static void AppendUnicode(List<Input> entries,char character)
    {
        entries.Add(new Input{type=1,code=character,flags=4});
        entries.Add(new Input{type=1,code=character,flags=6});
    }

    static bool ModifiersReleased(nint window,CancellationToken token)
    {
        RequireFocus(window,token);
        return GetAsyncKeyState(16)>=0 && GetAsyncKeyState(17)>=0 && GetAsyncKeyState(18)>=0 &&
            GetAsyncKeyState(91)>=0 && GetAsyncKeyState(92)>=0;
    }

    static void Dispatch(nint window,Input[] events,CancellationToken token)
    {
        if(!ModifiersReleased(window,token))
            throw new InvalidOperationException("Release the modifier keys before sending the batch.");
        if(SendInput((uint)events.Length,events,40)!=events.Length) throw new IOException("Input was blocked or partial. No retry was sent.");
    }

    [DllImport("user32")] static extern short GetAsyncKeyState(int key);

    internal static void TextInput(nint window,string text,CancellationToken token)
    {
        if(text.Length>12000 || text.Any(c=>char.IsControl(c) && c is not ('\r' or '\n')))
            throw new ArgumentException("Text input is too long or contains unsupported controls.");
        var entries=new List<Input>(text.Length*2);
        // Insert text without shortcuts. Native Enter is safe only in a verified multiline editor.
        foreach(char character in text.Replace("\r\n","\n").Replace('\r','\n')) {
            if(character=='\n') AppendKey(entries,13);
            else AppendUnicode(entries,character);
        }
        // Chunk SendInput in 32-char (64-event) batches so modern WinUI/RichEdit editors do not drop or repeat keys.
        const int batchEvents=64;
        for(int offset=0;offset<entries.Count;offset+=batchEvents) {
            int count=Math.Min(batchEvents,entries.Count-offset);
            Dispatch(window,entries.GetRange(offset,count).ToArray(),token);
            if(offset+count<entries.Count) Thread.Sleep(2);
        }
    }

    internal static async Task PrepareScrollCheck(WindowView view,ControlRef item,CancellationToken token)
    {
        await Focus(view,token);
        var element=Resolve(view,item,token);
        var scroll=(IUIAutomationScrollPattern)element.GetCurrentPattern(10004);
        if(scroll.CurrentVerticallyScrollable==0) throw new InvalidOperationException("Fixture did not expose vertical scrolling.");
        scroll.SetScrollPercent(-1,0);
        await Wait(()=>scroll.CurrentVerticalScrollPercent<=0,token);
    }

    internal static async Task BenchmarkText(WindowView view,ControlRef item,string text,bool batch,
        Action<string,double> measure,CancellationToken token)
    {
        await Focus(view,token);
        var control=Resolve(view,item,token);
        var value=(IUIAutomationValuePattern)control.GetCurrentPattern(10002);
        value.SetValue("");
        control.SetFocus();
        await Wait(()=>FocusedControl(view.Handle,item.Identity,token) && value.CurrentValue=="",token);
        var watch=Stopwatch.StartNew();
        if(batch) TextInput(view.Handle,text,token);
        else foreach(char character in text) TextInput(view.Handle,character.ToString(),token);
        measure("dispatch",watch.Elapsed.TotalMilliseconds);
        watch.Restart();
        await Wait(()=>FocusedControl(view.Handle,item.Identity,token) && value.CurrentValue==text,token);
        measure("verify",watch.Elapsed.TotalMilliseconds);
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

    static void Mouse(IReadOnlyList<Input> events)
    {
        if(SendInput((uint)events.Count,events.ToArray(),40)!=events.Count)
            throw new IOException("Windows blocked pointer input");
    }

    static Input PointerMove(int x,int y)
    {
        var desktop = new MonitorBounds(GetSystemMetrics(76),GetSystemMetrics(77),
            GetSystemMetrics(78),GetSystemMetrics(79));
        var (absoluteX,absoluteY)=desktop.NativePointerPoint(x,y);
        return new(){mouseX=absoluteX,mouseY=absoluteY,mouseFlags=0xE001};
    }

    static void MovePointer(nint window,int x,int y,CancellationToken token)
    {
        RequireFocus(window,token);
        if(!VisiblePoint(window,x,y)) throw new InvalidOperationException("The pointer target is covered or outside the window.");
        Mouse([PointerMove(x,y)]);
        if(!GetCursorPos(out var position) || position.X!=x || position.Y!=y)
            throw new InvalidOperationException("Pointer did not reach the requested control.");
    }

    static async Task Scroll(WindowView view,ControlRef item,IUIAutomationElement element,bool up,CancellationToken token)
    {
        var pattern=(IUIAutomationScrollPattern)element.GetCurrentPattern(10004);
        double start=pattern.CurrentVerticalScrollPercent;
        if(pattern.CurrentVerticallyScrollable==0 || (up?start<=0:start>=100))
            throw new InvalidOperationException(up?"Already at the top or not scrollable.":"Already at the bottom or not scrollable.");
        bool browser=view.App.Equals("chrome",StringComparison.OrdinalIgnoreCase) && item.Kind==50030;
        System.Drawing.Point? original=null;
        try {
            if(browser) {
                if(GetCursorPos(out var cursor)) original=cursor;
                MovePointer(view.Handle,item.X,item.Y,token);
                if(!VisiblePoint(view.Handle,item.X,item.Y))
                    throw new InvalidOperationException("The scroll target is covered.");
                Dispatch(view.Handle,[new(){mouseData=up?360:-360,mouseFlags=0x800}],token);
            } else {
                RequireFocus(view.Handle,token);
                pattern.Scroll(ScrollAmount.ScrollAmount_NoAmount,
                    up?ScrollAmount.ScrollAmount_LargeDecrement:ScrollAmount.ScrollAmount_LargeIncrement);
            }
            await Wait(()=>{
                RequireFocus(view.Handle,token);
                var current=(IUIAutomationScrollPattern)element.GetCurrentPattern(10004);
                double position=current.CurrentVerticalScrollPercent;
                return up?position<start:position>start;
            },token);
        } finally {
            if(original is { } before && GetCursorPos(out var now) && now.X==item.X && now.Y==item.Y &&
                GetForegroundWindow()==view.Handle) Mouse([PointerMove(before.X,before.Y)]);
        }
    }

    static bool Changed(WindowView view,ControlRef item,CancellationToken token)
    {
        if(Pid(view.Handle)!=view.Pid) return true;
        if(Name(view.Handle)!=view.Title) return true;
        var current=Inspect(view.Handle,token).Controls.FirstOrDefault(c=>c.Identity==item.Identity);
        return current==null || current.X!=item.X || current.Y!=item.Y || current.Width!=item.Width || current.Height!=item.Height;
    }

    public static async Task PointerAction(WindowView view,ControlRef source,ControlRef? destination,CancellationToken token)
    {
        await Focus(view,token);
        Validate(view,source,token);
        if(destination!=null) Validate(view,destination,token);
        MovePointer(view.Handle,source.X,source.Y,token);
        RequireFocus(view.Handle,token);
        if(destination==null) {
            Mouse([new(){mouseFlags=2},new(){mouseFlags=4},new(){mouseFlags=2},new(){mouseFlags=4}]);
        } else {
            if(source.Identity==destination.Identity) throw new ArgumentException("Choose distinct drag controls");
            bool pressed=false;
            try {
                Mouse([new(){mouseFlags=2}]);
                pressed=true;
                await Task.Delay(60,token);
                for(int step=1;step<=10;step++) {
                    await Task.Delay(20,token);
                    int x=source.X+(destination.X-source.X)*step/10;
                    int y=source.Y+(destination.Y-source.Y)*step/10;
                    MovePointer(view.Handle,x,y,token);
                }
                await Task.Delay(180,token);
            } finally {
                if(pressed) Mouse([new(){mouseFlags=4}]);
            }
        }
        await Wait(()=>Changed(view,source,token),token);
    }

    static bool FocusedControl(nint window,string identity,CancellationToken token)
    {
        RequireFocus(window,token);
        var focused=Client().GetFocusedElement();
        return focused.CurrentIsPassword==0 && Id(focused)==identity;
    }

    public static async Task Shortcut(WindowView view,string key,CancellationToken token)
    {
        ushort[] chord=key.ToLowerInvariant() switch {
            "tab"=>[9],
            "shift+tab"=>[16,9],
            "escape"=>[27],
            "enter"=>[13],
            "ctrl+a"=>[17,65],
            "ctrl+c"=>[17,67],
            "ctrl+v"=>[17,86],
            "ctrl+z"=>[17,90],
            "ctrl+f"=>[17,70],
            "alt+left"=>[18,37],
            "alt+right"=>[18,39],
            _=>throw new ArgumentException("Unsupported shortcut")
        };
        await Focus(view,token);
        var ui=Client();
        string focus=Id(ui.GetFocusedElement());
        Keys(view.Handle,token,chord);
        await Wait(()=>{
            if (Pid(view.Handle)!=view.Pid || Name(view.Handle)!=view.Title) return true;
            return GetForegroundWindow()==view.Handle && Id(ui.GetFocusedElement())!=focus;
        },token);
    }

    public static async Task Act(WindowView view,ControlRef item,Proposal proposal,CancellationToken token,nint clipboardOwner=0)
    {
        await Focus(view,token);
        var e=Resolve(view,item,token);
        RequireFocus(view.Handle,token);
        switch(proposal.Action) {
            case "type":
                if(item.Kind is not (50004 or 50030)) throw new InvalidOperationException("Choose an editable field");
                if(e.GetCurrentPattern(10002) is IUIAutomationValuePattern value) {
                    if(value.CurrentIsReadOnly!=0) throw new InvalidOperationException("Read only");
                    RequireFocus(view.Handle,token);
                    value.SetValue(proposal.Value);
                    await Wait(()=>value.CurrentValue==proposal.Value,token);
                    break;
                }
                var text=e.GetCurrentPattern(10014) as IUIAutomationTextPattern;
                if(text==null)
                    throw new InvalidOperationException("Cannot safely type into this field without a value or text pattern.");
                e.SetFocus();
                if(!FocusedControl(view.Handle,item.Identity,token))
                    throw new InvalidOperationException("The requested field did not receive focus.");
                string normalizedExpected=proposal.Value.Replace("\r\n","\n").Replace('\r','\n');
                if(text.DocumentRange.GetText(2).TrimEnd('\r','\n').Length!=0) {
                    Keys(view.Handle,token,17,65);
                    if(normalizedExpected.Length==0) { Keys(view.Handle,token,8); break; }
                }
                using(var paste=clipboardOwner!=0 && (normalizedExpected.Length>=64 || normalizedExpected.Contains('\n'))
                    ?ClipboardPaste.TrySet(clipboardOwner,normalizedExpected):null) {
                    if(paste!=null) {
                        if(!paste.StillCurrent) throw new InvalidOperationException("The clipboard changed before paste.");
                        Keys(view.Handle,token,17,86);
                    } else {
                        TextInput(view.Handle,normalizedExpected,token);
                    }
                    await Wait(()=>FocusedControl(view.Handle,item.Identity,token) &&
                        text.DocumentRange.GetText(12002).Replace("\r\n","\n").Replace('\r','\n').TrimEnd('\n')==normalizedExpected.TrimEnd('\n'),token);
                }
                break;
            case "scroll":
                if(proposal.Value is not ("up" or "down")) throw new ArgumentException("Invalid direction");
                await Scroll(view,item,e,proposal.Value=="up",token);
                break;
            case "expand":
                if(e.GetCurrentPattern(10005) is not IUIAutomationExpandCollapsePattern expansion)
                    throw new InvalidOperationException("This control does not support expanding or collapsing.");
                RequireFocus(view.Handle,token);
                if(proposal.Value=="expand") expansion.Expand();
                else if(proposal.Value=="collapse") expansion.Collapse();
                else throw new ArgumentException("Choose expand or collapse");
                await Wait(()=>expansion.CurrentExpandCollapseState==(proposal.Value=="expand"
                    ?ExpandCollapseState.ExpandCollapseState_Expanded:ExpandCollapseState.ExpandCollapseState_Collapsed),token);
                break;
            case "click":
                string expected=proposal.Value.Trim();
                bool Present(WindowView current) => current.Controls.Any(control=>
                    control.Name.Equals(expected,StringComparison.OrdinalIgnoreCase));
                if (expected.Length>0 && Present(view))
                    throw new InvalidOperationException("The expected result was already visible.");
                RequireFocus(view.Handle,token);
                if(e.GetCurrentPattern(10000) is IUIAutomationInvokePattern invoke) invoke.Invoke();
                else {
                    MovePointer(view.Handle,item.X,item.Y,token);
                    RequireFocus(view.Handle,token);
                    Mouse([new(){mouseFlags=2},new(){mouseFlags=4}]);
                }
                await Wait(()=>{
                    if (expected.Length>0) return Pid(view.Handle)==view.Pid && Present(Inspect(view.Handle,token));
                    return Pid(view.Handle)==0 || (Pid(view.Handle)==view.Pid &&
                        (Name(view.Handle)!=view.Title || Inspect(view.Handle,token).Controls.All(x=>x.Identity!=item.Identity)));
                },token);
                break;
            default: throw new InvalidOperationException("Unsupported operation");
        }
    }
}
