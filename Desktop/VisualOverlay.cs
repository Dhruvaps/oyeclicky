using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;
using Microsoft.UI.Xaml.Shapes;
using OyeClicky;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Windows.Foundation;
using Windows.UI;
using ShapePath=Microsoft.UI.Xaml.Shapes.Path;

internal sealed class VisualOverlay : IDisposable
{
    const int LayerStyles=0x08080020; // no activation, layered, click-through
    static readonly Color Key=Color.FromArgb(255,1,2,3);
    static readonly SolidColorBrush Transparent=new(Color.FromArgb(0,0,0,0));
    static readonly SolidColorBrush White=new(Color.FromArgb(255,240,249,255));
    readonly Canvas canvas=new(){Background=Transparent};
    readonly Stack<VisualScene> undo=new(),redo=new();
    readonly List<(SceneObject Object,UIElement Element,Action<double>? Animate)> rendered=[];
    Window? window,inputWindow;
    Canvas? inputCanvas;
    LayeredDrawingSurface? surface;
    RenderTargetBitmap? renderTarget;
    bool presenting,needsPresent;
    int generation;
    public string? PresentError {get;private set;}
    MonitorBounds bounds;
    long started;
    Microsoft.UI.Dispatching.DispatcherQueueTimer? animation;
    bool paused, interactive, speechPending;
    double pausedAt;
    int speechCue;
    readonly Dictionary<int,double> cueTimes=[];
    uint serial;
    VisualScene scene=VisualScene.Empty;
    SceneObject? guide;
    MonitorBounds? guideBounds;
    DispatcherTimer? expiry;
    List<ScenePoint>? stroke;
    Polyline? drawing;
    public string Tool {get;set;}="pen";
    public string ColorHex {get;set;}="#40E9FF";
    public string Text {get;set;}="Note";
    public double Thickness {get;set;}=4;
    public double GuidanceDurationSeconds {get;set;}=2.0;
    public bool Pinned {get;set;}
    DispatcherTimer? sceneExpiry;
    long? sceneFadeStart,guideFadeStart;
    public VisualScene Scene=>scene;
    public bool Visible=>surface?.Visible==true;
    public nint Handle=>surface?.Handle??0;
    public long Frames {get;private set;}
    public double LastFrameMs {get;private set;}
    public MonitorBounds Bounds=>bounds;
    public bool Excluded {get;private set;}

    void EnsureWindow()
    {
        if(window!=null) return;
        var root=new Grid{Background=Transparent,Children={canvas}};
        surface=new LayeredDrawingSurface();
        window=new Window{Content=root,Title="OyeClicky annotations"};
        var presenter=OverlappedPresenter.CreateForContextMenu();
        presenter.SetBorderAndTitleBar(false,false);
        presenter.IsAlwaysOnTop=true;
        window.AppWindow.SetPresenter(presenter);
        window.AppWindow.IsShownInSwitchers=false;
        nint host=WinRT.Interop.WindowNative.GetWindowHandle(window);
        Native.SetWindowLongPtrW(host,-20,Native.GetWindowLongPtrW(host,-20)|LayerStyles);
        Excluded=SetWindowDisplayAffinity(host,0x11);
        if(!Excluded || !Native.SetLayeredWindowAttributes(host,0,0,2)) {
            Dispose();
            throw new InvalidOperationException("A capture-excluded drawing host is unavailable.");
        }
        canvas.SizeChanged+=(_,_)=>Render();
    }

    public void Replace(VisualScene replacement,MonitorBounds area,bool atSpeech=false,bool pinned=true)
    {
        replacement=replacement.Validated();
        PresentError=null;
        sceneExpiry?.Stop();
        sceneFadeStart=null;
        Pinned=pinned;
        if(replacement.Objects.Length>0) EnsureWindow();
        Remember();
        scene=replacement;
        speechCue=0;
        cueTimes.Clear();
        speechPending=atSpeech && replacement.Objects.Any(o=>o.Delay>0 || o.Cue>0);
        ResetTime();
        Place(area);
    }

    /// <summary>
    /// Schedules automatic fade-out and cleanup for temporary AI explanation scenes after narration finishes.
    /// </summary>
    public void ScheduleCleanupAfterNarration()
    {
        if(Pinned || scene.Objects.Length==0) return;
        sceneExpiry??=new();
        sceneExpiry.Stop();
        sceneExpiry.Interval=TimeSpan.FromSeconds(Math.Clamp(GuidanceDurationSeconds,0.5,30));
        sceneExpiry.Tick-=BeginSceneFade;
        sceneExpiry.Tick+=BeginSceneFade;
        sceneExpiry.Start();
    }

    void BeginSceneFade(object? sender,object args)
    {
        sceneExpiry?.Stop();
        if(Pinned || scene.Objects.Length==0) return;
        sceneFadeStart=Stopwatch.GetTimestamp();
        Tick(true);
    }

    public async Task VerifyPresented(long previousFrame,CancellationToken token)
    {
        long start=Stopwatch.GetTimestamp();
        while((Frames<=previousFrame || !Visible) && Stopwatch.GetElapsedTime(start)<TimeSpan.FromSeconds(3)) {
            token.ThrowIfCancellationRequested();
            if(PresentError is { } error) throw new IOException(error);
            await Task.Delay(25,token);
        }
        token.ThrowIfCancellationRequested();
        if(Frames<=previousFrame || !Visible) throw new IOException("The drawing did not reach the desktop.");
    }

