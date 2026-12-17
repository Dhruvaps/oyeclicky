using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OyeClicky;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Channels;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

sealed partial class Assistant
{
    static string home => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OyeClicky","companion");
    static readonly string cli=Path.Combine(AppContext.BaseDirectory,"codex","codex-x86_64-pc-windows-msvc.exe");
    static readonly JsonSerializerOptions RequestJson=new() {
        DefaultIgnoreCondition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };
    static string SessionFile => Path.Combine(home,"thread.txt");
    CancellationTokenSource? agent;
    System.Drawing.Point? pin;
    long pinStarted;
    string? pinLabel;
    Action? updatePointer;
    DispatcherTimer? pinLifetime,followGuide;
    (WindowView View,ControlRef Control)? followed;
    DesktopMode Mode => (DesktopMode)Math.Max(0,mode.SelectedIndex);
    ComboBox mode=null!;
    static string VoicePreference => Path.Combine(home,"voice-submit.txt");
    nint lastExternal;
    (nint Window, int Pid, ControlRef Control, long Timestamp)? lastHighlight;
    static bool ReferencesHighlight(string text) => System.Text.RegularExpressions.Regex.IsMatch(text,
        @"\b(that one|that button|the highlighted (?:one|button|control)|click it)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    string? session;
    ToggleSwitch ring=null!, share=null!, speak=null!, voiceAsk=null!;
    TextBlock response=null!, aiStatus=null!, usageText=null!;
    ContentDialog? confirmation;
    Button sign=null!, ask=null!, fresh=null!;
    Border? statePill, modelPill, privacyPill;
    Microsoft.UI.Xaml.Shapes.Ellipse? orbCore, orbHalo;
    CompanionState companionState=CompanionState.Idle;
    readonly HashSet<string> permittedApps=new(StringComparer.OrdinalIgnoreCase){"notepad","calculator","CalculatorApp","explorer","chrome"};
    static string RoutineAppsFile => Path.Combine(home,"routine-apps.txt");

    void SetCompanionState(CompanionState state,string? activeModelLabel=null)
    {
        companionState=state;
        string hex=LiquidGlass.StateColor(state);
        if(orbCore!=null) {
            orbCore.Fill=LiquidGlass.Hex(hex,230);
            double size=state is CompanionState.Listening or CompanionState.Speaking?22:state==CompanionState.Idle?16:19;
            orbCore.Width=orbCore.Height=size;
        }
        if(orbHalo!=null) {
            orbHalo.Stroke=LiquidGlass.Hex(hex,140);
            orbHalo.Fill=LiquidGlass.Hex(hex,state==CompanionState.Idle?(byte)20:(byte)48);
        }
        if(statePill?.Child is TextBlock st) {
            st.Text=state.ToString();
            st.Foreground=LiquidGlass.Hex(hex);
            statePill.BorderBrush=LiquidGlass.Hex(hex,110);
            statePill.Background=LiquidGlass.Hex(hex,34);
        }
        if(activeModelLabel!=null && modelPill?.Child is TextBlock mt) mt.Text=activeModelLabel;
    }

    void ObserveWindow()
    {
        var h=GetForegroundWindow();
        GetWindowThreadProcessId(h,out int pid);
        if(pid>0 && pid!=Environment.ProcessId) lastExternal=h;
    }

    void CancelAgent()
    {
        if(agent is {IsCancellationRequested:false}) LogEvent(JournalEvent.Cancelled);
        agent?.Cancel();
        confirmation?.Hide();
        ClearPin();
    }

    void ClearPin()
    {
        pinLifetime?.Stop();
        followGuide?.Stop();
        followed=null;
        visuals.ClearGuide();
        if(pin==null) return;
        pin=null;
        pinLabel=null;
        updatePointer?.Invoke();
    }

    bool ShowPin(int x,int y,string? label=null)
    {
        if (!ring.IsEnabled) return false;
        pin=new(x,y);
        pinStarted=Stopwatch.GetTimestamp();
        pinLabel=label;
        timer.Start();
        updatePointer?.Invoke();
        if(pin==null) return false;
        pinLifetime??=new DispatcherTimer();
        pinLifetime.Interval=TimeSpan.FromSeconds(Math.Clamp(visuals.GuidanceDurationSeconds,0.5,30));
        pinLifetime.Stop();
        pinLifetime.Tick-=ExpirePin;
        pinLifetime.Tick+=ExpirePin;
        pinLifetime.Start();
        return true;
    }

    void ExpirePin(object? sender,object args) => ClearPin();

    void Follow(WindowView view,ControlRef control)
    {
        followed=(view,control);
        followGuide??=new(){Interval=TimeSpan.FromMilliseconds(400)};
        followGuide.Tick-=RefreshGuide;
        followGuide.Tick+=RefreshGuide;
        followGuide.Start();
    }

    async void RefreshGuide(object? sender,object args)
    {
        if(followed is not { } current || pin==null || followGuide==null) return;
        followGuide.Stop();
        try {
            using var deadline=new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
            var moved=await Task.Run(()=>WindowsTools.RefreshControl(current.View,current.Control,deadline.Token),deadline.Token)
                .WaitAsync(deadline.Token);
            if(followed!=current || closed) return;
            if(moved==null || !WindowsTools.VisiblePoint(current.View.Handle,moved.X,moved.Y)) { ClearPin(); return; }
            if(pin!=new System.Drawing.Point(moved.X,moved.Y)) {
                pin=new(moved.X,moved.Y);
                updatePointer?.Invoke();
                visuals.Guide(moved.X,moved.Y,VisualArea(current.View.Handle),moved.Name);
            }
            followGuide.Start();
        } catch(Exception) {
            if(followed==current) ClearPin();
        }
    }

    void SetupCompanion(StackPanel stack,ToggleSwitch toggle,Action stop,bool excluded)
    {
        ring=toggle;
        LogEvent(JournalEvent.Started);
        try {
            var monitor=DisplayBounds(MonitorFromWindow(WinRT.Interop.WindowNative.GetWindowHandle(panel!),2));
            LogEvent(JournalEvent.Display,detail:monitor.Width,extra:monitor.Height);
        } catch(IOException) { }
        SetupVisualControls(stack);
        sign=new Button{Content="Sign in with ChatGPT"};
        fresh=new Button{Content="New chat"};
        ask=new Button{Content="Ask"};
        aiStatus=new TextBlock{Text="Checking local Codex sign-in…",TextWrapping=TextWrapping.Wrap};
        response=new TextBlock{Text="Ready for voice or text commands.",TextWrapping=TextWrapping.Wrap,IsTextSelectionEnabled=true,Opacity=0.85};
        share=new ToggleSwitch{Header="Share relevant monitor images and control names with Codex",IsEnabled=excluded};
        mode=new ComboBox{Header="Desktop mode",ItemsSource=new[]{"Guide","Review","Assisted Drive"},SelectedIndex=0};
        speak=new ToggleSwitch{Header="Speak answers",IsOn=File.Exists(Path.Combine(models,Speaker.Model,"model.onnx"))};
        voiceAsk=new ToggleSwitch{Header="Submit completed push-to-talk commands"};
        try { voiceAsk.IsOn=File.Exists(VoicePreference) && File.ReadAllText(VoicePreference)=="enabled"; }
        catch(IOException) { }
        voiceAsk.Toggled+=(_,_)=>{
            try {
                Directory.CreateDirectory(home);
                File.WriteAllText(VoicePreference,voiceAsk.IsOn?"enabled":"disabled");
            } catch(IOException) { aiStatus.Text="Could not save voice preference"; }
        };
        var floating=new CheckBox{Content="Keep the companion above other windows"};
        floating.Click+=(_,_)=>{
            if(panel?.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
                presenter.IsAlwaysOnTop=floating.IsChecked==true;
        };
        var theme=new ComboBox{Header="Theme",ItemsSource=new[]{"System","Light","Dark"},SelectedIndex=0};
        string themePath=Path.Combine(home,"theme.txt");
        try {
            if(File.Exists(themePath) && int.TryParse(File.ReadAllText(themePath),out int storedTheme) && storedTheme is >=0 and <=2)
                theme.SelectedIndex=storedTheme;
        } catch(IOException) { }
        void ApplyTheme() => stack.RequestedTheme=theme.SelectedIndex switch {
            1=>ElementTheme.Light,
            2=>ElementTheme.Dark,
            _=>ElementTheme.Default
        };
        ApplyTheme();
        theme.SelectionChanged+=(_,_)=>{
            ApplyTheme();
            try {
                Directory.CreateDirectory(home);
                File.WriteAllText(themePath,theme.SelectedIndex.ToString());
            } catch(IOException) { aiStatus.Text="Could not save theme"; }
        };
        usageText=new TextBlock{Text="No provider usage recorded in this session yet.",TextWrapping=TextWrapping.Wrap};
        try {
            if(File.Exists(RoutineAppsFile)) {
                var saved=File.ReadAllText(RoutineAppsFile).Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
                if(saved.Length>0) { permittedApps.Clear(); foreach(var a in saved) permittedApps.Add(a); }
            }
        } catch(IOException) { }
        var (orbGrid,coreEl,haloEl)=LiquidGlass.CreateOrb();
        orbCore=coreEl; orbHalo=haloEl;
        statePill=LiquidGlass.Pill("Idle","#62DCCB");
        modelPill=LiquidGlass.Pill("Codex","#79A9FF");
        privacyPill=LiquidGlass.Pill("Screen private • Guide","#40E9FF");
        void UpdateBadge() {
            if(privacyPill?.Child is TextBlock pt)
                pt.Text=(share.IsOn?"Screen shared":"Screen private")+" • "+Mode;
        }
        share.Toggled+=(_,_)=>UpdateBadge();
        mode.SelectionChanged+=(_,_)=>UpdateBadge();
        var compact=new ToggleSwitch{Header="Compact floating voice mode"};
        var headerCard=LiquidGlass.Card(new StackPanel{
            Spacing=8,
            Children={
                new StackPanel{Orientation=Orientation.Horizontal,Spacing=10,Children={
                    orbGrid,
                    new StackPanel{VerticalAlignment=VerticalAlignment.Center,Children={
                        new TextBlock{Text="OyeClicky",FontSize=18,FontWeight=Microsoft.UI.Text.FontWeights.SemiBold},
                        new StackPanel{Orientation=Orientation.Horizontal,Spacing=6,Children={statePill,modelPill}}
                    }}
                }},
                new StackPanel{Orientation=Orientation.Horizontal,Spacing=6,Children={privacyPill}}
            }
        },new Thickness(12,10,12,10));
        stack.Children.Insert(0,headerCard);

        var routineAppsBox=new TextBox{Header="Permitted routine apps (comma-separated)",Text=string.Join(", ",permittedApps)};
        routineAppsBox.TextChanged+=(_,_)=>{
            permittedApps.Clear();
            foreach(var a in routineAppsBox.Text.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
                permittedApps.Add(a);
            try { Directory.CreateDirectory(home); File.WriteAllText(RoutineAppsFile,string.Join(",",permittedApps)); } catch(IOException) { }
        };
        var usageExpander=new Expander{Header="Usage & Performance",HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch,Content=LiquidGlass.Card(usageText)};
        var settingsExpander=new Expander{Header="Settings & Permissions",HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch};
        var settings=new StackPanel {Spacing=8,Children={
            new TextBlock{Text="Codex stores threads locally. Shared images include the entire target monitor. Account limits apply.",TextWrapping=TextWrapping.Wrap,FontSize=12,Opacity=0.8},
            share,mode,routineAppsBox,speak,voiceAsk,HandsFreeControl(),floating,theme,ProviderControls(),DiagnosticsControls(),UpdateControls()}};
        settingsExpander.Content=settings;
        compact.Toggled+=(_,_)=>{
            if(compact.IsOn) {
                advanced.IsExpanded=false;
                settingsExpander.IsExpanded=false;
                usageExpander.IsExpanded=false;
                panel?.AppWindow.Resize(new(420,310));
                if(panel?.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter p) p.IsAlwaysOnTop=true;
            } else {
                panel?.AppWindow.Resize(new(520,680));
                if(panel?.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter p) p.IsAlwaysOnTop=floating.IsChecked==true;
            }
        };
        int at=stack.Children.IndexOf(readback)+1;
        var responseCard=LiquidGlass.Card(response,new Thickness(12,10,12,10));
        responseCard.HorizontalAlignment=HorizontalAlignment.Stretch;
        foreach(var control in new UIElement[]{
            compact,
            new StackPanel{Orientation=Orientation.Horizontal,Spacing=6,Children={ask,fresh}},
            aiStatus,new Expander{Header="Conversation",HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch,Content=responseCard,IsExpanded=true},sign,
            usageExpander,settingsExpander}) stack.Children.Insert(at++,control);
        fresh.Click+=(_,_)=>{
            CancelAgent();
            try {
                if(File.Exists(SessionFile)) File.Delete(SessionFile);
                session=null; lastHighlight=null; response.Text=""; usageText.Text="No Codex usage reported for this chat yet"; aiStatus.Text="Next prompt starts a new thread";
            } catch(IOException ex) { aiStatus.Text=ex.Message; }
        };
        share.Toggled+=(_,_)=>{
            if(!share.IsOn) {
                lastHighlight=null;
                if(sign.IsEnabled) CancelAgent();
            }
        };
        mode.SelectionChanged+=(_,_)=>CancelAgent();
        sign.Click+=(_,_)=>Account(true);
        ask.Click+=(_,_)=>Submit(readback.Text);
        readback.PreviewKeyDown+=(_,e)=>{
            if (e.Key!=Windows.System.VirtualKey.Enter) return;
            e.Handled=true;
            if (!e.KeyStatus.WasKeyDown) Submit(readback.Text);
        };
        void Submit(string text) {
            if(Proposal.Stop(text)) { stop(); return; }
            if (!string.IsNullOrWhiteSpace(text) && ask.IsEnabled) Converse(text.Trim());
        }
        onTranscript=text=>{
            if(Proposal.Stop(text)) stop();
            else if(voiceAsk.IsOn && text.Length>0) Submit(text);
        };
        Account(false);
    }
    Action<string>? onTranscript;

    async void Account(bool interact)
    {
        CancelAgent();
        sign.IsEnabled=false;
        using var source=new CancellationTokenSource(TimeSpan.FromMinutes(3));
        agent=source;
        try {
            aiStatus.Text="Checking Codex…";
            await using var client=new CodexClient(cli,home,source.Token);
            bool connected=await client.Connect();
            if(interact && connected) {
                await client.Logout();
                connected=false;
                session=null;
                response.Text="";
                usageText.Text="No Codex usage reported for this chat yet";
                voiceAsk.IsOn=share.IsOn=false;
                mode.SelectedIndex=0;
                File.Delete(SessionFile);
            } else if(interact) {
                aiStatus.Text="Finish sign-in in your browser";
                await client.Login(uri=>Process.Start(new ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true}));
                connected=true;
            }
            if(source.IsCancellationRequested) return;
            if(connected && File.Exists(SessionFile)) {
                string id=File.ReadAllText(SessionFile).Trim();
                if(Guid.TryParse(id,out _)) session=id;
            }
            codexSignedIn=connected;
            sign.Content=connected?"Sign out of Codex":"Sign in with ChatGPT";
            aiStatus.Text=connected?(session==null?"Connected • new chat":"Connected • continuing saved chat"):"Sign in to use AI";
        } catch(Exception ex) {
            if(!closed) aiStatus.Text=source.IsCancellationRequested?"Sign-in check stopped":ex.Message;
        } finally {
            if(!closed) sign.IsEnabled=true;
            if(agent==source) agent=null;
        }
    }

    internal sealed record ScreenImage(nint Display, MonitorBounds DisplayArea, MonitorBounds Bounds, string Url, string Hash, long CapturedAt);
    internal static MonitorBounds DisplayBounds(nint display)
    {
        var info=new MonitorInfo{Size=40};
        if(!GetMonitorInfoW(display,ref info)) throw new IOException("Monitor no longer available");
        return new(info.Left,info.Top,info.Right-info.Left,info.Bottom-info.Top);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MonitorInfo {
        public int Size,Left,Top,Right,Bottom,WorkLeft,WorkTop,WorkRight,WorkBottom,Flags;
    }

    [DllImport("user32",ExactSpelling=true)] static extern bool GetMonitorInfoW(nint monitor,ref MonitorInfo info);

    async Task<ScreenImage> MonitorImage(nint window,CancellationToken token,bool crop=false)
    {
        var display=MonitorFromWindow(window,2);
        var bounds=DisplayBounds(display);
        var area=crop?WindowArea(window,bounds):bounds;
        var result=await Task.Run(()=>Capture.Snapshot(display,token),token);
        using var frame=result.Frame;
        token.ThrowIfCancellationRequested();
        if(frame.PixelWidth!=bounds.Width || frame.PixelHeight!=bounds.Height || DisplayBounds(display)!=bounds ||
            MonitorFromWindow(window,2)!=display || (crop && WindowArea(window,bounds)!=area))
            throw new IOException("Screen geometry changed while capturing");
        using var stream=new InMemoryRandomAccessStream();
        var encoder=await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId,stream);
        encoder.SetSoftwareBitmap(frame);
        double scale=Math.Min(1,1920.0/Math.Max(area.Width,area.Height));
        uint width=(uint)Math.Max(1,Math.Round(frame.PixelWidth*scale));
        uint height=(uint)Math.Max(1,Math.Round(frame.PixelHeight*scale));
        encoder.BitmapTransform.ScaledWidth=width;
        encoder.BitmapTransform.ScaledHeight=height;
        if(scale<1) encoder.BitmapTransform.InterpolationMode=BitmapInterpolationMode.Fant;
        if(area!=bounds) {
            uint left=(uint)Math.Round((area.Left-bounds.Left)*width/(double)bounds.Width);
            uint top=(uint)Math.Round((area.Top-bounds.Top)*height/(double)bounds.Height);
            uint right=(uint)Math.Round((area.Left-bounds.Left+area.Width)*width/(double)bounds.Width);
            uint bottom=(uint)Math.Round((area.Top-bounds.Top+area.Height)*height/(double)bounds.Height);
            encoder.BitmapTransform.Bounds=new BitmapBounds{X=left,Y=top,Width=right-left,Height=bottom-top};
        }
        await encoder.FlushAsync();
        if(stream.Size>12*1024*1024) throw new IOException("Image too large to share");
        using var reader=new DataReader(stream.GetInputStreamAt(0));
        var bytes=new byte[(int)stream.Size];
        await reader.LoadAsync((uint)bytes.Length);
        reader.ReadBytes(bytes);
        token.ThrowIfCancellationRequested();
        return new(display,bounds,area,"data:image/jpeg;base64,"+Convert.ToBase64String(bytes),
            Convert.ToHexString(SHA256.HashData(bytes)),Stopwatch.GetTimestamp());
    }
    [System.Runtime.InteropServices.DllImport("user32")] static extern nint MonitorFromWindow(nint h,uint flags);

    static MonitorBounds WindowArea(nint window,MonitorBounds monitor)
    {
        if(!GetWindowRect(window,out var rectangle)) return monitor;
        int left=Math.Max(rectangle.Left,monitor.Left),top=Math.Max(rectangle.Top,monitor.Top);
        int right=Math.Min(rectangle.Right,monitor.Left+monitor.Width);
        int bottom=Math.Min(rectangle.Bottom,monitor.Top+monitor.Height);
        return right-left>=64 && bottom-top>=64?new(left,top,right-left,bottom-top):monitor;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ScreenRect { public int Left,Top,Right,Bottom; }
    [DllImport("user32")] static extern bool GetWindowRect(nint window,out ScreenRect rectangle);

    async Task Confirm(string title,string description,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        panel!.Activate();
        var dialog=new ContentDialog {
            XamlRoot=panel.Content.XamlRoot,Title=title,Content=description,
            PrimaryButtonText="Allow",CloseButtonText="Deny",DefaultButton=ContentDialogButton.Close
        };
        confirmation=dialog;
        try {
            if(await dialog.ShowAsync()!=ContentDialogResult.Primary) throw new InvalidOperationException("Action denied");
            token.ThrowIfCancellationRequested();
            if(Mode==DesktopMode.Guide) throw new OperationCanceledException();
        } finally { if(confirmation==dialog) confirmation=null; }
    }

    async Task Authorize(TaskAuthorization authorization, ActionEvidence evidence, string description,
        string request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        int revision=authorization.Revision;
        TaskPermission permission=authorization.Evaluate(evidence);
        if(revision!=authorization.Revision) LogEvent(JournalEvent.AuthorizationRevoked,detail:authorization.Revision);
        int operation=DiagnosticJournal.Operation(evidence.Proposal.Action);
        LogEvent(JournalEvent.AuthorizationDecision,detail:operation,extra:(int)permission);
        switch(permission) {
            case TaskPermission.Denied:
                throw new InvalidOperationException("This mode or target does not allow the proposed desktop action.");
            case TaskPermission.ConfirmAction:
                await Confirm("Allow this action?",description,token);
                LogEvent(JournalEvent.AuthorizationGranted,detail:operation,extra:(int)permission);
                break;
            case TaskPermission.GrantScope:
                var target=evidence.Target;
                string first=request.Length>320?request[..320]+"…":request;
                try {
                    await Confirm("Allow routine actions for this task?",
                        $"{first}\n\n{target.Title} ({target.App})\n{target.Site}\n\n"+
                        "This covers routine input and navigation in this task. Sensitive actions still ask separately.",token);
                } catch(InvalidOperationException) {
                    LogEvent(JournalEvent.AuthorizationDecision,detail:operation,extra:(int)TaskPermission.Denied);
                    throw;
                }
                authorization.Grant(target);
                LogEvent(JournalEvent.AuthorizationGranted,detail:operation,extra:(int)permission);
                break;
        }
    }

    void SaveThread(string? id)
    {
        if (id==null) {
            session=null;
            File.Delete(SessionFile);
            return;
        }
        if (!Guid.TryParse(id,out _)) throw new InvalidDataException("Invalid Codex thread ID");
        if (session==id && File.Exists(SessionFile)) return;
        var stagingPath=SessionFile+".tmp";
        File.WriteAllText(stagingPath,id);
        File.Move(stagingPath,SessionFile,true);
        session=id;
    }

    readonly TaskUsage usage=new();

    void BeginUsage()
    {
        usage.ClearTask();
        usageText.Text=$"Task  0 Codex tokens reported\nThis app session  {usage.SessionTotal.TotalTokens:N0} tokens";
    }

    void ShowUsage(string thread,CodexUsage update)
    {
        if(closed) return;
        usage.Record(thread,update);
        var task=usage.Task;
        var sessionTotal=usage.SessionTotal;
        usageText.Text=$"Task  {task.InputTokens:N0} input ({task.CachedInputTokens:N0} cached) • {task.OutputTokens:N0} output\n"+
            $"This app session  {sessionTotal.TotalTokens:N0} tokens • current chat {update.Total.TotalTokens:N0} tokens";
        LogEvent(JournalEvent.TokenUsage,detail:(int)Math.Min(task.InputTokens,int.MaxValue),
            extra:(int)Math.Min(task.OutputTokens,int.MaxValue));
    }

    async Task ReadAnswers(ChannelReader<string> phrases,CancellationToken token)
    {
        if(!await phrases.WaitToReadAsync(token)) return;
        await audioLock.WaitAsync(token);
        try {
            int phraseIndex=0;
            await PlayPhrases(phrases.ReadAllAsync(token),token,status=>{
                if(!status.StartsWith("Speaking",StringComparison.Ordinal)) return;
                int cue=phraseIndex++;
                panel!.DispatcherQueue.TryEnqueue(()=>{
                    if(!token.IsCancellationRequested) visuals.AdvanceSpeech(cue);
                });
            });
        }
        finally { audioLock.Release(); }
    }

    async void Converse(string request)
    {
        if(VisualScene.LocalCommand(request) is { } visualCommand) {
            try {
                ObserveWindow();
                var area=VisualArea(lastExternal);
                bool applied=visuals.Edit(visualCommand,area);
                if(applied) providers.RecordLocalOperation();
                BeginUsage();
                aiStatus.Text=applied?"Local Drawing Engine • zero cloud tokens":"No matching annotation to edit.";
            } catch(Exception ex) { aiStatus.Text=ex.Message; }
            return;
        }
        bool visualRequest=VisualScene.LooksVisual(request);
        var routine=Routine.Parse(request);
        if(routine==null && !sign.IsEnabled) { aiStatus.Text="Finish the sign-in check first"; return; }
        CancelAgent();
        HaltAudio();
        ObserveWindow();
        nint target=lastExternal;
        var taskClock=Stopwatch.StartNew();
        LogEvent(JournalEvent.TaskStarted,detail:(int)Mode);
        var windows=routine!=null && (Mode!=DesktopMode.Guide || routine.Action is "calculate" or "calculationError")
            ?[]:WindowsTools.ListWindows(target);
        var named=windows.Where(window=>window.Label.IsNamedIn(request)).ToArray();
        if (named.Length==1) target=named[0].Handle;
        else if (named.Length>1 && !named.Any(window=>window.Handle==target))
            target=0;
        else if (windows.Count>0 && !windows.Any(window=>window.Handle==target))
            target=windows.FirstOrDefault()?.Handle ?? 0;
        var rememberedPoint=share.IsOn && ReferencesHighlight(request) && lastHighlight is { } remembered &&
            Stopwatch.GetElapsedTime(remembered.Timestamp)<=TimeSpan.FromMinutes(2) &&
            windows.Any(w=>w.Handle==remembered.Window && w.Pid==remembered.Pid)
            ?lastHighlight:null;
        if(rememberedPoint is { } prior && named.Length==0) target=prior.Window;
        var actions=new TaskActions();
        using var source=new CancellationTokenSource(TimeSpan.FromMinutes(3));
        agent=source;
        var token=source.Token;
        var initialWindow=windows.FirstOrDefault(window=>window.Handle==target);
        var authorization=new TaskAuthorization(Mode,request,null,token);
        ask.IsEnabled=false;
        var queue=Channel.CreateBounded<string>(64);
        var playback=speak.IsOn?Task.Run(()=>ReadAnswers(queue.Reader,token),token):Task.CompletedTask;
        bool aloud=speak.IsOn;
        response.Text="";
        BeginUsage();
        try {
            if(Mode==DesktopMode.Guide && routine?.Action is "calculate" or "calculationError") {
                response.Text=routine.Action=="calculate" && Calculation.ReadExpression(routine.Text) is { } math
                    ?$"{math.Expression} = {math.Result:G29}." : routine.Text;
                providers.RecordLocalOperation();
                aiStatus.Text="Local Calculator Engine • zero cloud tokens";
                if(aloud) { queue.Writer.TryWrite(response.Text); queue.Writer.TryComplete(); await playback; }
                return;
            }
            if(routine!=null && Mode!=DesktopMode.Guide) {
                var permission=DesktopPolicy.Decide(Mode,routine);
                LogEvent(JournalEvent.AuthorizationDecision,detail:-1,extra:permission==Permission.Execute
                    ?(int)TaskPermission.Authorized:(int)TaskPermission.ConfirmAction);
                if(permission==Permission.Confirm) {
                    await Confirm("Allow this task?",routine.Description,token);
                    LogEvent(JournalEvent.AuthorizationGranted,detail:-1);
                }
                LogEvent(JournalEvent.ToolStarted,detail:-1);
                aiStatus.Text="Executing and verifying the requested action…";
                nint clipboardOwner=WinRT.Interop.WindowNative.GetWindowHandle(panel!);
                var timings=new List<string>();
                var result=await Task.Run(()=>WindowsTools.RunRoutine(routine,target,token,clipboardOwner,
                    (stage,ms)=>timings.Add($"{stage} {ms:F1} ms")),token);
                token.ThrowIfCancellationRequested();
                response.Text=result;
                providers.RecordLocalOperation();
                aiStatus.Text="Local Execution • zero cloud tokens"+
                    (timings.Count==0?"":"\n"+string.Join(" • ",timings));
                LogEvent(JournalEvent.ToolVerified,taskClock.ElapsedMilliseconds,detail:-1);
                LogEvent(JournalEvent.TaskVerified,taskClock.ElapsedMilliseconds);
                if(aloud) { queue.Writer.TryWrite(response.Text); queue.Writer.TryComplete(); await playback; }
                return;
            }
            var initial=initialWindow==null?null:await Task.Run(()=>WindowsTools.TaskTarget(initialWindow.Handle,token),token)
                .WaitAsync(TimeSpan.FromSeconds(8),token);
            authorization.Dispose();
            authorization=new TaskAuthorization(Mode,request,initial,token,permittedApps);
            SetCompanionState(visualRequest?CompanionState.Drawing:CompanionState.Thinking);
            bool inspect=share.IsOn && (Proposal.NeedsScreen(request) || rememberedPoint!=null) && target!=0;
            bool captureImage=inspect && Proposal.PrefersImage(request);
            var role=visualRequest?TaskRole.Drawing:captureImage?TaskRole.Visual:Mode!=DesktopMode.Guide || inspect?TaskRole.Automation:TaskRole.Conversation;
            var candidates=providers.ResolveCandidates(role,captureImage,codexSignedIn);
            if(candidates.Count==0) {
                var primaryId=role switch {
                    TaskRole.Visual=>providers.Routing.VisualProviderId,
                    TaskRole.Automation=>providers.Routing.AutomationProviderId,
                    TaskRole.Drawing=>providers.Routing.DrawingProviderId,
                    TaskRole.Reasoning=>providers.Routing.ReasoningProviderId,
                    _=>providers.Routing.ConversationProviderId
                };
                if(primaryId=="codex" && !codexSignedIn)
                    throw new InvalidOperationException("Codex is not signed in. Sign in with ChatGPT or enable another provider in Model Studio.");
                throw new InvalidOperationException("No authorized AI provider is enabled for this request.");
            }
            CodexClient? client=null;
            await using var clientCleanup=new AsyncDisposableList();
            async Task<CodexClient> EnsureCodex() {
                if(client!=null) return client;
                aiStatus.Text="Connecting to Codex…";
                var created=new CodexClient(cli,home,token);
                clientCleanup.Add(created);
                if(!await created.Connect()) {
                    codexSignedIn=false;
                    sign.Content="Sign in with ChatGPT";
                    throw new InvalidOperationException("Sign in with ChatGPT to submit this request.");
                }
                codexSignedIn=true;
                sign.Content="Sign out of Codex";
                client=created;
                return created;
            }
            var conversation = new ConversationRecovery(session);
            var view=(WindowView?)null;
            var blank=(WindowView?)null;
            string observation="No action yet";
            bool includeWindows=share.IsOn && target==0;
            bool firstReply=true;
            ControlRef? previousPoint=rememberedPoint?.Control;
            nint previousPointWindow=rememberedPoint?.Window ?? 0;
            ScreenImage? screen=null;
            string focusHint="";
            string? sentHash=null;
            string? sentControls=null;
            string? sentWindows=null;
            for(int step=1;step<=16;step++) {
                token.ThrowIfCancellationRequested();
                string? image=null;
                if(inspect) {
                    if(!share.IsOn) throw new InvalidOperationException("Enable screen sharing in AI settings, then retry.");
                    if(target==0) throw new InvalidOperationException("Switch to the target app before asking.");
                    aiStatus.Text=captureImage?"Capturing current monitor…":"Reading accessible controls…";
                    bool crop=ContextSelection.CropToWindow(request);
                    Task<ScreenImage>? captureTask=captureImage?MonitorImage(target,token,crop):null;
                    var inspection=Task.Run(()=>WindowsTools.Inspect(target,token),token).WaitAsync(TimeSpan.FromSeconds(8),token);
                    if (captureTask!=null) {
                        await Task.WhenAll(inspection,captureTask);
                        screen=await captureTask;
                        if (screen.Hash!=sentHash) { image=screen.Url; sentHash=screen.Hash; }
                    }
                    view=await inspection;
                    if(captureTask==null && screen==null &&
                        Proposal.NeedsImageForControl(request,view.Controls.Select(control=>control.Name))) {
                        screen=await MonitorImage(target,token,crop);
                        image=screen.Url;
                        sentHash=screen.Hash;
                    }
                    if(previousPointWindow==target && previousPoint is { } priorControl)
                        previousPoint=view.Controls.FirstOrDefault(c=>c.Identity==priorControl.Identity && c.Kind==priorControl.Kind);
                    inspect=false;
                    captureImage=false;
                }
                token.ThrowIfCancellationRequested();
                var controls=view==null?null:ContextSelection.Relevant(view.Controls
                    .Where(c=>screen==null || screen.Bounds.Contains(c.X,c.Y)),request,focusHint+" "+observation,
                    c=>c.Name,c=>c.Kind,c=>c.Id,previousPointWindow==target?previousPoint?.Id:null)
                    .Select(c=>c.Describe()).ToArray();
                var windowLabels=includeWindows?windows.Select(w=>w.Label).ToArray():null;
                string? controlContext=controls==null?null:JsonSerializer.Serialize(controls,RequestJson);
                string? windowContext=windowLabels==null?null:JsonSerializer.Serialize(windowLabels,RequestJson);
                bool reuseControls=controlContext!=null && controlContext==sentControls;
                bool reuseWindows=windowContext!=null && windowContext==sentWindows;
                string Prompt(bool reuse) => JsonSerializer.Serialize(new {
                    userRequest=step==1 || !reuse?request:null,step,observation,screenPermission=share.IsOn,desktopMode=Mode.ToString(),
                    drawingProtocol=visualRequest && (step==1 || !reuse)?VisualScene.ModelProtocol:null,
                    screen=screen?.Bounds,
                    window=view?.Description,
                    documentText=view?.DocumentText,
                    windows=reuse && reuseWindows?null:windowLabels,
                    lastPoint=previousPointWindow==target && previousPoint!=null
                        ?new {id=previousPoint.Id,label=previousPoint.Name}:null,
                    controls=reuse && reuseControls?null:controls,
                    sameControls=reuse && reuseControls,
                    sameWindows=reuse && reuseWindows
                },RequestJson);
                var proposedImage=image ?? screen?.Url;
                var proposedThread=conversation.Thread;
                void EmitPhrase(string phrase) {
                    token.ThrowIfCancellationRequested();
                    conversation.MarkAnswerStarted();
                    if(firstReply) {
                        firstReply=false;
                        LogEvent(JournalEvent.FirstReply,taskClock.ElapsedMilliseconds);
                    }
                    response.Text+=phrase;
                    if(aloud && !queue.Writer.TryWrite(phrase)) throw new IOException("Speech queue full");
                }
                Proposal? proposal=null;
                Exception? lastProviderError=null;
                string actualProvider="";
                string actualModel="";
                long actualLatencyMs=0;
                var activeCandidates=providers.ResolveCandidates(role,proposedImage!=null,codexSignedIn);
                for(int ci=0;ci<activeCandidates.Count;ci++) {
                    var (profile,selectedModel)=activeCandidates[ci];
                    token.ThrowIfCancellationRequested();
                    aiStatus.Text=$"{profile.Name} ({selectedModel}) • step {step}"+(screen!=null?" • screen shared":"");
                    var turnWatch=Stopwatch.StartNew();
                    try {
                        if(profile.Kind==ProviderKind.Codex) {
                            var codex=await EnsureCodex();
                            proposal=await conversation.Run(codex.Thread, thread=>codex.Ask(thread,Prompt(thread==proposedThread),
                                thread==proposedThread || proposedThread==null ? image : proposedImage,EmitPhrase,
                                usage=>ShowUsage(thread,usage)),id=>{
                                if (id==null) {
                                    aiStatus.Text="Saved chat expired • restoring a usable session";
                                    LogEvent(JournalEvent.ThreadRecovered);
                                }
                                SaveThread(id);
                            },token);
                            actualProvider=profile.Name;
                            actualModel=selectedModel;
                            actualLatencyMs=turnWatch.ElapsedMilliseconds;
                        } else {
                            var (httpProposal,turnUsage)=await ProviderRouter.AskHttpProvider(
                                profile,selectedModel,Prompt(false),proposedImage,EmitPhrase,token);
                            proposal=httpProposal;
                            providers.RecordUsage(turnUsage);
                            usageText.Text=providers.FormatUsageSummary();
                            actualProvider=profile.Name;
                            actualModel=string.IsNullOrWhiteSpace(turnUsage.Model)?selectedModel:turnUsage.Model;
                            actualLatencyMs=turnUsage.LatencyMs;
                        }
                        if(ci>0) providers.RecordFallback();
                        break;
                    } catch(Exception ex) when(!token.IsCancellationRequested && ci+1<activeCandidates.Count) {
                        lastProviderError=ex;
                    }
                }
                if(proposal==null) throw lastProviderError ?? new InvalidOperationException("No AI provider succeeded.");
                token.ThrowIfCancellationRequested();
                if(controlContext!=null) sentControls=controlContext;
                if(windowContext!=null) sentWindows=windowContext;
                int operation=DiagnosticJournal.Operation(proposal.Action);
                LogEvent(JournalEvent.ToolProposed,taskClock.ElapsedMilliseconds,operation);
                if(proposal.Action=="answer") {
                    if(!aloud) visuals.BeginSpeech();
                    queue.Writer.TryComplete();
                    SetCompanionState(aloud?CompanionState.Speaking:CompanionState.Idle,$"{actualProvider} • {actualModel}");
                    aiStatus.Text=$"{actualProvider} ({actualModel}) • {actualLatencyMs} ms"+(aloud?" • Speaking…":"");
                    await playback;
                    token.ThrowIfCancellationRequested();
                    visuals.ScheduleCleanupAfterNarration();
                    SetCompanionState(CompanionState.Idle,$"{actualProvider} • {actualModel}");
                    aiStatus.Text=$"{actualProvider} ({actualModel}) • {actualLatencyMs} ms";
                    LogEvent(JournalEvent.TaskVerified,taskClock.ElapsedMilliseconds);
                    return;
                }
                if(proposal.Action=="draw") {
                    if(!visualRequest) throw new InvalidOperationException("A drawing was not requested.");
                    var drawing=VisualScene.Parse(proposal.Value);
                    var area=screen?.DisplayArea??VisualArea(target);
                    if(screen!=null) {
                        if(!share.IsOn || Stopwatch.GetElapsedTime(screen.CapturedAt)>TimeSpan.FromSeconds(30) ||
                            MonitorFromWindow(target,2)!=screen.Display ||
                            DisplayBounds(screen.Display)!=area ||
                            (screen.Bounds!=area && WindowArea(target,area)!=screen.Bounds))
                            throw new InvalidOperationException("Screen geometry changed. Inspect again before drawing.");
                        drawing=new(drawing.Objects.Select(o=>o with {Points=o.Points.Select(p=>
                            ContextSelection.Map(p,screen.Bounds,area)).ToArray()}).ToArray());
                    }
                    long previousFrame=visuals.Frames;
                    visuals.Replace(drawing,area,atSpeech:aloud,pinned:false);
                    if(drawing.Objects.Length>0) await visuals.VerifyPresented(previousFrame,token);
                    observation=drawing.Objects.Length==0?"VERIFIED cleared the drawing.":"VERIFIED sent the retained drawing to the overlay. Finish with the spoken explanation.";
                    continue;
                }
                if (proposal.Action is "inspect" or "observe") {
                    inspect=true;
                    focusHint=proposal.Value;
                    captureImage=proposal.Action=="observe";
                    continue;
                }
                if(proposal.Action=="windows") {
                    if(!share.IsOn) throw new InvalidOperationException("Enable screen sharing before listing window names.");
                    windows=WindowsTools.ListWindows(target);
                    includeWindows=true;
                    continue;
                }
                WindowsTools.WindowCandidate? selected=null;
                if(proposal.Action is "selectWindow" or "switchWindow") {
                    if(!includeWindows) throw new InvalidOperationException("List current windows before selecting one.");
                    selected=windows.SingleOrDefault(window=>window.Label.Id==proposal.Target);
                    if(selected==null || !WindowsTools.Matches(selected)) {
                        windows=WindowsTools.ListWindows(target);
                        observation="The selected window changed. Use the refreshed window list.";
                        continue;
                    }
                    if(proposal.Action=="selectWindow") {
                        target=selected.Handle;
                        view=null;
                        screen=null;
                        inspect=true;
                        captureImage=Proposal.PrefersImage(request);
                        observation="Selected a window for inspection without changing focus.";
                        continue;
                    }
                }
                ControlRef? item=null;
                if(proposal.Action is "point" or "type" or "click" or "doubleClick" or "drag" or "scroll" or "expand") {
                    if(view==null && share.IsOn) { inspect=true; continue; }
                    if(view==null) throw new InvalidOperationException("Enable screen sharing before inspecting controls.");
                    try { item=view.Find(proposal.Target); }
                    catch(InvalidOperationException) when (share.IsOn) {
                        observation="The control ID expired. Use the refreshed inspection.";
                        inspect=true;
                        continue;
                    }
                }
                if(proposal.Action is "point" or "pointVisual") {
                    int x,y;
                    if (item!=null) {
                        try {
                            await Task.Run(()=>WindowsTools.Validate(view!,item,token),token)
                                .WaitAsync(TimeSpan.FromSeconds(8),token);
                        } catch (InvalidOperationException) when (share.IsOn) {
                            observation="The suggested control moved or disappeared. Use the refreshed inspection.";
                            inspect=true;
                            continue;
                        }
                        (x,y)=(item.X,item.Y);
                    } else {
                        if (screen==null || Stopwatch.GetElapsedTime(screen.CapturedAt)>TimeSpan.FromSeconds(30) ||
                            MonitorFromWindow(target,2)!=screen.Display || DisplayBounds(screen.Display)!=screen.DisplayArea ||
                            (screen.Bounds!=screen.DisplayArea && WindowArea(target,screen.DisplayArea)!=screen.Bounds)) {
                            observation="Screenshot is absent or stale. Inspect again before pointing.";
                            inspect=true;
                            continue;
                        }
                        var (horizontal,vertical)=Proposal.ImagePoint(proposal.Value);
                        (x,y)=screen.Bounds.Target(horizontal,vertical);
                    }
                    token.ThrowIfCancellationRequested();
                    if (!WindowsTools.VisiblePoint(target,x,y))
                        throw new InvalidOperationException("The element is behind another window or on a different display. Select the visible window and try again.");
                    if(!ShowPin(x,y,item?.Name)) throw new InvalidOperationException("Click-through highlight unavailable.");
                    try {
                        visuals.Guide(x,y,VisualArea(target),item?.Name,visualRequest && step>1?step:null);
                    } catch(InvalidOperationException) { /* The independently verified ring remains visible. */ }
                    if(item!=null) Follow(view!,item);
                    previousPoint=item;
                    previousPointWindow=target;
                    lastHighlight=item!=null && view!=null?(target,view.Pid,item,Stopwatch.GetTimestamp()):null;
                    LogEvent(JournalEvent.ControlLocated,taskClock.ElapsedMilliseconds,item?.Kind ?? 0);
                    observation="VERIFIED displayed a highlight at the requested point. Finish with an answer.";
                    aiStatus.Text=observation;
                    continue;
                }
                if(proposal.Action=="wait") {
                    if(!share.IsOn) throw new InvalidOperationException("Enable screen sharing before watching for a visual step.");
                    try {
                        await Task.Run(()=>WindowsTools.Watch(target,proposal.Value,token),token);
                        ClearPin();
                        observation="VERIFIED expected window or accessibility condition. Advance the guide.";
                    } catch(InvalidOperationException) when(!token.IsCancellationRequested) {
                        observation="Expected interaction did not verify. Inspect and give a corrective instruction or finish.";
                    }
                    view=null;
                    screen=null;
                    inspect=true;
                    continue;
                }
                if(proposal.Action is "open" or "switch") WindowsTools.Program(proposal.Value);
                // Inspect the target locally for approval without sharing its labels.
                WindowView? localChrome=null;
                if(proposal.Action=="newTab" && target!=0) {
                    GetWindowThreadProcessId(target,out int pid);
                    if(pid>0) {
                        using var proc=Process.GetProcessById(pid);
                        if(proc.ProcessName=="chrome")
                            localChrome=await Task.Run(()=>WindowsTools.Inspect(target,token),token).WaitAsync(TimeSpan.FromSeconds(8),token);
                    }
                }
                if(proposal.Action=="key" && view==null && share.IsOn) { inspect=true; continue; }
                if(proposal.Action=="key" && view==null) throw new InvalidOperationException("Inspect the intended window before sending a shortcut.");
                if(proposal.Action=="search" && blank==null) throw new InvalidOperationException("No verified new tab");
                ControlRef? drop=null;
                if(proposal.Action=="drag") {
                    if(!int.TryParse(proposal.Value,out int destination) || destination==proposal.Target)
                        throw new InvalidOperationException("A drag needs two distinct controls in the same window.");
                    drop=view!.Find(destination);
                }
                var label=proposal.Action switch {
                    "newTab"=>"Open a new Chrome tab (launch Chrome if needed)",
                    "search"=>"Search Google in the new Chrome tab",
                    "type"=>"Replace field text",
                    "drag"=>$"Drag to {drop?.Name}",
                    "doubleClick"=>"Double-click",
                    "key"=>"Send keyboard shortcut",
                    _=>proposal.Action
                };
                nint stepWindow=selected?.Handle ?? (proposal.Action switch {
                    "open"=>0,
                    "switch"=>WindowsTools.FindApp(proposal.Value),
                    "newTab"=>localChrome?.Handle ?? WindowsTools.FindApp("chrome"),
                    "search"=>blank!.Handle,
                    _=>view?.Handle ?? target
                });
                string app=proposal.Action switch {
                    "open" or "switch"=>proposal.Value,
                    "newTab"=>"chrome",
                    _=>selected?.Label.App ?? view?.App ?? ""
                };
                if(stepWindow==0 && proposal.Action is not ("open" or "newTab"))
                    throw new InvalidOperationException("The requested application window is unavailable.");
                var verifiedTarget=stepWindow==0?new DesktopTarget(0,0,app,app):
                    await Task.Run(()=>WindowsTools.TaskTarget(stepWindow,token),token).WaitAsync(TimeSpan.FromSeconds(8),token);
                if (selected!=null && (!WindowsTools.Matches(selected) || selected.Pid!=verifiedTarget.Pid))
                    throw new InvalidOperationException("The selected window changed. Refresh the window list.");
                if(view!=null && view.Handle==stepWindow &&
                    (view.Pid!=verifiedTarget.Pid || view.Title!=verifiedTarget.Title))
                    throw new InvalidOperationException("The desktop target changed. Inspect it again.");
                var evidence=new ActionEvidence(proposal,verifiedTarget,item?.Name ?? "",item?.Parent ?? "",drop?.Name ?? "",true);
                await Authorize(authorization,evidence,
                    $"{label}\n{item?.Name}\n{verifiedTarget.Title} ({verifiedTarget.App})\n{proposal.Value}",request,token);
                if(!actions.TryDispatch(proposal,stepWindow,item?.Identity ?? ""))
                    throw new InvalidOperationException("That step was already dispatched for this target. Check the result before retrying.");
                LogEvent(JournalEvent.ToolStarted,taskClock.ElapsedMilliseconds,operation);
                aiStatus.Text="Executing and checking "+proposal.Action;
                conversation.MarkActionStarted();
                nint actClipboardOwner=WinRT.Interop.WindowNative.GetWindowHandle(panel!);
                var result=await Task.Run(async ()=>{
                    WindowsTools.VerifyTaskTarget(verifiedTarget,token);
                    switch(proposal.Action) {
                        case "newTab":
                            var chrome=verifiedTarget.IsWindow
                                ?localChrome ?? WindowsTools.Inspect(verifiedTarget.Handle,token):null;
                            var h=await WindowsTools.NewTab(chrome,token);
                            return (h,WindowsTools.Inspect(h,token));
                        case "search": await WindowsTools.Search(blank!,proposal.Value,token); break;
                        case "open": return (await WindowsTools.Open(proposal.Value,token),(WindowView?)null);
                        case "switch":
                            return (await WindowsTools.Activate(new WindowsTools.WindowCandidate(verifiedTarget.Handle,
                                verifiedTarget.Pid,new WindowLabel(0,verifiedTarget.App,verifiedTarget.Title)),token),(WindowView?)null);
                        case "switchWindow": return (await WindowsTools.Activate(selected!,token),(WindowView?)null);
                        case "key": await WindowsTools.Shortcut(view!,proposal.Value,token); break;
                        case "doubleClick":
                        case "drag": await WindowsTools.PointerAction(view!,item!,drop,token); break;
                        default: await WindowsTools.Act(view!,item!,proposal,token,actClipboardOwner); break;
                    }
                    return (target,(WindowView?)null);
                },token);
                token.ThrowIfCancellationRequested();
                if(!verifiedTarget.IsWindow && result.Item1!=0 && proposal.Action is "open" or "newTab") {
                    var launched=await Task.Run(()=>WindowsTools.TaskTarget(result.Item1,token),token);
                    authorization.BindLaunch(verifiedTarget,launched);
                }
                LogEvent(JournalEvent.ToolVerified,taskClock.ElapsedMilliseconds,operation);
                if(target!=result.Item1) screen=null;
                target=result.Item1;
                blank=result.Item2;
                view=null;
                sentControls=null;
                observation=$"VERIFIED {proposal.Action}: {proposal.Value}. Inspect again for new control IDs.";
                aiStatus.Text=observation;
            }
            throw new InvalidOperationException("Desktop task step limit reached");
        } catch(Exception ex) {
            LogEvent(token.IsCancellationRequested?JournalEvent.Cancelled:JournalEvent.TaskFailed,
                taskClock.ElapsedMilliseconds,ex.HResult);
            if(!closed && agent==source) {
                SetCompanionState(token.IsCancellationRequested?CompanionState.Idle:CompanionState.Error);
                aiStatus.Text=token.IsCancellationRequested?"Stopped or timed out":
                    ex is MissingCodexThreadException?"The saved chat expired. Check any actions already performed. The next request will start a new chat.":ex.Message;
            }
        } finally {
            quietUntil=Stopwatch.GetTimestamp()+Stopwatch.Frequency/3;
            authorization.Dispose();
            LogEvent(JournalEvent.AuthorizationRevoked,taskClock.ElapsedMilliseconds);
            source.Cancel();
            queue.Writer.TryComplete();
            try { await playback; } catch(Exception) { /* Already reported or cancelled. */ }
            if(agent==source) agent=null;
            if(!closed) {
                ask.IsEnabled=true;
                if(companionState!=CompanionState.Error) SetCompanionState(CompanionState.Idle);
            }
        }
    }
}

sealed class AsyncDisposableList : IAsyncDisposable
{
    readonly List<IAsyncDisposable> items=[];
    public void Add(IAsyncDisposable item)=>items.Add(item);
    public async ValueTask DisposeAsync() {
        foreach(var item in items) await item.DisposeAsync();
    }
}
