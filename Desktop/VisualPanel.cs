using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using OyeClicky;
using Windows.Graphics.Imaging;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;

sealed partial class Assistant
{
    readonly VisualOverlay visuals=new();
    ToggleSwitch? drawingMode;
    static MonitorBounds VisualArea(nint target)
    {
        if(target!=0) return DisplayBounds(MonitorFromWindow(target,2));
        if(Native.GetCursorPos(out var cursor)) return DisplayBounds(MonitorFromPoint(cursor,2));
        throw new IOException("No monitor is available.");
    }

    void StopVisuals()
    {
        if(drawingMode!=null) drawingMode.IsOn=false;
        visuals.Stop();
    }

    void SetupVisualControls(StackPanel stack)
    {
        drawingMode=new(){Header="Draw with mouse"};
        var tools=new ComboBox{ItemsSource=new[]{"pen","arrow","curved-arrow","line","rect","ellipse","highlight","callout","badge","text","spotlight","eraser"},SelectedIndex=0};
        var colors=new ComboBox{ItemsSource=new[]{"Cyan","Blue","Lime","Gold","Rose","White"},SelectedIndex=0};
        string[] palette=["#40E9FF","#349BFF","#49F093","#FFF068","#FF6687","#F5F8FF"];
        var thickness=new Slider{Width=100,Minimum=1,Maximum=20,Value=4};
        var label=new TextBox{PlaceholderText="Drawing label",MaxLength=96,Width=156};
        var status=new TextBlock{TextWrapping=TextWrapping.Wrap};
        tools.SelectionChanged+=(_,_)=>visuals.Tool=tools.SelectedItem?.ToString()??"pen";
        colors.SelectionChanged+=(_,_)=>visuals.ColorHex=palette[Math.Max(0,colors.SelectedIndex)];
        thickness.ValueChanged+=(_,_)=>visuals.Thickness=thickness.Value;
        label.TextChanged+=(_,_)=>visuals.Text=label.Text;
        bool? aboveWhileDrawing=null;
        drawingMode.Toggled+=(_,_)=>{
            try {
                ObserveWindow();
                visuals.SetInteractive(drawingMode.IsOn,VisualArea(lastExternal==0?WinRT.Interop.WindowNative.GetWindowHandle(panel!):lastExternal));
                if(panel?.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter) {
                    if(drawingMode.IsOn) {
                        aboveWhileDrawing=presenter.IsAlwaysOnTop;
                        presenter.IsAlwaysOnTop=true;
                        panel.Activate();
                    } else if(aboveWhileDrawing is { } original) {
                        presenter.IsAlwaysOnTop=original;
                        aboveWhileDrawing=null;
                    }
                }
                if(drawingMode.IsOn) status.Text="Draw outside the panel. Use Stop or Ctrl+Alt+Esc to exit.";
            } catch(Exception ex) { status.Text=ex.Message; drawingMode.IsOn=false; }
        };
        Button Edit(string text,string action) {
            var button=new Button{Content=text};
            button.Click+=(_,_)=>{
                try { visuals.Edit(action,VisualArea(lastExternal)); }
                catch(Exception ex) { status.Text=ex.Message; }
            };
            return button;
        }
        var export=new Button{Content="Save"};
        export.Click+=async (_,_)=>{
            try { await ExportDrawing(status); } catch(Exception ex) { status.Text=ex.Message; }
        };
        var load=new Button{Content="Open"};
        load.Click+=async (_,_)=>{
            try {
                var picker=new FileOpenPicker();
                picker.FileTypeFilter.Add(".oyescene");
                WinRT.Interop.InitializeWithWindow.Initialize(picker,WinRT.Interop.WindowNative.GetWindowHandle(panel!));
                var file=await picker.PickSingleFileAsync();
                if(file==null || closed) return;
                using var stream=await file.OpenReadAsync();
                if(stream.Size>VisualScene.MaxJson*4) throw new InvalidDataException("Scene file is too large.");
                using var reader=new StreamReader(stream.AsStreamForRead());
                var scene=VisualScene.Parse(await reader.ReadToEndAsync());
                if(closed) return;
                visuals.Replace(scene,VisualArea(lastExternal));
                status.Text="Drawing opened";
            } catch(Exception ex) { status.Text=ex.Message; }
        };
        var import3d=new Button{Content="Import 3D"};
        import3d.Click+=async (_,_)=>{
            try {
                var picker=new FileOpenPicker();
                picker.FileTypeFilter.Add(".obj");
                picker.FileTypeFilter.Add(".gltf");
                WinRT.Interop.InitializeWithWindow.Initialize(picker,WinRT.Interop.WindowNative.GetWindowHandle(panel!));
                var file=await picker.PickSingleFileAsync();
                if(file==null || closed) return;
                using var stream=await file.OpenReadAsync();
                if(stream.Size>48000) throw new InvalidDataException("3D model file exceeds 48 KB limit.");
                using var reader=new StreamReader(stream.AsStreamForRead());
                string meshData=await reader.ReadToEndAsync();
                if(closed) return;
                var model=new SceneObject("imported_mesh","mesh",[new(.30,.22),new(.70,.78)],
                    Width:2,Motion:"spin",Axis:"y",Fill:true,Label:file.DisplayName,MeshData:meshData);
                visuals.Replace(new([model]),VisualArea(lastExternal));
                status.Text="3D model imported";
            } catch(Exception ex) { status.Text=ex.Message; }
        };
        var physicsPresets=new ComboBox{ItemsSource=new[]{"projectile","pendulum","spring","orbit","collision"},SelectedIndex=0};
        var runPhysics=new Button{Content="Physics"};
        runPhysics.Click+=(_,_)=>{
            try {
                string preset=physicsPresets.SelectedItem?.ToString()??"projectile";
                visuals.Edit("physics "+preset,VisualArea(lastExternal));
                status.Text="Running "+preset+" demo";
            } catch(Exception ex) { status.Text=ex.Message; }
        };
        var cleanupSlider=new Slider{Header="Auto-clear guidance (s)",Minimum=1,Maximum=15,StepFrequency=0.5,Value=2.0,Width=180};
        cleanupSlider.ValueChanged+=(_,_)=>visuals.GuidanceDurationSeconds=cleanupSlider.Value;
        stack.Children.Add(new Expander{Header="Drawing",HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch,Content=new StackPanel{Spacing=6,Children={
            drawingMode,new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Children={tools,colors,thickness}},
            label,new StackPanel{Orientation=Orientation.Horizontal,Spacing=6,Children={
                Edit("Undo","undo"),Edit("Redo","redo"),Edit("Clear","clear"),Edit("Pin","pin"),export,load,import3d}},
            new StackPanel{Orientation=Orientation.Horizontal,Spacing=6,Children={
                Edit("Pause","pause"),Edit("Resume","resume"),Edit("Replay","replay"),Edit("Prev","previous step"),Edit("Next","next step")}},
            new StackPanel{Orientation=Orientation.Horizontal,Spacing=6,Children={physicsPresets,runPhysics}},
            cleanupSlider,status
        }}});
    }

    async Task ExportDrawing(TextBlock status)
    {
        var scene=visuals.Scene;
        if(scene.Objects.Length==0) { status.Text="There is no editable drawing to save."; return; }
        var picker=new FileSavePicker{SuggestedFileName="OyeClicky drawing"};
        picker.FileTypeChoices.Add("Editable drawing",new List<string>{".oyescene"});
        picker.FileTypeChoices.Add("Scalable vector graphics",new List<string>{".svg"});
        picker.FileTypeChoices.Add("Transparent image",new List<string>{".png"});
        if(scene.Objects.Any(o=>VisualScene.IsModel(o.Kind)))
            picker.FileTypeChoices.Add("3D scene",new List<string>{".gltf"});
        WinRT.Interop.InitializeWithWindow.Initialize(picker,WinRT.Interop.WindowNative.GetWindowHandle(panel!));
        var file=await picker.PickSaveFileAsync();
        if(file==null || closed) return;
        switch(file.FileType.ToLowerInvariant()) {
            case ".svg":
                await Windows.Storage.FileIO.WriteTextAsync(file,SceneExport.Svg(scene,visuals.Bounds.Width,visuals.Bounds.Height));
                break;
            case ".png":
                var bitmap=new RenderTargetBitmap();
                await visuals.RenderBitmap(bitmap);
                var pixels=await bitmap.GetPixelsAsync();
                using(var stream=await file.OpenAsync(Windows.Storage.FileAccessMode.ReadWrite)) {
                    stream.Size=0;
                    var encoder=await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId,stream);
                    using var reader=DataReader.FromBuffer(pixels);
                    byte[] bytes=new byte[(int)pixels.Length];
                    reader.ReadBytes(bytes);
                    encoder.SetPixelData(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Premultiplied,(uint)bitmap.PixelWidth,
                        (uint)bitmap.PixelHeight,96,96,bytes);
                    await encoder.FlushAsync();
                }
                break;
            case ".gltf":
                await Windows.Storage.FileIO.WriteTextAsync(file,SceneExport.Gltf(scene));
                break;
            default:
                await Windows.Storage.FileIO.WriteTextAsync(file,scene.Serialize());
                break;
        }
        status.Text="Drawing saved";
    }
}
