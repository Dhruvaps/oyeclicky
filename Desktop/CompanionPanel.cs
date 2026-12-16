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
    static string SessionFile => Path.Combine(home,"thread.txt");
    CancellationTokenSource? agent;
    System.Drawing.Point? pin;
    Action? updatePointer;
    DispatcherTimer? pinLifetime;
    DesktopMode Mode => (DesktopMode)Math.Max(0,mode.SelectedIndex);
    ComboBox mode=null!;
    static string VoicePreference => Path.Combine(home,"voice-submit.txt");
    nint lastExternal;
    string? session;
    ToggleSwitch ring=null!, share=null!, speak=null!, voiceAsk=null!;
    TextBlock response=null!, aiStatus=null!;
    ContentDialog? confirmation;
    Button sign=null!, ask=null!, fresh=null!;

    void ObserveWindow()
    {
        var h=GetForegroundWindow();
        GetWindowThreadProcessId(h,out int pid);
        if(pid>0 && pid!=Environment.ProcessId) lastExternal=h;
    }

    void CancelAgent()
    {
        agent?.Cancel();
        confirmation?.Hide();
        ClearPin();
    }

    void ClearPin()
    {
        pinLifetime?.Stop();
        if(pin==null) return;
        pin=null;
        updatePointer?.Invoke();
    }

    bool ShowPin(int x,int y)
    {
        if (!ring.IsEnabled) return false;
        pin=new(x,y);
        updatePointer?.Invoke();
        if(pin==null) return false;
        pinLifetime??=new DispatcherTimer{Interval=TimeSpan.FromSeconds(8)};
        pinLifetime.Stop();
        pinLifetime.Tick-=ExpirePin;
        pinLifetime.Tick+=ExpirePin;
        pinLifetime.Start();
        return true;
    }

    void ExpirePin(object? sender,object args) => ClearPin();

    void SetupCompanion(StackPanel stack,ToggleSwitch toggle,Action stop,bool excluded)
    {
        ring=toggle;
        sign=new Button{Content="Sign in with ChatGPT"};
        fresh=new Button{Content="New chat"};
        ask=new Button{Content="Ask Codex"};
        aiStatus=new TextBlock{Text="Checking local Codex sign-in…",TextWrapping=TextWrapping.Wrap};
        response=new TextBlock{TextWrapping=TextWrapping.Wrap,IsTextSelectionEnabled=true};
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
        var settings=new StackPanel {Spacing=6,Children={
            new TextBlock{Text="Codex stores threads locally. Shared images include the entire target monitor. Account limits apply.",TextWrapping=TextWrapping.Wrap},
            share,mode,speak,voiceAsk}};
        int at=stack.Children.IndexOf(readback)+1;
        foreach(var control in new UIElement[]{
            new StackPanel{Orientation=Orientation.Horizontal,Spacing=6,Children={ask,fresh}},
            aiStatus,response,sign,new Expander{Header="AI settings and permissions",Content=settings}}) stack.Children.Insert(at++,control);
        fresh.Click+=(_,_)=>{
            CancelAgent();
            try {
                if(File.Exists(SessionFile)) File.Delete(SessionFile);
                session=null; response.Text=""; aiStatus.Text="Next prompt starts a new thread";
            } catch(IOException ex) { aiStatus.Text=ex.Message; }
        };
        share.Toggled+=(_,_)=>{ if(!share.IsOn && sign.IsEnabled) CancelAgent(); };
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
            using var client=new CodexClient(cli,home,source.Token);
            bool connected=await client.Connect();
            if(interact && connected) {
                await client.Logout();
                connected=false;
                session=null;
                response.Text="";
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
            sign.Content=connected?"Sign out of Codex":"Sign in with ChatGPT";
            aiStatus.Text=connected?(session==null?"Connected • new chat":"Connected • continuing saved chat"):"Sign in to use AI";
        } catch(Exception ex) {
            if(!closed) aiStatus.Text=source.IsCancellationRequested?"Sign-in check stopped":ex.Message;
        } finally {
            if(!closed) sign.IsEnabled=true;
            if(agent==source) agent=null;
        }
    }

    internal sealed record ScreenImage(nint Display, MonitorBounds Bounds, string Url, string Hash, long CapturedAt);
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

    async Task<ScreenImage> MonitorImage(nint window,CancellationToken token)
    {
        var display=MonitorFromWindow(window,2);
        var bounds=DisplayBounds(display);
        var result=await Task.Run(()=>Capture.Snapshot(display,token),token);
        using var frame=result.Frame;
        token.ThrowIfCancellationRequested();
        if(frame.PixelWidth!=bounds.Width || frame.PixelHeight!=bounds.Height || DisplayBounds(display)!=bounds)
            throw new IOException("Monitor geometry changed while capturing");
        using var stream=new InMemoryRandomAccessStream();
        var encoder=await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId,stream);
        encoder.SetSoftwareBitmap(frame);
        if (Math.Max(frame.PixelWidth,frame.PixelHeight)>2560) {
            double scale=2560.0/Math.Max(frame.PixelWidth,frame.PixelHeight);
            encoder.BitmapTransform.ScaledWidth=(uint)Math.Max(1,Math.Round(frame.PixelWidth*scale));
            encoder.BitmapTransform.ScaledHeight=(uint)Math.Max(1,Math.Round(frame.PixelHeight*scale));
            encoder.BitmapTransform.InterpolationMode=BitmapInterpolationMode.Fant;
        }
        await encoder.FlushAsync();
        if(stream.Size>12*1024*1024) throw new IOException("Image too large to share");
        using var reader=new DataReader(stream.GetInputStreamAt(0));
        var bytes=new byte[(int)stream.Size];
        await reader.LoadAsync((uint)bytes.Length);
        reader.ReadBytes(bytes);
        token.ThrowIfCancellationRequested();
        return new(display,bounds,"data:image/jpeg;base64,"+Convert.ToBase64String(bytes),
            Convert.ToHexString(SHA256.HashData(bytes)),Stopwatch.GetTimestamp());
    }
    [System.Runtime.InteropServices.DllImport("user32")] static extern nint MonitorFromWindow(nint h,uint flags);

    async Task Approve(string description,CancellationToken token,Routine? routine=null)
    {
        token.ThrowIfCancellationRequested();
        var permission=DesktopPolicy.Decide(Mode,routine);
        if (permission==Permission.Denied) throw new InvalidOperationException("Guide mode only provides guidance. Choose Review or Assisted Drive to operate the desktop.");
        if (permission==Permission.Execute) return;
        panel!.Activate();
        var dialog=new ContentDialog {
            XamlRoot=panel.Content.XamlRoot,Title="Allow this one action?",Content=description,
            PrimaryButtonText="Allow once",CloseButtonText="Deny",DefaultButton=ContentDialogButton.Close
        };
        confirmation=dialog;
        try {
            if(await dialog.ShowAsync()!=ContentDialogResult.Primary) throw new InvalidOperationException("Action denied");
            token.ThrowIfCancellationRequested();
            if(Mode==DesktopMode.Guide) throw new OperationCanceledException();
        } finally { if(confirmation==dialog) confirmation=null; }
    }

    async Task ReadAnswers(ChannelReader<string> phrases,CancellationToken token)
    {
        await foreach(var text in phrases.ReadAllAsync(token)) {
            await audioLock.WaitAsync(token);
            try { await Play(text,token,_=>{}); }
            finally { audioLock.Release(); }
        }
    }

    async void Converse(string request)
    {
        var routine=Routine.Parse(request);
        if(routine==null && !sign.IsEnabled) { aiStatus.Text="Finish the sign-in check first"; return; }
        CancelAgent();
        HaltAudio();
        ObserveWindow();
        nint target=lastExternal;
        using var source=new CancellationTokenSource(TimeSpan.FromMinutes(3));
        agent=source;
        var token=source.Token;
        ask.IsEnabled=false;
        var queue=Channel.CreateBounded<string>(64);
        var playback=speak.IsOn?Task.Run(()=>ReadAnswers(queue.Reader,token),token):Task.CompletedTask;
        bool aloud=speak.IsOn;
        response.Text="";
        try {
            if(routine!=null && Mode!=DesktopMode.Guide) {
                await Approve(routine.Description,token,routine);
                aiStatus.Text="Executing and verifying the requested action…";
                var result=await Task.Run(()=>WindowsTools.RunRoutine(routine,target,token),token);
                token.ThrowIfCancellationRequested();
                response.Text=result;
                aiStatus.Text="Verified on this PC";
                if(aloud) { queue.Writer.TryWrite(response.Text); queue.Writer.TryComplete(); await playback; }
                return;
            }
            aiStatus.Text="Connecting…";
            using var client=new CodexClient(cli,home,token);
            if(!await client.Connect()) {
                sign.Content="Sign in with ChatGPT";
                throw new InvalidOperationException("Sign in with ChatGPT to submit this request.");
            }
            sign.Content="Sign out of Codex";
            string thread=await client.Thread(session);
            token.ThrowIfCancellationRequested();
            if(!Guid.TryParse(thread,out _)) throw new InvalidDataException("Invalid Codex thread");
            File.WriteAllText(SessionFile,thread);
            session=thread;
            var view=(WindowView?)null;
            var blank=(WindowView?)null;
            string observation="No action yet";
            bool inspect=share.IsOn && Proposal.NeedsScreen(request);
            ScreenImage? screen=null;
            string? sentHash=null;
            for(int step=1;step<=8;step++) {
                token.ThrowIfCancellationRequested();
                string? image=null;
                if(inspect) {
                    if(!share.IsOn) throw new InvalidOperationException("Enable screen sharing in AI settings, then retry.");
                    if(target==0) throw new InvalidOperationException("Switch to the target app before asking.");
                    aiStatus.Text="Sharing the target monitor and control names…";
                    view=await Task.Run(()=>WindowsTools.Inspect(target,token),token).WaitAsync(TimeSpan.FromSeconds(8),token);
                    screen=await MonitorImage(target,token);
                    if (screen.Hash!=sentHash) { image=screen.Url; sentHash=screen.Hash; }
                    inspect=false;
                }
                token.ThrowIfCancellationRequested();
                var prompt=JsonSerializer.Serialize(new {
                    userRequest=request,step,observation,screenPermission=share.IsOn,desktopMode=Mode.ToString(),
                    screen=screen?.Bounds,
                    window=view?.Description,
                    controls=view?.Controls.Where(c=>screen==null || screen.Bounds.Contains(c.X,c.Y)).Select(c=>c.Describe())
                });
                aiStatus.Text=$"Codex • step {step}"+(screen!=null?" • screen shared":"");
                var proposal=await client.Ask(thread,prompt,image,phrase=>{
                    token.ThrowIfCancellationRequested();
                    response.Text+=phrase;
                    if(aloud && !queue.Writer.TryWrite(phrase)) throw new IOException("Speech queue full");
                });
                token.ThrowIfCancellationRequested();
                if(proposal.Action=="answer") {
                    queue.Writer.TryComplete();
                    aiStatus.Text=aloud?"Speaking…":"Answered";
                    await playback;
                    token.ThrowIfCancellationRequested();
                    aiStatus.Text="Answered • saved chat";
                    return;
                }
                if(proposal.Action=="inspect") { inspect=true; continue; }
                ControlRef? item=null;
                if(proposal.Action is "point" or "type" or "click" or "scroll") {
                    if(view==null) throw new InvalidOperationException("No current control list. Enable screen sharing and retry.");
                    try { item=view.Find(proposal.Target); }
                    catch(InvalidOperationException) when (proposal.Action=="point" && share.IsOn) {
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
                            MonitorFromWindow(target,2)!=screen.Display || DisplayBounds(screen.Display)!=screen.Bounds) {
                            observation="Screenshot is absent or stale. Inspect again before pointing.";
                            inspect=true;
                            continue;
                        }
                        var (horizontal,vertical)=Proposal.ImagePoint(proposal.Value);
                        (x,y)=screen.Bounds.Target(horizontal,vertical);
                    }
                    token.ThrowIfCancellationRequested();
                    if (!WindowsTools.VisiblePoint(target,x,y)) throw new InvalidOperationException("The target is covered. Bring its window into view and try again.");
                    if(!ShowPin(x,y)) throw new InvalidOperationException("Click-through highlight unavailable.");
                    observation="VERIFIED displayed a highlight at the requested point. Finish with an answer.";
                    aiStatus.Text=observation;
                    continue;
                }
                if(proposal.Action=="wait") {
                    await Task.Run(()=>WindowsTools.WaitForTitle(target,proposal.Value,token),token);
                    observation="VERIFIED target title condition.";
                    view=null;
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
                if(proposal.Action=="search" && blank==null) throw new InvalidOperationException("No verified new tab");
                var label=proposal.Action switch {
                    "newTab"=>"Open a new Chrome tab (launch Chrome if needed)",
                    "search"=>"Search Google in the new Chrome tab",
                    "type"=>"Replace field text",
                    _=>proposal.Action
                };
                await Approve($"{label}\n{item?.Name}\n{localChrome?.Description ?? blank?.Description ?? view?.Description}\n{proposal.Value}",token);
                aiStatus.Text="Executing and checking "+proposal.Action;
                var result=await Task.Run(async ()=>{
                    switch(proposal.Action) {
                        case "newTab":
                            var h=await WindowsTools.NewTab(localChrome,token);
                            return (h,WindowsTools.Inspect(h,token));
                        case "search": await WindowsTools.Search(blank!,proposal.Value,token); break;
                        case "open": return (await WindowsTools.Open(proposal.Value,token),(WindowView?)null);
                        case "switch": return (await WindowsTools.Switch(proposal.Value,token),(WindowView?)null);
                        default: await WindowsTools.Act(view!,item!,proposal,token); break;
                    }
                    return (target,(WindowView?)null);
                },token);
                token.ThrowIfCancellationRequested();
                target=result.Item1;
                blank=result.Item2;
                view=null;
                observation=$"VERIFIED {proposal.Action}: {proposal.Value}. Inspect again for new control IDs.";
                aiStatus.Text=observation;
            }
            throw new InvalidOperationException("Eight-step limit reached");
        } catch(Exception ex) {
            if(!closed && agent==source) aiStatus.Text=token.IsCancellationRequested?"Stopped or timed out":ex.Message;
        } finally {
            source.Cancel();
            queue.Writer.TryComplete();
            try { await playback; } catch(Exception) { /* Already reported or cancelled. */ }
            if(agent==source) agent=null;
            if(!closed) ask.IsEnabled=true;
        }
    }
}
