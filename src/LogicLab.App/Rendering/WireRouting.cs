using Avalonia;
using Avalonia.Media;
using LogicLab.Core.Model;

namespace LogicLab.App.Rendering;

public enum WireStyle { Curved, Orthogonal }

/// <summary>Everything the router needs to know about one end of a wire.</summary>
public readonly record struct WireEnd(Point Position, Point2 Direction, Rect2? OwnerBounds = null);

/// <summary>A routed wire: either a cubic Bezier or a polyline drawn with rounded corners.</summary>
public sealed class WirePath
{
    private const double CornerRadius = 8;

    private readonly double cornerRadius;

    private WirePath(Point[] points, bool bezier, double corner = CornerRadius)
    {
        Points = points;
        IsBezier = bezier;
        cornerRadius = corner;
    }

    /// <summary>Bezier: start, control 1, control 2, end. Otherwise: polyline vertices.</summary>
    public Point[] Points { get; }
    public bool IsBezier { get; }

    /// <summary>A single straight segment (a breadboard jumper wire).</summary>
    public static WirePath Straight(Point from, Point to) => new([from, to], false, JumperCornerRadius);

    /// <summary>A jumper wire bent at each of <paramref name="bends"/>, with the tight corners of bent solid wire.</summary>
    public static WirePath Jumper(Point from, IEnumerable<Point> bends, Point to) => new([from, .. bends, to], false, JumperCornerRadius);

    private const double JumperCornerRadius = 3;

    /// <summary>
    /// Routes from an output (<paramref name="from"/>) to an input (<paramref name="to"/>).
    /// <paramref name="lane"/> separates parallel wires that loop back around their components.
    /// </summary>
    public static WirePath Route(WireEnd from, WireEnd to, WireStyle style, int lane = 0)
    {
        if (IsBackward(from, to) && from.OwnerBounds is { } a && to.OwnerBounds is { } b)
            return LoopAround(from, to, a, b, lane);
        return style == WireStyle.Curved ? Curved(from, to) : Orthogonal(from, to);
    }

    /// <summary>A left-to-right connection whose target sits behind its source (feedback).</summary>
    private static bool IsBackward(WireEnd from, WireEnd to)
    {
        var (d0, d1) = (from.Direction, to.Direction);
        if (d0.X == 0 || d0.X != -d1.X) return false;
        double along = (to.Position.X - from.Position.X) * d0.X;
        return along < 0;
    }

    /// <summary>
    /// Leaves the output and re-enters the input from behind. When the two parts are stacked with a gap
    /// between them the wire runs through that gap (a carry chain, a cross-coupled latch); otherwise it
    /// goes around above or below both.
    /// </summary>
    private static WirePath LoopAround(WireEnd from, WireEnd to, Rect2 a, Rect2 b, int lane)
    {
        double k = 22 + lane * 8;
        double y;
        var (upper, lower) = a.Y <= b.Y ? (a, b) : (b, a);
        if (lower.Y - upper.Bottom >= 24)
        {
            // Wires crossing the gap in opposite directions get separate tracks so they don't overlap.
            bool downward = from.Position.Y < to.Position.Y;
            y = (upper.Bottom + lower.Y) / 2 + (downward ? -5 : 5);
            if (!downward) k += 12;
        }
        else
        {
            double top = Math.Min(a.Y, b.Y) - 22 - lane * 8;
            double bottom = Math.Max(a.Bottom, b.Bottom) + 22 + lane * 8;
            double pinsY = (from.Position.Y + to.Position.Y) / 2;
            y = pinsY - top < bottom - pinsY ? top : bottom;
        }

        var p0 = from.Position;
        var p1 = to.Position;
        double x0 = p0.X + from.Direction.X * k;
        double x1 = p1.X + to.Direction.X * k;
        return new WirePath([p0, new(x0, p0.Y), new(x0, y), new(x1, y), new(x1, p1.Y), p1], false);
    }

    private static WirePath Curved(WireEnd from, WireEnd to)
    {
        var (p0, d0, p1, d1) = (from.Position, from.Direction, to.Position, to.Direction);
        var delta = p1 - p0;
        double dist = Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
        double k = Math.Clamp(dist * 0.45, 18, 140);
        double along = delta.X * d0.X + delta.Y * d0.Y;
        if (along < 0) k = Math.Min(k + -along * 0.35, 220);
        return new WirePath([p0, new(p0.X + d0.X * k, p0.Y + d0.Y * k), new(p1.X + d1.X * k, p1.Y + d1.Y * k), p1], true);
    }

