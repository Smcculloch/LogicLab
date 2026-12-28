using System.Globalization;
using LogicLab.Core.Model;

namespace LogicLab.Core.Electronics;

/// <summary>
/// A PN junction following the Shockley equation I = Is·(e^(V/nVt) − 1). Terminal 0 is the anode (+),
/// terminal 1 the cathode (−, the end with the band or the flat side). Current flows anode → cathode only.
/// </summary>
public abstract class DiodeBase : ElectricalPart
{
    private double lastVd;

    protected DiodeBase(string typeId) : base(typeId) { }

    internal override bool IsNonlinear => true;

    public Pin Anode => Terminals[0];
    public Pin Cathode => Terminals[1];

    /// <summary>Forward current, anode to cathode.</summary>
    public double Current { get; private set; }

    protected abstract double Saturation { get; }

    /// <summary>n·Vt: how many volts the voltage must rise for the current to grow e-fold.</summary>
    protected abstract double Slope { get; }

    /// <summary>A resistor inside the package, in series with the junction (0 for none).</summary>
    protected virtual double SeriesResistance => 0;

    /// <summary>True when the junction is broken and conducts nothing.</summary>
    protected virtual bool IsOpen => false;

    private double critical, criticalFor = double.NaN;

    /// <summary>The junction's critical voltage, worked out again only when its saturation current changes.</summary>
    private double Critical()
    {
        double saturation = Saturation;
        if (saturation != criticalFor)
        {
            critical = Junctions.Critical(saturation, Slope);
            criticalFor = saturation;
        }
        return critical;
    }

    internal override void Stamp(Stamper s)
    {
        if (IsOpen) return;
        double vd = s.V(Anode) - s.V(Cathode);
        if (SeriesResistance > 0)
        {
            // Junction and resistor in one package, with no node between them to solve for: work out the current
            // for this voltage directly. Its slope is at most 1/R, so Newton needs no step limiting here.
            var (current, conductance) = SeriesCurrent(vd);
            s.Junction(Anode, Cathode, vd, current, conductance);
            return;
        }
        bool limited = false;
        vd = Junctions.Limit(vd, lastVd, Slope, Critical(), ref limited);
        s.Limited |= limited;
        lastVd = vd;
        double e = Junctions.Exp(vd / Slope);
        s.Junction(Anode, Cathode, vd, Saturation * (e - 1), Saturation * e / Slope);
    }

    internal override void Accept(double dt) =>
        Current = IsOpen ? 0
            : SeriesResistance > 0
            ? SeriesCurrent(Across(Anode, Cathode)).Current
            : Saturation * (Junctions.Exp(Across(Anode, Cathode) / Slope) - 1);

    /// <summary>
    /// Current through junction + series resistor at total voltage <paramref name="v"/>, and its slope dI/dV.
    /// Solves x + R·Is·(e^(x/n) − 1) = v for the junction voltage x by Newton's method, starting where all of v
    /// would be across the resistor: the function is convex and rising, so it converges from there in a few steps.
    /// </summary>
    private (double Current, double Conductance) SeriesCurrent(double v)
    {
        double r = SeriesResistance, isat = Saturation, n = Slope;
        double x = v > 0 ? Math.Min(v, n * Math.Log(v / (r * isat) + 1)) : v;
        for (int i = 0; i < 60; i++)
        {
            double e = Junctions.Exp(x / n);
            double f = x + r * isat * (e - 1) - v;
            double step = f / (1 + r * isat * e / n);
            x -= step;
            if (Math.Abs(step) < 1e-12) break;
        }
        double ex = Junctions.Exp(x / n);
        double gj = isat * ex / n;
        return (isat * (ex - 1), gj / (1 + gj * r) + 1e-12);
    }

    public override void Reset()
    {
        base.Reset();
        lastVd = 0;
    }

    public override IEnumerable<Reading> Readings =>
    [
        new("Forward voltage", Units.Format(Across(Anode, Cathode), "V")),
        new("Current", Units.Format(Math.Max(0, Current), "A")),
    ];
}

/// <summary>Small signal silicon diode (1N4148): about 0.65 V forward drop.</summary>
public sealed class Diode : DiodeBase, IInsideView
{
    private bool showsInside;

