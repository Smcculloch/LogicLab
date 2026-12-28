using LogicLab.Core.Model;

namespace LogicLab.Core.Electronics;

/// <summary>
/// What the picture of a part's inside shows: how far the charges have drifted, and how strongly a voltage pulls at them.
/// It is a cartoon worked by the circuit, not a simulation of silicon: the drift follows the current, and the gathering of
/// charges, which takes a real transistor less than a billionth of a second, is slowed down until it can be seen.
/// </summary>
public sealed class ChargePicture
{
    /// <summary>The time the gathering takes, in seconds.</summary>
    private const double Gathering = 0.18;

    /// <summary>How fast charges drift at a large current, in units a second, and the current that gives half of that.</summary>
    private const double TopSpeed = 90, HalfSpeedCurrent = 2e-3;

    /// <summary>How far charges have drifted, in the direction of the current (electrons go the other way).</summary>
    public double Drift { get; private set; }

    /// <summary>The voltage that acts, on whatever scale the part uses, as far as the charges have followed it.</summary>
    public double Pull { get; private set; }

    /// <summary>Seconds since the start, for the trembling of charges that go nowhere.</summary>
    public double Time { get; private set; }

    /// <summary>With time standing still the charges are at once where they belong.</summary>
    internal void Step(double dt, double amps, double pull)
    {
        if (dt <= 0)
        {
            if (Time == 0) Pull = pull;
            return;
        }
        Time += dt;
        Pull += (pull - Pull) * (1 - Math.Exp(-dt / Gathering));
        Drift += TopSpeed * dt * amps / (Math.Abs(amps) + HalfSpeedCurrent);
    }

    internal void Reset() => Drift = Pull = Time = 0;
}

/// <summary>A part that can be drawn as what goes on inside it, instead of as its symbol (schematic projects only).</summary>
public interface IInsideView
{
    bool ShowsInside { get; }
    ChargePicture Charges { get; }
}

/// <summary>The "Show" property of the parts with an <see cref="IInsideView"/>.</summary>
internal static class InsideProperty
{
    private const string Symbol = "Symbol", Inside = "Inside";

    public static readonly PropertyDescriptor Descriptor = new("Show", "Show as", PropertyKind.Choice)
    {
        Choices = [Symbol, Inside],
        Hint = "Inside: a picture of the silicon, with its electrons and holes, that follows the circuit.",
    };

    public static string Format(bool inside) => inside ? Inside : Symbol;
    public static bool Parse(string value) => value == Inside;
}

/// <summary>
/// A MOSFET, the transistor that chips are made of (level 1 model: threshold, resistive and saturated regions, and the body
/// diode of a discrete one). The gate is a plate that touches nothing, so no current flows into it: the voltage between
/// gate and source alone decides. An N-channel one conducts while its gate is high, a P-channel one while it is low.
/// </summary>
public sealed class Mosfet : ElectricalPart, IInsideView
{
    /// <summary>Volts between gate and source at which it begins to conduct. Real ones vary: 0.8 to 3 V for a 2N7000.</summary>
    public const double Threshold = 2;

    private const double MaxCurrent = 0.2;
    private const double ChannelLengthModulation = 0.01;
    private const double BodySaturation = 1e-13;

    private double lastBody;
    private bool showsInside;

    public Mosfet(bool pChannel) : base(pChannel ? "PMOS" : "NMOS")
    {
        IsPChannel = pChannel;
        AddTerminal("G", 0, 30, PinSide.Left);
        AddTerminal("D", 40, 0, PinSide.Top);
        AddTerminal("S", 40, 60, PinSide.Bottom);
        LayOut();
    }

    public bool IsPChannel { get; }
    public string Model => IsPChannel ? "BS250" : "2N7000";

    public Pin Gate => Terminals[0];
    public Pin Drain => Terminals[1];
    public Pin Source => Terminals[2];

    /// <summary>Current through the channel, from drain to source (negative in a conducting P-channel one).</summary>
    public double DrainCurrent { get; private set; }

    /// <summary>True when there is a channel, whether or not anything flows through it.</summary>
    public bool IsOn => Pull > Threshold;

    /// <summary>Gate to source, with the sign that makes a larger number mean "more on".</summary>
    public double Pull => Sign * Across(Gate, Source);

    /// <summary>How well a channel conducts per volt above the threshold (A/V²): about 2 Ω and 4 Ω at 5 V. Holes move more slowly.</summary>
    private double Strength => IsPChannel ? 0.08 : 0.16;