    private static WirePath Orthogonal(WireEnd from, WireEnd to)
    {
        const double stub = 14;
        var (p0, d0, p1, d1) = (from.Position, from.Direction, to.Position, to.Direction);
        var a = new Point(p0.X + d0.X * stub, p0.Y + d0.Y * stub);
        var b = new Point(p1.X + d1.X * stub, p1.Y + d1.Y * stub);
        var pts = new List<Point> { p0 };
        bool h0 = d0.X != 0, h1 = d1.X != 0;

        if (h0 && h1)
        {
            bool facing = d0.X == -d1.X && (b.X - a.X) * d0.X >= 0;
            if (facing)
            {
                double mx = Math.Round((p0.X + p1.X) / 20) * 10;
                pts.Add(new Point(mx, p0.Y));
                pts.Add(new Point(mx, p1.Y));
            }
            else
            {
                double my = Math.Abs(a.Y - b.Y) < 1 ? a.Y + 30 : (a.Y + b.Y) / 2;
                pts.AddRange([a, new Point(a.X, my), new Point(b.X, my), b]);
            }
        }
        else if (!h0 && !h1)
        {
            bool facing = d0.Y == -d1.Y && (b.Y - a.Y) * d0.Y >= 0;
            if (facing)
            {
                double my = Math.Round((p0.Y + p1.Y) / 20) * 10;
                pts.Add(new Point(p0.X, my));
                pts.Add(new Point(p1.X, my));
            }
            else
            {
                double mx = Math.Abs(a.X - b.X) < 1 ? a.X + 30 : (a.X + b.X) / 2;
                pts.AddRange([a, new Point(mx, a.Y), new Point(mx, b.Y), b]);
            }
        }
        else if (h0)
        {
            pts.AddRange([a, new Point(b.X, a.Y), b]);
        }
        else
        {
            pts.AddRange([a, new Point(a.X, b.Y), b]);
        }
        pts.Add(p1);
        return new WirePath(Simplify(pts), false);
    }

    /// <summary>Drops repeated and collinear vertices so corners can be rounded cleanly.</summary>
    private static Point[] Simplify(List<Point> pts)
    {
        var result = new List<Point>();
        foreach (var p in pts)
        {
            if (result.Count > 0 && Near(result[^1], p)) continue;
            if (result.Count >= 2)
            {
                var (a, b) = (result[^2], result[^1]);
                bool collinear = (Math.Abs(a.X - b.X) < 0.01 && Math.Abs(b.X - p.X) < 0.01)
                                 || (Math.Abs(a.Y - b.Y) < 0.01 && Math.Abs(b.Y - p.Y) < 0.01);
                if (collinear) result.RemoveAt(result.Count - 1);
            }
            result.Add(p);
        }
        return result.ToArray();
    }

    private static bool Near(Point a, Point b) => Math.Abs(a.X - b.X) < 0.01 && Math.Abs(a.Y - b.Y) < 0.01;

    public StreamGeometry ToGeometry()
    {
        var geo = new StreamGeometry();
        using var sc = geo.Open();
        sc.BeginFigure(Points[0], false);
        if (IsBezier)
        {
            sc.CubicBezierTo(Points[1], Points[2], Points[3]);
        }
        else
        {
            for (int i = 1; i < Points.Length - 1; i++)
            {
                var (prev, corner, next) = (Points[i - 1], Points[i], Points[i + 1]);
                double r = Math.Min(cornerRadius, Math.Min(Distance(prev, corner), Distance(corner, next)) / 2);
                sc.LineTo(Toward(corner, prev, r));
                sc.QuadraticBezierTo(corner, Toward(corner, next, r));
            }
            sc.LineTo(Points[^1]);
        }
        sc.EndFigure(false);
        return geo;
    }

    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static Point Toward(Point from, Point to, double distance)
    {
        double d = Distance(from, to);
        return d < 1e-6 ? from : new Point(from.X + (to.X - from.X) * distance / d, from.Y + (to.Y - from.Y) * distance / d);
    }

    /// <summary>Approximates the path as a polyline for hit testing.</summary>
    public IEnumerable<Point> Sample(int segments = 28)
    {
        if (!IsBezier)
        {
            foreach (var p in Points) yield return p;
            yield break;
        }
        var (a, b, c, d) = (Points[0], Points[1], Points[2], Points[3]);
        for (int i = 0; i <= segments; i++)
        {
            double t = (double)i / segments, u = 1 - t;
            yield return a * (u * u * u) + b * (3 * u * u * t) + c * (3 * u * t * t) + d * (t * t * t);
        }
    }

    public double DistanceTo(Point p)
    {
        double best = double.MaxValue;
        Point? prev = null;
        foreach (var q in Sample())
        {
            if (prev is { } s) best = Math.Min(best, SegmentDistance(p, s, q));
            prev = q;
        }
        return best;
    }

    /// <summary>Axis-aligned box around the whole path, for culling.</summary>
    public Rect2 Bounds
    {
        get
        {
            double l = Points.Min(p => p.X), t = Points.Min(p => p.Y);
            return new Rect2(l, t, Points.Max(p => p.X) - l, Points.Max(p => p.Y) - t);
        }
    }

    private static double SegmentDistance(Point p, Point a, Point b)
    {
        var ab = b - a;
        double len2 = ab.X * ab.X + ab.Y * ab.Y;
        double t = len2 == 0 ? 0 : Math.Clamp(((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y) / len2, 0, 1);
        var proj = a + ab * t;
        var d = p - proj;
        return Math.Sqrt(d.X * d.X + d.Y * d.Y);
    }
}
