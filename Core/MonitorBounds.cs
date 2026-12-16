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

    public static int Pixels(int dips, uint dpi)
    {
        ArgumentOutOfRangeException.ThrowIfZero(dpi);
        return checked((int)Math.Round(dips * (double)dpi / 96));
    }
}
