using LogicLab.Core.Model;

namespace LogicLab.Core.Electronics;

/// <summary>A live measurement shown for a part, e.g. ("Current", "13.2 mA").</summary>
public readonly record struct Reading(string Name, string Value);

/// <summary>
/// One leg of a part drawn as the real thing: where it pokes into the breadboard (in the part's local frame), and the
/// terminal it belongs to. A push button has four legs but two terminals; a leg with no terminal is a dummy pin.
/// </summary>
public readonly record struct Leg(Point2 Local, Pin? Terminal, string Name);

/// <summary>
/// Base for breadboard parts. They have electrical <see cref="Component.Terminals"/> instead of logic pins and take
/// part in the circuit solve: each describes itself to the <see cref="Stamper"/> as conductances and current
/// sources (its "stamp"), the network solves for every node voltage, then each part reads back its own currents.
/// <para>
/// In a breadboard project (<see cref="CircuitStyle.Breadboard"/>) a part is <see cref="IsPhysical"/>: it takes its
/// real shape at real size (one breadboard hole, 0.1 inch, is 10 units) and its <see cref="Legs"/> plug into the holes
/// they sit on.
/// </para>
/// </summary>
public abstract class ElectricalPart : Component
{
    /// <summary>Distance between breadboard holes (0.1 inch) in world units; also the canvas snap.</summary>
    public const double Pitch = 10;

    private static readonly PropertyDescriptor SpacingProperty =
        new("Spacing", "Lead spacing (holes)", PropertyKind.Integer)
        {
            Min = 1,
            Max = 20,
            Hint = "How many holes apart the two legs go. Bend the leads to reach further.",
        };

    private static readonly PropertyDescriptor OffsetProperty =
        new("Offset", "Lead offset (holes)", PropertyKind.Integer)
        {
            Min = -5,
            Max = 5,
            Hint = "How many holes to the side the second leg goes, for a part plugged in at a slant. 0 keeps the legs in line.",
        };

    private string? warning;
    private int? spacing;
    private int offset;

    protected ElectricalPart(string typeId) : base(typeId) { }

    /// <summary>Breadboard parts have no logic behaviour.</summary>
    public override void Evaluate() { }

    /// <summary>Set when the part is used outside its ratings (too much current, short circuit, ...) or badly plugged in.</summary>
    public string? Warning
    {
        get => PlugWarning ?? warning;
        protected set => warning = value;
    }

    /// <summary>A problem with how the part sits in the breadboard, found when the network is built.</summary>
    internal string? PlugWarning { get; set; }

    // ---- Physical shape ---------------------------------------------------------------------

    /// <summary>True in a breadboard project: drawn as the real part, with legs that plug into holes.</summary>
    public bool IsPhysical { get; private set; }

    /// <summary>True when the legs plug into breadboard holes (false for parts off the board, such as the battery).</summary>
    public virtual bool PlugsIn => IsPhysical;

    /// <summary>Default lead spacing in holes for a two-legged part with bendable leads, or 0 when it is fixed.</summary>
    protected virtual int DefaultLeadSpacing => 0;

    /// <summary>How many holes apart the legs are (two-legged parts with bendable leads).</summary>
    public int LeadSpacing => spacing ?? DefaultLeadSpacing;

    /// <summary>
    /// How many holes to the side of the first leg the second one goes (two-legged parts with bendable leads), so a
    /// part can lean across the board as on a real build. The body stays midway between the legs.
    /// </summary>
    public int LeadOffset => offset;

    /// <summary>Where the legs go. By default one leg per terminal, at the terminal.</summary>
    public virtual IReadOnlyList<Leg> Legs => Terminals.Select(t => new Leg(new(t.LocalX, t.LocalY), t, t.Name)).ToArray();

    /// <summary>The solid body of the physical part in its local frame (clicks on it select the part).</summary>
    protected virtual Rect2 PhysicalBody => new(0, 0, Width, Height);

