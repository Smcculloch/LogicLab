using System.Globalization;
using LogicLab.Core.Model;

namespace LogicLab.Core.Electronics;

/// <summary>The positions of a <see cref="Multimeter"/>'s dial, clockwise.</summary>
public enum MeterDial { Off, DcVolts, AcVolts, Ohms, Diode, MicroAmps, MilliAmps, Amps, Gain }

/// <summary>What the display of a <see cref="Multimeter"/> shows: digits, unit and the small signs beside them.</summary>
public readonly record struct MeterDisplay(string Digits, string Unit, bool IsAuto = false, bool IsDc = false, bool IsAc = false, bool IsDiode = false, bool IsBeeper = false);

/// <summary>
/// A multimeter as it is held in the hand, with a dial to turn, three sockets for its two leads, and a fuse. It has the front, the
/// ranges and the limits of the UNI-T UT33A, by its manual, so that what works here works there. (The simple <see cref="Voltmeter"/>
/// only ever shows volts.)
/// <para>
/// As in the real one, what the dial says is what sits between the sockets: 10 MΩ for volts, a small voltage behind a resistor for ohms, and
/// almost a plain wire for current. That is why current must go through it, and why it blows its fuse when put across a battery.
/// </para>
/// </summary>
public sealed class Multimeter : ElectricalPart
{
    /// <summary>The VΩmA socket is made for this much, and its fuse for a little more.</summary>
    public const double MaxCurrent = 0.4, FuseCurrent = 0.5;

    private const double InputResistance = 10e6;

    /// <summary>What the current shunts are: at full scale, each of the lower two drops 0.4 V.</summary>
    private const double MicroShunt = 100, MilliShunt = 1, AmpShunt = 0.01;

    /// <summary>Ohms are measured with a voltage too low to switch on a diode or a transistor beside the resistor.</summary>
    private const double OhmsVolts = 0.4, OhmsSeries = 2000;

    /// <summary>The diode test pushes about half a milliamp. (The manual does not say what it goes up to; meters with two AAA cells reach about 1.5 V.)</summary>
    private const double DiodeVolts = 1.5, DiodeSeries = 1500;

    /// <summary>Below this the beeper sounds.</summary>
    public const double BeepResistance = 100;

    /// <summary>Not joined to anything inside, as far as anyone would notice.</summary>
    private const double Open = 1e-9;

    /// <summary>How fast the fuse goes: at the 4 A that 5 V drives through it in about 50 ms, just over its limit in seconds.</summary>
    private const double FuseRate = 0.3;

    private const double AverageSeconds = 0.2;

    private static readonly (MeterDial Dial, string Name)[] Names =
    [
        (MeterDial.Off, "OFF"), (MeterDial.DcVolts, "V⎓"), (MeterDial.AcVolts, "V~"), (MeterDial.Ohms, "Ω"), (MeterDial.Diode, "Diode, beeper"),
        (MeterDial.MicroAmps, "µA"), (MeterDial.MilliAmps, "mA"), (MeterDial.Amps, "A"), (MeterDial.Gain, "hFE"),
    ];

    private static readonly PropertyDescriptor DialProperty = new("Dial", "Dial", PropertyKind.Choice)
    {
        Choices = [.. Names.Select(n => n.Name)],
        Hint = "Or click a position on the meter itself. The yellow button switches between DC and AC, and between diode and beeper.",
    };

    private double average, swing, fuseHeat;
    private MeterDial dial;

    public Multimeter() : base("MULTIMETER")
    {
        Width = 200;
        Height = 350;
        AddTerminal("VΩmA", 100, 350, PinSide.Bottom);
        AddTerminal("COM", 150, 350, PinSide.Bottom);
        AddTerminal("10A", 50, 350, PinSide.Bottom);
    }

    public Pin Red => Terminals[0];
    public Pin Common => Terminals[1];
    public Pin TenAmps => Terminals[2];

    // It lies beside the board, with its leads on the holes to measure.
    public override bool PlugsIn => false;

    // ---- Front ----------------------------------------------------------------------------------

    /// <summary>Where the dial and the button are, for drawing and for clicks.</summary>
    public static readonly Point2 DialCenter = new(100, 178);
    public const double DialRadius = 58;
    public static readonly Rect2 SelectButton = new(24, 95, 31, 20);

    /// <summary>How far each position is from straight up, in degrees clockwise.</summary>
    public static double AngleOf(MeterDial position) => ((int)position - 4) * 18;

    public MeterDial Dial
    {
        get => dial;
        set
        {
            if (dial == value) return;
            dial = value;
            IsSecond = false; // every position starts with its first function
            average = swing = 0;
        }
    }