    public void Guide(int x,int y,MonitorBounds area,string? label,int? number=null)
    {
        if(!area.Contains(x,y)) return;
        EnsureWindow();
        var point=new ScenePoint((x-area.Left)/(double)area.Width,(y-area.Top)/(double)area.Height);
        double dx=point.X>.66?-.13:.13,dy=point.Y>.62?-.15:.15;
        var start=new ScenePoint(Math.Clamp(point.X+dx,.015,.82),Math.Clamp(point.Y+dy,.02,.91));
        var text=label==null?null:label[..Math.Min(64,label.Length)];
        if(text!=null) text=new string(text.Where(c=>!char.IsControl(c)).ToArray());
        if(number.HasValue) text=$"{number}. {text}";
        guide=new("guide","arrow",[start,new(start.X,point.Y),point],Width:5,Label:text,Style:"curved",Motion:"draw");
        guideBounds=area;
        guideFadeStart=null;
        ResetTime();
        // Keep an editable diagram on its original display.
        Place(scene.Objects.Length==0 || bounds==area?area:bounds);
        expiry??=new();
        expiry.Stop();
        expiry.Interval=TimeSpan.FromSeconds(Math.Clamp(GuidanceDurationSeconds,0.5,30));
        expiry.Tick-=EndGuide;
        expiry.Tick+=EndGuide;
        expiry.Start();
    }

    void EndGuide(object? sender,object args)
    {
        expiry?.Stop();
        if(guide==null) return;
        guideFadeStart=Stopwatch.GetTimestamp();
        Tick(true);
    }
    public void ClearGuide()
    {
        if(guide==null) return;
        expiry?.Stop();
        guideFadeStart=null;
        guide=null;
        guideBounds=null;
        Render();
    }

    void Place(MonitorBounds area)
    {
        if(bounds!=area) {
            surface?.Hide();
            generation++;
        }
        bounds=area;
        if(window==null) return;
        if(scene.Objects.Length==0 && guide==null && !interactive) { Hide(); return; }
        window.AppWindow.MoveAndResize(new(area.Left,area.Top,area.Width,area.Height));
        if(!window.AppWindow.IsVisible) window.AppWindow.Show(false);
        if(interactive && inputWindow!=null) {
            inputWindow.AppWindow.MoveAndResize(new(area.Left,area.Top,area.Width,area.Height));
            if(!inputWindow.AppWindow.IsVisible) inputWindow.AppWindow.Show(false);
        }
        Render();
    }

    public void SetInteractive(bool value,MonitorBounds area)
    {
        if(!value) {
            interactive=false;
            CancelStroke();
            inputWindow?.AppWindow.Hide();
            if(scene.Objects.Length==0 && guide==null) Hide();
            return;
        }
        EnsureWindow();
        if(inputWindow==null) {
            inputCanvas=new(){Background=new SolidColorBrush(Key)};
            inputWindow=new Window{Content=inputCanvas,Title="OyeClicky drawing input"};
            var presenter=OverlappedPresenter.CreateForContextMenu();
            presenter.SetBorderAndTitleBar(false,false);
            presenter.IsAlwaysOnTop=true;
            inputWindow.AppWindow.SetPresenter(presenter);
            inputWindow.AppWindow.IsShownInSwitchers=false;
            nint capture=WinRT.Interop.WindowNative.GetWindowHandle(inputWindow);
            Native.SetWindowLongPtrW(capture,-20,Native.GetWindowLongPtrW(capture,-20)|(LayerStyles&~0x20));
            if(!SetWindowDisplayAffinity(capture,0x11) || !Native.SetLayeredWindowAttributes(capture,0,3,2)) {
                inputWindow.Close();
                inputWindow=null;
                inputCanvas=null;
                throw new InvalidOperationException("A capture-excluded drawing input window is unavailable.");
            }
            inputCanvas.PointerPressed+=Press;
            inputCanvas.PointerMoved+=Move;
            inputCanvas.PointerReleased+=Release;
            inputCanvas.PointerCaptureLost+=(_,_)=>CancelStroke();
        }
        interactive=true;
        Place(scene.Objects.Length>0?bounds:area);
    }

    void Press(object sender,PointerRoutedEventArgs args)
    {
        if(!interactive || inputCanvas==null || !args.GetCurrentPoint(inputCanvas).Properties.IsLeftButtonPressed) return;
        var p=GetPoint(args);
        if(Tool=="eraser") {
            var target=scene.Objects.LastOrDefault(o=>o.Points.Any(vertex=>Math.Abs(vertex.X-p.X)<.06 && Math.Abs(vertex.Y-p.Y)<.09));
            if(target!=null) Replace(scene with {Objects=scene.Objects.Where(o=>o.Id!=target.Id).ToArray()},bounds);
            return;
        }
        if(scene.Objects.Length>=VisualScene.MaxObjects) return;
        if(Tool is "text" or "badge") {
            if(!string.IsNullOrWhiteSpace(Text))
                Add(new(NextId(),Tool,[p],ColorHex,Thickness,Label:Text));
            return;
        }
        stroke=[p];
        drawing=new(){Stroke=Brush(ColorHex),StrokeThickness=Thickness,Opacity=.8};
        drawing.Points.Add(PointAt(p));
        canvas.Children.Add(drawing);
        RequestFrame();
        inputCanvas.CapturePointer(args.Pointer);
        args.Handled=true;
    }

