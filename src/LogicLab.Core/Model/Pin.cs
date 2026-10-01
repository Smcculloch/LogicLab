namespace LogicLab.Core.Model;

public enum PinKind { Input, Output }

/// <summary>A single-bit connection point on a component.</summary>
public sealed class Pin
{
    internal readonly List<Wire> wires = [];

    internal Pin(Component owner, PinKind kind, int index, string name, double localX, double localY, PinSide side, bool isClock)
    {
        Owner = owner;
        Kind = kind;
        Index = index;
        Name = name;
        LocalX = localX;
        LocalY = localY;
        Side = side;
        IsClock = isClock;
    }

    public Component Owner { get; }
    public PinKind Kind { get; }
    public int Index { get; }
    public string Name { get; }
    public double LocalX { get; }
    public double LocalY { get; }
    public PinSide Side { get; }
    public bool IsClock { get; }

    /// <summary>Current logic level. For inputs this mirrors the driving output.</summary>
    public bool Value { get; internal set; }

    /// <summary>Output value computed by the last evaluation, committed by the simulator.</summary>
    internal bool Next { get; set; }

    public IReadOnlyList<Wire> Wires => wires;
    public bool IsConnected => wires.Count > 0;

    public Point2 WorldPosition => Owner.LocalToWorld(LocalX, LocalY);
    public PinSide WorldSide => Owner.RotateSide(Side);

    public override string ToString() => $"{Owner.TypeId}.{Name}";
}