    /// <summary>The yellow button was pressed: AC instead of DC current, the beeper instead of the diode test.</summary>
    public bool IsSecond { get; private set; }

    private bool HasSecond => Dial is MeterDial.Diode or MeterDial.MicroAmps or MeterDial.MilliAmps or MeterDial.Amps;
    private bool MeasuresAc => Dial == MeterDial.AcVolts || Dial != MeterDial.Diode && IsSecond;

    public override bool IsInteractive => true;

    public override bool Interact(InteractionKind kind, Point2 local)
    {
        if (kind != InteractionKind.Click) return false;
        if (SelectButton.Contains(local))
        {
            if (!HasSecond) return false;
            IsSecond = !IsSecond;
            average = swing = 0;
            return true;
        }
        var from = local - DialCenter;
        double angle = Math.Atan2(from.X, -from.Y) * 180 / Math.PI;
        if (from.Length is < 15 or > DialRadius + 38 || Math.Abs(angle) > 85) return false;
        var before = Dial;
        Dial = (MeterDial)Math.Clamp((int)Math.Round(angle / 18) + 4, 0, Names.Length - 1);
        return Dial != before;
    }

    // ---- Inside ---------------------------------------------------------------------------------

    /// <summary>The current in at VΩmA and out at COM.</summary>
    public double Current { get; private set; }

    /// <summary>The current in at 10A and out at COM.</summary>
    public double LargeCurrent { get; private set; }

    /// <summary>The fuse behind VΩmA has blown. Volts and ohms still work, but no current gets through on µA and mA.</summary>
    public bool IsFuseBlown { get; private set; }

    public void ReplaceFuse()
    {
        IsFuseBlown = false;
        fuseHeat = 0;
    }

    /// <summary>The voltage the meter itself puts on its leads, and the resistor behind it.</summary>
    private (double Volts, double Series)? Source => Dial switch
    {
        MeterDial.Ohms => (OhmsVolts, OhmsSeries),
        MeterDial.Diode => IsSecond ? (OhmsVolts, OhmsSeries) : (DiodeVolts, DiodeSeries),
        _ => null,
    };

    private double InputConductance => Dial switch
    {
        MeterDial.DcVolts or MeterDial.AcVolts => 1 / InputResistance,
        MeterDial.MicroAmps when !IsFuseBlown => 1 / MicroShunt,
        MeterDial.MilliAmps when !IsFuseBlown => 1 / MilliShunt,
        _ => Open,
    };

    internal override void Stamp(Stamper s)
    {
        // The 10A socket is joined to COM whatever the dial says: there is no switch, and no fuse either.
        s.Conductance(TenAmps, Common, 1 / AmpShunt);
        if (Source is not var (volts, series))
        {
            s.Conductance(Red, Common, InputConductance);
            return;
        }
        s.Conductance(Red, Common, 1 / series);
        s.Current(Common, Red, volts / series);
    }

    // The averages for AC, and the fuse, take time.
    internal override bool IsDynamic => true;

    private double Input => Dial switch
    {
        MeterDial.DcVolts or MeterDial.AcVolts => Across(Red, Common),
        MeterDial.Amps => LargeCurrent,
        _ => Current,
    };

    internal override void Accept(double dt)
    {
        double volts = Across(Red, Common);
        Current = Source is var (own, series) ? (volts - own) / series : volts * InputConductance;
        LargeCurrent = Across(TenAmps, Common) / AmpShunt;
        if (dt > 0 && MeasuresAc)
        {
            // As cheap meters do: the average of what swings about the middle, scaled to be right for a sine.
            double share = 1 - Math.Exp(-dt / AverageSeconds);
            average += (Input - average) * share;
            swing += (Math.Abs(Input - average) - swing) * share;
        }
        Warning = FindProblem(volts);
    }

    internal override void Wear(double dt, bool canBurnOut)
    {
        if (IsFuseBlown) return;
        double over = Dial is MeterDial.MicroAmps or MeterDial.MilliAmps ? Math.Pow(Current / FuseCurrent, 2) - 1 : -1;
        fuseHeat = over > 0 ? Math.Min(1, fuseHeat + over * FuseRate * dt) : fuseHeat * Math.Exp(-dt / 0.5);
        if (fuseHeat < 1 || !canBurnOut) return;
        IsFuseBlown = true;
        fuseHeat = 0;
    }

    public override void Reset()
    {
        base.Reset();
        average = swing = fuseHeat = 0;
    }

    // ---- Display --------------------------------------------------------------------------------

    private const string Overload = "OL";