    void Move(object sender,PointerRoutedEventArgs args)
    {
        if(stroke is not { } active || drawing==null || active.Count>=120) return;
        var p=GetPoint(args);
        if(Tool=="pen") {
            if(Math.Abs(active[^1].X-p.X)+Math.Abs(active[^1].Y-p.Y)<.001) return;
            active.Add(p);
            drawing.Points.Add(PointAt(p));
        } else if(active.Count==1) {
            active.Add(p);
            drawing.Points.Add(PointAt(p));
        } else {
            active[1]=p;
            drawing.Points[1]=PointAt(p);
        }
        RequestFrame();
        args.Handled=true;
    }

    void Release(object sender,PointerRoutedEventArgs args)
    {
        if(stroke==null) return;
        Move(sender,args);
        var points=stroke.ToArray();
        CancelStroke();
        inputCanvas?.ReleasePointerCapture(args.Pointer);
        string kind=Tool switch {"highlight"=>"rect","curved-arrow"=>"arrow",_=>Tool};
        string style=Tool=="curved-arrow"?"curved":"solid";
        if(Tool=="curved-arrow" && points.Length>=2) {
            var mid=new ScenePoint((points[0].X+points[^1].X)/2,(points[0].Y+points[^1].Y)/2 - 0.08);
            points=[points[0],new(Math.Clamp(mid.X,0,1),Math.Clamp(mid.Y,0,1)),points[^1]];
        }
        if(points.Length<2 || (kind is "rect" or "ellipse" or "spotlight") &&
            (Math.Abs(points[0].X-points[1].X)<.002 || Math.Abs(points[0].Y-points[1].Y)<.002)) return;
        Add(new(NextId(),kind,points,ColorHex,Thickness,Tool=="highlight"?.38:1,
            Label:Tool=="callout"?(string.IsNullOrWhiteSpace(Text)?"Note":Text):null,Style:style,Fill:Tool=="highlight"));
    }

    ScenePoint GetPoint(PointerRoutedEventArgs args)
    {
        var p=args.GetCurrentPoint(inputCanvas).Position;
        return new(Math.Clamp(p.X/Math.Max(1,inputCanvas!.ActualWidth),0,1),Math.Clamp(p.Y/Math.Max(1,inputCanvas.ActualHeight),0,1));
    }

    string NextId()
    {
        string id;
        do { id="hand_"+(++serial); } while(scene.Objects.Any(o=>o.Id==id));
        return id;
    }

    void Add(SceneObject item)
    {
        var items=scene.Objects.Append(item).ToArray();
        if(items.Sum(o=>o.Points.Length)<=900) Replace(new(items),bounds);
    }

    void CancelStroke()
    {
        if(drawing!=null) canvas.Children.Remove(drawing);
        drawing=null;
        stroke=null;
    }

    void ResetTime()
    {
        started=Stopwatch.GetTimestamp();
        paused=false;
        pausedAt=0;
    }

    void Remember()
    {
        if(undo.Count==16) {
            var recent=undo.Take(15).Reverse().ToArray();
            undo.Clear();
            foreach(var previous in recent) undo.Push(previous);
        }
        undo.Push(scene);
        redo.Clear();
    }

    public bool Edit(string command,MonitorBounds area)
    {
        if(command.Contains(';',StringComparison.Ordinal)) {
            bool any=false;
            foreach(var part in command.Split(';',StringSplitOptions.RemoveEmptyEntries))
                any|=EditSingle(part,area);
            return any;
        }
        return EditSingle(command,area);
    }

