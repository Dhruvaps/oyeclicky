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
            await Task.Delay(3000);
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
        } catch (Exception ex) { Log($"probe unavailable {ex.GetType().Name} {ex.HResult:X8}"); }
        finally { panel!.Close(); }
    }
}
