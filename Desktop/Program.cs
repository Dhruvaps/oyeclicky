using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Windowing;
using System.Runtime.InteropServices;
using OyeClicky;
using static Native;

sealed partial class Assistant : Application
{
    Window? panel, marker;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(16) };

    [STAThread]
    static void Main()
    {
        AppDomain.CurrentDomain.UnhandledException += (_,e) => {
            if(e.ExceptionObject is Exception ex) LogFailure(ex);
        };
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Start(init => {
            SynchronizationContext.SetSynchronizationContext(
                new Microsoft.UI.Dispatching.DispatcherQueueSynchronizationContext(
                    Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread()));
            _ = new Assistant();
        });
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        UnhandledException += (_,e) => LogFailure(e.Exception);
        try { Launch(); }
        catch (Exception ex) { LogFailure(ex); throw; }
    }

    void Launch()
    {
        Resources.MergedDictionaries.Add(new XamlControlsResources());
        var title = new Microsoft.Windows.ApplicationModel.Resources.ResourceLoader().GetString("PanelTitle");
        panel = new Window { Title = title };
        panel.AppWindow.Resize(new(500, 620));
        var cyan = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 64, 233, 255));
        var status = new TextBlock { Text = "Pointer off" };
        var toggle = new ToggleSwitch { Header = "Highlight cursor" };
        var stack = new StackPanel {
            Padding = new Thickness(22), Spacing = 10,
            Children = { new TextBlock { Text = title, FontSize = 25, FontWeight=Microsoft.UI.Text.FontWeights.SemiBold } }
        };
        panel.Content = new ScrollViewer { Content = stack };
        marker = new Window { Content = new Grid { Background = cyan } };
        var presenter = OverlappedPresenter.CreateForContextMenu();
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsAlwaysOnTop = true;
        marker.AppWindow.SetPresenter(presenter);
        marker.AppWindow.IsShownInSwitchers = false;
        var handle = WinRT.Interop.WindowNative.GetWindowHandle(marker);
        SetWindowLongPtrW(handle, -20, GetWindowLongPtrW(handle, -20) | 0x08080020);
        if (!SetLayeredWindowAttributes(handle, 0, 230, 2) ||
            (GetWindowLongPtrW(handle, -20) & 0x08080020) != 0x08080020)
        {
            toggle.IsEnabled = false;
            status.Text = "Click-through unavailable";
        }
        int previous = 0;
        System.Drawing.Point? previousPoint=null;
        long lastDpiCheck=0;
        long? lastPulse=null;
        updatePointer = () => {
            if (pin is not { } p && (!toggle.IsOn || !GetCursorPos(out p))) {
                timer.Stop();
                previousPoint=null;
                marker.AppWindow.Hide();
                status.Text = "Pointer off";
                return;
            }
            if(pin!=null && Stopwatch.GetElapsedTime(pinStarted)<TimeSpan.FromMilliseconds(480)) {
                var progress=Stopwatch.GetElapsedTime(pinStarted).TotalMilliseconds/480;
                SetLayeredWindowAttributes(handle,0,(byte)(170+75*Math.Sin(progress*Math.PI)),2);
                lastPulse=pinStarted;
            } else if(lastPulse!=null) {
                SetLayeredWindowAttributes(handle,0,230,2);
                lastPulse=null;
                if(pin!=null && !toggle.IsOn) timer.Stop();
            }
            if (previousPoint==p && marker.AppWindow.IsVisible &&
                Stopwatch.GetElapsedTime(lastDpiCheck)<TimeSpan.FromSeconds(1)) return;
            lastDpiCheck=Stopwatch.GetTimestamp();
            if (GetDpiForMonitor(MonitorFromPoint(p,2),0,out var dpi,out _) != 0) dpi = GetDpiForWindow(handle);
            var size = MonitorBounds.Pixels(48, dpi == 0 ? 96u : dpi);
            if(previousPoint!=p || size!=previous || !marker.AppWindow.IsVisible) {
                marker.AppWindow.MoveAndResize(new(p.X-size/2,p.Y-size/2,size,size));
                previousPoint=p;
                updates++; totalUpdates++;
            }
            if (size != previous) {
                if (!Ring(handle, size)) {
                    pin=null;
                    toggle.IsOn = false;
                    timer.Stop();
                    marker.AppWindow.Hide();
                    status.Text = "Overlay shape unavailable";
                    return;
                }
                previous = size;
            }
            if (!marker.AppWindow.IsVisible) marker.AppWindow.Show(false);
            status.Text = pin!=null ? pinLabel ?? "AI guidance • stop to clear" : $"X {p.X}   Y {p.Y}   DPI {dpi}";
        };
        toggle.Toggled += (_, _) => {
            if (toggle.IsOn) timer.Start();
            else timer.Stop();
            updatePointer();
        };
        timer.Tick += (_, _) => updatePointer();
        Tools(panel, handle, toggle, stack,status);
        panel.Closed += (_, _) => { timer.Stop(); marker.Close(); };
        panel.Activate();
    }
}

static class Native
{
    [DllImport("user32")] internal static extern bool GetCursorPos(out System.Drawing.Point point);
    [DllImport("user32")] internal static extern uint GetDpiForWindow(nint window);
    [DllImport("user32")] internal static extern nint GetWindowLongPtrW(nint window, int index);
    [DllImport("user32")] internal static extern nint SetWindowLongPtrW(nint window, int index, nint value);
    [DllImport("user32")] internal static extern bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);
    [DllImport("gdi32")] static extern nint CreateEllipticRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32")] static extern int CombineRgn(nint target, nint first, nint second, int mode);
    [DllImport("gdi32")] static extern bool DeleteObject(nint region);
    [DllImport("user32")] static extern int SetWindowRgn(nint window, nint region, bool redraw);

    internal static bool Ring(nint window, int size)
    {
        int inset = Math.Max(2, size / 16);
        var outer = CreateEllipticRgn(0, 0, size, size);
        var inner = CreateEllipticRgn(inset, inset, size-inset, size-inset);
        // Windows takes ownership of the outer region only on success.
        bool applied = outer != 0 && inner != 0 && CombineRgn(outer, outer, inner, 4) > 1
                       && SetWindowRgn(window, outer, true) != 0;
        if (inner != 0) DeleteObject(inner);
        if (!applied && outer != 0) DeleteObject(outer);
        return applied;
    }
}
