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

    public Battery() : base("BATTERY")
    {
        Width = 60;
        Height = 80;
        AddTerminal("+", 30, 0, PinSide.Top);
        AddTerminal("−", 30, 80, PinSide.Bottom);
    }

    public double Voltage { get; set; } = 4.5;
    public Pin Positive => Terminals[0];
    public Pin Negative => Terminals[1];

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
    }

    public override string GetProperty(string name) =>
        name == VoltageProperty.Name ? Format(Voltage) : base.GetProperty(name);

    public override void SetProperty(string name, string value)
    {
        if (name == VoltageProperty.Name) Voltage = ParseDouble(value, Voltage, VoltageProperty.Min, VoltageProperty.Max);
        else base.SetProperty(name, value);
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

    internal override void Stamp(Stamper s) { }
}
