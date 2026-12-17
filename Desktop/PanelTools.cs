using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using OyeClicky;

sealed partial class Assistant
{
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint h, out int pid);
    [DllImport("user32",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int GetWindowTextW(nint h, StringBuilder text, int capacity);
    [DllImport("user32")] static extern nint MonitorFromPoint(System.Drawing.Point p, uint flags);
    [DllImport("shcore")] static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [DllImport("user32")] static extern bool SetWindowDisplayAffinity(nint window, uint value);
    [DllImport("user32")] static extern bool RegisterHotKey(nint h, int id, uint mods, int key);
    [DllImport("user32")] static extern bool UnregisterHotKey(nint h, int id);
    [DllImport("user32")] static extern short GetAsyncKeyState(int key);
    delegate nint Subclass(nint h, uint msg, nint wp, nint lp, nuint id, nuint data);
    [DllImport("comctl32")] static extern bool SetWindowSubclass(nint h, Subclass fn, nuint id, nuint data);
    [DllImport("comctl32")] static extern bool RemoveWindowSubclass(nint h, Subclass fn, nuint id);
    [DllImport("comctl32")] static extern nint DefSubclassProc(nint h, uint msg, nint wp, nint lp);

    Subclass? hook;
    int updates, totalUpdates;
    bool held, closed;
    TextBlock speech = null!;
    TextBlock info = null!;
    Image preview = null!;
    SoftwareBitmapSource? previewBitmap;
    Expander advanced = null!;
    CancellationTokenSource? capture;
    partial void Talk(bool down);
    partial void HaltAudio();
    partial void AddVoice(StackPanel stack);

    static string Foreground()
    {
        var h = GetForegroundWindow();
        GetWindowThreadProcessId(h, out var pid);
        var title = new StringBuilder(256);
        GetWindowTextW(h,title,title.Capacity);
        try {
            using var process = Process.GetProcessById(pid);
            return $"{process.ProcessName} ({pid}) • {title}";
        } catch (Exception) { return $"PID {pid} • {title}"; }
    }

    async Task DisplayFrame(Windows.Graphics.Imaging.SoftwareBitmap bitmap, CancellationToken token)
    {
        using var converted = Windows.Graphics.Imaging.SoftwareBitmap.Convert(bitmap,
            Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied);
        var image = previewBitmap ??= new SoftwareBitmapSource();
        await image.SetBitmapAsync(converted);
        token.ThrowIfCancellationRequested();
        if(preview.Source!=image) preview.Source=image;
    }

    async Task Preview(Button button, bool excluded)
    {
        if (!excluded) { info.Text = "Overlay exclusion unavailable. Capture disabled."; return; }
        using var source = new CancellationTokenSource();
        capture = source;
        button.IsEnabled = false;
        preview.Source = null;
        info.Text = "Move cursor to target monitor • capturing in 2 s";
        try {
            await Task.Delay(2000,source.Token);
            if (!Native.GetCursorPos(out var p)) throw new InvalidOperationException("Cursor unavailable");
            var monitor = MonitorFromPoint(p,2);
            string app = Foreground();
            info.Text = "Capturing one frame…";
            var watch = Stopwatch.StartNew();
            var result = await Task.Run(() => Capture.Snapshot(monitor,source.Token),source.Token);
            using var bitmap = result.Frame;
            watch.Stop();
            source.Token.ThrowIfCancellationRequested();
            await DisplayFrame(bitmap,source.Token);
            info.Text = $"{result.Backend} • {bitmap.PixelWidth}×{bitmap.PixelHeight} • {watch.ElapsedMilliseconds} ms\n{app}";
        } catch (Exception ex) {
            if (!source.IsCancellationRequested) info.Text = $"Capture failed: {ex.Message}";
        } finally { capture = null; if (!closed) button.IsEnabled = true; }
    }

    void Tools(Window window, nint markerHandle, ToggleSwitch toggle, StackPanel stack,TextBlock pointerStatus)
    {
        speech = new() { TextWrapping = TextWrapping.Wrap };
        info = new() { TextWrapping = TextWrapping.Wrap };
        preview = new() { MaxHeight = 190 };
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        bool excluded = SetWindowDisplayAffinity(markerHandle,0x11);
        var current = new TextBlock { MaxLines=1, TextTrimming=TextTrimming.CharacterEllipsis };
        var metrics = new TextBlock { TextWrapping=TextWrapping.Wrap };
        var snap = new Button { Content = "Preview monitor under cursor (2 s)" };
        snap.Click += async (_,_) => await Preview(snap,excluded);
        var stop = new Button { Content = "Stop • Ctrl+Alt+Esc" };
        var letter = new TextBox { Width=54, MaxLength=1 };
        var apply = new Button { Content = "Set Ctrl+Alt+letter" };
        var hot = new TextBlock { TextWrapping=TextWrapping.Wrap };
        var row = new StackPanel { Orientation=Orientation.Horizontal, Spacing=8, Children={letter,apply} };
        var diagnostics=new StackPanel {Spacing=8,Children={toggle,pointerStatus,row,current,metrics,snap,info,preview}};
        advanced=new Expander{Header="Advanced diagnostics",HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch,Content=diagnostics};
        foreach (var child in new UIElement[]{stop,hot,speech,advanced}) stack.Children.Add(child);
        AddVoice(stack);
        int key=0;
        var sampler = new DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };
        var release = new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(20) };
        void Stop() {
            held=false; release.Stop(); DisableHandsFree(); capture?.Cancel(); CancelAgent(); HaltAudio(); StopVisuals();
            toggle.IsOn=false; preview.Source=null; previewBitmap=null; info.Text="Stopped"; speech.Text="";
        }
        var tray=new TrayIntegration(hwnd,()=>{window.AppWindow.Show(); window.Activate();},window.Close);
        var hide=new Button{Content="Hide to system tray"};
        hide.Click+=(_,_)=>{
            if(!tray.Install()) { info.Text="The Windows system tray is unavailable."; return; }
            Stop();
            window.AppWindow.Hide();
        };
        diagnostics.Children.Add(hide);
        diagnostics.Children.Add(TrayIntegration.StartupControl(info));
        SetupCompanion(stack,toggle,Stop,excluded);
        stop.Click += (_,_) => Stop();
        release.Tick += (_,_) => {
            if (held && (GetAsyncKeyState(key)>=0 || GetAsyncKeyState(17)>=0 || GetAsyncKeyState(18)>=0)) {
                held=false; release.Stop(); speech.Text="Released"; Talk(false);
            }
        };
        hook = (h,msg,wp,lp,id,data) => {
            if (tray.Handle(msg,lp)) return 0;
            if (msg != 0x312 || (wp!=1 && wp!=2)) return DefSubclassProc(h,msg,wp,lp);
            if (wp==1) Stop();
            else if (!held && key!=0 && GetAsyncKeyState(key)<0) {
                held=true; release.Start(); speech.Text="Push-to-talk held"; Talk(true);
            }
            return 0;
        };
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OyeClicky","ptt.txt");
        bool subclassed=SetWindowSubclass(hwnd,hook,1,0);
        hide.IsEnabled=subclassed;
        bool ready = subclassed && RegisterHotKey(hwnd,1,0x4003,0x1B);
        void Bind() {
            if (!ready) { hot.Text="Emergency shortcut unavailable. PTT disabled."; return; }
            if (held) return;
            try {
                int next = Diagnostics.TalkKey(letter.Text);
                if (key!=next) {
                    if (key!=0) UnregisterHotKey(hwnd,2);
                    if (!RegisterHotKey(hwnd,2,0x4003,next)) {
                        key=0; hot.Text="Shortcut busy. Choose another letter."; return;
                    }
                    key=next;
                }
                hot.Text=$"Hold Ctrl+Alt+{(char)key} to talk";
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path,letter.Text);
            } catch (ArgumentException ex) { hot.Text=ex.Message; }
              catch (Exception) { hot.Text+=" • preference unavailable"; }
        }
        try { letter.Text=File.ReadAllText(path); } catch (Exception) { letter.Text="V"; }
        apply.Click += (_,_) => Bind();
        Bind();
        var process=Process.GetCurrentProcess();
        var clock=Stopwatch.StartNew();
        var prior=process.TotalProcessorTime;
        sampler.Tick += (_,_) => {
            process.Refresh();
            var now=process.TotalProcessorTime;
            var elapsed=clock.Elapsed;
            clock.Restart();
            ObserveWindow();
            current.Text=Foreground();
            metrics.Text=$"CPU {Diagnostics.Cpu(now-prior,elapsed,Environment.ProcessorCount):F1}% • RAM {process.WorkingSet64/1048576.0:F1} MiB • ring {updates/elapsed.TotalSeconds:F1} updates/s";
            updates=0; prior=now;
        };
        sampler.Start();
        Probe(toggle,excluded,ready,key!=0);
        window.Closed += (_,_) => {
            closed=true;
            DisableHandsFree();
            held=false;
            sampler.Stop();
            release.Stop();
            pinLifetime?.Stop();
            followGuide?.Stop();
            capture?.Cancel();
            agent?.Cancel();
            HaltAudio();
            visuals.Dispose();
            process.Dispose();
            tray.Dispose();
            previewBitmap=null;
            UnregisterHotKey(hwnd,1);
            UnregisterHotKey(hwnd,2);
            RemoveWindowSubclass(hwnd,hook,1);
        };
    }
}
