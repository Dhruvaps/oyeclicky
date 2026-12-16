using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OyeClicky;
using System.Diagnostics;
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
    nint lastExternal;
    bool signedIn;
    string? session;
    ToggleSwitch ring=null!, share=null!, allow=null!, speak=null!, voiceAsk=null!;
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
        if(pin!=null) { pin=null; ring.IsOn=false; }
    }

    void SetupCompanion(StackPanel stack,ToggleSwitch toggle,Action stop,bool excluded)
    {
        ring=toggle;
        sign=new Button{Content="Sign in with ChatGPT"};
        fresh=new Button{Content="New chat"};
        ask=new Button{Content="Ask Codex"};
        aiStatus=new TextBlock{Text="Checking local Codex sign-in…",TextWrapping=TextWrapping.Wrap};
        response=new TextBlock{TextWrapping=TextWrapping.Wrap,IsTextSelectionEnabled=true};
        share=new ToggleSwitch{Header="Share relevant monitor images and control names with Codex",IsEnabled=excluded};
        allow=new ToggleSwitch{Header="Allow desktop proposals • confirm each step"};
        speak=new ToggleSwitch{Header="Speak answers",IsOn=File.Exists(Path.Combine(models,Speaker.Model,"model.onnx"))};
        voiceAsk=new ToggleSwitch{Header="Send push-to-talk transcripts to Codex"};
        var settings=new StackPanel {Spacing=6,Children={
            new TextBlock{Text="Codex stores threads locally. Shared images include the entire target monitor. Account limits apply.",TextWrapping=TextWrapping.Wrap},
            share,allow,speak,voiceAsk}};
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
        allow.Toggled+=(_,_)=>{ if(!allow.IsOn && sign.IsEnabled) CancelAgent(); };
        sign.Click+=(_,_)=>Account(true);
        ask.Click+=(_,_)=>Submit(readback.Text);
        void Submit(string text) {
            if(Proposal.Stop(text)) { stop(); return; }
            if(text.Trim().Length>0) Converse(text.Trim());
        }
        onTranscript=text=>{
            if(Proposal.Stop(text)) stop();
            else if(voiceAsk.IsOn && signedIn && text.Length>0) Submit(text);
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
                voiceAsk.IsOn=share.IsOn=allow.IsOn=false;
                File.Delete(SessionFile);
            } else if(interact) {
                aiStatus.Text="Finish sign-in in your browser";
                await client.Login(uri=>Process.Start(new ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true}));
                connected=true;
            }
            if(source.IsCancellationRequested) return;
            signedIn=connected;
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

    async Task<string> MonitorImage(nint window,CancellationToken token)
    {
        var display=MonitorFromWindow(window,2);
        var result=await Task.Run(()=>Capture.Snapshot(display,token),token);
        using var frame=result.Frame;
        token.ThrowIfCancellationRequested();
        using var stream=new InMemoryRandomAccessStream();
        var encoder=await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId,stream);
        encoder.SetSoftwareBitmap(frame);
        await encoder.FlushAsync();
        if(stream.Size>12*1024*1024) throw new IOException("Image too large to share");
        using var reader=new DataReader(stream.GetInputStreamAt(0));
        var bytes=new byte[(int)stream.Size];
        await reader.LoadAsync((uint)bytes.Length);
        reader.ReadBytes(bytes);
        token.ThrowIfCancellationRequested();
        return "data:image/jpeg;base64,"+Convert.ToBase64String(bytes);
    }
    [System.Runtime.InteropServices.DllImport("user32")] static extern nint MonitorFromWindow(nint h,uint flags);

    async Task Approve(string description,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(!allow.IsOn) throw new InvalidOperationException("Enable desktop proposals first.");
        panel!.Activate();
        var dialog=new ContentDialog {
            XamlRoot=panel.Content.XamlRoot,Title="Allow this one action?",Content=description,
            PrimaryButtonText="Allow once",CloseButtonText="Deny",DefaultButton=ContentDialogButton.Close
        };
        confirmation=dialog;
        try {
            if(await dialog.ShowAsync()!=ContentDialogResult.Primary) throw new InvalidOperationException("Action denied");
            token.ThrowIfCancellationRequested();
            if(!allow.IsOn) throw new OperationCanceledException();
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
        if(!signedIn || !sign.IsEnabled) { aiStatus.Text="Sign in before asking"; return; }
        CancelAgent();
        HaltAudio();
        ObserveWindow();
        nint target=lastExternal;
        using var source=new CancellationTokenSource(TimeSpan.FromMinutes(3));
        agent=source;
        var token=source.Token;
        var queue=Channel.CreateBounded<string>(64);
        var playback=speak.IsOn?Task.Run(()=>ReadAnswers(queue.Reader,token),token):Task.CompletedTask;
        bool aloud=speak.IsOn;
        response.Text="";
        try {
            aiStatus.Text="Connecting…";
            using var client=new CodexClient(cli,home,token);
            if(!await client.Connect()) throw new InvalidOperationException("Please sign in again");
            string thread=await client.Thread(session);
            token.ThrowIfCancellationRequested();
            if(!Guid.TryParse(thread,out _)) throw new InvalidDataException("Invalid Codex thread");
            File.WriteAllText(SessionFile,thread);
            session=thread;
            var view=(WindowView?)null;
            var blank=(WindowView?)null;
            string observation="No action yet";
            bool inspect=share.IsOn && Proposal.NeedsScreen(request);
            bool sentImage=false;
            for(int step=1;step<=8;step++) {
                token.ThrowIfCancellationRequested();
                string? image=null;
                if(inspect) {
                    if(!share.IsOn) throw new InvalidOperationException("Enable screen sharing in AI settings, then retry.");
                    if(target==0) throw new InvalidOperationException("Switch to the target app before asking.");
                    aiStatus.Text="Sharing the target monitor and control names…";
                    view=await Task.Run(()=>WindowsTools.Inspect(target,token),token).WaitAsync(TimeSpan.FromSeconds(8),token);
                    image=await MonitorImage(target,token);
                    sentImage=true; inspect=false;
                }
                token.ThrowIfCancellationRequested();
                var prompt=JsonSerializer.Serialize(new {
                    userRequest=request,step,observation,screenPermission=share.IsOn,desktopPermission=allow.IsOn,
                    window=view?.Description,controls=view?.Controls.Select(c=>c.Describe())
                });
                aiStatus.Text=$"Codex • step {step}"+(sentImage?" • screen shared":"");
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
                    item=view.Find(proposal.Target);
                }
                if(proposal.Action=="point") {
                    await Task.Run(()=>WindowsTools.Validate(view!,item!,token),token);
                    token.ThrowIfCancellationRequested();
                    if(!ring.IsEnabled) throw new InvalidOperationException("Ring unavailable");
                    pin=new System.Drawing.Point(item!.X,item.Y);
                    ring.IsOn=true;
                    observation="VERIFIED highlighted "+item.Name+". Finish with an answer.";
                    aiStatus.Text=observation;
                    continue;
                }
                if(!allow.IsOn) throw new InvalidOperationException("Enable desktop proposals in AI settings to continue.");
                if(proposal.Action=="open") WindowsTools.Program(proposal.Value);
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
        }
    }
}
