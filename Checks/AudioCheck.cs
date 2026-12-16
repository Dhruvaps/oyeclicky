using OyeClicky;

static class AudioCheck
{
    public static async Task Run(string root)
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var speaker=new Speaker(root);
        using var listener=new Listener(root);
        var pcm=new List<float>();
        foreach(var audio in speaker.Synthesize("The quick brown fox jumps over the lazy dog.",timeout.Token)) {
            Console.WriteLine($"Kokoro {audio.Rate} Hz, {audio.Samples.Length} samples");
            if(audio.Samples.Length<1000 || !audio.Samples.Any(x=>Math.Abs(x)>0.01)) throw new Exception("Empty speech");
            // Test fixture only. Microphone capture requests native WASAPI conversion.
            for(double i=0;i<audio.Samples.Length;i+=audio.Rate/16000.0) pcm.Add(audio.Samples[(int)i]);
        }
        pcm.AddRange(new float[32000]);
        int blocks=0,partials=0;
        bool detected=false,ended=false;
        async IAsyncEnumerable<float[]> Feed() {
            foreach(var chunk in pcm.Chunk(512)) {
                blocks++;
                yield return chunk;
                await Task.Yield();
            }
        }
        var result=await listener.Listen(Feed(),t=>{ partials++; Console.WriteLine("partial "+t); },
            on=>{if(on) detected=true; else ended=true;},timeout.Token);
        Console.WriteLine($"final {result} • {blocks} blocks");
        if (!detected || !ended || partials==0 || blocks*512>=pcm.Count ||
            !result.TrimEnd('.').Equals("The quick brown fox jumps over the lazy dog",StringComparison.OrdinalIgnoreCase)) throw new Exception("Speech round trip failed");
        timeout.Cancel();
        try { await listener.Listen(Feed(),_=>{},_=>{},timeout.Token); throw new Exception("Cancellation failed"); }
        catch(OperationCanceledException) {}
        Console.WriteLine("Speech round trip and cancellation checks passed");
    }
}
