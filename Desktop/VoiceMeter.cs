using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

sealed class VoiceMeter : StackPanel
{
    readonly Rectangle[] bars = new Rectangle[22];
    readonly double[] history = new double[22];
    readonly DispatcherTimer refresh = new() { Interval = TimeSpan.FromMilliseconds(40) };
    float peak;

    public VoiceMeter()
    {
        Orientation=Orientation.Horizontal;
        Height=27;
        Spacing=3;
        VerticalAlignment=VerticalAlignment.Center;
        Visibility=Visibility.Collapsed;
        var brush=new SolidColorBrush(Windows.UI.Color.FromArgb(255,24,149,161));
        for(int i=0;i<bars.Length;i++) {
            bars[i]=new Rectangle {
                Width=3,Height=2,RadiusX=1.5,RadiusY=1.5,
                Fill=brush,VerticalAlignment=VerticalAlignment.Center
            };
            Children.Add(bars[i]);
        }
        refresh.Tick+=(_,_)=>{
            Array.Copy(history,1,history,0,history.Length-1);
            history[^1]=Interlocked.Exchange(ref peak,0);
            for(int i=0;i<bars.Length;i++) bars[i].Height=2+23*Math.Min(1,history[i]*4);
        };
    }

    public void AddSamples(float[] samples)
    {
        float maximum=0;
        foreach(var sample in samples) maximum=Math.Max(maximum,Math.Abs(sample));
        // One writer is active because recording is serialized.
        Volatile.Write(ref peak,Math.Max(Volatile.Read(ref peak),maximum));
    }

    public void Start()
    {
        Array.Clear(history);
        Volatile.Write(ref peak,0);
        Visibility=Visibility.Visible;
        refresh.Start();
    }

    public void Stop(bool hide=true)
    {
        refresh.Stop();
        if(hide) Visibility=Visibility.Collapsed;
    }
}
