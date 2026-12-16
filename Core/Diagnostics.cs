namespace OyeClicky;

public static class Diagnostics
{
    public static int TalkKey(string value) =>
        value.Length == 1 && char.IsAsciiLetter(value[0]) ? char.ToUpperInvariant(value[0]) :
        throw new ArgumentException("Choose one letter A-Z");

    public static double Cpu(TimeSpan cpu, TimeSpan elapsed, int processors)
    {
        if (processors < 1 || elapsed <= TimeSpan.Zero) throw new ArgumentOutOfRangeException();
        return 100 * cpu.TotalSeconds / elapsed.TotalSeconds / processors;
    }

    public static (int Width,int Height) Rotate(int[] pixels,int width,int height,int turns)
    {
        if (turns is < 0 or > 3 || width <= 0 || height <= 0 || checked(width*height) != pixels.Length)
            throw new ArgumentException("Invalid frame");
        if (turns == 0) return (width,height);
        if (turns == 2) { Array.Reverse(pixels); return (width,height); }
        var source = (int[])pixels.Clone();
        for (int y=0; y<height; y++)
        for (int x=0; x<width; x++)
            pixels[turns == 1 ? x*height + height-1-y : (width-1-x)*height+y] = source[y*width+x];
        return (height,width);
    }
}
