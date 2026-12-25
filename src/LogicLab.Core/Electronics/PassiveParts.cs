using System.Globalization;
using LogicLab.Core.Model;

namespace LogicLab.Core.Electronics;

/// <summary>Fixed resistor, drawn with its colour bands.</summary>
public sealed class Resistor : ElectricalPart
{
    public const double RatedPower = 0.25;

    private static readonly PropertyDescriptor ResistanceProperty =
        new("Resistance", "Resistance (Ω)", PropertyKind.Text) { Hint = "e.g. 220, 1k, 4.7k (or 4k7), 10k, 1M" };

    public Resistor() : base("RESISTOR")
    {
        Width = 80;
        Height = 20;
        AddTerminal("1", 0, 10, PinSide.Left);
        AddTerminal("2", 80, 10, PinSide.Right);
    }

    public double Resistance { get; set; } = 220;

    public double Current => Across(Terminals[0], Terminals[1]) / Resistance;

    // A ¼ W resistor is 6.3 mm long: about 2.5 holes. Its leads bend down into holes 4 apart by default.
    protected override int DefaultLeadSpacing => 4;

    protected override void LayOut()
    {
        if (IsPhysical)
        {
            LayOutTwoLeads();
            return;
        }
        Width = 80;
        Height = 20;
        PlacePin(Terminals[0], 0, 10, PinSide.Left);
        PlacePin(Terminals[1], 80, 10, PinSide.Right);
    }

    /// <summary>The body lying on the board between the legs (shorter when the legs are close together).</summary>
    protected override Rect2 PhysicalBody
    {
        get
        {
            double length = Math.Clamp(LeadSpacing * Pitch - 4, 8, 25);
            return new(Width / 2 - length / 2, Height / 2 - 4.5, length, 9);
        }
    }


    internal override void Stamp(Stamper s) => s.Conductance(Terminals[0], Terminals[1], 1 / Resistance);

    internal override void Accept(double dt)
    {
        double power = Current * Current * Resistance;
        Warning = power > RatedPower * 1.5
            ? $"Overheating: {Units.Format(power, "W")} is more than a ¼ W resistor can take. It would scorch. Use a larger resistance."
            : null;
    }

    public override IEnumerable<Reading> Readings =>
    [
        new("Voltage across", Units.Format(Math.Abs(Across(Terminals[0], Terminals[1])), "V")),
        new("Current", Units.Format(Math.Abs(Current), "A")),
        new("Power", Units.Format(Current * Current * Resistance, "W")),
    ];

    /// <summary>The four colour bands (digit, digit, multiplier, tolerance) for this resistance, as colour names.</summary>
    public IReadOnlyList<string> ColorBands => BandsFor(Resistance);

    public static readonly string[] BandColors = ["Black", "Brown", "Red", "Orange", "Yellow", "Green", "Blue", "Violet", "Grey", "White"];

    public static IReadOnlyList<string> BandsFor(double ohms)
    {
        if (ohms < 1) return ["Black", "Black", "Silver", "Gold"];
        int exponent = (int)Math.Floor(Math.Log10(ohms)) - 1;
        int digits = (int)Math.Round(ohms / Math.Pow(10, exponent));
        if (digits >= 100)
        {
            digits /= 10;
            exponent++;
        }
        string multiplier = exponent switch
        {
            < -1 => "Silver",
            -1 => "Gold",
            > 9 => "White",
            _ => BandColors[exponent],
        };
        return [BandColors[digits / 10], BandColors[digits % 10], multiplier, "Gold"];
    }

    public override IEnumerable<PropertyDescriptor> GetProperties()
    {
        foreach (var p in base.GetProperties()) yield return p;
        yield return ResistanceProperty;
    }

    public override string GetProperty(string name) =>
        name == ResistanceProperty.Name ? Units.Compact(Resistance) : base.GetProperty(name);

    public override void SetProperty(string name, string value)
    {
        if (name == ResistanceProperty.Name) Resistance = Units.Parse(value, Resistance, 0.01, 100e6);
        else base.SetProperty(name, value);
    }
}

/// <summary>
/// Variable resistor with a wiper. The track runs from terminal A to terminal B; the wiper W taps it at
/// <see cref="Position"/> percent of the way from A. Click the left or right half to turn it down or up.
/// </summary>
public sealed class Potentiometer : ElectricalPart
{
    private static readonly PropertyDescriptor ResistanceProperty =
        new("Resistance", "Track resistance (Ω)", PropertyKind.Text) { Hint = "e.g. 10k" };

    private static readonly PropertyDescriptor PositionProperty =
        new("Position", "Wiper position (%)", PropertyKind.Integer) { Min = 0, Max = 100, Hint = "0 = at A, 100 = at B. Click the part's left/right half to turn it." };

    public Potentiometer() : base("POT")
    {
        Width = 80;
        Height = 50;
        AddTerminal("A", 0, 20, PinSide.Left);
        AddTerminal("B", 80, 20, PinSide.Right);
        AddTerminal("W", 40, 50, PinSide.Bottom);
    }

    public double Resistance { get; set; } = 10e3;
    public int Position { get; set; } = 50;
    public override bool IsInteractive => true;

    // A trimmer potentiometer: a square body with three legs in a row, A, W, B, along its front edge.
    protected override void LayOut()
    {
        if (IsPhysical)
        {
            Width = 40;
            Height = 40;
            PlacePin(Terminals[0], 10, 30, PinSide.Bottom);
            PlacePin(Terminals[1], 30, 30, PinSide.Bottom);
            PlacePin(Terminals[2], 20, 30, PinSide.Bottom);
            return;
        }
        Width = 80;
        Height = 50;
        PlacePin(Terminals[0], 0, 20, PinSide.Left);
        PlacePin(Terminals[1], 80, 20, PinSide.Right);
        PlacePin(Terminals[2], 40, 50, PinSide.Bottom);
    }

