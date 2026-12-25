using LogicLab.Core.Electronics.Computer;
using LogicLab.Core.Model;

namespace LogicLab.Core.Electronics;

/// <summary>
/// A 16×2 character LCD module (a "1602"): an HD44780 controller behind a 16-pin header. VSS/VDD power it; V0 sets
/// the contrast (near VSS for the darkest characters); RS picks instruction (low) or data (high); RW reads (high) or
/// writes (low); the controller takes D0-D7 (or D4-D7 in 4-bit mode) when E falls. A and K light the backlight
/// through a resistor on the module's board.
/// <para>
/// On a breadboard the header plugs into a row of holes and the board hangs beside it, as when the module is pushed
/// in at the edge of a board; rotate it to put the display above or below.
/// </para>
/// </summary>
public sealed class Lcd1602 : LogicIc
{
    private static readonly int[] DataPins = [7, 8, 9, 10, 11, 12, 13, 14];
    private const int ContrastPin = 3, RsPin = 4, RwPin = 5, EnablePin = 6, AnodePin = 15, CathodePin = 16;

    /// <summary>The module's own size: about 80 × 36 mm, its header 0.3 inch from the left edge.</summary>
    private const double ModuleWidth = 32 * Pitch, ModuleHeight = 15 * Pitch, FirstPinX = 3 * Pitch;

    /// <summary>The backlight: an LED of about 3.1 V behind a 100 Ω resistor on the module, ~19 mA from 5 V.</summary>
    private const double BacklightVoltage = 3.1, BacklightResistance = 100, BacklightFullCurrent = 0.015;

    /// <summary>The controller's bias divider seen from V0: left open, V0 floats up to VDD and nothing shows.</summary>
    private const double ContrastResistance = 10e3;

    /// <summary>The HD44780's pull-ups on RS, RW and the data lines (50-250 µA at 5 V).</summary>
    private const double PullUpResistance = 33e3;

    private readonly Hd44780 lcd = new();
    private bool backlightOn;

    public Lcd1602() : base("LCD1602", "",
    [
        new("VSS", IcPinKind.Ground, "Ground (−)"), new("VDD", IcPinKind.Supply, "Supply (+5 V)"),
        new("V0", IcPinKind.Analog, "Contrast: near VSS is darkest"),
        Input("RS", "Register select: low for instructions, high for characters"), Input("RW", "Read (high) or write (low)"),
        Input("E", "Enable: the controller takes the data when it falls"),
        .. Enumerable.Range(0, 8).Select(i => Both($"D{i}", $"Data bit {i}")),
        new("A", IcPinKind.Analog, "Backlight + (anode)"), new("K", IcPinKind.Analog, "Backlight − (cathode)"),
    ])
    {
    }

    public override string PartNumber => "1602 LCD";
    protected override bool HasFamily => false;

    /// <summary>
    /// HD44780U at 5 V: inputs high above 2.2 V and low below 0.6 V, weak outputs (it only answers reads), about
    /// 1.5 mA of supply current.
    /// </summary>
    protected override LogicSpec Spec { get; } = new(2.7, 5.5, 2.5, 0, 400, 200, 0.005, 3.3e3, 0, 0.6, 2.2, false);

    protected override bool HasPullUp(int pin) => pin is RsPin or RwPin || DataPins.Contains(pin);

    public override Pin Supply => PinNumber(2);
    public override Pin Ground => PinNumber(1);

    /// <summary>The controller: what it shows, its cursor and its memory.</summary>
    public Hd44780 Controller => lcd;

    // ---- Shape --------------------------------------------------------------------------------

    protected override void LayOut()
    {
        for (int n = 1; n <= PinCount; n++)
        {
            if (IsPhysical) PlacePin(Terminals[n - 1], FirstPinX + Pitch * (n - 1), Pitch, PinSide.Top);
            else PlacePin(Terminals[n - 1], 20 * n, 160, PinSide.Bottom);
        }
        (Width, Height) = IsPhysical ? (ModuleWidth, ModuleHeight) : (20 * (PinCount + 1), 160.0);
    }

    protected override Rect2 PhysicalBody => new(0, 2, Width, Height - 2);

    // ---- Behaviour ----------------------------------------------------------------------------

    protected override void PowerOn() => lcd.PowerOn();

