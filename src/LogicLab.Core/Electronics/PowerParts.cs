using LogicLab.Core.Model;

namespace LogicLab.Core.Electronics;

/// <summary>
/// DC supply with a small internal resistance, so shorting it gives a large (and reported) current instead of an
/// impossible equation. Drawn upright: + at the top, − at the bottom.
/// </summary>
public sealed class Battery : ElectricalPart
{
    public const double InternalResistance = 0.2;
    public const double ShortCircuitCurrent = 2;

    private static readonly PropertyDescriptor VoltageProperty =
        new("Voltage", "Voltage (V)", PropertyKind.Number) { Min = 0.5, Max = 24, Hint = "2 × AA = 3 V, 3 × AA = 4.5 V, USB = 5 V" };

    private const string PlusFirst = "+ −", MinusFirst = "− +";

    private static readonly PropertyDescriptor LeadsProperty =
        new("Leads", "Lead order", PropertyKind.Choice)
        {
            Choices = [PlusFirst, MinusFirst],
            Hint = "Which side the red (+) and black (−) leads come out. Swap them when the holder is turned and its wires would cross.",
        };

    public Battery() : base("BATTERY")
    {
        Width = 60;
        Height = 80;
        AddTerminal("+", 30, 0, PinSide.Top);
        AddTerminal("−", 30, 80, PinSide.Bottom);
    }

    public double Voltage { get; set; } = 4.5;

    /// <summary>On a breadboard: the − lead comes out where the + lead usually does, and the other way round.</summary>
    public bool LeadsSwapped { get; private set; }
    public Pin Positive => Terminals[0];
    public Pin Negative => Terminals[1];

    // A battery holder beside the board, its red (+) and black (−) leads coming out of the top.
    public override bool PlugsIn => false;

    protected override void LayOut()
    {
        if (IsPhysical)
        {
            Width = 80;
            Height = 120;
            // Only the positions swap: the pins keep their indexes, so wires stay on the same pole.
            PlacePin(Positive, LeadsSwapped ? 50 : 30, 0, PinSide.Top);
            PlacePin(Negative, LeadsSwapped ? 30 : 50, 0, PinSide.Top);
            return;
        }
        Width = 60;
        Height = 80;
        PlacePin(Positive, 30, 0, PinSide.Top);
        PlacePin(Negative, 30, 80, PinSide.Bottom);
    }

    /// <summary>Current delivered out of the + terminal.</summary>
    public double Current { get; private set; }

    internal override void Stamp(Stamper s)
    {
        // Thevenin source (Voltage in series with R) as its Norton equivalent: Voltage/R in parallel with R.
        double g = 1 / InternalResistance;
        s.Conductance(Positive, Negative, g);
        s.Current(Negative, Positive, Voltage * g);
    }

    internal override void Accept(double dt)
    {
        Current = (Voltage - Across(Positive, Negative)) / InternalResistance;
        Warning = Current > ShortCircuitCurrent
            ? $"Short circuit! {Units.Format(Current, "A")} is flowing straight from + to −. A real battery would get hot and drain fast. Check for a wire joining + to − without a part in between."
            : null;
    }

    public override IEnumerable<Reading> Readings =>
    [
        new("Terminal voltage", Units.Format(Across(Positive, Negative), "V")),
        new("Current", Units.Format(Current, "A")),
        new("Power", Units.Format(Current * Across(Positive, Negative), "W")),
    ];

    public override IEnumerable<PropertyDescriptor> GetProperties()
    {
        foreach (var p in base.GetProperties()) yield return p;
        yield return VoltageProperty;
        if (IsPhysical) yield return LeadsProperty; // the schematic symbol is always + at the top
    }

    public override string GetProperty(string name) => name switch
    {
        _ when name == VoltageProperty.Name => Format(Voltage),
        _ when name == LeadsProperty.Name => LeadsSwapped ? MinusFirst : PlusFirst,
        _ => base.GetProperty(name),
    };

    public override void SetProperty(string name, string value)
    {
        if (name == VoltageProperty.Name)
        {
            Voltage = ParseDouble(value, Voltage, VoltageProperty.Min, VoltageProperty.Max);
        }
        else if (name == LeadsProperty.Name)
        {
            LeadsSwapped = value == MinusFirst;
            LayOut();
        }
        else
        {
            base.SetProperty(name, value);
        }
    }
}

/// <summary>The 0 V reference. Every terminal wired to a ground symbol is the same node.</summary>
public sealed class Ground : ElectricalPart
{
    public Ground() : base("GROUND")
    {
        Width = 40;
        Height = 40;
        AddTerminal("GND", 20, 0, PinSide.Top);
    }

    /// <summary>A schematic symbol: a real breadboard has no ground symbol, only the wire to the battery's −.</summary>
    public override bool PlugsIn => false;

    internal override void Stamp(Stamper s) { }
}

/// <summary>
/// "+V" supply rail symbol. Every rail symbol is joined to every other one (like ground symbols), so a circuit needs
/// just one wire from the battery's + to a rail, instead of a wire to every part that needs power.
/// </summary>
public sealed class SupplyRail : ElectricalPart
{
    public SupplyRail() : base("RAIL")
    {
        Width = 40;
        Height = 40;
        AddTerminal("+V", 20, 40, PinSide.Bottom);
    }

    public override bool PlugsIn => false;

    internal override void Stamp(Stamper s) { }
}