    private double Sign => IsPChannel ? -1 : 1;

    // ---- Shape ------------------------------------------------------------------------------

    public ChargePicture Charges { get; } = new();

    public bool ShowsInside
    {
        get => showsInside && !IsPhysical;
        set
        {
            showsInside = value;
            LayOut();
        }
    }

    // On a breadboard: TO-92 from above, flat face to the front, legs source, gate, drain from the left (the 2N7000's order).
    protected override void LayOut()
    {
        if (IsPhysical)
        {
            Width = 40;
            Height = 20;
            PlacePin(Source, 10, 10, PinSide.Bottom);
            PlacePin(Gate, 20, 10, PinSide.Bottom);
            PlacePin(Drain, 30, 10, PinSide.Bottom);
        }
        else if (showsInside)
        {
            Width = 260;
            Height = 170;
            PlacePin(Source, 0, 40, PinSide.Left);
            PlacePin(Gate, 130, 0, PinSide.Top);
            PlacePin(Drain, 260, 40, PinSide.Right);
        }
        else
        {
            // The source goes towards the supply it belongs to: − for N, + for P, so a P-channel one has it at the top.
            Width = 60;
            Height = 60;
            PlacePin(Gate, 0, 30, PinSide.Left);
            PlacePin(Drain, 40, IsPChannel ? 60 : 0, IsPChannel ? PinSide.Bottom : PinSide.Top);
            PlacePin(Source, 40, IsPChannel ? 0 : 60, IsPChannel ? PinSide.Top : PinSide.Bottom);
        }
    }

    protected override Rect2 PhysicalBody => new(9, 1, 22, 14);

    // ---- Behaviour --------------------------------------------------------------------------

    internal override bool IsNonlinear => true;
    internal override bool IsDynamic => ShowsInside;

    // As with the other transistors: a circuit that flips itself over needs short steps for Newton to land.
    internal override double MaxTimeStep => ElectricalNetwork.MaxStep;

    internal override void Stamp(Stamper s)
    {
        double p = Sign;
        double vg = p * s.V(Gate), vd = p * s.V(Drain), vs = p * s.V(Source);

        // The channel is symmetrical: whichever end is lower (for N) acts as the source.
        bool swapped = vd < vs;
        var (drain, source) = swapped ? (Source, Drain) : (Drain, Source);
        if (swapped) (vd, vs) = (vs, vd);
        var (current, gm, gds) = Channel(vg - vs, vd - vs);
        double rest = p * (current - gm * (vg - vs) - gds * (vd - vs));
        s.Add(drain, Gate, gm);
        s.Add(drain, drain, gds);
        s.Add(drain, source, -gm - gds);
        s.Leaving(drain, rest);
        s.Add(source, Gate, -gm);
        s.Add(source, drain, -gds);
        s.Add(source, source, gm + gds);
        s.Leaving(source, -rest);

        // The body diode conducts when the drain goes past the source the wrong way.
        var (anode, cathode) = IsPChannel ? (Drain, Source) : (Source, Drain);
        const double slope = Junctions.ThermalVoltage;
        bool limited = false;
        double v = Junctions.Limit(s.V(anode) - s.V(cathode), lastBody, slope, Junctions.Critical(BodySaturation, slope), ref limited);
        s.Limited |= limited;
        lastBody = v;
        double e = Junctions.Exp(v / slope);
        s.Junction(anode, cathode, v, BodySaturation * (e - 1), BodySaturation * e / slope);
    }

    /// <summary>The channel's current for vgs and vds ≥ 0 in the N-channel frame, and its slopes.</summary>
    private (double Current, double Gm, double Gds) Channel(double vgs, double vds)
    {
        double over = vgs - Threshold, k = Strength;
        if (over <= 0) return (0, 0, 0);
        double stretch = 1 + ChannelLengthModulation * vds;
        if (vds < over)
        {
            double shape = over * vds - vds * vds / 2;
            return (k * shape * stretch, k * vds * stretch, k * ((over - vds) * stretch + shape * ChannelLengthModulation));
        }
        double half = k * over * over / 2;
        return (half * stretch, k * over * stretch, half * ChannelLengthModulation);
    }

