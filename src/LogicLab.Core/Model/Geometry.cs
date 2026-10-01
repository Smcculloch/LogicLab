namespace LogicLab.Core.Model;

public readonly record struct Point2(double X, double Y)
{
    public static Point2 operator +(Point2 a, Point2 b) => new(a.X + b.X, a.Y + b.Y);
    public static Point2 operator -(Point2 a, Point2 b) => new(a.X - b.X, a.Y - b.Y);
    public static Point2 operator *(Point2 a, double k) => new(a.X * k, a.Y * k);

    public double Length => Math.Sqrt(X * X + Y * Y);
}

public readonly record struct Rect2(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public Point2 Center => new(X + Width / 2, Y + Height / 2);

    public bool Contains(Point2 p) => p.X >= X && p.X <= Right && p.Y >= Y && p.Y <= Bottom;

    public bool Intersects(Rect2 o) => o.X <= Right && o.Right >= X && o.Y <= Bottom && o.Bottom >= Y;

    public Rect2 Inflate(double d) => new(X - d, Y - d, Width + 2 * d, Height + 2 * d);

    public static Rect2 FromPoints(Point2 a, Point2 b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
}

/// <summary>Side of a component a pin sits on. Order matters: rotating clockwise adds one.</summary>
public enum PinSide { Left, Top, Right, Bottom }

public static class PinSideExtensions
{
    /// <summary>Unit vector pointing out of the component on this side.</summary>
    public static Point2 Outward(this PinSide side) => side switch
    {
        PinSide.Left => new(-1, 0),
        PinSide.Top => new(0, -1),
        PinSide.Right => new(1, 0),
        _ => new(0, 1),
    };
}
