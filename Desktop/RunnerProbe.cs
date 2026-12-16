using System.Diagnostics;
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
        } catch (Exception ex) { Log($"probe unavailable {ex.GetType().Name} {ex.HResult:X8}"); }
        finally { panel!.Close(); }
    }
}