    bool EditSingle(string command,MonitorBounds area)
    {
        switch(command) {
            case "undo": return Restore(undo,redo,area);
            case "redo": return Restore(redo,undo,area);
            case "clear": Replace(VisualScene.Empty,area); return true;
            case "pin": Pinned=true; sceneExpiry?.Stop(); sceneFadeStart=null; return scene.Objects.Length>0;
            case "unpin": Pinned=false; ScheduleCleanupAfterNarration(); return scene.Objects.Length>0;
            case "pause": pausedAt=Elapsed; paused=true; Tick(false); return Visible;
            case "resume":
                if(!paused) return false;
                started=Stopwatch.GetTimestamp()-(long)(pausedAt*Stopwatch.Frequency);
                paused=false; Tick(NeedsFrames(Elapsed)); return true;
            case "replay":
                if(!Visible) return false;
                ResetTime(); Render(); return true;
        }
        if(command.StartsWith("spin ",StringComparison.Ordinal)) {
            Replace(new([new("model",command[5..],[new(.30,.22),new(.70,.78)],
                Width:2,Motion:"spin",Axis:"xyz",Fill:command!="spin axes")]),area);
            return true;
        }
        if(command.StartsWith("physics ",StringComparison.Ordinal)) {
            string preset=command[8..];
            Replace(new([new("physics","physics",[new(.18,.18),new(.82,.82)],
                Width:3,Motion:"spin",Physics:preset,Label:char.ToUpperInvariant(preset[0])+preset[1..])]),area);
            return true;
        }
        if(command=="remove arrows") {
            ClearGuide();
            Replace(new(scene.Objects.Where(o=>o.Kind!="arrow").ToArray()),bounds);
            return true;
        }
        if(command=="remove spotlights") {
            Replace(new(scene.Objects.Where(o=>o.Kind!="spotlight").ToArray()),bounds);
            return true;
        }
        if(command=="remove text") {
            Replace(new(scene.Objects.Where(o=>o.Kind!="text").Select(o=>o with {Label=null}).ToArray()),bounds);
            return true;
        }
        if(command is "zoom in" or "zoom out" && scene.Objects.Length>0) {
            double factor=command=="zoom in"?1.18:0.84;
            Replace(new(scene.Objects.Select(o=>o with {
                Points=o.Points.Select(p=>new ScenePoint(Math.Clamp(0.5+(p.X-0.5)*factor,0,1),Math.Clamp(0.5+(p.Y-0.5)*factor,0,1))).ToArray()
            }).ToArray()),bounds);
            return true;
        }
        if(command is "wireframe" or "solid" or "orthographic" or "perspective") {
            var model=scene.Objects.LastOrDefault(o=>VisualScene.IsModel(o.Kind));
            if(model==null) return false;
            Change(model,command switch {
                "wireframe"=>model with {Fill=false},
                "solid"=>model with {Fill=true},
                "orthographic"=>model with {Orthographic=true},
                _=>model with {Orthographic=false}
            });
            return true;
        }
        if(command is "next step" or "previous step") {
            int maxCue=scene.Objects.Length==0?0:scene.Objects.Max(o=>o.Cue);
            if(maxCue==0) return false;
            speechCue=command=="next step"?Math.Min(maxCue,speechCue+1):Math.Max(0,speechCue-1);
            cueTimes[speechCue]=Elapsed;
            Frame();
            return true;
        }
        if(command.StartsWith("rotate the model ",StringComparison.Ordinal)) {
            var model=scene.Objects.LastOrDefault(o=>VisualScene.IsModel(o.Kind));
            if(model==null) return false;
            var parts=command.Split(' ');
            double angle=int.Parse(parts[3]);
            Change(model,model with {Angle=(model.Angle+angle)%360,Axis=parts.Length>5?parts[^1]:model.Axis,Motion="none"});
            return true;
        }
        if(command.StartsWith("move the diagram ",StringComparison.Ordinal) && scene.Objects.Length>0) {
            double dx=command.EndsWith("left",StringComparison.Ordinal)?-.08:.08;
            dx=Math.Clamp(dx,-scene.Objects.SelectMany(o=>o.Points).Min(p=>p.X),1-scene.Objects.SelectMany(o=>o.Points).Max(p=>p.X));
            Replace(new(scene.Objects.Select(o=>o with {Points=o.Points.Select(p=>p with {X=p.X+dx}).ToArray()}).ToArray()),bounds);
            return true;
        }
        if(command=="make the background dimmer") {
            var spot=scene.Objects.LastOrDefault(o=>o.Kind=="spotlight");
            if(spot==null) return false;
            Change(spot,spot with {Opacity=Math.Min(1,spot.Opacity+.15)});
            return true;
        }
        var arrow=scene.Objects.LastOrDefault(o=>o.Kind=="arrow")??guide;
        if(arrow==null) return false;
        var color=command.Split(' ').Select(word=>word switch {
            "blue"=>"#349BFF","red"=>"#FF5050","green"=>"#49F093","yellow"=>"#FFF068","purple"=>"#C588FF","white"=>"#F5F8FF",_=>null
        }).LastOrDefault(c=>c!=null)??arrow.Color;
        var width=command.Contains("thicker")?Math.Min(40,arrow.Width+2):
            command.Contains("thinner")?Math.Max(1,arrow.Width-2):arrow.Width;
        var changed=arrow with {Color=color,Width=width};
        if(arrow==guide) { guide=changed; Render(); }
        else Change(arrow,changed);
        return true;
    }

    void Change(SceneObject old,SceneObject replacement)=>
        Replace(new(scene.Objects.Select(o=>o==old?replacement:o).ToArray()),bounds);

    bool Restore(Stack<VisualScene> source,Stack<VisualScene> destination,MonitorBounds area)
    {
        if(!source.TryPop(out var prior)) return false;
        if(prior.Objects.Length>0) EnsureWindow();
        destination.Push(scene);
        scene=prior;
        ResetTime();
        Place(bounds.Width==0?area:bounds);
        return true;
    }

    public void BeginSpeech()
    {
        if(!speechPending) return;
        speechPending=false;
        ResetTime();
        Render();
    }

    /// <summary>
    /// Advances the active speech-synchronized cue index so objects tagged with <see cref="SceneObject.Cue"/> reveal in sync with spoken phrases.
    /// </summary>
    public void AdvanceSpeech(int phraseIndex)
    {
        if(speechPending) BeginSpeech();
        if(phraseIndex<=speechCue) return;
        speechCue=phraseIndex;
        cueTimes[phraseIndex]=Elapsed;
        Frame();
    }

    public void Stop()
    {
        expiry?.Stop();
        sceneExpiry?.Stop();
        sceneFadeStart=null;
        guideFadeStart=null;
        Pinned=false;
        guide=null;
        guideBounds=null;
        scene=VisualScene.Empty;
        speechPending=false;
        interactive=false;
        inputWindow?.AppWindow.Hide();
        undo.Clear();
        redo.Clear();
        Hide();
    }

    void Hide()
    {
        Tick(false);
        generation++;
        needsPresent=false;
        surface?.Hide();
        renderTarget=null;
        CancelStroke();
        rendered.Clear();
        canvas.Children.Clear();
        window?.AppWindow.Hide();
    }

    public async Task RenderBitmap(Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap bitmap)
    {
        if(!Visible || canvas.ActualWidth<1) throw new InvalidOperationException("Show the drawing before saving an image.");
        double scale=Math.Min(1,2560d/Math.Max(bounds.Width,bounds.Height));
        await bitmap.RenderAsync(canvas,(int)(bounds.Width*scale),(int)(bounds.Height*scale));
    }

    public void Dispose()
    {
        Stop();
        inputWindow?.Close();
        inputWindow=null;
        window?.Close();
        window=null;
        surface?.Dispose();
        surface=null;
    }