    internal override void Accept(double dt)
    {
        double p = Sign, vds = p * Across(Drain, Source);
        double channel = vds >= 0 ? Channel(p * Across(Gate, Source), vds).Current : -Channel(p * Across(Gate, Drain), -vds).Current;
        double body = BodySaturation * (Junctions.Exp(-vds / Junctions.ThermalVoltage) - 1);
        DrainCurrent = p * (channel - body);
        Charges.Step(dt, DrainCurrent, Pull);
        Warning = !Gate.IsJoined && (Drain.IsJoined || Source.IsJoined)
            ? "The gate is not connected. It touches nothing inside either, so on a real one it keeps whatever charge it picks up, and the transistor may be on or off. Join it to something that is always high or low."
            : Math.Abs(DrainCurrent) > MaxCurrent
                ? $"{Units.Format(Math.Abs(DrainCurrent), "A")} through the channel, more than the ~0.2 A this small transistor can handle. Put a resistor in its path."
                : null;
    }

    public override void Reset()
    {
        base.Reset();
        lastBody = 0;
        Charges.Reset();
    }

    public override IEnumerable<Reading> Readings =>
    [
        new("State", IsOn ? "On" : "Off"),
        new(IsPChannel ? "Gate below source" : "Gate above source", Units.Format(Pull, "V")),
        new("Current", Units.Format(Math.Abs(DrainCurrent), "A")),
        new("Drain to source", Units.Format(Math.Abs(Across(Drain, Source)), "V")),
    ];

    public override IEnumerable<PropertyDescriptor> GetProperties()
    {
        foreach (var p in base.GetProperties()) yield return p;
        if (!IsPhysical) yield return InsideProperty.Descriptor;
    }

    public override string GetProperty(string name) =>
        name == InsideProperty.Descriptor.Name ? InsideProperty.Format(showsInside) : base.GetProperty(name);

    public override void SetProperty(string name, string value)
    {
        if (name == InsideProperty.Descriptor.Name) ShowsInside = InsideProperty.Parse(value);
        else base.SetProperty(name, value);
    }
}

/// <summary>
/// A cube of one material, a centimetre each way, with a contact on two opposite sides: copper, glass, or silicon that is
/// pure or has a little of something else in it. Always drawn as what goes on inside. For showing, not for building with.
/// </summary>
public sealed class MaterialSample : ElectricalPart, IInsideView
{
    public const string Copper = "Copper", Glass = "Glass", Silicon = "Pure silicon", NType = "N-type silicon", PType = "P-type silicon";

    private static readonly PropertyDescriptor MaterialProperty = new("Material", "Material", PropertyKind.Choice)
    {
        Choices = [Copper, Glass, Silicon, NType, PType],
        Hint = "N-type has an atom of phosphorus among every five million of silicon, P-type one of boron.",
    };

    public MaterialSample() : base("MATERIAL")
    {
        Width = 200;
        Height = 120;
        AddTerminal("1", 0, 60, PinSide.Left);
        AddTerminal("2", 200, 60, PinSide.Right);
    }

    public string Material { get; set; } = Silicon;

    /// <summary>Of the cube, in ohms. Copper's would be two millionths of an ohm; anything this small is a wire here.</summary>
    public double Resistance => Material switch
    {
        Copper => 1e-3,
        Glass => 1e14,
        NType => 0.5,
        PType => 1.4,
        _ => 320e3,
    };

    public bool ShowsInside => true;
    public ChargePicture Charges { get; } = new();

    /// <summary>From terminal 1 to terminal 2.</summary>
    public double Current { get; private set; }

    internal override bool IsDynamic => true;
    internal override void Stamp(Stamper s) => s.Conductance(Terminals[0], Terminals[1], 1 / Resistance);

    internal override void Accept(double dt)
    {
        Current = Across(Terminals[0], Terminals[1]) / Resistance;
        Charges.Step(dt, Current, 0);
    }

    public override void Reset()
    {
        base.Reset();
        Charges.Reset();
    }

    public override IEnumerable<Reading> Readings =>
    [
        new("Resistance", Material switch { Copper => "Almost none", Glass => "Too high to measure", _ => Units.Format(Resistance, "Ω") }),
        new("Current", Units.Format(Math.Abs(Current) < 1e-9 ? 0 : Math.Abs(Current), "A")),
    ];

    public override IEnumerable<PropertyDescriptor> GetProperties() => base.GetProperties().Append(MaterialProperty);
    public override string GetProperty(string name) => name == MaterialProperty.Name ? Material : base.GetProperty(name);

    public override void SetProperty(string name, string value)
    {
        if (name != MaterialProperty.Name) base.SetProperty(name, value);
        else if (MaterialProperty.Choices.Contains(value)) Material = value;
    }
}
