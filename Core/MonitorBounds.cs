namespace OyeClicky;

public readonly record struct MonitorBounds(int Left, int Top, int Width, int Height)
{
    // Inputs are fractions within the captured monitor, including both edge pixels.
    public (int X, int Y) Target(double x, double y)
    {
        if (Width <= 0 || Height <= 0) throw new InvalidOperationException("Empty monitor");
        if (!(x >= 0 && x <= 1 && y >= 0 && y <= 1))
            throw new ArgumentOutOfRangeException(nameof(x), "Target outside capture");
        return checked((Left + (int)Math.Round(x * (Width - 1)),
                        Top + (int)Math.Round(y * (Height - 1))));
    }

    public bool Contains(int x,int y) =>
        (long)x-Left>=0 && (long)x-Left<Width && (long)y-Top>=0 && (long)y-Top<Height;

    // Windows absolute mouse input treats each pixel as an interval in [0, 65536).
    public (int X, int Y) NativePointerPoint(int x,int y)
    {
        if(!Contains(x,y)) throw new ArgumentOutOfRangeException(nameof(x),"Point is outside the virtual desktop.");
        return ((int)((((long)x-Left)*65536+Width-1)/Width),
                (int)((((long)y-Top)*65536+Height-1)/Height));
    }

    // Single-pixel axes have only one valid coordinate.
    public (double X, double Y) Normalize(int screenX, int screenY)
    {
        if (Width <= 0 || Height <= 0) throw new InvalidOperationException("Empty monitor");
        long x = (long)screenX - Left, y = (long)screenY - Top;
        if (x < 0 || x >= Width) throw new ArgumentOutOfRangeException(nameof(screenX));
        if (y < 0 || y >= Height) throw new ArgumentOutOfRangeException(nameof(screenY));
        return (x / (double)Math.Max(1, Width - 1), y / (double)Math.Max(1, Height - 1));
    }

    public static int Pixels(int dips, uint dpi)
    {
        ArgumentOutOfRangeException.ThrowIfZero(dpi);
        return checked((int)Math.Round(dips * (double)dpi / 96));
    }
}