    void Render()
    {
        if(window==null) return;
        if(scene.Objects.Length==0 && guide==null && !interactive) { Hide(); return; }
        if(canvas.ActualWidth<1 || canvas.ActualHeight<1) return;
        CancelStroke();
        canvas.Children.Clear();
        rendered.Clear();
        var spots=scene.Objects.Where(o=>o.Kind=="spotlight").ToArray();
        if(spots.Length>0) DrawSpotlights(spots);
        foreach(var item in scene.Objects.Where(o=>o.Kind!="spotlight")) Draw(item);
        if(guide!=null && guideBounds==bounds) Draw(guide);
        Frame();
    }

    void DrawSpotlights(SceneObject[] spots)
    {
        var geometry=new GeometryGroup{FillRule=FillRule.EvenOdd};
        geometry.Children.Add(new RectangleGeometry{Rect=new(0,0,canvas.ActualWidth,canvas.ActualHeight)});
        foreach(var spot in spots) geometry.Children.Add(new RectangleGeometry{Rect=Area(spot)});
        canvas.Children.Add(new ShapePath{Data=geometry,Fill=Brush("#121420"),
            Opacity=Math.Min(.88,.56*spots.Max(o=>o.Opacity))});
    }

    void Draw(SceneObject o)
    {
        var layer=new Canvas{Width=canvas.ActualWidth,Height=canvas.ActualHeight};
        canvas.Children.Add(layer);
        Action<double>? animate=null;
        var brush=Brush(o.Color);
        if(VisualScene.IsModel(o.Kind)) animate=DrawMesh(layer,o,brush);
        else if(o.Kind=="plot") animate=DrawPlot(layer,o,brush);
        else if(o.Kind=="physics") animate=DrawPhysics(layer,o,brush);
        else if(o.Kind=="callout") {
            var target=PointAt(o.Points[0]);
            var badgePos=PointAt(o.Points[1]);
            var mid=o.Points.Length>=3?PointAt(o.Points[2]):new Point((target.X+badgePos.X)/2,badgePos.Y);
            var fig=new PathFigure{StartPoint=target,IsClosed=false};
            fig.Segments.Add(new QuadraticBezierSegment{Point1=mid,Point2=badgePos});
            layer.Children.Add(new ShapePath{Stroke=brush,StrokeThickness=Math.Max(2,o.Width*0.75),
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
                Data=new PathGeometry{Figures={fig}}});
            var dot=new Ellipse{Width=10,Height=10,Fill=brush};
            Canvas.SetLeft(dot,target.X-5); Canvas.SetTop(dot,target.Y-5);
            layer.Children.Add(dot);
            var card=Label(o.Label??"",brush);
            Canvas.SetLeft(card,Math.Clamp(badgePos.X-40,0,Math.Max(0,canvas.ActualWidth-215)));
            Canvas.SetTop(card,Math.Clamp(badgePos.Y-16,0,Math.Max(0,canvas.ActualHeight-34)));
            layer.Children.Add(card);
        } else if(o.Kind=="badge") {
            var p=PointAt(o.Points[0]);
            var pill=new Border{Background=brush,CornerRadius=new(14),Padding=new(10,4,10,4),
                Child=new TextBlock{Text=o.Label??"1",Foreground=Brush("#0B1422"),FontSize=14,
                    FontWeight=Microsoft.UI.Text.FontWeights.Bold}};
            Canvas.SetLeft(pill,Math.Clamp(p.X-16,0,Math.Max(0,canvas.ActualWidth-215)));
            Canvas.SetTop(pill,Math.Clamp(p.Y-14,0,Math.Max(0,canvas.ActualHeight-34)));
            layer.Children.Add(pill);
        } else if(o.Kind is "rect" or "ellipse") {
            var area=Area(o);
            Shape shape=o.Kind=="rect"?new Rectangle{RadiusX=8,RadiusY=8}:new Ellipse();
            shape.Width=area.Width; shape.Height=area.Height;
            shape.Stroke=brush; shape.StrokeThickness=o.Width;
            if(o.Fill) shape.Fill=new SolidColorBrush(brush.Color){Opacity=.30};
            Canvas.SetLeft(shape,area.X); Canvas.SetTop(shape,area.Y);
            layer.Children.Add(shape);
        } else if(o.Kind is not ("text" or "badge" or "callout")) {
            var points=o.Points.Select(PointAt).ToArray();
            var figure=new PathFigure {StartPoint=points[0],IsClosed=o.Kind=="polygon",IsFilled=o.Fill};
            if(o.Style=="curved" && points.Length==3)
                figure.Segments.Add(new QuadraticBezierSegment{Point1=points[1],Point2=points[2]});
            else if(o.Style=="curved" && points.Length>3) {
                for(int i=1;i<points.Length-1;i++) {
                    var mid=new Point((points[i].X+points[i+1].X)/2,(points[i].Y+points[i+1].Y)/2);
                    figure.Segments.Add(new QuadraticBezierSegment{Point1=points[i],Point2=mid});
                }
                figure.Segments.Add(new LineSegment{Point=points[^1]});
            } else
                foreach(var point in points.Skip(1)) figure.Segments.Add(new LineSegment{Point=point});
            var path=new ShapePath{Stroke=brush,StrokeThickness=o.Width,StrokeLineJoin=PenLineJoin.Round,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
                Data=new PathGeometry{Figures={figure}},Fill=o.Fill?brush:null};
            if(o.Style is "dashed" or "dotted") path.StrokeDashArray=new(){o.Style=="dotted"?1:4,3};
            layer.Children.Add(path);
            if(o.Kind=="arrow") {
                layer.Children.Add(Head(points[^2],points[^1],brush,o.Width));
                if(o.DoubleHead) layer.Children.Add(Head(points[1],points[0],brush,o.Width));
            }
            if(o.Motion=="flow") {
                path.StrokeDashArray=new(){3,2};
                animate=elapsed=>{ path.StrokeDashOffset=-elapsed*12; };
            } else if(o.Motion=="draw") {
                // Reveal the retained vector path over time using its stroke length.
                double distance=points.Zip(points.Skip(1),(a,b)=>Vector2.Distance(new((float)a.X,(float)a.Y),new((float)b.X,(float)b.Y))).Sum();
                var original=path.StrokeDashArray;
                var dash=new DoubleCollection{Math.Max(1,distance/o.Width),Math.Max(1,distance/o.Width)};
                animate=elapsed=>{
                    if(elapsed<.55 && original is not {Count:>0}) {
                        path.StrokeDashArray=dash;
                        path.StrokeDashOffset=dash[0]*(1-Math.Clamp(elapsed/.55,0,1));
                    } else { path.StrokeDashArray=original; path.StrokeDashOffset=0; }
                    for(int i=1;i<layer.Children.Count;i++)
                        layer.Children[i].Opacity=Math.Clamp((elapsed-.30)/.25,0,1);
                };
            }
        }
        if(!string.IsNullOrWhiteSpace(o.Label)) {
            var p=PointAt(o.Points[0]);
            var label=Label(o.Label,brush);
            Canvas.SetLeft(label,Math.Clamp(p.X,0,Math.Max(0,canvas.ActualWidth-215)));
            Canvas.SetTop(label,Math.Clamp(p.Y-(o.Kind=="text"?0:31),0,Math.Max(0,canvas.ActualHeight-30)));
            layer.Children.Add(label);
        }
        rendered.Add((o,layer,animate));
    }