    /// <summary>The physical part's body in its local frame, for drawing.</summary>
    public Rect2 Body => PhysicalBody;

    internal override void ApplyStyle(CircuitStyle style)
    {
        bool physical = style == CircuitStyle.Breadboard;
        if (physical == IsPhysical) return;
        IsPhysical = physical;
        PlugWarning = null;
        LayOut();
    }

    /// <summary>Sets <see cref="Component.Width"/>, <see cref="Component.Height"/> and terminal positions for the current style.</summary>
    protected virtual void LayOut() { }

    /// <summary>
    /// The usual shape of a part with two bendable leads lying flat on the board: legs <see cref="LeadSpacing"/>
    /// holes apart along y = 10, with a hole's margin at each end for the body to overhang. A <see cref="LeadOffset"/>
    /// moves the second leg that many holes down (or up), and the part grows to hold it; bodies are drawn centred on
    /// the part, midway between the legs.
    /// </summary>
    protected void LayOutTwoLeads(double height = 2 * Pitch)
    {
        Width = (LeadSpacing + 2) * Pitch;
        Height = height + Math.Abs(offset) * Pitch;
        double y = Math.Round(height / 2 / Pitch) * Pitch + Math.Max(-offset, 0) * Pitch;
        PlacePin(Terminals[0], Pitch, y, PinSide.Left);
        PlacePin(Terminals[1], Width - Pitch, y + offset * Pitch, PinSide.Right);
    }

    public override bool HitTest(Point2 local)
    {
        if (!IsPhysical || !PlugsIn) return true;
        if (PhysicalBody.Inflate(1.5).Contains(local)) return true;
        // The leads: from each leg to the nearest point of the body.
        var body = PhysicalBody;
        foreach (var leg in Legs)
        {
            var near = new Point2(Math.Clamp(leg.Local.X, body.X, body.Right), Math.Clamp(leg.Local.Y, body.Y, body.Bottom));
            if (DistanceToSegment(local, leg.Local, near) < 3.5) return true;
        }
        return false;
    }

