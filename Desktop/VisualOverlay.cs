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
    byte[]? buffer;
    bool presenting,needsPresent;
    int generation;
    public string? PresentError {get;private set;}
    MonitorBounds bounds;
    long started;
    Microsoft.UI.Dispatching.DispatcherQueueTimer? animation;
    bool paused, interactive, speechPending;
    double pausedAt;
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
    public VisualScene Scene=>scene;
    public bool Visible=>surface?.Visible==true;
    public nint Handle=>surface?.Handle??0;
    public long Frames {get;private set;}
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

    public void Replace(VisualScene replacement,MonitorBounds area,bool atSpeech=false)
    {
        replacement=replacement.Validated();
        PresentError=null;
        if(replacement.Objects.Length>0) EnsureWindow();
        Remember();
        scene=replacement;
        speechPending=atSpeech && replacement.Objects.Any(o=>o.Delay>0);
        ResetTime();
        Place(area);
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
        ResetTime();
        // Keep an editable diagram on its original display.
        Place(scene.Objects.Length==0 || bounds==area?area:bounds);
        expiry??=new(){Interval=TimeSpan.FromSeconds(8)};
        expiry.Stop();
        expiry.Tick-=EndGuide;
        expiry.Tick+=EndGuide;
        expiry.Start();
    }

    void EndGuide(object? sender,object args)=>ClearGuide();
    public void ClearGuide()
    {
        if(guide==null) return;
        expiry?.Stop();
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
        if(Tool=="text") {
            if(!string.IsNullOrWhiteSpace(Text))
                Add(new(NextId(),"text",[p],ColorHex,Thickness,Label:Text));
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
        string kind=Tool=="highlight"?"rect":Tool;
        if(points.Length<2 || (kind is "rect" or "ellipse" or "spotlight") &&
            (Math.Abs(points[0].X-points[1].X)<.002 || Math.Abs(points[0].Y-points[1].Y)<.002)) return;
        Add(new(NextId(),kind,points,ColorHex,Thickness,Tool=="highlight"?.38:1,Fill:Tool=="highlight"));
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
        switch(command) {
            case "undo": return Restore(undo,redo,area);
            case "redo": return Restore(redo,undo,area);
            case "clear": Replace(VisualScene.Empty,area); return true;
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
        if(command=="remove arrows") {
            ClearGuide();
            Replace(new(scene.Objects.Where(o=>o.Kind!="arrow").ToArray()),bounds);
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

    public void Stop()
    {
        expiry?.Stop();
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
        buffer=null;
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
        else if(o.Kind is "rect" or "ellipse") {
            var area=Area(o);
            Shape shape=o.Kind=="rect"?new Rectangle{RadiusX=8,RadiusY=8}:new Ellipse();
            shape.Width=area.Width; shape.Height=area.Height;
            shape.Stroke=brush; shape.StrokeThickness=o.Width;
            if(o.Fill) shape.Fill=new SolidColorBrush(brush.Color){Opacity=.30};
            Canvas.SetLeft(shape,area.X); Canvas.SetTop(shape,area.Y);
            layer.Children.Add(shape);
        } else if(o.Kind!="text") {
            var points=o.Points.Select(PointAt).ToArray();
            var figure=new PathFigure {StartPoint=points[0],IsClosed=o.Kind=="polygon",IsFilled=o.Fill};
            if(o.Style=="curved" && points.Length==3)
                figure.Segments.Add(new QuadraticBezierSegment{Point1=points[1],Point2=points[2]});
            else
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
            if(o.Motion=="draw") {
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

    Action<double> DrawMesh(Canvas layer,SceneObject o,SolidColorBrush brush)
    {
        var mesh=SceneMesh.Create(o.Kind);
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

    static SolidColorBrush Brush(string hex)=>new(Color.FromArgb(255,
        Convert.ToByte(hex.Substring(1,2),16),Convert.ToByte(hex.Substring(3,2),16),Convert.ToByte(hex.Substring(5,2),16)));

    double Elapsed=>paused?pausedAt:speechPending?0:Math.Max(0,Stopwatch.GetElapsedTime(started).TotalSeconds);
    bool NeedsFrames(double elapsed)=>!paused && !speechPending && rendered.Any(row=>
        elapsed<row.Object.Delay || row.Object.Motion is "pulse" or "spin" ||
        row.Object.Motion=="draw" && elapsed<row.Object.Delay+.6);

    void Frame()
    {
        double elapsed=Elapsed;
        foreach(var (o,element,update) in rendered) {
            double local=elapsed-o.Delay;
            element.Opacity=local<0?0:o.Opacity*(o.Motion=="pulse"?.70+.30*Math.Sin(local*6):1);
            if(local>=0) update?.Invoke(local);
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
                using var reader=DataReader.FromBuffer(await renderer.GetPixelsAsync());
                if(ticket!=generation || bounds!=area || window?.AppWindow.IsVisible!=true) continue;
                int count=checked(area.Width*area.Height*4);
                if(buffer?.Length!=count) buffer=new byte[count];
                reader.ReadBytes(buffer);
                surface.Present(area,buffer);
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