    static Border Label(string text,SolidColorBrush brush)=>new() {
        Background=Brush("#132238"),BorderBrush=brush,BorderThickness=new(1),
        CornerRadius=new(6),Padding=new(6,3,6,3),
        Child=new TextBlock{Text=text,Foreground=White,FontSize=14,MaxWidth=202,
            MaxLines=2,TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis}
    };

    static Polygon Head(Point from,Point to,SolidColorBrush color,double width)
    {
        double angle=Math.Atan2(to.Y-from.Y,to.X-from.X);
        double size=Math.Max(12,width*3.3);
        Point Wing(double side)=>new(to.X-size*Math.Cos(angle+side),to.Y-size*Math.Sin(angle+side));
        return new(){Fill=color,Points={to,Wing(.51),Wing(-.51)}};
    }

    Action<double> DrawPlot(Canvas layer,SceneObject o,SolidColorBrush brush)
    {
        var rect=Area(o);
        var panelBg=new Rectangle{Width=rect.Width,Height=rect.Height,RadiusX=10,RadiusY=10,
            Fill=new SolidColorBrush(Color.FromArgb(195,12,18,30)),Stroke=Brush("#2D4A6E"),StrokeThickness=1.5};
        Canvas.SetLeft(panelBg,rect.X); Canvas.SetTop(panelBg,rect.Y);
        layer.Children.Add(panelBg);
        double pad=28,pw=Math.Max(20,rect.Width-pad*2),ph=Math.Max(20,rect.Height-pad*2);
        double ox=rect.X+pad,oy=rect.Y+pad;
        var gridBrush=Brush("#223854");
        for(int i=0;i<=4;i++) {
            double gx=ox+pw*i/4,gy=oy+ph*i/4;
            layer.Children.Add(new Line{X1=gx,Y1=oy,X2=gx,Y2=oy+ph,Stroke=gridBrush,StrokeThickness=1});
            layer.Children.Add(new Line{X1=ox,Y1=gy,X2=ox+pw,Y2=gy,Stroke=gridBrush,StrokeThickness=1});
        }
        var axisBrush=Brush("#62DCCB");
        layer.Children.Add(new Line{X1=ox,Y1=oy+ph/2,X2=ox+pw,Y2=oy+ph/2,Stroke=axisBrush,StrokeThickness=1.5});
        layer.Children.Add(new Line{X1=ox+pw/2,Y1=oy,X2=ox+pw/2,Y2=oy+ph,Stroke=axisBrush,StrokeThickness=1.5});
        var curve=new Polyline{Stroke=brush,StrokeThickness=Math.Max(2,o.Width),StrokeLineJoin=PenLineJoin.Round};
        var sampled=new List<Point>();
        const int steps=96;
        for(int i=0;i<=steps;i++) {
            double x=-5.0+10.0*i/steps;
            double? y=SceneImport.EvaluateFormula(o.Formula??"x",x);
            if(y is { } v && Math.Abs(v)<=10) {
                double sx=ox+pw*i/steps;
                double sy=oy+ph/2 - (v/5.0)*(ph/2);
                sampled.Add(new(sx,Math.Clamp(sy,oy,oy+ph)));
            }
        }
        foreach(var pt in sampled) curve.Points.Add(pt);
        layer.Children.Add(curve);
        if(o.Motion=="draw" && sampled.Count>1) {
            return elapsed=>{
                int count=Math.Clamp((int)(sampled.Count*Math.Clamp(elapsed/0.8,0,1)),1,sampled.Count);
                curve.Points.Clear();
                for(int i=0;i<count;i++) curve.Points.Add(sampled[i]);
            };
        }
        return _=>{};
    }