    /// <summary>What is on the display. All its ranges but 10 A choose themselves, and go up to 3999 in the last digits.</summary>
    public MeterDisplay Display
    {
        get
        {
            bool ac = MeasuresAc;
            double value = ac ? swing * 1.111 : Input;
            MeterDisplay Shown((string Digits, string Unit) text) => new(text.Digits, text.Unit, IsAuto: true, IsDc: !ac, IsAc: ac);
            switch (Dial)
            {
                case MeterDial.Off: return new("", "");
                case MeterDial.DcVolts: return Shown(InRange(value, (0.1e-3, 1e-3, 1, "mV"), (1e-3, 1, 3, "V"), (10e-3, 1, 2, "V"), (0.1, 1, 1, "V"), (1, 1, 0, "V")));
                case MeterDial.AcVolts: return Shown(InRange(value, (1e-3, 1, 3, "V"), (10e-3, 1, 2, "V"), (0.1, 1, 1, "V"), (1, 1, 0, "V")));
                case MeterDial.MicroAmps: return Shown(InRange(value, (0.1e-6, 1e-6, 1, "µA"), (1e-6, 1e-6, 0, "µA")));
                case MeterDial.MilliAmps: return Shown(InRange(value, (10e-6, 1e-3, 2, "mA"), (0.1e-3, 1e-3, 1, "mA")));
                case MeterDial.Amps: return Shown(InRange(value, (1e-3, 1, 3, "A"), (10e-3, 1, 2, "A")));
                case MeterDial.Ohms:
                    var (digits, unit) = InRange(Resistance, (0.1, 1, 1, "Ω"), (1, 1e3, 3, "kΩ"), (10, 1e3, 2, "kΩ"), (100, 1e3, 1, "kΩ"), (1e3, 1e6, 3, "MΩ"), (10e3, 1e6, 2, "MΩ"));
                    return new(digits, unit, IsAuto: true);
                case MeterDial.Diode when IsSecond:
                    return new(InRange(Resistance, (0.1, 1, 1, "Ω")).Digits, "Ω", IsBeeper: true);
                case MeterDial.Diode:
                    double volts = Across(Red, Common);
                    return new(volts > DiodeVolts * 0.97 ? Overload : InRange(volts, (1e-3, 1, 3, "V")).Digits, "V", IsDiode: true);
                default: return new("0", "β"); // no transistor in its socket
            }
        }
    }

    /// <summary>The resistance between the leads, as far as the meter can tell: infinite if nothing joins them.</summary>
    private double Resistance => Current > -1e-12 ? double.PositiveInfinity : Math.Max(0, Across(Red, Common) / -Current);

    /// <summary>The beeper is on and the leads are joined.</summary>
    public bool IsBeeping => Dial == MeterDial.Diode && IsSecond && Resistance < BeepResistance;

    /// <summary>The value in the lowest range it fits in: each with the worth of its last digit, its unit and its decimals.</summary>
    private static (string Digits, string Unit) InRange(double value, params (double Step, double Unit, int Decimals, string Name)[] ranges)
    {
        foreach (var (step, unit, decimals, name) in ranges)
        {
            double counts = Math.Round(value / step);
            if (Math.Abs(counts) > 3999) continue;
            return ((counts == 0 ? 0 : counts * step / unit).ToString("F" + decimals, CultureInfo.InvariantCulture), name);
        }
        return (Overload, ranges[^1].Name);
    }

    // ---- Help -----------------------------------------------------------------------------------

    private string? FindProblem(double volts)
    {
        bool mainCurrent = Dial is MeterDial.MicroAmps or MeterDial.MilliAmps;
        if (IsFuseBlown && mainCurrent)
            return "The fuse has blown: too much current went through the VΩmA socket. Now none gets through, and the display stays at 0. Take a lead away from the circuit, then replace the fuse.";
        if (mainCurrent && Math.Abs(Current) > MaxCurrent)
            return $"{Units.Format(Math.Abs(Current), "A")} through a socket made for 0.4 A: the fuse is about to blow. On µA and mA the meter is almost a plain wire. Put it in the loop, in a row with the parts, never straight across the supply.";
        if (Math.Abs(LargeCurrent) > 0.05 && Dial != MeterDial.Amps || Math.Abs(LargeCurrent) > 10)
            return $"{Units.Format(Math.Abs(LargeCurrent), "A")} through the 10A socket. It is joined to COM by almost a plain wire, whatever the dial says, and has no fuse. For anything but large currents the red lead goes in VΩmA.";
        if (Dial is MeterDial.Off or MeterDial.Gain) return null;
        if (Dial == MeterDial.Amps && Red.IsConnected && !TenAmps.IsConnected)
            return "With the dial on A, the red lead goes in the 10A socket.";
        if (Dial != MeterDial.Amps && TenAmps.IsConnected && !Red.IsConnected)
            return "The red lead is in the 10A socket, which only works with the dial on A. Move it to VΩmA.";
        if (Source is var (own, _) && (volts < -0.005 || volts > own + 0.005))
            return "There is power on what you are measuring, so this number means nothing. Switch the circuit off first: for ohms, diodes and the beeper the meter uses its own battery.";
        if (Dial == MeterDial.MicroAmps && Display.Digits == Overload)
            return "OL: more than the 4000 µA (4 mA) this position can show. Turn the dial to mA.";
        return null;
    }