    protected override void Evaluate()
    {
        bool rs = In(RsPin), rw = In(RwPin);
        if (Falling(EnablePin))
        {
            if (rw) lcd.CompleteRead(rs);
            else lcd.Write(rs, (byte)Read(DataPins));
        }

        if (In(EnablePin) && rw)
        {
            int value = lcd.ReadValue(rs);
            for (int bit = 0; bit < 8; bit++)
            {
                if (lcd.FourBit && bit < 4) Release(DataPins[bit]); // in 4-bit mode only D4-D7 answer
                else Out(DataPins[bit], (value >> bit & 1) != 0);
            }
        }
        else
        {
            Release(DataPins);
        }
    }

    internal override bool IsDynamic => true;

    internal override void BeginStep(double dt)
    {
        if (IsPowered) lcd.Elapse(dt);
    }

    internal override void Stamp(Stamper s)
    {
        base.Stamp(s);
        s.Conductance(PinNumber(ContrastPin), Supply, 1 / ContrastResistance);
        foreach (int pin in (ReadOnlySpan<int>)[RsPin, RwPin, .. DataPins])
            s.Conductance(PinNumber(pin), Supply, 1 / PullUpResistance);

        // The backlight as an LED that starts conducting at its forward voltage: off below it, the resistor above.
        // Each piece is linear, so the solve needs another iteration only when the backlight switches piece.
        var anode = PinNumber(AnodePin);
        var cathode = PinNumber(CathodePin);
        bool on = s.V(anode) - s.V(cathode) > BacklightVoltage;
        s.Limited |= on != backlightOn;
        backlightOn = on;
        double g = backlightOn ? 1 / BacklightResistance : 1e-9;
        s.Conductance(anode, cathode, g);
        s.Current(cathode, anode, g * BacklightVoltage);
    }

    /// <summary>Current through the backlight, anode to cathode.</summary>
    public double BacklightCurrent => Math.Max(0, (Across(PinNumber(AnodePin), PinNumber(CathodePin)) - BacklightVoltage) / BacklightResistance);

    /// <summary>How brightly the backlight shines, 0 to 1.</summary>
    public double Backlight => Math.Clamp(BacklightCurrent / BacklightFullCurrent, 0, 1);

    /// <summary>The voltage that drives the liquid crystal: VDD − V0.</summary>
    public double DriveVoltage => IsPowered ? Across(Supply, PinNumber(ContrastPin)) : 0;

    /// <summary>How dark a lit dot is, 0 to 1: characters appear from about 3 V of drive and are crisp from 4 V.</summary>
    public double Contrast => Math.Clamp((DriveVoltage - 2.8) / 1.2, 0, 1);

    /// <summary>
    /// How dark an unlit dot is in a row, 0 to 1. Turned up too far, the background darkens too. Before the
    /// controller is set to two lines it drives the panel harder, so the top row shows a line of dark blocks: the
    /// familiar sign of a module powered up but not yet initialised.
    /// </summary>
    public double Background(int row)
    {
        double v = DriveVoltage;
        if (!lcd.TwoLines) return row == 0 ? Math.Clamp((v - 3.4) / 1.0, 0, 0.85) : 0;
        return Math.Clamp((v - 4.7) / 1.0, 0, 0.3);
    }

    protected override string? ChipProblem() =>
        !PinNumber(ContrastPin).IsJoined
            ? "V0 (contrast) is not connected, so it floats up to VDD and the display shows nothing. Connect it to − " +
              "(or to the middle leg of a 10 kΩ potentiometer between + and −)."
            : null;

    protected override void SaveChipState(IDictionary<string, string> state) => state["lcd"] = lcd.SaveState();

    protected override void LoadChipState(IReadOnlyDictionary<string, string> state)
    {
        if (state.GetValueOrDefault("lcd") is { } saved) lcd.LoadState(saved);
    }

    public override IEnumerable<Reading> Readings =>
    [
        .. base.Readings,
        new("Contrast drive (VDD − V0)", Units.Format(DriveVoltage, "V")),
        new("Backlight", Units.Format(BacklightCurrent, "A")),
        new("Line 1", Line(0)),
        new("Line 2", Line(1)),
    ];

    /// <summary>The text on a row as characters, for the panel (custom characters show as ▫).</summary>
    public string Line(int row)
    {
        var chars = new char[16];
        for (int column = 0; column < 16; column++)
        {
            int code = lcd.CodeAt(row, column);
            chars[column] = code switch
            {
                < 0 => ' ',
                < 16 => '▫',
                0x5C => '¥',
                0x7E => '→',
                0x7F => '←',
                < 0x80 => (char)code,
                _ => '▪',
            };
        }
        return new string(chars);
    }
}
