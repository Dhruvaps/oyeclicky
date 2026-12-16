using OyeClicky;

var screen = new MonitorBounds(-3440, -200, 3440, 1440);
var tests = new (string Name, Func<bool> Run)[] {
    ("round trip", () => {
        for (int y = -200; y < 1240; y += 17)
        for (int x = -3440; x < 0; x += 13) {
            var point = screen.Normalize(x, y);
            if (screen.Target(point.X, point.Y) != (x, y)) return false;
        }
        return true;
    }),
    ("single pixel", () => new MonitorBounds(5, 7, 1, 1).Normalize(5, 7) == (0, 0)),
    ("exclusive right", () => Rejects<ArgumentOutOfRangeException>(() => screen.Normalize(0, 0))),
    ("exclusive bottom", () => Rejects<ArgumentOutOfRangeException>(() => screen.Normalize(-1, 1240))),
    ("distant origin", () => Rejects<ArgumentOutOfRangeException>(() => screen.Normalize(int.MaxValue, 0))),
    ("hotkey", () => Diagnostics.TalkKey("v") == 86),
    ("invalid chord", () => Rejects<ArgumentException>(() => Diagnostics.TalkKey("F9"))),
    ("cpu capacity", () => Diagnostics.Cpu(TimeSpan.FromSeconds(1),TimeSpan.FromSeconds(2),4) == 12.5),
    ("portrait", () => { int[] a = [1,2,3,4,5,6]; return Diagnostics.Rotate(a,3,2,1) == (2,3) && a.SequenceEqual([4,1,5,2,6,3]) && Diagnostics.Rotate(a,2,3,3) == (3,2) && a.SequenceEqual([1,2,3,4,5,6]); }),
    ("inverted", () => { int[] a = [1,2]; Diagnostics.Rotate(a,2,1,2); return a.SequenceEqual([2,1]); }),
    ("bad pitch", () => Rejects<ArgumentException>(() => Diagnostics.Rotate([1],2,2,0))),
    ("signed PCM", () => Models.Pcm16([0,128,0,0,255,127],6).SequenceEqual([-1f,0f,32767f/32768])),
    ("partial PCM", () => Rejects<ArgumentException>(() => Models.Pcm16([1],1))),
    ("sentence split", () => Models.Phrases("One. Two?").SequenceEqual(["One.","Two?"])),
    ("phrase bound", () => Models.Phrases(new string('x',321)).Select(s=>s.Length).SequenceEqual([160,160,1])),
    ("origin", () => screen.Target(0,0) == (-3440,-200)),
    ("inclusive edge", () => screen.Target(1,1) == (-1,1239)),
    ("center", () => screen.Target(.5,.5) == (-1720,520)),
    ("150% DPI", () => MonitorBounds.Pixels(48,144) == 72),
    ("200% DPI", () => MonitorBounds.Pixels(48,192) == 96),
    ("invalid DPI", () => Rejects<ArgumentOutOfRangeException>(() => MonitorBounds.Pixels(48,0))),
    ("NaN", () => Rejects<ArgumentOutOfRangeException>(() => screen.Target(double.NaN,0))),
    ("outside", () => Rejects<ArgumentOutOfRangeException>(() => screen.Target(0,1.01))),
    ("empty", () => Rejects<InvalidOperationException>(() => default(MonitorBounds).Target(0,0))),
    ("overflow", () => Rejects<OverflowException>(() => (screen with { Left = int.MaxValue }).Target(1,0)))
};
foreach (var test in tests)
    if (!test.Run()) throw new Exception(test.Name);
Console.WriteLine($"{tests.Length} regression checks passed");

static bool Rejects<T>(Action action) where T : Exception
{
    try { action(); return false; }
    catch (T) { return true; }
}

if (args is ["--voice",var root]) await AudioCheck.Run(root);