    public Diode() : base("DIODE")
    {
        Width = 60;
        Height = 20;
        AddTerminal("A", 0, 10, PinSide.Left);
        AddTerminal("K", 60, 10, PinSide.Right);
    }

    protected override double Saturation => 2.52e-9;
    protected override double Slope => 1.752 * Junctions.ThermalVoltage;

    // Lies flat like a resistor; the silver band marks the cathode end (terminal 1).
    protected override int DefaultLeadSpacing => 4;

    protected override void LayOut()
    {
        if (IsPhysical)
        {
            LayOutTwoLeads();
            return;
        }
        Width = showsInside ? 240 : 60;
        Height = showsInside ? 120 : 20;
        PlacePin(Anode, 0, Height / 2, PinSide.Left);
        PlacePin(Cathode, Width, Height / 2, PinSide.Right);
    }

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

    internal override bool IsDynamic => ShowsInside;

    internal override void Accept(double dt)
    {
        base.Accept(dt);
        Charges.Step(dt, Current, Across(Anode, Cathode));
    }

    public override void Reset()
    {
        base.Reset();
        Charges.Reset();
    }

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

    protected override Rect2 PhysicalBody
    {
        get
        {
            double length = Math.Clamp(LeadSpacing * Pitch - 4, 8, 18);
            return new(Width / 2 - length / 2, Height / 2 - 3.5, length, 7);
        }
    }
}

/// <summary>
/// 5 mm LED. Its forward voltage depends on the colour (red ≈ 2 V, blue/white ≈ 3.1 V at 20 mA). Brightness follows
/// the current and is smoothed over ~15 ms like the eye's persistence, so a fast-blinking or PWM-dimmed LED looks dim
/// rather than flickering.
/// <para>
/// Above <see cref="MaxCurrent"/> it heats up, the faster the further above, and in the end burns out: it stays dark and
/// conducts nothing until it is replaced (<see cref="Replace"/>). A brief spike, such as a capacitor emptying through it,
/// does no harm. A real LED can last longer at a moderate overload; here it fails while someone is watching.
/// </para>
/// </summary>
public sealed class LightEmittingDiode : DiodeBase
{
    public const double FullBrightnessCurrent = 0.015;
    public const double MaxCurrent = 0.030;

    /// <summary>Heat gained per second at twice <see cref="MaxCurrent"/> (it burns out at 1): two seconds there, about
    /// ten at 20% over, and a fraction of a second with no resistor at all.</summary>
    private const double HeatingRate = 0.5;

    /// <summary>How fast it cools once the current is back within limits.</summary>
    private const double CoolingSeconds = 0.5;

    private const double SlopeVolts = 0.08;

    /// <summary>The resistor built into the kit's LEDs.</summary>
    public const double KitResistance = 1000;

    /// <summary>
    /// Full brightness for an LED with a built-in resistor: such LEDs are high-efficiency types, made to be bright at
    /// the 2–3 mA that 1 kΩ lets through from a 4.5 V battery.
    /// </summary>
    private const double KitFullBrightnessCurrent = 0.0025;

    private const string NoResistor = "None";
    private const string KitResistor = "1 kΩ";

    private static readonly PropertyDescriptor ColorProperty =
        new("Color", "Colour", PropertyKind.Choice) { Choices = LedColors.Names };

    private static readonly PropertyDescriptor ResistorProperty =
        new("Resistor", "Built-in resistor", PropertyKind.Choice)
        {
            Choices = [NoResistor, KitResistor],
            Hint = "Some kit LEDs have a 1 kΩ resistor inside, so they can go straight onto a 4.5 V battery or a chip pin.",
        };

    public LightEmittingDiode() : base("BB_LED")
    {
        Width = 60;
        Height = 40;
        AddTerminal("A", 0, 20, PinSide.Left);
        AddTerminal("K", 60, 20, PinSide.Right);
    }

    public string Color
    {
        get => color;
        set
        {
            color = value;
            saturation = 0.020 / Math.Exp(ForwardVoltage(value) / SlopeVolts);
        }
    }

    private string color = "Red";
    private double saturation = 0.020 / Math.Exp(ForwardVoltage("Red") / SlopeVolts);

