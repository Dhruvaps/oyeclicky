using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using OyeClicky;

static class VoiceBenchmark
{
    internal sealed record Recording(string File, string Reference);

    public static async Task Run(string models,string? manifest)
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(10));
        using var listener=new Listener(models);
        var token=timeout.Token;
        var samples=new List<(float[] Pcm,string Reference)>();
        if(manifest==null) {
            using var speaker=new Speaker(models);
            foreach(string sentence in new[]{"The quick brown fox jumps over the lazy dog.", "Stop."}) {
                var audio=speaker.Synthesize(sentence,token).Single();
                var pcm=Enumerable.Range(0,(int)(audio.Samples.Length*16000L/audio.Rate))
                    .Select(i=>audio.Samples[i*audio.Rate/16000]).ToArray();
                samples.Add((pcm,sentence));
            }
            Console.WriteLine("Generated English reference fixture");
        } else {
            var folder=Path.GetDirectoryName(Path.GetFullPath(manifest))!;
            var recordings=JsonSerializer.Deserialize<Recording[]>(File.ReadAllText(manifest),
                new JsonSerializerOptions {PropertyNameCaseInsensitive=true});
            if(recordings is not {Length:>0}) throw new InvalidDataException("Empty ASR manifest");
            foreach (var recording in recordings) samples.Add((ReadPcm(Path.Combine(folder,recording.File)),recording.Reference));
        }
        int words=0,errors=0,index=0;
        foreach (var sample in samples) {
            var clock=Stopwatch.StartNew();
            long? firstPartial=null;
            int samplesDelivered=0;
            async IAsyncEnumerable<float[]> Feed()
            {
                foreach(var block in sample.Pcm.Concat(new float[24000]).Chunk(512)) {
                    var due=TimeSpan.FromSeconds(samplesDelivered/16000.0)-clock.Elapsed;
                    if(due>TimeSpan.Zero) await Task.Delay(due,token);
                    samplesDelivered+=block.Length;
                    yield return block;
                }
            }
            string final=await listener.Listen(Feed(),_=>firstPartial??=clock.ElapsedMilliseconds,_=>{},token);
            var reference=Words(sample.Reference);
            var recognized=Words(final);
            if(reference.Length==0) throw new InvalidDataException("Missing reference words");
            int distance=Distance(reference,recognized);
            words+=reference.Length;
            errors+=distance;
            Console.WriteLine($"Sample {++index}: words {reference.Length}, edits {distance}, first partial {firstPartial?.ToString() ?? "none"} ms, final {clock.ElapsedMilliseconds} ms");
        }
        Console.WriteLine($"Word error rate {errors/(double)words:P1} across {samples.Count} recordings");
    }

    static string[] Words(string text) =>
        Regex.Matches(text.ToLowerInvariant(),@"[\p{L}\p{N}]+['’]?[\p{L}\p{N}]*").Select(m=>m.Value).ToArray();

    static int Distance(string[] reference,string[] recognized)
    {
        var row=Enumerable.Range(0,recognized.Length+1).ToArray();
        for(int i=1;i<=reference.Length;i++) {
            int prior=row[0];
            row[0]=i;
            for(int j=1;j<=recognized.Length;j++) {
                int old=row[j];
                row[j]=Math.Min(prior+(reference[i-1]==recognized[j-1]?0:1),Math.Min(row[j]+1,row[j-1]+1));
                prior=old;
            }
        }
        return row[^1];
    }

    static float[] ReadPcm(string path)
    {
        using var stream=File.OpenRead(path);
        using var wav=new BinaryReader(stream);
        if(new string(wav.ReadChars(4))!="RIFF") throw new InvalidDataException("Expected RIFF WAV");
        wav.ReadUInt32();
        if(new string(wav.ReadChars(4))!="WAVE") throw new InvalidDataException("Expected WAV");
        bool format=false;
        while(stream.Length-stream.Position>=8) {
            var id=new string(wav.ReadChars(4));
            uint length=wav.ReadUInt32();
            long next=stream.Position+length+(length&1);
            if(next>stream.Length) throw new InvalidDataException("Truncated WAV");
            if(id=="fmt " && length>=16) {
                format=wav.ReadUInt16()==1 && wav.ReadUInt16()==1 && wav.ReadUInt32()==16000;
                if(format) { wav.ReadUInt32(); wav.ReadUInt16(); format=wav.ReadUInt16()==16; }
            } else if(id=="data" && format && length<=16_000*2*180) {
                return Models.Pcm16(wav.ReadBytes((int)length),(int)length);
            }
            stream.Position=next;
        }
        throw new InvalidDataException("Expected a 16 kHz mono PCM16 WAV under three minutes");
    }
}
