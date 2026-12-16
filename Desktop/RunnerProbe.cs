using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Controls;
using OyeClicky;

sealed partial class Assistant
{
    static void LogFailure(Exception ex) => TraceRunner(ex.ToString());
    static void TraceRunner(string message)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true") return;
        try {
            File.AppendAllText(Path.Combine(AppContext.BaseDirectory,"probe.txt"),message+Environment.NewLine);
        } catch (IOException) {}
    }

    [System.Runtime.InteropServices.DllImport("user32")] static extern bool SetCursorPos(int x,int y);

    [System.Runtime.InteropServices.DllImport("user32")] static extern nint WindowFromPoint(System.Drawing.Point p);
    [System.Runtime.InteropServices.DllImport("user32")] static extern nint GetDC(nint window);
    [System.Runtime.InteropServices.DllImport("user32")] static extern int ReleaseDC(nint window,nint dc);
    [System.Runtime.InteropServices.DllImport("gdi32")] static extern uint GetPixel(nint dc,int x,int y);
    [System.Runtime.InteropServices.DllImport("gdi32")] static extern nint CreateCompatibleDC(nint dc);
    [System.Runtime.InteropServices.DllImport("gdi32")] static extern nint CreateCompatibleBitmap(nint dc,int width,int height);
    [System.Runtime.InteropServices.DllImport("gdi32")] static extern nint SelectObject(nint dc,nint bitmap);
    [System.Runtime.InteropServices.DllImport("gdi32")] static extern bool DeleteObject(nint bitmap);
    [System.Runtime.InteropServices.DllImport("gdi32")] static extern bool DeleteDC(nint dc);
    [System.Runtime.InteropServices.DllImport("gdi32")] static extern bool BitBlt(nint destination,int x,int y,int width,int height,
        nint source,int sourceX,int sourceY,uint operation);
    [System.Runtime.InteropServices.DllImport("dwmapi")] static extern int DwmFlush();

    static uint Pixel(System.Drawing.Point position)
    {
        nint screen=GetDC(0);
        if(screen==0) return uint.MaxValue;
        nint copy=CreateCompatibleDC(screen),bitmap=CreateCompatibleBitmap(screen,1,1),old=0;
        try {
            if(copy==0 || bitmap==0) return uint.MaxValue;
            old=SelectObject(copy,bitmap);
            return BitBlt(copy,0,0,1,1,screen,position.X,position.Y,0x40CC0020)?GetPixel(copy,0,0):uint.MaxValue;
        } finally {
            if(old!=0 && old!=-1) SelectObject(copy,old);
            if(bitmap!=0) DeleteObject(bitmap);
            if(copy!=0) DeleteDC(copy);
            ReleaseDC(0,screen);
        }
    }

    async Task VerifyDrawing(nint hwnd,Action<string> log)
    {
        var bounds=VisualArea(hwnd);
        var origin=new System.Drawing.Point(bounds.Left+bounds.Width/8,bounds.Top+bounds.Height/8);
        var blank=new System.Drawing.Point(bounds.Left+bounds.Width*7/8,bounds.Top+bounds.Height/8);
        var hit=WindowFromPoint(origin);
        var foreground=GetForegroundWindow();
        uint background=Pixel(origin),clear=Pixel(blank);
        var sample=new VisualScene([
            new("guide","rect",[new(.10,.10),new(.25,.27)],"#FF5050",Width:9,Fill:true),
            new("flow","arrow",[new(.25,.28),new(.31,.31),new(.44,.43)],Style:"curved",Motion:"draw",Label:"Check"),
            new("vector","axes",[new(.60,.55),new(.91,.87)],Motion:"spin",Axis:"xyz"),
            new("cube","cube",[new(.28,.52),new(.59,.88)],Motion:"spin",Axis:"xyz",Fill:true)
        ]);
        var compile=Stopwatch.StartNew();
        long previousFrame=visuals.Frames;
        visuals.Replace(VisualScene.Parse(sample.Serialize()),bounds);
        double dispatch=compile.Elapsed.TotalMilliseconds;
        await visuals.VerifyPresented(previousFrame,CancellationToken.None);
        DwmFlush();
        uint excludedPaint=Pixel(origin),drawn,uncovered;
        if(!SetWindowDisplayAffinity(visuals.Handle,0))
            throw new IOException("Hosted rendering probe could not sample the desktop surface.");
        try {
            await Task.Delay(200);
            DwmFlush();
            drawn=Pixel(origin);
            uncovered=Pixel(blank);
        } finally {
            if(!SetWindowDisplayAffinity(visuals.Handle,0x11))
                throw new IOException("Hosted rendering probe could not restore capture exclusion.");
        }
        if(!visuals.Visible || !visuals.Excluded || WindowFromPoint(origin)!=hit || foreground!=GetForegroundWindow())
            throw new InvalidOperationException($"Visual scene visibility={visuals.Visible}, capture exclusion={visuals.Excluded}, click-through={WindowFromPoint(origin)==hit}, retained focus={foreground==GetForegroundWindow()}, error={visuals.PresentError}");
        bool desktopPixels=drawn!=uint.MaxValue && background!=uint.MaxValue && drawn!=background;
        if(desktopPixels && ((clear!=uint.MaxValue && uncovered!=clear) || excludedPaint!=background))
            throw new InvalidOperationException($"Visual scene desktop mask failed: {background:X8}->{excludedPaint:X8}->{drawn:X8}, clear {clear:X8}->{uncovered:X8}");
        using var process=Process.GetCurrentProcess();
        long frames=visuals.Frames;
        var initialCpu=process.TotalProcessorTime;
        var interval=Stopwatch.StartNew();
        await Task.Delay(2200);
        process.Refresh();
        double rate=(visuals.Frames-frames)/interval.Elapsed.TotalSeconds;
        if(rate<1) throw new InvalidOperationException("Visual animation did not advance.");
        var rendered=new Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap();
        await visuals.RenderBitmap(rendered);
        if(rendered.PixelWidth<=0 || rendered.PixelHeight<=0) throw new IOException("Drawing bitmap was empty.");
        byte[] pixels=(await rendered.GetPixelsAsync()).ToArray();
        int painted=0,transparent=0;
        for(int i=3;i<pixels.Length;i+=4) {
            if(pixels[i]==0) transparent++;
            if(pixels[i]>0 && pixels[i-1]>pixels[i-3]+24) painted++;
        }
        if(painted<100 || transparent<100) throw new InvalidOperationException($"Drawing surface was not transparent and painted ({painted}/{transparent}).");
        if(!visuals.Edit("undo",bounds) || visuals.Visible || !visuals.Edit("redo",bounds))
            throw new InvalidOperationException("Drawing history did not restore the scene.");
        await Task.Delay(250);
        if(!visuals.Visible) throw new InvalidOperationException("Restored drawing did not reach the desktop.");
        StopVisuals();
        if(visuals.Visible || visuals.Scene.Objects.Length!=0) throw new InvalidOperationException("Stop left a drawing active.");
        log($"Visual scene verified click-through, export, undo/redo and stop. Dispatch {dispatch:F1} ms, {rate:F1} drawing surface updates/s, {Diagnostics.Cpu(process.TotalProcessorTime-initialCpu,interval.Elapsed,Environment.ProcessorCount):F2}% CPU, {process.WorkingSet64/1048576d:F1} MiB, desktop pixels {(desktopPixels?"verified":"unavailable")}");
    }

    // A dedicated run on an ephemeral hosted runner. Never persist screen content.
    async void Probe(ToggleSwitch toggle, bool excluded, bool stopKey, bool talkKey)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true" ||
            !Environment.GetCommandLineArgs().Contains("--runner-probe")) return;
        var file=Path.Combine(AppContext.BaseDirectory,"probe.txt");
        void Log(string text) => File.AppendAllText(file,text+Environment.NewLine);
        try {
            await Task.Delay(1500);
            Log($"Registered stop={stopKey}, talk={talkKey}, foreground resolved={GetForegroundWindow()!=0}");
            var hwnd=WinRT.Interop.WindowNative.GetWindowHandle(panel!);
            var view=await Task.Run(()=>WindowsTools.Inspect(hwnd,CancellationToken.None));
            var button=view.Controls.First(c=>c.Kind==50000 && c.Name.Contains("Stop"));
            await Task.Run(()=>WindowsTools.Validate(view,button,CancellationToken.None));
            Log($"UIA verified {view.Controls.Count} controls, stop at {button.X},{button.Y}");
            if(toggle.IsOn || !ShowPin(button.X,button.Y) || toggle.IsOn || !marker!.AppWindow.IsVisible)
                throw new InvalidOperationException("Independent highlight did not appear");
            var position=marker.AppWindow.Position;
            var size=marker.AppWindow.Size;
            if (position.X+size.Width/2!=button.X || position.Y+size.Height/2!=button.Y)
                throw new InvalidOperationException("Highlight did not land on UIA control");
            ClearPin();
            if(marker.AppWindow.IsVisible) throw new InvalidOperationException("Highlight did not clear");
            Log("Independent UIA highlight verified with cursor tracking off");
            try { await VerifyDrawing(hwnd,Log); }
            catch(Exception ex) { Log("Visual scene failure "+ex.Message); throw; }
            string clipboard=ClipboardPaste.Probe(hwnd);
            Log(clipboard);
            if(clipboard.StartsWith("Clipboard probe failed",StringComparison.Ordinal))
                throw new InvalidOperationException(clipboard);
            using var proc=Process.GetCurrentProcess();
            var cpu=proc.TotalProcessorTime;
            var clock=Stopwatch.StartNew();
            await Task.Delay(5000);
            proc.Refresh();
            Log($"idle {clock.Elapsed.TotalSeconds:F2}s CPU {Diagnostics.Cpu(proc.TotalProcessorTime-cpu,clock.Elapsed,Environment.ProcessorCount):F2}% working set {proc.WorkingSet64/1048576d:F1} MiB");
            toggle.IsOn=true;
            var start=totalUpdates;
            clock.Restart();
            if(Native.GetCursorPos(out var original)) {
                var area=DisplayBounds(MonitorFromPoint(original,2));
                try {
                    for(int i=0;i<180;i++) {
                        int x=area.Left+area.Width/4+(i%(Math.Max(1,area.Width/2)));
                        SetCursorPos(x,area.Top+area.Height/2);
                        await Task.Delay(16);
                    }
                } finally { SetCursorPos(original.X,original.Y); }
            } else await Task.Delay(3000);
            Log($"overlay {(totalUpdates-start)/clock.Elapsed.TotalSeconds:F1} updates/s, exclusion set {excluded}");
            if (!excluded || !Native.GetCursorPos(out var point)) return;
            var display=MonitorFromPoint(point,2);
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(10));
            clock.Restart();
            var result=await Task.Run(()=>Capture.Snapshot(display,deadline.Token));
            using var frame=result.Frame;
            Log($"{result.Backend} {frame.PixelWidth}x{frame.PixelHeight} acquisition {clock.ElapsedMilliseconds} ms");
            advanced.IsExpanded=true;
            await DisplayFrame(frame,deadline.Token);
            await Task.Delay(250);
            Log($"Preview assigned={preview.Source!=null}, layout {preview.ActualWidth:F0}x{preview.ActualHeight:F0}");
            if (result.Backend=="WGC") {
                clock.Restart();
                using var fallback=await Task.Run(()=>Capture.Duplicate(display,deadline.Token));
                Log($"DXGI {fallback.PixelWidth}x{fallback.PixelHeight} acquisition {clock.ElapsedMilliseconds} ms");
                await DisplayFrame(fallback,deadline.Token);
                Log("DXGI preview assigned");
            }
            var cropped=await MonitorImage(hwnd,deadline.Token,true);
            if(cropped.DisplayArea!=DisplayBounds(cropped.Display) || cropped.Bounds==cropped.DisplayArea ||
                !cropped.Url.StartsWith("data:image/jpeg;base64,",StringComparison.Ordinal))
                throw new InvalidOperationException("Target-window screenshot crop did not verify.");
            Log($"Screen context crop verified {cropped.DisplayArea.Width}x{cropped.DisplayArea.Height} to {cropped.Bounds.Width}x{cropped.Bounds.Height}");
            if(Environment.GetCommandLineArgs().Contains("--runner-soak")) {
                toggle.IsOn=false;
                var soak=Stopwatch.StartNew();
                proc.Refresh();
                long initial=proc.WorkingSet64, initialPrivate=proc.PrivateMemorySize64;
                int initialHandles=proc.HandleCount;
                long highest=initial;
                int seconds=int.TryParse(Environment.GetEnvironmentVariable("OYE_SOAK_SECONDS"),out int duration)
                    ?Math.Clamp(duration,30,300):60;
                int frames=0;
                var handleSamples=new List<int>();
                using var soakLimit=new CancellationTokenSource(TimeSpan.FromSeconds(seconds+20));
                while(soak.Elapsed<TimeSpan.FromSeconds(seconds)) {
                    using var bitmap=frames%2==0
                        ?(await Task.Run(()=>Capture.Snapshot(display,soakLimit.Token))).Frame
                        :await Task.Run(()=>Capture.Duplicate(display,soakLimit.Token));
                    await DisplayFrame(bitmap,soakLimit.Token);
                    frames++;
                    proc.Refresh();
                    highest=Math.Max(highest,proc.WorkingSet64);
                    if(soak.Elapsed.TotalSeconds>=seconds*(handleSamples.Count+1)/4.0) handleSamples.Add(proc.HandleCount);
                    await Task.Delay(1800,soakLimit.Token);
                }
                proc.Refresh();
                Log($"Capture soak {soak.Elapsed.TotalSeconds:F1}s {frames} frames, working set start {initial/1048576.0:F1} MiB peak {highest/1048576.0:F1} MiB final {proc.WorkingSet64/1048576.0:F1} MiB, private {initialPrivate/1048576.0:F1}→{proc.PrivateMemorySize64/1048576.0:F1} MiB, handles {initialHandles}→{proc.HandleCount}");
                Log($"Capture soak handles at quarters {string.Join(", ",handleSamples)}");
                preview.Source=null;
                previewBitmap=null;
                await Task.Run(()=>{
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                });
                await Task.Delay(1000);
                proc.Refresh();
                Log($"Capture soak after cleanup {proc.HandleCount} handles and {proc.PrivateMemorySize64/1048576.0:F1} MiB private");
            }
        } catch (Exception ex) { Log($"probe unavailable {ex.GetType().Name} {ex.HResult:X8}: {ex.Message}"); }
        finally { panel!.Close(); }
    }
}
