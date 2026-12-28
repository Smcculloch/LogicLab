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

    protected override void LayOut()
    {
        if (IsPhysical)
        {
            LayOutPhysical();
            return;
        }
        Width = 60;
        Height = 40;
        PlacePin(Terminals[0], 0, 20, PinSide.Left);
        PlacePin(Terminals[1], 60, 20, PinSide.Right);
    }

    /// <summary>Sets the real part's size and terminal positions.</summary>
    protected abstract void LayOutPhysical();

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

    // A 6 mm tactile switch: four legs, 3 holes apart side to side and 2 front to back. Each side-to-side pair is
    // joined inside the switch (that is terminal 1, and terminal 2); pressing joins the two pairs.
    protected override void LayOutPhysical()
    {
        Width = 50;
        Height = 40;
        PlacePin(Terminals[0], 10, 10, PinSide.Top);
        PlacePin(Terminals[1], 10, 30, PinSide.Bottom);
    }

    public override IReadOnlyList<Leg> Legs => IsPhysical
        ?
        [
            new(new(10, 10), Terminals[0], "1"), new(new(40, 10), Terminals[0], "1"),
            new(new(10, 30), Terminals[1], "2"), new(new(40, 30), Terminals[1], "2"),
        ]
        : base.Legs;

    protected override Rect2 PhysicalBody => new(13, 8, 24, 24);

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

    // A miniature slide switch with three legs in a row. Switched on, the slider joins the middle leg (2) to the
    // left one (1); the right leg is the "off" contact, which this on/off switch leaves unconnected.
    protected override void LayOutPhysical()
    {
        Width = 40;
        Height = 20;
        PlacePin(Terminals[0], 10, 10, PinSide.Bottom);
        PlacePin(Terminals[1], 20, 10, PinSide.Bottom);
    }

    public override IReadOnlyList<Leg> Legs => IsPhysical
        ? [new(new(10, 10), Terminals[0], "1"), new(new(20, 10), Terminals[1], "2"), new(new(30, 10), null, "3")]
        : base.Legs;

    protected override Rect2 PhysicalBody => new(3, 3, 34, 14);

    public override bool Interact(InteractionKind kind, Point2 local)
    {
        if (kind != InteractionKind.Click) return false;
        IsOn = !IsOn;
        return true;
    }

    public override void SaveState(IDictionary<string, string> state) => state["on"] = Flag(IsOn);
    public override void LoadState(IReadOnlyDictionary<string, string> state) => IsOn = ReadFlag(state, "on");
}

/// <summary>Two-way switch (single pole, double throw): joins the middle contact to either of the others. Click to flip it.</summary>
public sealed class TwoWaySwitch : ElectricalPart
{
    private const double OnResistance = 0.05;

    public TwoWaySwitch() : base("BB_SWITCH2")
    {
        AddTerminal("C", 60, 30, PinSide.Right);
        AddTerminal("1", 0, 10, PinSide.Left);
        AddTerminal("0", 0, 50, PinSide.Left);
        LayOut();
    }

    public Pin Common => Terminals[0];
    public Pin Up => Terminals[1];
    public Pin Down => Terminals[2];

    /// <summary>True when the middle contact is joined to <see cref="Up"/>.</summary>
    public bool IsUp { get; set; }

    // The same miniature slide switch as the on/off one, with all three legs in use.
    protected override void LayOut()
    {
        if (IsPhysical)
        {
            Width = 40;
            Height = 20;
            PlacePin(Up, 10, 10, PinSide.Bottom);
            PlacePin(Common, 20, 10, PinSide.Bottom);
            PlacePin(Down, 30, 10, PinSide.Bottom);
            return;
        }
        Width = 60;
        Height = 60;
        PlacePin(Common, 60, 30, PinSide.Right);
        PlacePin(Up, 0, 10, PinSide.Left);
        PlacePin(Down, 0, 50, PinSide.Left);
    }

    protected override Rect2 PhysicalBody => new(3, 3, 34, 14);

    internal override void Stamp(Stamper s) => s.Conductance(Common, IsUp ? Up : Down, 1 / OnResistance);

    public override bool IsInteractive => true;

    public override bool Interact(InteractionKind kind, Point2 local)
    {
        if (kind != InteractionKind.Click) return false;
        IsUp = !IsUp;
        return true;
    }

    public override IEnumerable<Reading> Readings => [new("Joined to", IsUp ? "1" : "0")];

    public override void SaveState(IDictionary<string, string> state) => state["up"] = Flag(IsUp);
    public override void LoadState(IReadOnlyDictionary<string, string> state) => IsUp = ReadFlag(state, "up");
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

    // A handheld multimeter beside the board: wire its probe sockets to the holes you want to measure.
    public override bool PlugsIn => false;

    protected override void LayOut()
    {
        if (IsPhysical)
        {
            Width = 100;
            Height = 140;
            PlacePin(Terminals[0], 30, 140, PinSide.Bottom);
            PlacePin(Terminals[1], 70, 140, PinSide.Bottom);
            return;
        }
        Width = 80;
        Height = 60;
        PlacePin(Terminals[0], 20, 60, PinSide.Bottom);
        PlacePin(Terminals[1], 60, 60, PinSide.Bottom);
    }

    internal override void Stamp(Stamper s) => s.Conductance(Terminals[0], Terminals[1], 1 / InputResistance);

    public override IEnumerable<Reading> Readings => [new("Reading", Units.Format(Reading, "V"))];
}