    /// <summary>How to measure with the dial where it is, in steps, for someone with the real one in hand.</summary>
    public IReadOnlyList<string> Guide => Dial switch
    {
        MeterDial.Off =>
        [
            "Black lead in COM. It stays there.",
            "Red lead in VΩmA, for everything but large currents.",
            "Turn the dial to what you want to know: V⎓ for volts, Ω for ohms, mA for current.",
        ],
        MeterDial.DcVolts =>
        [
            "Leave the circuit as it is, with its power on.",
            "Touch one probe to each side of what you want to know about: across it.",
            "It shows how much higher the red probe is than the black one. A minus sign means that the black one is higher.",
        ],
        MeterDial.AcVolts =>
        [
            "For voltages that swing up and down all the time, such as from a transformer.",
            "On a battery it shows 0: that voltage does not swing. Use V⎓ for a breadboard.",
        ],
        MeterDial.Ohms =>
        [
            "Switch the circuit's power off. The meter sends its own small current.",
            "Touch a probe to each end of the resistor, either way round.",
            "OL means more than it can show: nothing joins the two probes.",
            "If other parts join the two ends too, it measures them as well. Then take one leg out first.",
        ],
        MeterDial.Diode when IsSecond =>
        [
            "Switch the circuit's power off.",
            "Touch two places. If a wire joins them, the meter beeps.",
            "Good for finding a loose wire or the wrong hole without looking at the display.",
        ],
        MeterDial.Diode =>
        [
            "Switch the circuit's power off.",
            "Red probe on the diode's + side, black on the end with the ring. A good one shows 0.5 to 0.8 V.",
            "The other way round it shows OL: nothing gets through.",
            "The yellow button changes to the beeper.",
        ],
        MeterDial.MicroAmps or MeterDial.MilliAmps =>
        [
            "Current is measured by letting it go through the meter. Switch the power off and open the loop in one place.",
            "Put the meter in the gap: red on the side towards +, black on the side towards −. Switch the power on.",
            "Never touch the probes to + and − now: the meter is almost a plain wire, and its fuse would blow.",
            "When done, turn the dial back to V⎓ or OFF, before you measure volts with it.",
            .. Dial == MeterDial.MicroAmps ? (string[])["µA goes up to 4 mA. If you do not know how much it will be, begin with mA."] : ["mA goes up to 400 mA, enough for most of what is on a breadboard."],
        ],
        MeterDial.Amps =>
        [
            "For more than 0.4 A, such as a motor. Move the red lead to the 10A socket.",
            "Put the meter in a gap in the loop, as for mA.",
            "Large currents heat the meter: at most 10 seconds, then a pause of 15 minutes.",
            "Move the red lead back to VΩmA when done.",
        ],
        _ => ["Tells how much a transistor amplifies, with its legs in the small blue socket. LogicLab's meter has no transistor to put there."],
    };

    public override IEnumerable<Reading> Readings
    {
        get
        {
            var shown = Display;
            return
            [
                new("Display", $"{shown.Digits} {shown.Unit}".Trim() is { Length: > 0 } text ? text : "off"),
                new("Fuse", IsFuseBlown ? "blown" : "good"),
            ];
        }
    }

    // ---- Settings -------------------------------------------------------------------------------

    public override IEnumerable<PropertyDescriptor> GetProperties()
    {
        foreach (var p in base.GetProperties()) yield return p;
        yield return DialProperty;
    }

    public override string GetProperty(string name) => name == DialProperty.Name ? Names[(int)Dial].Name : base.GetProperty(name);

    public override void SetProperty(string name, string value)
    {
        if (name != DialProperty.Name) base.SetProperty(name, value);
        else if (Array.FindIndex(Names, n => n.Name == value) is var i and >= 0) Dial = Names[i].Dial;
    }

    public override void SaveState(IDictionary<string, string> state)
    {
        state["second"] = Flag(IsSecond);
        state["fuse"] = Flag(!IsFuseBlown);
    }

    public override void LoadState(IReadOnlyDictionary<string, string> state)
    {
        IsSecond = HasSecond && ReadFlag(state, "second");
        IsFuseBlown = state.ContainsKey("fuse") && !ReadFlag(state, "fuse");
    }
}