    private static double DistanceToSegment(Point2 p, Point2 a, Point2 b)
    {
        var ab = b - a;
        double lengthSquared = ab.X * ab.X + ab.Y * ab.Y;
        double t = lengthSquared == 0 ? 0 : Math.Clamp(((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y) / lengthSquared, 0, 1);
        return (p - (a + ab * t)).Length;
    }

    public override IEnumerable<PropertyDescriptor> GetProperties()
    {
        foreach (var p in base.GetProperties()) yield return p;
        if (IsPhysical && DefaultLeadSpacing > 0)
        {
            yield return SpacingProperty;
            yield return OffsetProperty;
        }
    }

    public override string GetProperty(string name) =>
        name == SpacingProperty.Name ? LeadSpacing.ToString(System.Globalization.CultureInfo.InvariantCulture)
        : name == OffsetProperty.Name ? offset.ToString(System.Globalization.CultureInfo.InvariantCulture)
        : base.GetProperty(name);

    public override void SetProperty(string name, string value)
    {
        if (name == SpacingProperty.Name)
        {
            spacing = ParseInt(value, LeadSpacing, (int)SpacingProperty.Min, (int)SpacingProperty.Max);
            LayOut();
        }
        else if (name == OffsetProperty.Name)
        {
            offset = ParseInt(value, offset, (int)OffsetProperty.Min, (int)OffsetProperty.Max);
            LayOut();
        }
        else
        {
            base.SetProperty(name, value);
        }
    }

    /// <summary>Live values for the properties panel, valid after the last solve.</summary>
    public virtual IEnumerable<Reading> Readings => [];

    /// <summary>True for parts whose behaviour depends on elapsed time (capacitors, microcontrollers).</summary>
    internal virtual bool IsDynamic => false;

    /// <summary>
    /// The longest time step this part can follow. The network lengthens its steps while nothing changes fast, up to
    /// this (a microcontroller, whose pins change at step boundaries, keeps them short).
    /// </summary>
    internal virtual double MaxTimeStep => double.PositiveInfinity;

    /// <summary>
    /// The longest step this part can follow just now, which may be shorter than the network would ever choose: a serial
    /// line while bits go by.
    /// </summary>
    internal virtual double StepLimitNow => double.PositiveInfinity;

    /// <summary>The network has been worked out: terminals with the same <see cref="Pin.NetworkNode"/> are joined.</summary>
    internal virtual void NetworkBuilt(IReadOnlyList<ElectricalPart> parts) { }

    /// <summary>How far this part's stored state moved in the last step, in volts (a capacitor's charge): the network
    /// keeps this small by choosing the step length.</summary>
    internal virtual double LastStepChange => 0;

    /// <summary>
    /// Adds this part's contribution to the circuit equations, linearised around the stamper's current guess
    /// of the node voltages. Called once per Newton iteration.
    /// </summary>
    internal abstract void Stamp(Stamper s);

    /// <summary>Time is about to advance by <paramref name="dt"/> seconds (only called for dynamic parts).</summary>
    internal virtual void BeginStep(double dt) { }

    /// <summary>True for parts with digital logic inside (logic chips, the 555's flip-flop): see <see cref="UpdateLogic"/>.</summary>
    internal virtual bool HasLogic => false;

    /// <summary>
    /// True for parts whose current is not proportional to their voltage (junctions): the network then iterates
    /// (Newton-Raphson) until they agree with the voltages.
    /// </summary>
    internal virtual bool IsNonlinear => false;

    /// <summary>
    /// Called after each solve, with <see cref="Pin.Voltage"/> up to date: read the input levels, work out the outputs
    /// and return true if any output's drive changed, so the circuit must be solved again. With
    /// <paramref name="oneOutput"/> set, change at most one output (the network does this to break a race between two
    /// outputs that keep flipping each other, as the logic simulator does).
    /// </summary>
    internal virtual bool UpdateLogic(bool oneOutput) => false;

    /// <summary>Set by the network when this part's outputs were still changing after many rounds: a loop that never settles.</summary>
    internal bool Unsettled { get; set; }

    /// <summary>
    /// The solve finished and <see cref="Pin.Voltage"/> holds the result. Work out currents, readings and warnings;
    /// commit any state (capacitor charge). <paramref name="dt"/> is 0 for a solve with time standing still.
    /// </summary>
    internal virtual void Accept(double dt) { }

    /// <summary>
    /// Called after <see cref="Accept"/> when time has passed: a part used beyond its ratings suffers for it, and with
    /// <paramref name="canBurnOut"/> set it may break.
    /// </summary>
    internal virtual void Wear(double dt, bool canBurnOut) { }

    /// <summary>Discharges capacitors, restarts microcontrollers (Simulation ▸ Reset).</summary>
    public override void Reset() => Warning = null;

    /// <summary>Voltage across two terminals.</summary>
    protected static double Across(Pin a, Pin b) => a.Voltage - b.Voltage;
}

/// <summary>
/// Assembles the nodal equations G·v = i for one Newton iteration. Each node is a group of terminals joined by
/// wires; ground (node -1) is the reference at 0 V and has no equation of its own.
/// </summary>
public sealed class Stamper
{
    internal readonly SparseSolver Matrix = new();
    internal double[] I = [];
    internal double[] Guess = [];

    /// <summary>Time step in seconds; 0 when solving with time standing still.</summary>
    public double Dt { get; internal set; }

    /// <summary>
    /// Set by nonlinear parts when they had to limit a junction voltage, and by piecewise-linear parts when they switched
    /// piece, so the solve is not yet converged.
    /// </summary>
    internal bool Limited { get; set; }

