using LogicLab.Core.Model;

namespace LogicLab.Core.Electronics;

/// <summary>
/// NE555 timer in an 8-pin DIP. Inside: three 5 kΩ resistors from VCC to GND set CTRL (pin 5) at ⅔ VCC and a tap at
/// ⅓ VCC; one comparator sets a flip-flop when TRIG (pin 2) drops below ⅓ VCC, another resets it when THR (pin 6) rises
/// above ⅔ VCC. While it is set, OUT (pin 3) is high; while it is reset, OUT is low and DIS (pin 7) shorts to GND,
/// emptying the timing capacitor. RESET (pin 4) low forces it reset. Wired astable (RA from VCC to DIS, RB from DIS to
/// THR and TRIG, C to GND) it oscillates at about 1.44 / ((RA + 2·RB)·C): Ben Eater's clock module.
/// Figures from the NE555 datasheet: 4.5-16 V, output about 1.4 V below VCC when high (1.7 V at 100 mA), up to 200 mA.
/// </summary>
public sealed class Timer555 : DipPart
{
    public const double MinVoltage = 4.5;
    public const double MaxVoltage = 16;
    private const double DividerResistance = 5e3;
    private const double QuiescentResistance = 1.5e3;   // about 3 mA at 5 V
    // The high side is a Darlington pair: about 1.4 V below VCC at a light load, 1.7 V at 100 mA. At 5 V that is
    // 3.6 V, just enough for a 74HC input (3.5 V); 74LS inputs need only 2 V.
    private const double OutputHighDrop = 1.4;
    private const double OutputHighResistance = 3;
    private const double OutputResistance = 10;
    private const double DischargeResistance = 10;
    private const double MaxOutputCurrent = 0.2;

    private static readonly string[] Names = ["GND", "TRIG", "OUT", "RESET", "CTRL", "THR", "DIS", "VCC"];

    private bool set;
    private bool powered;

    public Timer555() : base("NE555", Names) { }

    public override string PartNumber => "NE555";
    public override Pin Supply => Terminals[7];
    public override Pin Ground => Terminals[0];
    public Pin Trigger => Terminals[1];
    public Pin Output => Terminals[2];
    public Pin ResetPin => Terminals[3];
    public Pin Control => Terminals[4];
    public Pin Threshold => Terminals[5];
    public Pin Discharge => Terminals[6];

    /// <summary>The internal flip-flop: true while OUT is high.</summary>
    public bool IsOutputHigh => powered && set;

    // ---- Electrical behaviour ---------------------------------------------------------------

    internal override bool HasLogic => true;

    internal override void Stamp(Stamper s)
    {
        s.Conductance(Supply, Ground, 1 / QuiescentResistance);
        // The divider: 5 kΩ from VCC to CTRL, then 10 kΩ (two 5 kΩ, tapped at ⅓ VCC) down to GND.
        s.Conductance(Supply, Control, 1 / DividerResistance);
        s.Conductance(Control, Ground, 1 / (2 * DividerResistance));
        if (!powered) return;
        if (set)
        {
            double g = 1 / OutputHighResistance;
            s.Conductance(Output, Supply, g);
            s.Current(Output, Supply, g * OutputHighDrop);
        }
        else
        {
            s.Conductance(Output, Ground, 1 / OutputResistance);
            s.Conductance(Discharge, Ground, 1 / DischargeResistance);
        }
    }

    internal override bool UpdateLogic(bool oneOutput)
    {
        double vcc = SupplyVoltage;
        bool wasDriving = powered;
        bool wasSet = set;
        if (vcc < 3)
        {
            powered = false;
            set = false;
            return wasDriving;
        }
        powered = true;
        double ctrl = Across(Control, Ground);
        bool reset = ResetPin.IsJoined && Across(ResetPin, Ground) < 0.7;
        // The trigger comparator wins when both fire, as in the real chip (it sets the flip-flop).
        if (reset) set = false;
        else if (Across(Trigger, Ground) < ctrl / 2) set = true;
        else if (Across(Threshold, Ground) > ctrl) set = false;
        return set != wasSet || !wasDriving;
    }

    /// <summary>Current out of OUT into the circuit (negative when it sinks current).</summary>
    public double OutputCurrent => !powered ? 0
        : set ? (Across(Supply, Output) - OutputHighDrop) / OutputHighResistance
        : -Across(Output, Ground) / OutputResistance;

    internal override void Accept(double dt)
    {
        double vcc = SupplyVoltage;
        Warning = vcc < -0.3 ? "The supply is connected backwards: VCC (pin 8) must go to +, GND (pin 1) to −."
            : vcc > MaxVoltage + 0.25 ? $"{Units.Format(vcc, "V")} is too much: an NE555 runs on 4.5-16 V."
            : powered && vcc < MinVoltage - 0.2 ? $"An NE555 needs at least 4.5 V; on {Units.Format(vcc, "V")} it may not work reliably."
            : Math.Abs(OutputCurrent) > MaxOutputCurrent ? $"OUT (pin 3) is carrying {Units.Format(Math.Abs(OutputCurrent), "A")}, more than the 200 mA it can take. Add a resistor."
            : powered && !ResetPin.IsJoined ? "RESET (pin 4) is not connected. Tie it to + so stray noise cannot reset the timer."
            : null;
    }

    public override void Reset()
    {
        base.Reset();
        set = false;
        powered = false;
    }

    // ---- Panel information ------------------------------------------------------------------

    public override IEnumerable<ChipPinState> PinStates
    {
        get
        {
            double vcc = SupplyVoltage;
            string Compare(Pin pin, double limit, string above, string below) =>
                Across(pin, Ground) > limit ? above : below;
            string[] functions =
            [
                "Ground (−)",
                $"Trigger: {Compare(Trigger, vcc / 3, "above ⅓ VCC", "below ⅓ VCC, starts a high")}",
                $"Output: {(IsOutputHigh ? "high" : "low")}",
                ResetPin.IsJoined ? $"Reset (active low): {(Across(ResetPin, Ground) < 0.7 ? "resetting" : "high, running")}" : "Reset (active low): not connected",
                "Control: ⅔ VCC from the divider",
                $"Threshold: {Compare(Threshold, 2 * vcc / 3, "above ⅔ VCC, ends the high", "below ⅔ VCC")}",
                $"Discharge: {(powered && !set ? "shorted to GND" : "open")}",
                "Supply (+)",
            ];
            for (int n = 1; n <= 8; n++)
                yield return new ChipPinState(n, Names[n - 1], functions[n - 1], Across(Terminals[n - 1], Ground));
        }
    }

    public override IEnumerable<Reading> Readings =>
    [
        new("Supply (VCC − GND)", Units.Format(SupplyVoltage, "V")),
        new("Output", IsOutputHigh ? "high" : "low"),
        new("Output current", Units.Format(OutputCurrent, "A")),
    ];

    public override void SaveState(IDictionary<string, string> state)
    {
        state["set"] = set ? "1" : "0";
        state["power"] = powered ? "1" : "0";
    }

    public override void LoadState(IReadOnlyDictionary<string, string> state)
    {
        set = state.GetValueOrDefault("set") == "1";
        powered = state.GetValueOrDefault("power") == "1";
    }
}
