using System.Diagnostics;
using System.Runtime.InteropServices;
using OyeClicky;

static class BrowserCheck
{
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32")] static extern short GetAsyncKeyState(int key);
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
            <p id="typing-time">Typing timing pending</p>
            <script>
              let firstInput;
              const field = document.querySelector('input');
              field.addEventListener('input', () => {
                if (!field.value) firstInput = undefined;
                else {
                  firstInput ??= performance.now();
                  if (field.value.length === 500) {
                    document.querySelector('#typing-time').textContent =
                      'Typing DOM ms ' + (performance.now() - firstInput).toFixed(1);
                    firstInput = undefined;
                  }
                }
              });
            </script>
            <button onclick="document.title='Accepted input '+document.querySelector('input').value">Accept entry</button>
            <button ondblclick="document.title='Double-click received'">Open by double-click</button>
            <button id="source" style="touch-action:none; user-select:none">Drag source</button>
            <button id="drop">Drop destination</button>
            <output>No drag events seen</output>
            <script>
              const source = document.querySelector('#source');
              const target = document.querySelector('#drop');
              const status = document.querySelector('output:not(#verification):not(#calcDisplay)');
              let origin;
              source.addEventListener('pointerdown', event => {
                origin = event.clientX;
                source.setPointerCapture(event.pointerId);
                status.textContent = 'Drag started';
              });
              source.addEventListener('pointermove', event => {
                if (origin === undefined) return;
                const r = target.getBoundingClientRect();
                if (event.clientX >= r.left && event.clientX < r.right &&
                    event.clientY >= r.top && event.clientY < r.bottom)
                  status.textContent = 'Drag over target';
              });
              source.addEventListener('pointerup', event => {
                const moved = origin !== undefined && Math.abs(event.clientX - origin) > 12;
                origin = undefined;
                if (moved && document.elementFromPoint(event.clientX, event.clientY) === target)
                  document.title = 'Drop received';
              });
            </script>
            <button onclick="document.querySelector('#verification').textContent='Confirmed without a title change'">Verify state change</button>
            <output id="verification">Awaiting click</output>
            <details><summary>Fixture menu</summary><p>Menu content</p></details>
            <section aria-label="Calculator fixture">
              <output id="calcDisplay">Display is 0</output>
              <button onclick="calculateKey('2')">Digit two</button>
              <button onclick="calculateKey('4')">Digit four</button>
              <button onclick="calculateKey('5')">Digit five</button>
              <button onclick="calculateKey('*')">Multiply</button>
              <button onclick="calculateKey('3')">Digit three</button>
              <button onclick="calculateKey('6')">Digit six</button>
              <button onclick="calculateKey('Enter')">Equals</button>
              <script>
                let shown='0', left=null;
                function calculateKey(key) {
                  if (key==='Escape') { shown='0'; left=null; }
                  else if (key==='*') { left=Number(shown); shown='0'; }
                  else if (key==='Enter' && left!==null) { shown=String(left*Number(shown)); left=null; }
                  else if (/^[0-9]$/.test(key)) shown=shown==='0'?key:shown+key;
                  const display=document.querySelector('#calcDisplay');
                  display.textContent='Display is '+shown;
                }
                document.addEventListener('keydown',event=>{
                  if (event.target instanceof HTMLInputElement) return;
                  if (/^[0-9*]$/.test(event.key) || ['Enter','Escape'].includes(event.key)) {
                    event.preventDefault();
                    calculateKey(event.key);
                  }
                });
              </script>
            </section>
            <main style="height:3200px">Scrolling content</main>
            """);
        var launch=new ProcessStartInfo(WindowsTools.Program("chrome")) {UseShellExecute=false};
        foreach(var arg in new[]{"--user-data-dir="+folder,"--no-first-run","--no-default-browser-check",
            "--force-renderer-accessibility","--disable-search-engine-choice-screen","--disable-sync",
            "--disable-features=ChromeWhatsNewUI,PrivacySandboxSettings4,SignInPromo,SigninIntercept","--new-window",new Uri(page).AbsoluteUri}) launch.ArgumentList.Add(arg);
        using var proc=Process.Start(launch)!;
        try {
            nint hwnd=0;
            for(int i=0;i<40;i++) {
                await Task.Delay(500,token);
                proc.Refresh();
                hwnd=proc.MainWindowHandle;
                if(hwnd!=0 && proc.MainWindowTitle.Contains("OyeClicky test form")) break;
            }
            Console.WriteLine($"Test Chrome: {proc.MainWindowTitle}");
            if(hwnd==0) throw new Exception("No Chrome window");
            bool foreground=SetForegroundWindow(hwnd);
            await Task.Delay(600,token);
            WindowView Inspect() => WindowsTools.Inspect(hwnd,token);
            var initial=Inspect();
            Console.WriteLine($"UIA app {initial.App}, title matches={initial.Title==proc.MainWindowTitle}, foreground={hwnd==GetForegroundWindow()}, activation={foreground}, controls={initial.Controls.Count}");
            if(hwnd!=GetForegroundWindow() || initial.App!="chrome" || !initial.Title.Contains("OyeClicky test form"))
                throw new InvalidOperationException("Chrome did not focus the test form");
            ControlRef Target(WindowView v,string name,int kind) => v.Controls.FirstOrDefault(x=>x.Name==name && x.Kind==kind)
                ?? throw new Exception($"Missing {name} among {v.Controls.Count} controls");
            var discovered=WindowsTools.ListWindows(hwnd).Single(w=>w.Handle==hwnd);
            if(await WindowsTools.Activate(discovered,token)!=hwnd) throw new Exception("Wrong discovered window");
            if(await WindowsTools.Switch("chrome",token)!=hwnd) throw new Exception("Wrong Chrome window");
            Console.WriteLine("Switched to isolated Chrome");
            var close=initial.Controls.FirstOrDefault(c=>c.Kind==50000 && c.Name=="Close" && c.Parent=="window title bar")
                ?? Target(initial,"Close",50000);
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
            string sample=string.Concat(Enumerable.Repeat("Café पुणे 245 × 36  ",40))[..500];
            foreach(bool batch in new[]{false,true}) {
                var fieldView=Inspect();
                var metrics=new List<string>();
                await WindowsTools.BenchmarkText(fieldView,Target(fieldView,"Test field",50004),sample,batch,
                    (stage,ms)=>metrics.Add($"{stage}={ms:F1}ms"),token);
                string timing=Inspect().Controls.FirstOrDefault(c=>c.Name.StartsWith("Typing DOM ms",StringComparison.Ordinal))?.Name??"DOM timing unavailable";
                Console.WriteLine($"Native benchmark 500 characters {(batch?"batched":"per-key")} {string.Join(" ",metrics)} {timing}");
            }
            var verifyView=Inspect();
            var verifyControl=Target(verifyView,"Verify state change",50000);
            await WindowsTools.Act(verifyView,verifyControl,new Proposal("click",verifyControl.Id,"Confirmed without a title change",""),token);
            Console.WriteLine("Verified accessible result with unchanged window title");
            await WindowsTools.Shortcut(Inspect(),"Tab",token);
            Console.WriteLine("Verified approved keyboard shortcut moves focus");
            var pointerView=Inspect();
            var doubleClick=Target(pointerView,"Open by double-click",50000);
            await WindowsTools.PointerAction(pointerView,doubleClick,null,token);
            if(!Inspect().Title.Contains("Double-click received")) throw new Exception("Double-click outcome failed");
            Console.WriteLine("Verified native double-click outcome");
            var dragView=Inspect();
            using (var stopDrag=CancellationTokenSource.CreateLinkedTokenSource(token)) {
                var activeDrag=WindowsTools.PointerAction(dragView,Target(dragView,"Drag source",50000),
                    Target(dragView,"Drop destination",50000),stopDrag.Token);
                bool mouseDown=false;
                while(!activeDrag.IsCompleted && !mouseDown) {
                    mouseDown=GetAsyncKeyState(1)<0;
                    if(!mouseDown) await Task.Delay(12,token);
                }
                stopDrag.Cancel();
                try {
                    await activeDrag;
                    throw new Exception("Drag finished before it could be cancelled");
                } catch (OperationCanceledException) when (mouseDown && stopDrag.IsCancellationRequested) {
                    if(GetAsyncKeyState(1)<0 || Inspect().Title!=dragView.Title)
                        throw new Exception("Cancelled drag did not release the mouse without dropping");
                    Console.WriteLine("Verified cancellation during a held native drag");
                }
            }
            dragView=Inspect();
            try {
                await WindowsTools.PointerAction(dragView,Target(dragView,"Drag source",50000),
                    Target(dragView,"Drop destination",50000),token);
            } catch(InvalidOperationException ex) {
                var events=Inspect().Controls.Where(c=>c.Name.StartsWith("Drag ") || c.Name.Contains("drag events seen"));
                throw new InvalidOperationException($"Drag fixture reported {string.Join(", ",events.Select(c=>c.Name))}",ex);
            }
            if(!Inspect().Title.Contains("Drop received")) throw new Exception("Drag outcome failed");
            Console.WriteLine("Verified custom control drag outcome");
            var calculation=Calculation.Parse("Open Calculator and calculate 245 × 36")!;
            string? Display() => Inspect().Controls.FirstOrDefault(c=>c.Name.StartsWith("Display is ",StringComparison.Ordinal))?.Name;
            var multiAction=Stopwatch.StartNew();
            using(var authorization=new TaskAuthorization(DesktopMode.AssistedDrive,"Calculate 245 × 36 in Chrome",null,token)) {
                foreach(var (buttonName,display) in new[]{
                    ("Digit two","2"),("Digit four","24"),("Digit five","245"),("Multiply","0"),
                    ("Digit three","3"),("Digit six","36"),("Equals","8820")
                }) {
                    var current=Inspect();
                    var item=Target(current,buttonName,50000);
                    var click=new Proposal("click",item.Id,"Display is "+display,"");
                    var desktop=WindowsTools.TaskTarget(hwnd,token);
                    if(authorization.Evaluate(new(click,desktop,item.Name,item.Parent,Grounded:true))!=TaskPermission.Authorized)
                        throw new Exception("Ordinary Calculator action asked for approval");
                    WindowsTools.VerifyTaskTarget(desktop,token);
                    try { await WindowsTools.Act(current,item,click,token); }
                    catch(Exception ex) { throw new InvalidOperationException($"Calculator fixture on {buttonName} expected {display}, saw {Display()}",ex); }
                }
            }
            if(Display()!="Display is 8820") throw new Exception("Dynamic Calculator steps did not verify 8820");
            Console.WriteLine($"Native benchmark seven scoped Calculator clicks {multiAction.Elapsed.TotalMilliseconds:F1}ms, verified 8820");
            string keyed;
            multiAction.Restart();
            var calculatorMetrics=new List<string>();
            try {
                keyed=await WindowsTools.EnterCalculation(hwnd,calculation,Display,"test",token,
                    measure:(stage,ms)=>calculatorMetrics.Add($"{stage}={ms:F1}ms"));
            }
            catch(Exception ex) { throw new InvalidOperationException($"Calculator native sequence ended at {Display()}",ex); }
            multiAction.Stop();
            if(!keyed.Contains("8820") || Display()!="Display is 8820")
                throw new Exception("Native Calculator key sequence did not verify 8820");
            Console.WriteLine($"Native benchmark Calculator batch {string.Join(" ",calculatorMetrics)} total={multiAction.Elapsed.TotalMilliseconds:F1}ms, verified 8820");
            var changed=Inspect();
            var document=changed.Controls.First(x=>x.Kind==50030);
            await WindowsTools.PrepareScrollCheck(changed,document,token);
            changed=Inspect();
            document=changed.Controls.First(x=>x.Kind==50030);
            await WindowsTools.Act(changed,document,new Proposal("scroll",document.Id,"down",""),token);
            Console.WriteLine("UIA scroll verified");
            string scrolled=await WindowsTools.RunRoutine(Routine.Parse("Scroll down")!,hwnd,token);
            if(scrolled!="Scrolled down.") throw new Exception("Local scrolling outcome unverified");
            Console.WriteLine("Verified local scroll command");
            var opened=await WindowsTools.NewTab(Inspect(),token);
            if(opened!=hwnd) throw new Exception("Unexpected window");
            Console.WriteLine("New Chrome tab verified");
            if(!string.IsNullOrEmpty(query)) {
                var blank=Inspect();
                using var stopped=new CancellationTokenSource();
                stopped.Cancel();
                try {
                    await WindowsTools.Search(blank,query,stopped.Token);
                    throw new Exception("Search ran after cancellation");
                } catch(OperationCanceledException) when(stopped.IsCancellationRequested) {
                    if(Inspect().Title!=blank.Title) throw new Exception("Tab changed after cancellation");
                    Console.WriteLine("Verified cancelled search left tab unchanged");
                }
                try { await WindowsTools.Search(blank,query,token); }
                catch (Exception ex) {
                    var state=Inspect();
                    Console.WriteLine($"Search diagnostics: {ex.Message} • {state.Title} • doc " +
                        string.Join(", ",state.Controls.Where(x=>x.Kind is 50004 or 50030).Select(x=>x.Name)));
                    throw;
                }
                Console.WriteLine("Google results verified");
            }
        } finally { if(!proc.HasExited) proc.Kill(true); }
    }
}