    /// <summary>Starts a new topology of <paramref name="n"/> nodes.</summary>
    internal void Resize(int n)
    {
        Matrix.Reset(n);
        I = new double[n];
    }

    internal void Clear()
    {
        Matrix.Clear();
        Array.Clear(I);
        Limited = false;
    }

    public static int Node(Pin terminal) => terminal.NetworkNode;

    /// <summary>The voltage of a terminal in the current guess.</summary>
    public double V(Pin terminal) => terminal.NetworkNode is var n and >= 0 ? Guess[n] : 0;

    /// <summary>A conductance <paramref name="g"/> (siemens, 1/Ω) between two terminals.</summary>
    public void Conductance(Pin a, Pin b, double g)
    {
        int na = a.NetworkNode, nb = b.NetworkNode;
        if (na >= 0) Matrix.Add(na, na, g);
        if (nb >= 0) Matrix.Add(nb, nb, g);
        if (na >= 0 && nb >= 0)
        {
            Matrix.Add(na, nb, -g);
            Matrix.Add(nb, na, -g);
        }
    }

    /// <summary>A current source inside the part that takes <paramref name="amps"/> out of node <paramref name="from"/> and pushes it into <paramref name="to"/>.</summary>
    public void Current(Pin from, Pin to, double amps)
    {
        int nf = from.NetworkNode, nt = to.NetworkNode;
        if (nf >= 0) I[nf] -= amps;
        if (nt >= 0) I[nt] += amps;
    }

    /// <summary>
    /// Stamps a two-terminal nonlinear element (a diode junction) linearised at voltage <paramref name="v0"/>, where it
    /// carries <paramref name="i0"/> from <paramref name="a"/> to <paramref name="b"/> with slope <paramref name="g"/> = dI/dV.
    /// </summary>
    public void Junction(Pin a, Pin b, double v0, double i0, double g)
    {
        Conductance(a, b, g);
        Current(a, b, i0 - g * v0);
    }

    /// <summary>Adds <paramref name="g"/> to the equation of <paramref name="row"/> for the voltage of <paramref name="column"/>.</summary>
    internal void Add(Pin row, Pin column, double g)
    {
        int r = row.NetworkNode, c = column.NetworkNode;
        if (r >= 0 && c >= 0) Matrix.Add(r, c, g);
    }

    /// <summary>A current of <paramref name="amps"/> leaving <paramref name="row"/>'s node into the part (moved to the right-hand side).</summary>
    internal void Leaving(Pin row, double amps)
    {
        int r = row.NetworkNode;
        if (r >= 0) I[r] -= amps;
    }
}

/// <summary>Shared maths for semiconductor junctions.</summary>
internal static class Junctions
{
    public const double ThermalVoltage = 0.025852; // kT/q at 27 °C

    /// <summary>e^x that grows linearly past x = 80 instead of overflowing.</summary>
    public static double Exp(double x) => x > 80 ? Math.Exp(80) * (1 + x - 80) : Math.Exp(x);

    /// <summary>The junction voltage above which Newton steps are limited (SPICE's vcrit).</summary>
    public static double Critical(double saturation, double nvt) => nvt * Math.Log(nvt / (Math.Sqrt(2) * saturation));

    /// <summary>
    /// SPICE's pnjlim: stops a Newton iteration from jumping a forward-biased junction so far up the exponential
    /// that the next guess overflows. Returns the voltage to use and reports whether it had to limit.
    /// </summary>
    public static double Limit(double vNew, double vOld, double nvt, double vCrit, ref bool limited)
    {
        if (vNew > vCrit && Math.Abs(vNew - vOld) > 2 * nvt)
        {
            limited = true;
            if (vOld > 0)
            {
                double arg = 1 + (vNew - vOld) / nvt;
                return arg > 0 ? vOld + nvt * Math.Log(arg) : vCrit;
            }
            return nvt * Math.Log(vNew / nvt);
        }
        return vNew;
    }
}
