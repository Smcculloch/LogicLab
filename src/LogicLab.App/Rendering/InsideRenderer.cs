using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using LogicLab.Core.Electronics;

namespace LogicLab.App.Rendering;

/// <summary>
/// Draws what goes on inside a piece of silicon: electrons (blue balls) and holes (orange rings) that gather, part and
/// drift as the circuit makes them (<see cref="ChargePicture"/>). Not to scale: a real transistor has millions of atoms
/// for each one here. Where charges rest is worked out from their number, so the picture is the same every time.
/// </summary>
internal static class InsideRenderer
{
    private const double Ball = 3.4;

    /// <summary>A number from 0 to 1 that looks random but is always the same for the same <paramref name="i"/>.</summary>
    private static double Scatter(int i, int salt)
    {
        double x = Math.Sin(i * 12.9898 + salt * 78.233) * 43758.5453;
        return x - Math.Floor(x);
    }

    /// <summary>The trembling of a charge that goes nowhere.</summary>
    private static Point Tremble(Point p, int i, double time) =>
        new(p.X + 1.6 * Math.Sin(time * 5.1 + i * 2.4), p.Y + 1.6 * Math.Cos(time * 4.3 + i * 1.7));

    private static double Wrap(double x, double length) => x - Math.Floor(x / length) * length;
    private static double Between(double a, double b, double t) => a + (b - a) * Math.Clamp(t, 0, 1);

    private static void Electron(DrawingContext ctx, Point p, double size = Ball) => ctx.DrawEllipse(Paint.Electron, null, p, size, size);
    private static void Hole(DrawingContext ctx, Point p) => ctx.DrawEllipse(null, Paint.HolePen, p, Ball - 0.4, Ball - 0.4);
    private static void Lead(DrawingContext ctx, double x0, double y0, double x1, double y1) => ctx.DrawLine(Paint.LeadPen, new Point(x0, y0), new Point(x1, y1));

    private static void Text(DrawingContext ctx, string text, double x, double y, double size, IBrush brush, bool flip) =>
        TextCache.Draw(ctx, text, new Point(x, y), size, brush, weight: FontWeight.SemiBold, flip: flip);

    /// <summary>Which kind of silicon it is, on a spot of its own colour so that no charge hides it.</summary>
    private static void Letter(DrawingContext ctx, string letter, double x, double y, bool p, bool flip)
    {
        ctx.DrawEllipse(p ? Paint.PTypeFill : Paint.NTypeFill, null, new Point(x, y), 9, 9);
        Text(ctx, letter, x, y, 12, Paint.TextBrush, flip);
    }

    // ---- A piece of material ------------------------------------------------------------------

    private const int Columns = 6, Rows = 4;

    private static Point Atom(int column, int row) => new(35 + column * 26, 21 + row * 26);

