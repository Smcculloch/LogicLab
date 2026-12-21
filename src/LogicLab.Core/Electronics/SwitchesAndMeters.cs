using LogicLab.Core.Model;

namespace LogicLab.Core.Electronics;

/// <summary>Base for switches: a near-zero resistance when closed, an open circuit otherwise.</summary>
public abstract class SwitchPart : ElectricalPart
{
    private const double ClosedResistance = 0.05;

    protected SwitchPart(string typeId) : base(typeId)
    {
        Width = 60;
        Height = 40;
        AddTerminal("1", 0, 20, PinSide.Left);
        AddTerminal("2", 60, 20, PinSide.Right);
    }

    public abstract bool IsClosed { get; }
    public override bool IsInteractive => true;

    internal override void Stamp(Stamper s)
    {
        if (IsClosed) s.Conductance(Terminals[0], Terminals[1], 1 / ClosedResistance);
    }

    public override IEnumerable<Reading> Readings =>
    [
        new("State", IsClosed ? "Closed (conducting)" : "Open"),
        new("Current", Units.Format(IsClosed ? Math.Abs(Across(Terminals[0], Terminals[1])) / ClosedResistance : 0, "A")),
    ];
}

/// <summary>Momentary tactile push button: closed only while held down.</summary>
public sealed class TactileButton : SwitchPart
{
    public TactileButton() : base("BB_BUTTON") { }

    public bool IsPressed { get; set; }
    public override bool IsClosed => IsPressed;

    public override bool Interact(InteractionKind kind, Point2 local)
    {
        bool pressed = kind switch
        {
            InteractionKind.Press => true,
            InteractionKind.Release => false,
            _ => IsPressed,
        };
        if (pressed == IsPressed) return false;
        IsPressed = pressed;
        return true;
    }
}

/// <summary>Slide switch (single pole, single throw): click to toggle on and off.</summary>
public sealed class SlideSwitch : SwitchPart
{
    public SlideSwitch() : base("BB_SWITCH") { }

    public bool IsOn { get; set; }
    public override bool IsClosed => IsOn;

    public override bool Interact(InteractionKind kind, Point2 local)
    {
        if (kind != InteractionKind.Click) return false;
        IsOn = !IsOn;
        return true;
    }

    public override void SaveState(IDictionary<string, string> state) => state["on"] = Flag(IsOn);
    public override void LoadState(IReadOnlyDictionary<string, string> state) => IsOn = ReadFlag(state, "on");
}

/// <summary>Digital voltmeter: shows the voltage of its red (+) probe relative to its black (COM) probe. 10 MΩ input.</summary>
public sealed class Voltmeter : ElectricalPart
{
    private const double InputResistance = 10e6;

    public Voltmeter() : base("VOLTMETER")
    {
        Width = 80;
        Height = 60;
        AddTerminal("+", 20, 60, PinSide.Bottom);
        AddTerminal("COM", 60, 60, PinSide.Bottom);
    }

    public double Reading => Across(Terminals[0], Terminals[1]);

    internal override void Stamp(Stamper s) => s.Conductance(Terminals[0], Terminals[1], 1 / InputResistance);

    public override IEnumerable<Reading> Readings => [new("Reading", Units.Format(Reading, "V"))];
}