    /// <summary>The resistor inside the package, in ohms: 0 for an ordinary LED, <see cref="KitResistance"/> for a kit LED.</summary>
    public double BuiltInResistance { get; set; }

    protected override double SeriesResistance => BuiltInResistance;

    // A 5 mm LED seen from above: a round dome two holes across, its legs one hole apart. The longer leg is the anode.
    protected override int DefaultLeadSpacing => 1;

    protected override void LayOut()
    {
        if (IsPhysical)
        {
            LayOutTwoLeads();
            return;
        }
        Width = 60;
        Height = 40;
        PlacePin(Anode, 0, 20, PinSide.Left);
        PlacePin(Cathode, 60, 20, PinSide.Right);
    }

    protected override Rect2 PhysicalBody => new(Width / 2 - 10, Height / 2 - 10, 20, 20);

    /// <summary>0 (dark) to 1 (full), smoothed over time.</summary>
    public double Brightness { get; private set; }

    public bool IsLit => Brightness > 0.04;

    /// <summary>How overheated it is, from 0 to 1, where it burns out.</summary>
    public double Heat { get; private set; }

    /// <summary>Burnt out by too much current: dark, and an open circuit, until it is replaced. Switching off does not mend it.</summary>
    public bool IsBurnt { get; private set; }

    /// <summary>Simulated seconds since it burnt out while running, for the smoke; infinite if it was loaded burnt.</summary>
    public double SecondsSinceBurnt { get; private set; } = double.PositiveInfinity;

    protected override bool IsOpen => IsBurnt;

    /// <summary>Puts a new LED in its place.</summary>
    public void Replace()
    {
        IsBurnt = false;
        SecondsSinceBurnt = double.PositiveInfinity;
        Reset();
    }

    /// <summary>Typical forward voltage at 20 mA for each colour.</summary>
    public static double ForwardVoltage(string color) => color switch
    {
        "Orange" => 2.05,
        "Yellow" => 2.1,
        "Green" => 2.2,
        "Blue" or "White" or "Cyan" => 3.1,
        "Purple" => 3.2,
        _ => 2.0,
    };

    protected override double Saturation => saturation; // set with the colour: worked out in every Newton iteration
    protected override double Slope => SlopeVolts;

    internal override bool IsDynamic => true;

    internal override void Accept(double dt)
    {
        base.Accept(dt);
        double full = BuiltInResistance > 0 ? KitFullBrightnessCurrent : FullBrightnessCurrent;
        double target = Current <= 0 ? 0 : Math.Pow(Math.Min(1, Current / full), 0.6);
        Brightness = dt > 0 ? Brightness + (target - Brightness) * (1 - Math.Exp(-dt / 0.015)) : target;

        double reverse = -Across(Anode, Cathode);
        Warning = IsBurnt
            ? "Burnt out: too much current went through it, so it no longer lights or conducts. Find out why (is there a resistor in series?), then replace the LED."
            : Current > MaxCurrent
            ? $"Too much current: {Units.Format(Current, "A")}. An LED takes about 20 mA at most, so it is overheating and will burn out. Add a series resistor (220 Ω to 1 kΩ)."
            : reverse > 5
                ? $"{Units.Format(reverse, "V")} backwards across the LED. LEDs only survive about 5 V in reverse."
                : null;
    }

    internal override void Wear(double dt, bool canBurnOut)
    {
        if (IsBurnt)
        {
            SecondsSinceBurnt += dt;
            return;
        }
        double excess = Current / MaxCurrent - 1;
        Heat = excess > 0 ? Math.Min(1, Heat + excess * HeatingRate * dt) : Heat * Math.Exp(-dt / CoolingSeconds);
        if (Heat < 1 || !canBurnOut) return;
        IsBurnt = true;
        Heat = SecondsSinceBurnt = 0;
    }

    /// <summary>Its current stops dead when it burns out, so the network goes back to short steps.</summary>
    internal override double LastStepChange => SecondsSinceBurnt == 0 ? 1 : 0;

    public override void Reset()
    {
        base.Reset();
        Brightness = Heat = 0;
    }

    public override void SaveState(IDictionary<string, string> state)
    {
        base.SaveState(state);
        if (IsBurnt) state["burnt"] = Flag(true);
    }