    Action<double> DrawPhysics(Canvas layer,SceneObject o,SolidColorBrush brush)
    {
        var rect=Area(o);
        var bg=new Rectangle{Width=rect.Width,Height=rect.Height,RadiusX=10,RadiusY=10,
            Fill=new SolidColorBrush(Color.FromArgb(190,12,18,30)),Stroke=Brush("#2D4A6E"),StrokeThickness=1.5};
        Canvas.SetLeft(bg,rect.X); Canvas.SetTop(bg,rect.Y);
        layer.Children.Add(bg);
        var trail=new Polyline{Stroke=Brush("#349BFF"),StrokeThickness=2,Opacity=0.65};
        layer.Children.Add(trail);
        var linkLines=new List<Line>();
        var bodyShapes=new List<(Ellipse Circle,Line Vector,Border Tag)>();
        string preset=o.Physics??"projectile";
        return elapsed=>{
            var snap=PhysicsScene.Evaluate(preset,elapsed);
            trail.Points.Clear();
            foreach(var (tx,ty) in snap.Trail) trail.Points.Add(new(rect.X+tx*rect.Width,rect.Y+ty*rect.Height));
            while(linkLines.Count<snap.Links.Length) {
                var ln=new Line{StrokeThickness=2.5};
                linkLines.Add(ln); layer.Children.Add(ln);
            }
            for(int i=0;i<linkLines.Count;i++) {
                if(i<snap.Links.Length) {
                    var l=snap.Links[i];
                    linkLines[i].Visibility=Visibility.Visible;
                    linkLines[i].Stroke=Brush(l.Color);
                    linkLines[i].X1=rect.X+l.X1*rect.Width; linkLines[i].Y1=rect.Y+l.Y1*rect.Height;
                    linkLines[i].X2=rect.X+l.X2*rect.Width; linkLines[i].Y2=rect.Y+l.Y2*rect.Height;
                } else linkLines[i].Visibility=Visibility.Collapsed;
            }
            while(bodyShapes.Count<snap.Bodies.Length) {
                var c=new Ellipse();
                var v=new Line{Stroke=Brush("#FFF068"),StrokeThickness=2};
                var t=Label("",brush);
                layer.Children.Add(c); layer.Children.Add(v); layer.Children.Add(t);
                bodyShapes.Add((c,v,t));
            }
            for(int i=0;i<bodyShapes.Count;i++) {
                var (c,v,t)=bodyShapes[i];
                if(i<snap.Bodies.Length) {
                    var b=snap.Bodies[i];
                    double r=Math.Max(8,b.Radius*Math.Min(rect.Width,rect.Height));
                    double cx=rect.X+b.X*rect.Width,cy=rect.Y+b.Y*rect.Height;
                    c.Visibility=v.Visibility=t.Visibility=Visibility.Visible;
                    c.Width=c.Height=r*2; c.Fill=Brush(b.Color);
                    Canvas.SetLeft(c,cx-r); Canvas.SetTop(c,cy-r);
                    v.X1=cx; v.Y1=cy;
                    v.X2=cx+b.Vx*rect.Width; v.Y2=cy+b.Vy*rect.Height;
                    ((TextBlock)t.Child).Text=b.Label;
                    Canvas.SetLeft(t,cx+r+4); Canvas.SetTop(t,cy-12);
                } else c.Visibility=v.Visibility=t.Visibility=Visibility.Collapsed;
            }
        };
    }

    Action<double> DrawMesh(Canvas layer,SceneObject o,SolidColorBrush brush)
    {
        var mesh=SceneMesh.Create(o.Kind,o.MeshData);
        var rect=Area(o);
        double size=Math.Min(rect.Width,rect.Height)*.47;
        var vertices=new Vector3[mesh.Vertices.Length];
        var projected=new Point[vertices.Length];
        var faces=o.Fill?mesh.Faces.Select(face=>new Polygon {
            Stroke=brush,StrokeThickness=.7,Fill=new SolidColorBrush(brush.Color),Points=Points(face.Length)
        }).ToArray():[];
        foreach(var face in faces) layer.Children.Add(face);
        var palette=new[]{Brush("#FF6376"),Brush("#52EA93"),Brush("#79A9FF")};
        var edges=(o.Fill && o.Kind!="axes"?[]:mesh.Edges).Select((edge,i)=>new Line{
            Stroke=o.Kind=="axes"?palette[i]:brush,StrokeThickness=o.Width
        }).ToArray();
        foreach(var line in edges) layer.Children.Add(line);
        var labels=o.Kind=="axes"?new[]{Label("X",palette[0]),Label("Y",palette[1]),Label("Z",palette[2])}:[];
        foreach(var label in labels) layer.Children.Add(label);
        return elapsed=>{
            double angle=o.Angle+(o.Motion=="spin"?elapsed*52:0);
            var rotation=SceneMesh.Rotation(o.Axis,angle)*SceneMesh.Rotation("x",23);
            for(int i=0;i<vertices.Length;i++) {
                vertices[i]=Vector3.Transform(mesh.Vertices[i],rotation);
                var p=SceneMesh.Project(vertices[i],o.Orthographic);
                projected[i]=new(rect.X+rect.Width/2+p.X*size,rect.Y+rect.Height/2+p.Y*size);
            }
            for(int i=0;i<faces.Length;i++) {
                var indices=mesh.Faces[i];
                var normal=Vector3.Cross(vertices[indices[1]]-vertices[indices[0]],vertices[indices[2]]-vertices[indices[0]]);
                double shade=normal.LengthSquared()<.00001?0:.25+.65*Math.Abs(Vector3.Dot(Vector3.Normalize(normal),new(.25f,.48f,.84f)));
                ((SolidColorBrush)faces[i].Fill).Color=Color.FromArgb(255,(byte)(brush.Color.R*shade),(byte)(brush.Color.G*shade),(byte)(brush.Color.B*shade));
                Canvas.SetZIndex(faces[i],(int)(indices.Average(index=>vertices[index].Z)*1000)+1200);
                for(int j=0;j<indices.Length;j++) faces[i].Points[j]=projected[indices[j]];
            }
            for(int i=0;i<edges.Length;i++) {
                var (a,b)=mesh.Edges[i];
                edges[i].X1=projected[a].X; edges[i].Y1=projected[a].Y;
                edges[i].X2=projected[b].X; edges[i].Y2=projected[b].Y;
            }
            for(int i=0;i<labels.Length;i++) {
                Canvas.SetLeft(labels[i],projected[i+1].X); Canvas.SetTop(labels[i],projected[i+1].Y);
            }
        };
    }