    public static void Draw(DrawingContext ctx, MaterialSample m, bool flip)
    {
        var body = new Rect(16, 4, 168, 112);
        Lead(ctx, 0, 60, 14, 60);
        Lead(ctx, 186, 60, 200, 60);
        ctx.DrawRectangle(Paint.ContactMetal, null, new Rect(11, 30, 6, 60), 1, 1);
        ctx.DrawRectangle(Paint.ContactMetal, null, new Rect(183, 30, 6, 60), 1, 1);
        var fill = m.Material switch
        {
            MaterialSample.Copper => Paint.CopperFill,
            MaterialSample.Glass => Paint.GlassFill,
            MaterialSample.NType => Paint.NTypeFill,
            MaterialSample.PType => Paint.PTypeFill,
            _ => Paint.SiliconFill,
        };
        ctx.DrawRectangle(fill, Paint.ThinOutlinePen, body, 4, 4, Paint.ComponentShadow);
        using var _ = ctx.PushClip(body);

        bool metal = m.Material == MaterialSample.Copper;
        var charges = m.Charges;
        if (!metal)
        {
            // Every bond is a pair of electrons that two atoms share.
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Columns; c++)
                {
                    if (c + 1 < Columns) Bond(ctx, Atom(c, r), Atom(c + 1, r));
                    if (r + 1 < Rows) Bond(ctx, Atom(c, r), Atom(c, r + 1));
                }
        }
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Columns; c++)
            {
                bool added = (c, r) is (0, 2) or (1, 0) or (2, 3) or (3, 1) or (5, 2);
                var (name, brush) = m.Material switch
                {
                    MaterialSample.Copper => ("Cu", Paint.AtomCopper),
                    MaterialSample.Glass => (c + r) % 3 == 0 ? ("Si", Paint.AtomSilicon) : ("O", Paint.AtomOxygen),
                    MaterialSample.NType when added => ("P", Paint.AtomPhosphorus),
                    MaterialSample.PType when added => ("B", Paint.AtomBoron),
                    _ => ("Si", (IBrush)Paint.AtomSilicon),
                };
                var at = Atom(c, r);
                ctx.DrawEllipse(brush, Paint.ThinOutlinePen, at, 7.5, 7.5);
                Text(ctx, name, at.X, at.Y, 7, Paint.TextBrush, flip);
            }

        // The free ones. Electrons go against the current, holes with it.
        (int electrons, int holes) = m.Material switch
        {
            MaterialSample.Copper => (30, 0),
            MaterialSample.NType => (5, 0),     // one for each atom that was added
            MaterialSample.PType => (0, 5),
            MaterialSample.Silicon => (1, 1),
            _ => (0, 0),
        };
        Point Free(int i, int count, int salt, double drift) => Tremble(new Point(
            body.X + Wrap((i + 0.7 * Scatter(i, salt)) / count * body.Width + drift, body.Width),
            34 + 26 * (i % 3) + 8 * (Scatter(i, salt + 1) - 0.5)), i, charges.Time);
        for (int i = 0; i < electrons; i++) Electron(ctx, Free(i, electrons, 1, -charges.Drift));
        for (int i = 0; i < holes; i++) Hole(ctx, Free(i, holes, 5, charges.Drift));
    }

    private static void Bond(DrawingContext ctx, Point a, Point b)
    {
        ctx.DrawLine(Paint.BondPen, a, b);
        var middle = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
        var along = a.Y == b.Y ? new Vector(0, 2.4) : new Vector(2.4, 0);
        ctx.DrawEllipse(Paint.BoundElectron, null, middle + along, 1.6, 1.6);
        ctx.DrawEllipse(Paint.BoundElectron, null, middle - along, 1.6, 1.6);
    }

    // ---- A diode --------------------------------------------------------------------------------

    public static void Draw(DrawingContext ctx, Diode d, bool flip)
    {
        const double left = 22, right = 218, middle = 120, top = 8, bottom = 112;
        Lead(ctx, 0, 60, 18, 60);
        Lead(ctx, 222, 60, 240, 60);
        ctx.DrawRectangle(Paint.ContactMetal, null, new Rect(16, 30, 6, 60), 1, 1);
        ctx.DrawRectangle(Paint.ContactMetal, null, new Rect(218, 30, 6, 60), 1, 1);
        ctx.DrawRectangle(Paint.PTypeFill, null, new Rect(left, top, middle - left, bottom - top));
        ctx.DrawRectangle(Paint.NTypeFill, null, new Rect(middle, top, right - middle, bottom - top));

        // The empty zone: wide when pushed apart, gone when pushed together. Its width follows the root of the voltage.
        var charges = d.Charges;
        double zone = 27 * Math.Sqrt(Math.Clamp(1 - charges.Pull / 0.68, 0.01, 5));
        ctx.DrawRectangle(Paint.EmptyZone, null, new Rect(middle - zone, top, 2 * zone, bottom - top));
        ctx.DrawRectangle(null, Paint.ThinOutlinePen, new Rect(left, top, right - left, bottom - top), 3, 3);
        ctx.DrawLine(Paint.BondPen, new Point(middle, top), new Point(middle, bottom));
        if (zone > 14)
        {
            // What is left behind there: atoms that have lost their electron, and atoms that have one too many.
            for (int i = 0; i < 4; i++)
            {
                double y = 24 + i * 24;
                Text(ctx, "−", middle - zone / 2, y, 11, Paint.TextDimBrush, flip);
                Text(ctx, "+", middle + zone / 2, y, 11, Paint.TextDimBrush, flip);
            }
        }

        const int count = 16;
        double room = middle - zone - left - 4;
        for (int i = 0; i < count; i++)
        {
            double along = Wrap((i + 0.6 * Scatter(i, 11)) / count * room + charges.Drift, room);
            double y = top + 10 + (i * 7 % count + 0.8 * Scatter(i, 12)) / count * 84;
            Hole(ctx, Tremble(new Point(left + 4 + along, y), i, charges.Time));
            Electron(ctx, Tremble(new Point(right - 4 - along, y), i + 40, charges.Time));
        }
        Letter(ctx, "P", left + 11, bottom - 11, p: true, flip);
        Letter(ctx, "N", right - 11, bottom - 11, p: false, flip);
    }

    // ---- A MOSFET -------------------------------------------------------------------------------

    /// <summary>
    /// A slice through the transistor. Written for an N-channel one, whose carriers are electrons; in a P-channel one the
    /// silicon is the other kind everywhere and the carriers are holes.
    /// </summary>
    public static void Draw(DrawingContext ctx, Mosfet m, bool flip)
    {
        bool p = m.IsPChannel;
        void Carrier(Point at) { if (p) Hole(ctx, at); else Electron(ctx, at); }
        void Other(Point at) { if (p) Electron(ctx, at); else Hole(ctx, at); }

        const double left = 14, right = 246, surface = 62, bottom = 164;
        const double sourceX = 58, drainX = 202, channelLeft = 92, channelRight = 168;
        var charges = m.Charges;
        double pull = Math.Clamp(charges.Pull / Mosfet.Threshold, -0.5, 2.5);   // 1 is just enough for a bridge
        double bridge = Math.Clamp((pull - 1) / 0.6, 0, 1);

        // The silicon, and the two islands of the other type in it.
        ctx.DrawRectangle(p ? Paint.NTypeFill : Paint.PTypeFill, Paint.ThinOutlinePen, new Rect(left, surface, right - left, bottom - surface), 4, 4, Paint.ComponentShadow);
        foreach (double x in new[] { sourceX, drainX })
        {
            ctx.DrawRectangle(p ? Paint.PTypeFill : Paint.NTypeFill, Paint.BondPen, new RoundedRect(new Rect(x - 34, surface, 68, 44), 0, 0, 16, 16));
            ctx.DrawRectangle(Paint.ContactMetal, null, new Rect(x - 20, surface - 8, 40, 9), 1, 1);
        }
        if (bridge > 0)
            using (ctx.PushOpacity(bridge))
                ctx.DrawRectangle(p ? Paint.PTypeFill : Paint.NTypeFill, null, new Rect(channelLeft - 2, surface, channelRight - channelLeft + 4, 17));

        // The gate: a metal plate on a sheet of glass.
        ctx.DrawRectangle(Paint.GlassSheet, null, new Rect(channelLeft - 8, surface - 7, channelRight - channelLeft + 16, 7));
        ctx.DrawRectangle(Paint.ContactMetal, null, new Rect(channelLeft - 8, surface - 23, channelRight - channelLeft + 16, 16), 2, 2);
        Lead(ctx, 130, 0, 130, surface - 23);
        Lead(ctx, 0, 40, sourceX, 40);
        Lead(ctx, sourceX, 40, sourceX, surface - 8);
        Lead(ctx, 260, 40, drainX, 40);
        Lead(ctx, drainX, 40, drainX, surface - 8);
        int signs = (int)Math.Round(Math.Clamp(pull, 0, 2.5) * 3.2);
        for (int i = 0; i < signs; i++)
            Text(ctx, p ? "−" : "+", 130 + (i - (signs - 1) / 2.0) * 10, surface - 15, 11, Paint.InkBrush, flip);

        // The body's own charges are pushed down, away from the plate.
        for (int i = 0; i < 26; i++)
        {
            double x = left + 10 + (right - left - 20) * ((i % 13 + 0.5 * Scatter(i, 21)) / 13);
            double y = surface + 52 + 40 * Scatter(i, 22);
            if (x > channelLeft + 6 && x < channelRight - 6 && i % 2 == 0)
            {
                double rest = surface + 10 + 34 * Scatter(i, 23);
                y = Between(rest, rest + 42, Math.Max(0, pull) / 1.2);
            }
            Other(Tremble(new Point(x, y), i, charges.Time));
        }

        // The few carriers that wander in the body are pulled up under the plate, until they join the islands.
        for (int i = 0; i < 9; i++)
        {
            double t = Math.Clamp(pull * 1.15 - 0.3 * Scatter(i, 31), 0, 1);
            t = t * t * (3 - 2 * t);
            double x = Between(channelLeft - 20 + 116 * Scatter(i, 32), channelLeft + 6 + i * (channelRight - channelLeft - 12) / 8, t);
            Carrier(Tremble(new Point(x, Between(surface + 58 + 36 * Scatter(i, 33), surface + 6.5, t)), i + 60, charges.Time));
        }

        // The stream: from the source's contact, under the plate and up to the drain's. Without a bridge it is two pools.
        (double X, double Y)[] path = [(sourceX, surface + 5), (sourceX, surface + 22), (channelLeft + 2, surface + 9), (channelRight - 2, surface + 9), (drainX, surface + 22), (drainX, surface + 5)];
        double[] at = new double[path.Length];
        for (int i = 1; i < path.Length; i++) at[i] = at[i - 1] + Math.Sqrt(Math.Pow(path[i].X - path[i - 1].X, 2) + Math.Pow(path[i].Y - path[i - 1].Y, 2));
        double length = at[^1];
        // Drift is with the current. Electrons go against it, and an N-channel one's current goes from drain to source.
        double drift = p ? -charges.Drift : charges.Drift;
        for (int lane = 0; lane < 2; lane++)
            for (int i = 0; i < 16; i++)
            {
                double s = Wrap((i + 0.5 * lane) * length / 16 + drift, length);
                int k = 1;
                while (k < path.Length - 1 && at[k] < s) k++;
                double f = (s - at[k - 1]) / (at[k] - at[k - 1]);
                double x = Between(path[k - 1].X, path[k].X, f), y = Between(path[k - 1].Y, path[k].Y, f) + lane * 5 - 1;
                if (x > channelLeft && x < channelRight && (bridge <= 0 || lane == 1 && bridge < 0.6)) continue;
                Carrier(Tremble(new Point(x, y), i + 20 * lane, charges.Time));
            }
        for (int i = 0; i < 12; i++) // the pools in the islands
        {
            double x = (i % 2 == 0 ? sourceX : drainX) + 54 * (Scatter(i, 41) - 0.5);
            Carrier(Tremble(new Point(x, surface + 9 + 28 * Scatter(i, 42)), i + 90, charges.Time));
        }

        Letter(ctx, p ? "P" : "N", sourceX - 24, surface + 12, p, flip);
        Letter(ctx, p ? "P" : "N", drainX + 24, surface + 12, p, flip);
        Letter(ctx, p ? "N" : "P", left + 12, bottom - 12, !p, flip);
        TextCache.Draw(ctx, "Source", new Point(20, 28), 9.5, Paint.TextDimBrush, flip: flip);
        TextCache.Draw(ctx, "Drain", new Point(242, 28), 9.5, Paint.TextDimBrush, flip: flip);
        TextCache.Draw(ctx, "Gate", new Point(150, 14), 9.5, Paint.TextDimBrush, flip: flip);
    }
}