    protected override Rect2 PhysicalBody => new(4, 2, 32, 26);

    private (double Aw, double Wb) Halves()
    {
        double minimum = 1; // even turned fully, the wiper contact has a little resistance
        return (Math.Max(minimum, Resistance * Position / 100.0), Math.Max(minimum, Resistance * (100 - Position) / 100.0));
    }

    internal override void Stamp(Stamper s)
    {
        var (aw, wb) = Halves();
        s.Conductance(Terminals[0], Terminals[2], 1 / aw);
        s.Conductance(Terminals[2], Terminals[1], 1 / wb);
    }

    public override bool Interact(InteractionKind kind, Point2 local)
    {
        if (kind != InteractionKind.Click) return false;
        int before = Position;
        Position = Math.Clamp(Position + (local.X < Width / 2 ? -10 : 10), 0, 100);
        return Position != before;
    }

    public override IEnumerable<Reading> Readings
    {
        get
        {
            var (aw, wb) = Halves();
            return
            [
                new("A to W", Units.Format(aw, "Ω")),
                new("W to B", Units.Format(wb, "Ω")),
                new("Wiper voltage", Units.Format(Terminals[2].Voltage, "V")),
            ];
        }
    }

    public override IEnumerable<PropertyDescriptor> GetProperties()
    {
        foreach (var p in base.GetProperties()) yield return p;
        yield return ResistanceProperty;
        yield return PositionProperty;
    }

    public override string GetProperty(string name) => name switch
    {
        "Resistance" => Units.Compact(Resistance),
        "Position" => Position.ToString(CultureInfo.InvariantCulture),
        _ => base.GetProperty(name),
    };

    public override void SetProperty(string name, string value)
    {
        switch (name)
        {
            case "Resistance": Resistance = Units.Parse(value, Resistance, 10, 100e6); break;
            case "Position": Position = ParseInt(value, Position, 0, 100); break;
            default: base.SetProperty(name, value); break;
        }
    }
}

/// <summary>
/// Capacitor. 1 µF and above is drawn as an electrolytic with its + lead on the left (terminal 0);
/// smaller values as a ceramic disc. The charge is saved with the circuit.
/// </summary>
public sealed class Capacitor : ElectricalPart
{
    private static readonly PropertyDescriptor CapacitanceProperty =
        new("Capacitance", "Capacitance (F)", PropertyKind.Text) { Hint = "e.g. 100n (0.1µ), 10u, 100u, 1000u" };

    private double voltage; // committed voltage across the plates, + minus −

    public Capacitor() : base("CAPACITOR")
    {
        Width = 60;
        Height = 40;
        AddTerminal("+", 0, 20, PinSide.Left);
        AddTerminal("−", 60, 20, PinSide.Right);
    }

    public double Capacitance { get; set; } = 100e-6;
    public bool IsElectrolytic => Capacitance >= 1e-6;

    // Seen from above: an electrolytic is a standing can, a ceramic a small disc; both have legs one hole apart.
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
        PlacePin(Terminals[0], 0, 20, PinSide.Left);
        PlacePin(Terminals[1], 60, 20, PinSide.Right);
    }

    protected override Rect2 PhysicalBody => IsElectrolytic
        ? new(Width / 2 - 9.5, Height / 2 - 9.5, 19, 19)
        : new(Width / 2 - 6, Height / 2 - 5, 12, 10);
    public double Voltage => voltage;
    public double Current { get; private set; }

    internal override bool IsDynamic => true;

    private double lastChange;
    internal override double LastStepChange => lastChange;

    internal override void Stamp(Stamper s)
    {
        // Backward Euler: i = C/dt · (v - v_prev). With time standing still the capacitor holds its voltage,
        // modelled as a very short step (a very stiff companion conductance).
        double g = Capacitance / (s.Dt > 0 ? s.Dt : 1e-9);
        s.Conductance(Terminals[0], Terminals[1], g);
        s.Current(Terminals[1], Terminals[0], g * voltage);
    }

    internal override void Accept(double dt)
    {
        double v = Across(Terminals[0], Terminals[1]);
        if (dt > 0)
        {
            Current = Capacitance * (v - voltage) / dt;
            lastChange = Math.Abs(v - voltage);
            voltage = v;
        }
        Warning = IsElectrolytic && voltage < -1
            ? "This electrolytic capacitor is connected backwards (more voltage on − than on +). Real ones can bulge or pop. Turn it round."
            : null;
    }

    public override void Reset()
    {
        base.Reset();
        voltage = 0;
        Current = 0;
    }

    public override IEnumerable<Reading> Readings =>
    [
        new("Voltage", Units.Format(voltage, "V")),
        new("Current", Units.Format(Current, "A")),
        new("Charge", Units.Format(Capacitance * voltage, "C")),
    ];

    public override IEnumerable<PropertyDescriptor> GetProperties()
    {
        foreach (var p in base.GetProperties()) yield return p;
        yield return CapacitanceProperty;
    }

    public override string GetProperty(string name) =>
        name == CapacitanceProperty.Name ? Units.Compact(Capacitance) : base.GetProperty(name);

    public override void SetProperty(string name, string value)
    {
        if (name == CapacitanceProperty.Name) Capacitance = Units.Parse(value, Capacitance, 1e-12, 1);
        else base.SetProperty(name, value);
    }

    public override void SaveState(IDictionary<string, string> state) =>
        state["v"] = Math.Round(voltage, 4).ToString(CultureInfo.InvariantCulture);

    public override void LoadState(IReadOnlyDictionary<string, string> state) =>
        voltage = state.TryGetValue("v", out var v) ? ParseDouble(v, 0, -1000, 1000) : 0;
}
