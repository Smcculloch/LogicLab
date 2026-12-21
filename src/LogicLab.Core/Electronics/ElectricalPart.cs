using LogicLab.Core.Model;

namespace LogicLab.Core.Electronics;

/// <summary>A live measurement shown for a part, e.g. ("Current", "13.2 mA").</summary>
public readonly record struct Reading(string Name, string Value);

/// <summary>
/// Base for breadboard parts. They have electrical <see cref="Component.Terminals"/> instead of logic pins and take
/// part in the circuit solve: each describes itself to the <see cref="Stamper"/> as conductances and current
/// sources (its "stamp"), the network solves for every node voltage, then each part reads back its own currents.
/// </summary>
public abstract class ElectricalPart : Component
{
    protected ElectricalPart(string typeId) : base(typeId) { }

    /// <summary>Breadboard parts have no logic behaviour.</summary>
    public override void Evaluate() { }

    /// <summary>Set when the part is used outside its ratings (too much current, short circuit, ...).</summary>
    public string? Warning { get; protected set; }

    /// <summary>Live values for the properties panel, valid after the last solve.</summary>
    public virtual IEnumerable<Reading> Readings => [];

    /// <summary>True for parts whose behaviour depends on elapsed time (capacitors, microcontrollers).</summary>
    internal virtual bool IsDynamic => false;

    /// <summary>
    /// Adds this part's contribution to the circuit equations, linearised around the stamper's current guess
    /// of the node voltages. Called once per Newton iteration.
    /// </summary>
    internal abstract void Stamp(Stamper s);

    /// <summary>Time is about to advance by <paramref name="dt"/> seconds (only called for dynamic parts).</summary>
    internal virtual void BeginStep(double dt) { }

    /// <summary>
    /// The solve finished and <see cref="Pin.Voltage"/> holds the result. Work out currents, readings and warnings;
    /// commit any state (capacitor charge). <paramref name="dt"/> is 0 for a solve with time standing still.
    /// </summary>
    internal virtual void Accept(double dt) { }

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
    private readonly Dictionary<Pin, int> nodes;
    internal double[,] G = new double[0, 0];
    internal double[] I = [];
    internal double[] Guess = [];

    internal Stamper(Dictionary<Pin, int> nodes) => this.nodes = nodes;

    /// <summary>Time step in seconds; 0 when solving with time standing still.</summary>
    public double Dt { get; internal set; }

    /// <summary>Set by nonlinear parts when they had to limit a junction voltage, so the solve is not yet converged.</summary>
    internal bool Limited { get; set; }

    internal void Resize(int n)
    {
        if (G.GetLength(0) != n)
        {
            G = new double[n, n];
            I = new double[n];
        }
    }

    internal void Clear()
    {
        Array.Clear(G);
        Array.Clear(I);
        Limited = false;
    }

    public int Node(Pin terminal) => nodes.TryGetValue(terminal, out var n) ? n : -1;

    /// <summary>The voltage of a terminal in the current guess.</summary>
    public double V(Pin terminal) => Node(terminal) is var n and >= 0 ? Guess[n] : 0;

    /// <summary>A conductance <paramref name="g"/> (siemens, 1/Ω) between two terminals.</summary>
    public void Conductance(Pin a, Pin b, double g)
    {
        int na = Node(a), nb = Node(b);
        if (na >= 0) G[na, na] += g;
        if (nb >= 0) G[nb, nb] += g;
        if (na >= 0 && nb >= 0)
        {
            G[na, nb] -= g;
            G[nb, na] -= g;
        }
    }

    /// <summary>A current source inside the part that takes <paramref name="amps"/> out of node <paramref name="from"/> and pushes it into <paramref name="to"/>.</summary>
    public void Current(Pin from, Pin to, double amps)
    {
        int nf = Node(from), nt = Node(to);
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
        int r = Node(row), c = Node(column);
        if (r >= 0 && c >= 0) G[r, c] += g;
    }

    /// <summary>A current of <paramref name="amps"/> leaving <paramref name="row"/>'s node into the part (moved to the right-hand side).</summary>
    internal void Leaving(Pin row, double amps)
    {
        int r = Node(row);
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