    static PointCollection Points(int count)
    {
        var points=new PointCollection();
        for(int i=0;i<count;i++) points.Add(new());
        return points;
    }

    Point PointAt(ScenePoint p)=>new(p.X*canvas.ActualWidth,p.Y*canvas.ActualHeight);
    Rect Area(SceneObject o)
    {
        var a=PointAt(o.Points[0]); var b=PointAt(o.Points[1]);
        return new(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Abs(b.X-a.X),Math.Abs(b.Y-a.Y));
    }

    static readonly Dictionary<string,SolidColorBrush> BrushCache=new(StringComparer.OrdinalIgnoreCase);
    static SolidColorBrush Brush(string hex)=>BrushCache.TryGetValue(hex,out var cached)?cached:
        BrushCache[hex]=new(Color.FromArgb(255,
            Convert.ToByte(hex.Substring(1,2),16),Convert.ToByte(hex.Substring(3,2),16),Convert.ToByte(hex.Substring(5,2),16)));

    double Elapsed=>paused?pausedAt:speechPending?0:Math.Max(0,Stopwatch.GetElapsedTime(started).TotalSeconds);
    bool NeedsFrames(double elapsed)=>!paused && !speechPending && (sceneFadeStart!=null || guideFadeStart!=null || rendered.Any(row=>
        elapsed<row.Object.Delay || row.Object.Kind=="physics" ||
        row.Object.Motion is "pulse" or "spin" or "bounce" or "flow" ||
        row.Object.Motion=="draw" && elapsed<row.Object.Delay+.9));

    void Frame()
    {
        double elapsed=Elapsed;
        double sceneFade=1,guideFade=1;
        if(sceneFadeStart is { } sf) {
            double t=Stopwatch.GetElapsedTime(sf).TotalSeconds;
            if(t>=0.35) { sceneFadeStart=null; Replace(VisualScene.Empty,bounds); return; }
            sceneFade=1-t/0.35;
        }
        if(guideFadeStart is { } gf) {
            double t=Stopwatch.GetElapsedTime(gf).TotalSeconds;
            if(t>=0.35) { ClearGuide(); return; }
            guideFade=1-t/0.35;
        }
        foreach(var (o,element,update) in rendered) {
            if(o.Cue>0 && speechCue<o.Cue) { element.Opacity=0; continue; }
            double baseTime=o.Cue>0 && cueTimes.TryGetValue(o.Cue,out double ct)?ct+o.Delay:o.Delay;
            double local=elapsed-baseTime;
            if(local<0) { element.Opacity=0; continue; }
            double fade=o==guide?guideFade:sceneFade;
            element.Opacity=fade*o.Opacity*(o.Motion=="pulse"?.70+.30*Math.Sin(local*6):1);
            if(o.Motion=="bounce") {
                if(element.RenderTransform is not TranslateTransform tt) element.RenderTransform=tt=new();
                tt.Y=Math.Sin(local*6)*6;
            }
            update?.Invoke(local);
        }
        Tick(NeedsFrames(elapsed));
        RequestFrame();
    }

    void Tick(bool enable)
    {
        if(!enable) { animation?.Stop(); return; }
        if(animation==null) {
            animation=window!.DispatcherQueue.CreateTimer();
            animation.Interval=TimeSpan.FromMilliseconds(1000d/60);
            animation.Tick+=(_,_)=>{ if(!presenting) Frame(); };
        }
        if(!animation.IsRunning) animation.Start();
    }

    async void RequestFrame()
    {
        needsPresent=true;
        if(presenting || surface==null || bounds.Width<1 || bounds.Height<1 || window?.AppWindow.IsVisible!=true) return;
        presenting=true;
        try {
            while(needsPresent && window?.AppWindow.IsVisible==true) {
                needsPresent=false;
                int ticket=generation;
                var area=bounds;
                var renderer=renderTarget??=new();
                await renderer.RenderAsync(canvas,area.Width,area.Height);
                if(ticket!=generation || bounds!=area || window?.AppWindow.IsVisible!=true) continue;
                var frameWatch=Stopwatch.StartNew();
                var pixels=await renderer.GetPixelsAsync();
                if(ticket!=generation || bounds!=area || window?.AppWindow.IsVisible!=true) continue;
                surface.Present(area,pixels);
                LastFrameMs=frameWatch.Elapsed.TotalMilliseconds;
                Frames++;
            }
        } catch(Exception ex) {
            PresentError=ex.Message;
            Tick(false);
            surface?.Hide();
        } finally { presenting=false; }
    }

    [DllImport("user32")] static extern bool SetWindowDisplayAffinity(nint window,uint affinity);
}
