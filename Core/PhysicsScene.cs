namespace OyeClicky;

/// <summary>
/// Deterministic real-time physics demonstration snapshots for 2D/3D overlay visualizations.
/// </summary>
public static class PhysicsScene
{
    public readonly record struct Body(double X, double Y, double Radius, double Vx, double Vy, string Color, string Label);
    public readonly record struct Link(double X1, double Y1, double X2, double Y2, string Color);
    public readonly record struct Snapshot(Body[] Bodies, Link[] Links, (double X, double Y)[] Trail, string Caption);

    /// <summary>
    /// Computes the physics state at elapsed seconds <paramref name="t"/> in normalized [0,1]x[0,1] box coordinates.
    /// </summary>
    public static Snapshot Evaluate(string preset, double t)
    {
        return preset.ToLowerInvariant() switch {
            "pendulum" => Pendulum(t),
            "spring" => Spring(t),
            "orbit" => Orbit(t),
            "collision" => Collision(t),
            _ => Projectile(t)
        };
    }

    static Snapshot Projectile(double t)
    {
        const double period = 2.6;
        double local = t % period;
        double u = local / period; // 0..1
        double x = 0.08 + 0.84 * u;
        double y = 0.84 - 4.0 * 0.62 * u * (1.0 - u);
        double vx = 0.32;
        double vy = -4.0 * 0.62 * (1.0 - 2.0 * u) / period;
        var trail = new (double, double)[28];
        for (int i = 0; i < trail.Length; i++) {
            double tu = u * i / (trail.Length - 1);
            trail[i] = (0.08 + 0.84 * tu, 0.84 - 4.0 * 0.62 * tu * (1.0 - tu));
        }
        return new(
            [new(x, y, 0.032, vx * 0.25, vy * 0.25, "#40E9FF", "m")],
            [new(0.06, 0.86, 0.94, 0.86, "#62DCCB")],
            trail,
            "Projectile: parabolic trajectory under constant g");
    }

    static Snapshot Pendulum(double t)
    {
        double angle = 0.68 * Math.Cos(t * 2.5);
        double omega = -0.68 * 2.5 * Math.Sin(t * 2.5);
        const double px = 0.5, py = 0.14, len = 0.62;
        double bx = px + len * Math.Sin(angle);
        double by = py + len * Math.Cos(angle);
        var trail = new (double, double)[25];
        for (int i = 0; i < trail.Length; i++) {
            double a = -0.68 + 1.36 * i / (trail.Length - 1);
            trail[i] = (px + len * Math.Sin(a), py + len * Math.Cos(a));
        }
        double vx = len * omega * Math.Cos(angle) * 0.14;
        double vy = -len * omega * Math.Sin(angle) * 0.14;
        return new(
            [new(bx, by, 0.038, vx, vy, "#FFF068", "bob")],
            [new(px, py, bx, by, "#62DCCB")],
            trail,
            "Simple pendulum: SHM restoring torque");
    }

    static Snapshot Spring(double t)
    {
        double disp = 0.24 * Math.Cos(t * 3.4);
        double vel = -0.24 * 3.4 * Math.Sin(t * 3.4);
        double by = 0.52 + disp;
        var links = new List<Link>();
        const int coils = 8;
        double prevX = 0.5, prevY = 0.10;
        for (int i = 1; i <= coils; i++) {
            double ny = 0.10 + (by - 0.10) * i / (coils + 1);
            double nx = i % 2 == 0 ? 0.43 : 0.57;
            links.Add(new(prevX, prevY, nx, ny, "#62DCCB"));
            prevX = nx; prevY = ny;
        }
        links.Add(new(prevX, prevY, 0.5, by, "#62DCCB"));
        return new(
            [new(0.5, by, 0.045, 0, vel * 0.12, "#49F093", "k·x")],
            [.. links],
            [],
            "Hooke's law: F = -k·x");
    }

    static Snapshot Orbit(double t)
    {
        double theta = t * 1.8;
        const double cx = 0.5, cy = 0.5, rx = 0.34, ry = 0.26;
        double x = cx + rx * Math.Cos(theta);
        double y = cy + ry * Math.Sin(theta);
        double vx = -rx * 1.8 * Math.Sin(theta) * 0.18;
        double vy = ry * 1.8 * Math.Cos(theta) * 0.18;
        var trail = new (double, double)[48];
        for (int i = 0; i < trail.Length; i++) {
            double a = 2 * Math.PI * i / (trail.Length - 1);
            trail[i] = (cx + rx * Math.Cos(a), cy + ry * Math.Sin(a));
        }
        return new(
            [
                new(cx, cy, 0.052, 0, 0, "#FFF068", "M"),
                new(x, y, 0.028, vx, vy, "#40E9FF", "m")
            ],
            [new(cx, cy, x, y, "#349BFF")],
            trail,
            "Kepler orbit: central gravitational force");
    }

    static Snapshot Collision(double t)
    {
        const double period = 2.4;
        double u = (t % period) / period;
        double x1 = u < 0.5 ? 0.14 + (0.45 - 0.14) * (u * 2) : 0.45 - (0.45 - 0.18) * ((u - 0.5) * 2);
        double x2 = u < 0.5 ? 0.53 : 0.53 + (0.86 - 0.53) * ((u - 0.5) * 2);
        double v1 = u < 0.5 ? 0.12 : -0.09;
        double v2 = u < 0.5 ? 0.0 : 0.14;
        return new(
            [
                new(x1, 0.52, 0.042, v1, 0, "#40E9FF", "m₁"),
                new(x2, 0.52, 0.036, v2, 0, "#FF6687", "m₂")
            ],
            [new(0.08, 0.58, 0.92, 0.58, "#62DCCB")],
            [],
            "Elastic collision: momentum & kinetic energy conserved");
    }
}
