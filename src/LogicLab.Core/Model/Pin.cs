namespace LogicLab.Core.Model;

/// <summary>
/// <see cref="Input"/> and <see cref="Output"/> pins carry one logic bit, driven from output to input.
/// <see cref="Terminal"/> pins belong to breadboard parts: they have no direction, any number of wires may meet at
/// one, and they carry a voltage worked out by the electrical solver rather than a bit.
/// </summary>
public enum PinKind { Input, Output, Terminal }

/// <summary>A connection point on a component: a single-bit logic pin or an electrical terminal.</summary>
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
    public double LocalX { get; internal set; }
    public double LocalY { get; internal set; }
    public PinSide Side { get; internal set; }
    public bool IsClock { get; }

    /// <summary>Current logic level. For inputs this mirrors the driving output.</summary>
    public bool Value { get; internal set; }

    /// <summary>Voltage relative to ground (or the battery's negative terminal), for <see cref="PinKind.Terminal"/> pins.</summary>
    public double Voltage { get; internal set; }

    public bool IsTerminal => Kind == PinKind.Terminal;

    /// <summary>Output value computed by the last evaluation, committed by the simulator.</summary>
    internal bool Next { get; set; }

    public IReadOnlyList<Wire> Wires => wires;
    public bool IsConnected => wires.Count > 0;

    /// <summary>
    /// For a terminal: joined to another part's terminal, by wires or through a breadboard's strip. Kept up to date by
    /// the electrical network; false until a simulator has solved the circuit.
    /// </summary>
    public bool IsJoined { get; internal set; }

    /// <summary>For a terminal: its node in the electrical network's equations, or −1 for the reference (0 V).</summary>
    internal int NetworkNode { get; set; } = -1;

    public Point2 WorldPosition => Owner.LocalToWorld(LocalX, LocalY);
    public PinSide WorldSide => Owner.RotateSide(Side);

    public override string ToString() => $"{Owner.TypeId}.{Name}";
}