    public override void LoadState(IReadOnlyDictionary<string, string> state)
    {
        base.LoadState(state);
        IsBurnt = ReadFlag(state, "burnt");
    }

    public override IEnumerable<Reading> Readings => base.Readings.Append(new("Brightness", $"{Brightness * 100:0} %"));

    public override IEnumerable<PropertyDescriptor> GetProperties()
    {
        foreach (var p in base.GetProperties()) yield return p;
        yield return ColorProperty;
        yield return ResistorProperty;
    }

    public override string GetProperty(string name) => name switch
    {
        _ when name == ColorProperty.Name => Color,
        _ when name == ResistorProperty.Name => BuiltInResistance > 0 ? KitResistor : NoResistor,
        _ => base.GetProperty(name),
    };

    public override void SetProperty(string name, string value)
    {
        if (name == ColorProperty.Name) Color = LedColors.Names.Contains(value) ? value : Color;
        else if (name == ResistorProperty.Name) BuiltInResistance = value == KitResistor ? KitResistance : 0;
        else base.SetProperty(name, value);
    }
}

/// <summary>
/// Bipolar junction transistor (Ebers-Moll transport model). Terminals: collector, base, emitter. A small base current
/// lets a current about <see cref="Gain"/> times larger flow from collector to emitter (NPN) or emitter to collector (PNP).
/// </summary>
public sealed class Transistor : ElectricalPart
{
    private const double SaturationCurrent = 1e-14;
    private const double ReverseGain = 2;
    private const double MaxCollectorCurrent = 0.5;

    private static readonly PropertyDescriptor GainProperty =
        new("Gain", "Current gain (hFE)", PropertyKind.Integer) { Min = 10, Max = 1000, Hint = "Collector current ÷ base current. S8050/S8550: 120-400." };

    private double lastVbe, lastVbc;

    public Transistor(bool pnp) : base(pnp ? "PNP" : "NPN")
    {
        IsPnp = pnp;
        Width = 60;
        Height = 60;
        AddTerminal("C", 40, 0, PinSide.Top);
        AddTerminal("B", 0, 30, PinSide.Left);
        AddTerminal("E", 40, 60, PinSide.Bottom);
    }

    public bool IsPnp { get; }
    public string Model => IsPnp ? "S8550" : "S8050";

    // A TO-92 package from above: flat face to the front (+y), legs E, B, C from left to right, one hole apart.
    protected override void LayOut()
    {
        if (IsPhysical)
        {
            Width = 40;
            Height = 20;
            PlacePin(Collector, 30, 10, PinSide.Bottom);
            PlacePin(Base, 20, 10, PinSide.Bottom);
            PlacePin(Emitter, 10, 10, PinSide.Bottom);
            return;
        }
        Width = 60;
        Height = 60;
        PlacePin(Collector, 40, 0, PinSide.Top);
        PlacePin(Base, 0, 30, PinSide.Left);
        PlacePin(Emitter, 40, 60, PinSide.Bottom);
    }

    protected override Rect2 PhysicalBody => new(9, 1, 22, 14);
    public int Gain { get; set; } = 200;

    public Pin Collector => Terminals[0];
    public Pin Base => Terminals[1];
    public Pin Emitter => Terminals[2];

    /// <summary>Current into the collector (negative for a conducting PNP).</summary>
    public double CollectorCurrent { get; private set; }

    public double BaseCurrent { get; private set; }

    public bool IsConducting => Math.Abs(CollectorCurrent) > 1e-4;

    private static double Vt => Junctions.ThermalVoltage;

    internal override bool IsNonlinear => true;

    // Two transistors in a loop (a flasher) switch over regeneratively: no solution lies near the old state, and Newton
    // has to land on the far side. Short steps throughout give it the best chance, so transistor circuits keep them.
    internal override double MaxTimeStep => ElectricalNetwork.MaxStep;

