using SherpaOnnx;

namespace OyeClicky;

// Each recognizer instance has one consumer. A fresh stream isolates each utterance.
public sealed class Listener : IDisposable
{
    public const string Model = "sherpa-onnx-streaming-zipformer-en-kroko-2025-08-06";
    readonly OnlineRecognizer recognizer;
    readonly VoiceActivityDetector detector;

    public Listener(string root)
    {
        string FileAt(string name) => Models.Require(root,Model,name);
        var config = new OnlineRecognizerConfig();
        config.ModelConfig.Transducer.Encoder = FileAt("encoder.onnx");
        config.ModelConfig.Transducer.Decoder = FileAt("decoder.onnx");
        config.ModelConfig.Transducer.Joiner = FileAt("joiner.onnx");
        config.ModelConfig.Tokens = FileAt("tokens.txt");
        config.ModelConfig.NumThreads = 2;
        var vad = new VadModelConfig();
        vad.SileroVad.Model = Models.Require(root,"","silero_vad.onnx");
        vad.SileroVad.MinSilenceDuration = 0.7f;
        vad.SileroVad.MinSpeechDuration = 0.15f;
        vad.SileroVad.WindowSize = 512;
        vad.SampleRate = 16000;
        detector = new VoiceActivityDetector(vad,60);
        recognizer = new OnlineRecognizer(config);
    }

    public async Task<string> Listen(IAsyncEnumerable<float[]> input, Action<string> partial,
                                      Action<bool> activity, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        detector.Reset();
        using var stream = recognizer.CreateStream();
        string previous = "";
        bool active = false;
        void Decode() {
            while (recognizer.IsReady(stream)) {
                token.ThrowIfCancellationRequested();
                recognizer.Decode(stream);
            }
        }
        await foreach (var block in input.WithCancellation(token).ConfigureAwait(false)) {
            token.ThrowIfCancellationRequested();
            detector.AcceptWaveform(block);
            stream.AcceptWaveform(16000,block);
            Decode();
            if (!active && (detector.IsSpeechDetected() || !detector.IsEmpty())) {
                active=true;
                activity(true);
            }
            if (active) {
                string text = recognizer.GetResult(stream).Text.Trim();
                if (text.Length > 0 && text!=previous) partial(previous=text);
                if (!detector.IsEmpty()) break;
            }
        }
        token.ThrowIfCancellationRequested();
        detector.Flush();
        if (!active && detector.IsEmpty()) return "";
        activity(false);
        stream.AcceptWaveform(16000,new float[24000]);
        stream.InputFinished();
        Decode();
        return recognizer.GetResult(stream).Text.Trim();
    }

    public void Dispose() { detector.Dispose(); recognizer.Dispose(); }
}

public sealed class Speaker : IDisposable
{
    public const string Model = "kokoro-en-v0_19";
    readonly OfflineTts tts;
    public Speaker(string root)
    {
        var config = new OfflineTtsConfig();
        config.Model.Kokoro.Model = Models.Require(root,Model,"model.onnx");
        config.Model.Kokoro.Voices = Models.Require(root,Model,"voices.bin");
        config.Model.Kokoro.Tokens = Models.Require(root,Model,"tokens.txt");
        var data = Path.Combine(root,Model,"espeak-ng-data");
        if (!Directory.Exists(data)) throw new DirectoryNotFoundException(data);
        config.Model.Kokoro.DataDir = data;
        config.Model.NumThreads=2;
        config.MaxNumSentences=1;
        tts=new OfflineTts(config);
    }

    public IEnumerable<(int Rate,float[] Samples)> Synthesize(string text,CancellationToken token)
    {
        foreach (var chunk in Models.Phrases(text)) {
            token.ThrowIfCancellationRequested();
            var audio = tts.GenerateWithCallback(chunk,1f,0,(_,_) => token.IsCancellationRequested ? 0 : 1);
            try {
            token.ThrowIfCancellationRequested();
            yield return (audio.SampleRate,audio.Samples); } finally { audio.Dispose(); }
        }
    }
    public void Dispose() => tts.Dispose();
}

public static class Models
{
    public static string Require(string root,string directory,string file)
    {
        var path=Path.Combine(root,directory,file);
        if (!File.Exists(path)) throw new FileNotFoundException("Run scripts/setup-voice.ps1 first. Missing " + file);
        return path;
    }

    public static IEnumerable<string> Phrases(string text)
    {
        int start=0;
        for (int i=0;i<text.Length;i++) {
            if (text[i] is '.' or '?' or '!' or '\n' || (i-start>=80 && char.IsWhiteSpace(text[i])) || i-start>=159) {
                string phrase=text[start..(i+1)].Trim();
                if (phrase.Length>0) yield return phrase;
                start=i+1;
            }
        }
        if (start<text.Length && text[start..].Trim() is {Length:>0} tail) yield return tail;
    }

    public static float[] Pcm16(byte[] bytes,int count)
    {
        if (count < 0 || count > bytes.Length || count%2!=0) throw new ArgumentException("Incomplete PCM");
        var samples=new float[count/2];
        for(int i=0;i<samples.Length;i++)
            samples[i]=System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(i*2))/32768f;
        return samples;
    }
}
