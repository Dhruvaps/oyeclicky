using System.Diagnostics;
using NAudio.CoreAudioApi;
using Microsoft.UI.Xaml.Controls;
using NAudio.Wave;
using OyeClicky;
using System.Threading.Channels;

sealed partial class Assistant
{
    static readonly string models = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                                "OyeClicky","models");
    readonly SemaphoreSlim audioLock = new(1);
    CancellationTokenSource? turn;
    CancellationTokenSource? releaseMic;
    VoiceSubmission? voiceSubmission;
    int inputRevision;
    int finalizedRevision;
    TextBox readback = null!;
    VoiceMeter voiceMeter=null!;
    Listener? listener;
    Speaker? speaker;
    Microsoft.UI.Xaml.DispatcherTimer? handsFreeTimer;
    ToggleSwitch? handsFree;
    bool handsFreeRecording;
    long quietUntil;

    partial void AddVoice(StackPanel stack)
    {
        readback = new() { Header="Type a request or hold push-to-talk", MaxLength=1024 };
        voiceMeter=new VoiceMeter();
        stack.Children.Insert(stack.Children.IndexOf(speech)+1,voiceMeter);
        readback.TextChanged+=(_,_)=>inputRevision++;
        var play = new Button { Content="Read aloud" };
        play.Click += (_,_) => {
            if (held || string.IsNullOrWhiteSpace(readback.Text)) return;
            CancelAgent();
            string text=readback.Text;
            RunAudio((source,report)=>Play(text,source.Token,report));
        };
        stack.Children.Insert(stack.Children.IndexOf(voiceMeter)+1,readback);
        stack.Children.Insert(stack.Children.IndexOf(readback)+1,play);
    }

    ToggleSwitch HandsFreeControl()
    {
        handsFree=new ToggleSwitch {Header="Hands-free microphone (local listening between requests)"};
        handsFreeTimer=new Microsoft.UI.Xaml.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(200)};
        handsFreeTimer.Tick+=(_,_)=>{
            if(closed || handsFree?.IsOn!=true || held || turn!=null || agent!=null ||
                Stopwatch.GetTimestamp()<quietUntil) return;
            if(!File.Exists(Path.Combine(models,"silero_vad.onnx"))) {
                handsFree.IsOn=false;
                speech.Text="Install the local voice models to use hands-free listening.";
                return;
            }
            var submission=new VoiceSubmission();
            submission.Release();
            RunAudio((source,report)=>Record(CancellationToken.None,source.Token,report,true),null,submission,inputRevision,true);
        };
        handsFree.Toggled+=(_,_)=>{
            if(handsFree.IsOn) handsFreeTimer.Start();
            else {
                handsFreeTimer.Stop();
                if(handsFreeRecording) turn?.Cancel();
            }
        };
        return handsFree;
    }

    void DisableHandsFree()
    {
        handsFreeTimer?.Stop();
        if(!closed && handsFree!=null) handsFree.IsOn=false;
    }

    partial void HaltAudio()
    {
        voiceSubmission=null;
        voiceMeter?.Stop(hide:!closed);
        turn?.Cancel();
        releaseMic?.Cancel();
        if (closed) {
            _ = Task.Run(async () => {
                await audioLock.WaitAsync();
                try { listener?.Dispose(); speaker?.Dispose(); }
                finally { audioLock.Release(); }
            });
        }
    }

    partial void Talk(bool down)
    {
        if (!down) {
            releaseMic?.Cancel();
            if (voiceSubmission?.Release() is { } text && inputRevision==finalizedRevision)
                onTranscript?.Invoke(text);
            return;
        }
        CancelAgent();
        int revision=inputRevision;
        var release = new CancellationTokenSource();
        var submission=new VoiceSubmission();
        RunAudio((source, report)=>Record(release.Token,source.Token,report),release,submission,revision);
    }

    async void RunAudio(Func<CancellationTokenSource,Action<string>,Task<string?>> operation, CancellationTokenSource? release=null, VoiceSubmission? submission=null,int revision=0,bool automatic=false)
    {
        HaltAudio();
        releaseMic=release;
        voiceSubmission=submission;
        handsFreeRecording=automatic;
        var queue=speech.DispatcherQueue;
        using var source=new CancellationTokenSource(TimeSpan.FromSeconds(automatic?25:90));
        turn=source;
        var audioClock=Stopwatch.StartNew();
        bool firstPartial=true;
        if(submission!=null) LogEvent(JournalEvent.VoiceStarted);
        speech.Text=submission!=null?"Opening microphone…":"Preparing local audio…";
        void Report(string value) => queue.TryEnqueue(() => {
            if (!closed && turn==source && !source.IsCancellationRequested) {
                if(firstPartial && value.Contains("Partial",StringComparison.Ordinal)) {
                    firstPartial=false;
                    LogEvent(JournalEvent.VoicePartial,audioClock.ElapsedMilliseconds);
                }
                if(value.StartsWith("● Microphone on",StringComparison.Ordinal)) voiceMeter.Start();
                if(value=="Finishing…") voiceMeter.Stop();
                speech.Text=value;
            }
        });
        try {
            var text=await Task.Run(async () => {
                await audioLock.WaitAsync(source.Token);
                try { return await operation(source,Report); }
                finally { audioLock.Release(); }
            });
            if (closed || turn!=source || source.IsCancellationRequested) return;
            if(text!=null && submission!=null && inputRevision!=revision && !Proposal.Stop(text)) {
                voiceSubmission=null;
                speech.Text="Dictation discarded because the command field was edited";
                return;
            }
            if (text!=null) {
                recentTranscript=text;
                LogEvent(JournalEvent.VoiceFinal,audioClock.ElapsedMilliseconds,text.Length,text.Trim().Length);
                readback.Text=text;
                finalizedRevision=inputRevision;
            }
            speech.Text=text switch { null=>"Playback complete", ""=>"No speech detected", _=>"Transcript ready" };
            if (text!=null && voiceSubmission==submission) {
                if (Proposal.Stop(text)) onTranscript?.Invoke(text);
                else if (submission?.Complete(text) is { } command) {
                    if (automatic && handsFree?.IsOn==true) Converse(command);
                    else if(!automatic) onTranscript?.Invoke(command);
                }
            }
        } catch (OperationCanceledException) {
            if (!closed && turn==source) speech.Text="Audio stopped";
        } catch (Exception ex) {
            LogEvent(JournalEvent.VoiceFailed,audioClock.ElapsedMilliseconds,ex.HResult);
            if (!closed && turn==source && !source.IsCancellationRequested) {
                if(automatic) DisableHandsFree();
                speech.Text=ex.Message;
            }
        } finally {
            if (turn==source) { voiceMeter.Stop(hide:!closed); turn=null; releaseMic=null; handsFreeRecording=false; }
            release?.Dispose();
        }
    }

    async Task<string?> Record(CancellationToken released,CancellationToken token,Action<string> report,bool automatic=false)
    {
        Models.Require(models,"","silero_vad.onnx");
        token.ThrowIfCancellationRequested();
        if (released.IsCancellationRequested) return "";
        var channel=Channel.CreateBounded<float[]>(256);
        using var mic=new WasapiCapture { WaveFormat=new WaveFormat(16000,16,1) };
        mic.DataAvailable+=(_,e)=>{
            var samples=Models.Pcm16(e.Buffer,e.BytesRecorded);
            voiceMeter.AddSamples(samples);
            if (!channel.Writer.TryWrite(samples))
                channel.Writer.TryComplete(new IOException("Microphone backlog exceeded"));
        };
        mic.RecordingStopped+=(_,e)=>channel.Writer.TryComplete(e.Exception);
        mic.StartRecording();
        report(automatic?"● Microphone on • hands-free":"● Microphone on • release to finish");
        using var stop=token.Register(mic.StopRecording);
        using var finish=released.Register(mic.StopRecording);
        try {
            listener??=new Listener(models);
            return await listener.Listen(channel.Reader.ReadAllAsync(token),
                text=>report((released.IsCancellationRequested ? "Partial • " : "● Partial • ")+text),on=>report(on?"● Speech detected":"Finishing…"),token);
        } finally { mic.StopRecording(); channel.Writer.TryComplete(); }
    }

    async IAsyncEnumerable<string> OnePhrase(string text)
    {
        yield return text;
        await Task.CompletedTask;
    }

    Task<string?> Play(string text,CancellationToken token,Action<string> report) =>
        PlayPhrases(OnePhrase(text),token,report);

    async Task<string?> PlayPhrases(IAsyncEnumerable<string> phrases,CancellationToken token,Action<string> report)
    {
        speaker??=new Speaker(models);
        using var lifetime=CancellationTokenSource.CreateLinkedTokenSource(token);
        var chunks=Channel.CreateBounded<(int Rate,float[] Samples)>(2);
        var producer=Task.Run(async () => {
            try {
                await foreach(string phrase in phrases.WithCancellation(lifetime.Token)) {
                    foreach (var chunk in speaker.Synthesize(phrase,lifetime.Token))
                        await chunks.Writer.WriteAsync(chunk,lifetime.Token);
                }
                chunks.Writer.TryComplete();
            } catch(Exception ex) { chunks.Writer.TryComplete(ex); }
        });
        try {
            await foreach(var chunk in chunks.Reader.ReadAllAsync(token)) {
                token.ThrowIfCancellationRequested();
                var bytes=new byte[chunk.Samples.Length*4];
                Buffer.BlockCopy(chunk.Samples,0,bytes,0,bytes.Length);
                using var wave=new RawSourceWaveStream(new MemoryStream(bytes), WaveFormat.CreateIeeeFloatWaveFormat(chunk.Rate,1));
                using var output=new WasapiOut();
                var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                output.PlaybackStopped+=(_,e)=>{
                    if (e.Exception!=null) done.TrySetException(e.Exception);
                    else done.TrySetResult();
                };
                output.Init(wave);
                token.ThrowIfCancellationRequested();
                report("Speaking • hold PTT to interrupt");
                output.Play();
                try { await done.Task.WaitAsync(token); }
                finally { output.Stop(); }
            }
        } finally { lifetime.Cancel(); await producer; }
        return null;
    }
}