    internal override void Stamp(Stamper s)
    {
        double p = IsPnp ? -1 : 1;
        double vb = s.V(Base);
        double vbe = p * (vb - s.V(Emitter)), vbc = p * (vb - s.V(Collector));
        bool limited = false;
        double critical = Junctions.Critical(SaturationCurrent, Vt);
        vbe = Junctions.Limit(vbe, lastVbe, Vt, critical, ref limited);
        vbc = Junctions.Limit(vbc, lastVbc, Vt, critical, ref limited);
        s.Limited |= limited;
        (lastVbe, lastVbc) = (vbe, vbc);

        var (ic, ib, gf, gr) = Currents(vbe, vbc);
        // Derivatives of the NPN-frame currents with respect to the two junction voltages.
        double dIcBe = gf, dIcBc = -gr * (1 + 1 / ReverseGain);
        double dIbBe = gf / Gain, dIbBc = gr / ReverseGain;
        StampTerminal(s, Collector, ic, dIcBe, dIcBc, vbe, vbc, p);
        StampTerminal(s, Base, ib, dIbBe, dIbBc, vbe, vbc, p);
        StampTerminal(s, Emitter, -(ic + ib), -(dIcBe + dIbBe), -(dIcBc + dIbBc), vbe, vbc, p);
    }

    /// <summary>NPN-frame collector and base currents (into the device) and the junction slopes.</summary>
    private (double Ic, double Ib, double Gf, double Gr) Currents(double vbe, double vbc)
    {
        double ef = Junctions.Exp(vbe / Vt), er = Junctions.Exp(vbc / Vt);
        double forward = SaturationCurrent * (ef - 1), reverse = SaturationCurrent * (er - 1);
        return (forward - reverse * (1 + 1 / ReverseGain), forward / Gain + reverse / ReverseGain,
            SaturationCurrent * ef / Vt, SaturationCurrent * er / Vt);
    }

    /// <summary>
    /// The current into the device at one terminal is p·f(vbe', vbc') with vbe' = p(vb − ve), vbc' = p(vb − vc).
    /// Linearised: (dBe + dBc)·vb − dBe·ve − dBc·vc + p·(f − dBe·vbe' − dBc·vbc').
    /// </summary>
    private void StampTerminal(Stamper s, Pin row, double f, double dBe, double dBc, double vbe, double vbc, double p)
    {
        s.Add(row, Base, dBe + dBc);
        s.Add(row, Emitter, -dBe);
        s.Add(row, Collector, -dBc);
        s.Leaving(row, p * (f - dBe * vbe - dBc * vbc));
    }

    internal override void Accept(double dt)
    {
        double p = IsPnp ? -1 : 1;
        var (ic, ib, _, _) = Currents(p * Across(Base, Emitter), p * Across(Base, Collector));
        CollectorCurrent = p * ic;
        BaseCurrent = p * ib;
        Warning = Math.Abs(CollectorCurrent) > MaxCollectorCurrent
            ? $"{Units.Format(Math.Abs(CollectorCurrent), "A")} through the collector, more than the ~0.5 A this small transistor can handle. Add a resistor in the collector circuit."
            : null;
    }

    public override void Reset()
    {
        base.Reset();
        lastVbe = lastVbc = 0;
    }

    /// <summary>"Off", "Saturated" (fully on, like a closed switch) or "Active" (amplifying).</summary>
    public string Region
    {
        get
        {
            if (!IsConducting) return "Off";
            double vce = (IsPnp ? -1 : 1) * Across(Collector, Emitter);
            return vce < 0.3 ? "Saturated (fully on)" : "Active (amplifying)";
        }
    }

    public override IEnumerable<Reading> Readings =>
    [
        new("State", Region),
        new("Base current", Units.Format(Math.Abs(BaseCurrent), "A")),
        new("Collector current", Units.Format(Math.Abs(CollectorCurrent), "A")),
        new(IsPnp ? "V emitter-base" : "V base-emitter", Units.Format(Math.Abs(Across(Base, Emitter)), "V")),
        new(IsPnp ? "V emitter-collector" : "V collector-emitter", Units.Format(Math.Abs(Across(Collector, Emitter)), "V")),
    ];

    public override IEnumerable<PropertyDescriptor> GetProperties()
    {
        foreach (var p in base.GetProperties()) yield return p;
        yield return GainProperty;
    }

    public override string GetProperty(string name) =>
        name == GainProperty.Name ? Gain.ToString(CultureInfo.InvariantCulture) : base.GetProperty(name);

    public override void SetProperty(string name, string value)
    {
        if (name == GainProperty.Name) Gain = ParseInt(value, Gain, 10, 1000);
        else base.SetProperty(name, value);
    }
}
