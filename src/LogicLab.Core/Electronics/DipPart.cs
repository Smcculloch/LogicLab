using LogicLab.Core.Model;

namespace LogicLab.Core.Electronics;

/// <summary>One row of a chip's pin table in the properties panel.</summary>
public readonly record struct ChipPinState(int Number, string Name, string Function, double Voltage);

/// <summary>
/// A chip in a dual in-line package (DIP). On a breadboard it straddles the centre channel, notch to the left: pins 1
/// to N/2 run left to right along the front row and the rest right to left along the back row, the rows 0.3 inch
/// (3 holes) apart, or 0.6 inch for a wide package (<see cref="RowSpan"/>). In a schematic it is a box with pins 1 to
/// N/2 down its left side and the rest up its right side.
/// </summary>
public abstract class DipPart : ElectricalPart
{
    /// <summary>Width of the schematic box.</summary>
    protected const double SchematicWidth = 160;

    protected DipPart(string typeId, IReadOnlyList<string> pinNames) : base(typeId)
    {
        foreach (var name in pinNames) AddTerminal(name, 0, 0, PinSide.Left);
        LayOut();
    }

    public int PinCount => Terminals.Count;

    /// <summary>
    /// How many holes apart the two rows of pins are: 3 (0.3 inch) for most chips, 6 for the wide 28- and 40-pin
    /// packages of memories and microprocessors. A wide chip still straddles the channel, with a free hole or two less
    /// on each side.
    /// </summary>
    public virtual int RowSpan => 3;

    /// <summary>The type printed on top of the chip.</summary>
    public abstract string PartNumber { get; }

    /// <summary>The positive supply pin (VCC or VDD).</summary>
    public abstract Pin Supply { get; }

    /// <summary>The ground pin (GND or VSS): the chip measures its logic levels from here.</summary>
    public abstract Pin Ground { get; }

    public double SupplyVoltage => Across(Supply, Ground);

    /// <summary>The pin with the number printed in the datasheet (1 is next to the notch).</summary>
    public Pin PinNumber(int number) => Terminals[number - 1];

    /// <summary>Each pin's number, name, what it is doing and its voltage, for the panel.</summary>
    public abstract IEnumerable<ChipPinState> PinStates { get; }

    protected override void LayOut()
    {
        int count = PinCount, half = count / 2;
        for (int n = 1; n <= count; n++)
        {
            bool first = n <= half;
            var pin = Terminals[n - 1];
            if (IsPhysical)
                PlacePin(pin, Pitch * (first ? n : count + 1 - n), first ? 10 + RowSpan * Pitch : 10, first ? PinSide.Bottom : PinSide.Top);
            else
                PlacePin(pin, first ? 0 : SchematicWidth, 40 + 20 * (first ? n - 1 : count - n), first ? PinSide.Left : PinSide.Right);
        }
        (Width, Height) = IsPhysical ? (Pitch * (half + 1), 20 + RowSpan * Pitch) : (SchematicWidth, 20.0 * half + 40);
    }

    protected override Rect2 PhysicalBody => new(4, 15, Width - 8, RowSpan * Pitch - 10);
}
