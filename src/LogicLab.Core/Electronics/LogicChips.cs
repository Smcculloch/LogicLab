using System.Globalization;
using LogicLab.Core.Model;

namespace LogicLab.Core.Electronics;

/// <summary>
/// The two 74-series families on a hobby bench. 74HC is CMOS: it runs on 2-6 V, its inputs draw no current (so one left
/// unconnected floats and reads at random) and its outputs swing rail to rail. 74LS is TTL, as in Ben Eater's builds:
/// it needs 5 V, an unconnected input reads high, and its high output sits a diode drop or two below the supply.
/// </summary>
public enum LogicFamily { HC, LS }

/// <summary>
/// What a chip's pin does. A <see cref="Bidirectional"/> pin (a data bus) reads its level like an input and drives it
/// like an output when the chip chooses to; the rest of the time it lets go. An <see cref="Analog"/> pin is handled by
/// the chip's own stamp (an LCD's contrast input); a <see cref="NotConnected"/> pin goes nowhere inside.
/// </summary>
public enum IcPinKind { Input, Output, Supply, Ground, Bidirectional, Analog, NotConnected }

/// <summary>
/// One pin of a logic chip, as its datasheet describes it. <paramref name="Section"/> groups the pins of one gate or
/// flip-flop (0: the whole chip), so an unconnected input only matters when its own section's output is used.
/// </summary>
public sealed record IcPin(string Name, IcPinKind Kind, string Description, int Section = 0);

/// <summary>
/// A digital chip in a DIP package: a 74-series logic chip, or a memory or microprocessor with its own
/// <see cref="Spec"/>. Each input pin reads its voltage (from the chip's GND pin) as high or low at the thresholds,
/// keeping its last level in between; each output pulls its pin towards VCC or GND through the output resistance, or
/// lets go (high impedance). Subclasses describe their pins and implement <see cref="Evaluate"/> with <see cref="In"/>,
/// <see cref="Rising"/>, <see cref="Falling"/>, <see cref="Out"/> and <see cref="Release"/>.
/// Electrical figures are typical datasheet values at 4.5-5 V.
/// </summary>
public abstract class LogicIc : DipPart
{
    private enum Drive : byte { Off, Low, High }

    /// <summary>
    /// A chip's electrical behaviour: supply range, the supply below which the chip does nothing, output stage (high
    /// side: a drop below VCC and a resistance; low side: a resistance), the most current an output should carry,
    /// the supply current (as a resistance), the pull-up a TTL input has inside, and the input thresholds: fractions
    /// of the supply for CMOS levels, or volts for TTL-compatible inputs.
    /// </summary>
    protected internal sealed record LogicSpec(
        double MinSupply, double MaxSupply, double PowerOn, double HighDrop, double HighResistance, double LowResistance,
        double MaxCurrent, double QuiescentResistance, double InputPullUp,
        double LowThreshold, double HighThreshold, bool ThresholdsScale);

    private static readonly LogicSpec Hc = new(2, 6, 1.5, 0, 50, 50, 0.025, 1e6, 0, 0.3, 0.7, true);
    private static readonly LogicSpec Ls = new(4.75, 5.25, 3, 1.4, 100, 25, 0.03, 2e3, 20e3, 0.8, 2.0, false);

    /// <summary>
    /// A 5 V CMOS chip with TTL-compatible inputs (high above 2 V, low below 0.8 V), as memories and the 65xx family
    /// are, so 74LS outputs drive them reliably.
    /// </summary>
    protected static readonly LogicSpec CmosTtlInputs = new(4.5, 5.5, 2.5, 0, 50, 50, 0.025, 50e3, 0, 0.8, 2.0, false);

    private static readonly PropertyDescriptor FamilyProperty = new("Family", "Logic family", PropertyKind.Choice)
    {
        Choices = ["74HC", "74LS"],
        Hint = "74HC (CMOS) runs on 2-6 V; tie every input it uses to + or −. 74LS (TTL), as in Ben Eater's builds, needs 5 V, and an input left unconnected reads high.",
    };

    private readonly IcPin[] pins;
    private readonly string number;
    private readonly int supply, ground;
    private readonly bool[] level;
    private readonly bool[] previous;
    private readonly Drive[] drive;
    private readonly Drive[] next;
    private bool powered;

    /// <param name="typeId">The saved type, family-neutral ("IC7400").</param>
    /// <param name="number">The part number after the family ("00" makes 74HC00 or 74LS00).</param>
    protected LogicIc(string typeId, string number, IcPin[] pins) : base(typeId, pins.Select(p => p.Name).ToArray())
    {
        this.pins = pins;
        this.number = number;
        supply = Array.FindIndex(pins, p => p.Kind == IcPinKind.Supply);
        ground = Array.FindIndex(pins, p => p.Kind == IcPinKind.Ground);
        level = new bool[pins.Length];
        previous = new bool[pins.Length];
        drive = new Drive[pins.Length];
        next = new Drive[pins.Length];
    }

    public LogicFamily Family { get; set; } = LogicFamily.HC;

    public override string PartNumber => (Family == LogicFamily.HC ? "74HC" : "74LS") + number;

    /// <summary>
    /// True for 74-series chips, which come in both families (the "Family" property). Chips with one datasheet of their
    /// own (memories, microprocessors) override <see cref="Spec"/> and <see cref="PartNumber"/> and return false.
    /// </summary>
    protected virtual bool HasFamily => true;

    public override Pin Supply => Terminals[supply];
    public override Pin Ground => Terminals[ground];

    /// <summary>True while the supply is high enough for the chip to work.</summary>
    public bool IsPowered => powered;

    public IReadOnlyList<IcPin> Pinout => pins;

    /// <summary>The chip's electrical behaviour; by default that of its family.</summary>
    protected virtual LogicSpec Spec => Family == LogicFamily.HC ? Hc : Ls;

    /// <summary>Works out the outputs from the inputs (and any stored state). Pins are numbered as in the datasheet.</summary>
    protected new abstract void Evaluate();

    /// <summary>Clears stored state, as at power-on.</summary>
    protected virtual void PowerOn() { }

    /// <summary>The level an input pin reads.</summary>
    protected new bool In(int pin) => level[pin - 1];

    /// <summary>True when an input has just gone from low to high (a rising clock edge).</summary>
    protected bool Rising(int pin) => level[pin - 1] && !previous[pin - 1];

    /// <summary>True when an input has just gone from high to low (a falling clock edge).</summary>
    protected bool Falling(int pin) => !level[pin - 1] && previous[pin - 1];

    /// <summary>True while the chip drives the pin (high or low) rather than letting it go.</summary>
    protected bool IsDriving(int pin) => drive[pin - 1] != Drive.Off;

    /// <summary>Drives an output pin high or low.</summary>
    protected new void Out(int pin, bool high) => next[pin - 1] = high ? Drive.High : Drive.Low;

    /// <summary>Lets go of an output pin (high impedance), as a tri-state output does when disabled.</summary>
    protected void Release(int pin) => next[pin - 1] = Drive.Off;

    /// <summary>Reads a group of input pins as a binary number, the first pin being bit 0.</summary>
    protected int Read(params ReadOnlySpan<int> bits)
    {
        int value = 0;
        for (int i = 0; i < bits.Length; i++)
            if (In(bits[i])) value |= 1 << i;
        return value;
    }

    /// <summary>Drives a group of output pins with a binary number, the first pin being bit 0.</summary>
    protected void Write(int value, params ReadOnlySpan<int> bits)
    {
        for (int i = 0; i < bits.Length; i++) Out(bits[i], (value >> i & 1) != 0);
    }

    /// <summary>Lets go of a group of pins.</summary>
    protected void Release(ReadOnlySpan<int> pins)
    {
        foreach (int pin in pins) Release(pin);
    }

    // ---- Electrical behaviour ---------------------------------------------------------------

    /// <summary>
    /// Below <c>Low</c> an input reads low, above <c>High</c> high; in between it keeps its last level. CMOS thresholds
    /// scale with the supply (30 % and 70 %); TTL's are fixed at 0.8 V and 2 V.
    /// </summary>
    private (double Low, double High) Thresholds(double vcc)
    {
        var spec = Spec;
        return spec.ThresholdsScale ? (spec.LowThreshold * vcc, spec.HighThreshold * vcc) : (spec.LowThreshold, spec.HighThreshold);
    }

    private static bool Reads(IcPinKind kind) => kind is IcPinKind.Input or IcPinKind.Bidirectional;

    /// <summary>
    /// True when an input pin is pulled up inside the chip, so it reads high left unconnected rather than floating.
    /// TTL inputs are; some CMOS chips (an LCD controller's data lines) have pull-ups on particular pins.
    /// </summary>
    protected virtual bool HasPullUp(int pin) => Spec.InputPullUp > 0;

    internal override bool HasLogic => true;

    internal override bool UpdateLogic(bool oneOutput)
    {
        var spec = Spec;
        double vcc = SupplyVoltage;
        if (vcc < spec.PowerOn)
        {
            bool wasDriving = drive.Any(d => d != Drive.Off);
            powered = false;
            Array.Fill(drive, Drive.Off);
            return wasDriving;
        }

        bool powerOn = !powered;
        powered = true;
        var (low, high) = Thresholds(vcc);
        for (int i = 0; i < pins.Length; i++)
        {
            if (!Reads(pins[i].Kind)) continue;
            double v = Across(Terminals[i], Ground);
            if (v > high) level[i] = true;
            else if (v < low) level[i] = false;
        }
        if (powerOn)
        {
            Array.Copy(level, previous, level.Length); // no clock edge at power-on
            PowerOn();
        }

        Array.Copy(drive, next, drive.Length);
        Evaluate();
        Array.Copy(level, previous, level.Length);

        bool changed = false;
        for (int i = 0; i < drive.Length; i++)
        {
            if (next[i] == drive[i]) continue;
            drive[i] = next[i];
            changed = true;
            if (oneOutput) break;
        }
        return changed || powerOn;
    }

    internal override void Stamp(Stamper s)
    {
        var spec = Spec;
        s.Conductance(Supply, Ground, 1 / spec.QuiescentResistance);
        for (int i = 0; i < pins.Length; i++)
        {
            var pin = Terminals[i];
            if (pins[i].Kind == IcPinKind.Input && spec.InputPullUp > 0)
            {
                s.Conductance(pin, Supply, 1 / spec.InputPullUp); // a TTL input pulls itself up: left open, it reads high
            }
            else if (drive[i] == Drive.High)
            {
                double g = 1 / spec.HighResistance;
                s.Conductance(pin, Supply, g);
                if (spec.HighDrop > 0) s.Current(pin, Supply, g * spec.HighDrop); // sits HighDrop below VCC
            }
            else if (drive[i] == Drive.Low)
            {
                s.Conductance(pin, Ground, 1 / spec.LowResistance);
            }
        }
    }

    /// <summary>Current out of an output pin into the circuit (negative when it sinks current).</summary>
    public double OutputCurrent(int pinNumber)
    {
        var spec = Spec;
        var pin = Terminals[pinNumber - 1];
        return drive[pinNumber - 1] switch
        {
            Drive.High => (Across(Supply, pin) - spec.HighDrop) / spec.HighResistance,
            Drive.Low => -Across(pin, Ground) / spec.LowResistance,
            _ => 0,
        };
    }

    internal override void Accept(double dt) => Warning = FindProblem() ?? (powered ? ChipProblem() : null);

    /// <summary>A problem particular to the chip (a program that does not assemble, say), checked after the wiring.</summary>
    protected virtual string? ChipProblem() => null;

    private string? FindProblem()
    {
        var spec = Spec;
        double vcc = SupplyVoltage;
        int vccPin = Supply.Index + 1, gndPin = Ground.Index + 1;
        if (vcc < -0.3)
            return $"The supply is connected backwards: VCC (pin {vccPin}) must go to +, GND (pin {gndPin}) to −.";
        if (vcc > spec.MaxSupply + 0.25)
            return $"{Units.Format(vcc, "V")} is too much: a {PartNumber} runs on {Units.Format(spec.MinSupply, "V")}-{Units.Format(spec.MaxSupply, "V")}.";
        if (!powered) return null;
        if (HasFamily && Family == LogicFamily.LS && vcc < 4.5)
            return $"74LS chips need 5 V (4.75-5.25 V); on {Units.Format(vcc, "V")} they may not work reliably. Use a 5 V supply, or set the family to 74HC.";
        if (!HasFamily && vcc < spec.MinSupply - 0.25)
            return $"A {PartNumber} needs {Units.Format(spec.MinSupply, "V")}-{Units.Format(spec.MaxSupply, "V")}; on {Units.Format(vcc, "V")} it may not work reliably.";
        if (Unsettled)
            return "Its outputs never settle: they feed back to its inputs in a loop that keeps flipping them (a real chip would oscillate very fast).";

        for (int n = 1; n <= pins.Length; n++)
        {
            double current = Math.Abs(OutputCurrent(n));
            if (current > spec.MaxCurrent)
                return $"Pin {n} ({pins[n - 1].Name}) is carrying {Units.Format(current, "A")}; a {PartNumber} output can take about {Units.Format(spec.MaxCurrent, "A")}. " +
                       "Put a resistor (220 Ω or more) in series with the LED, and don't join two outputs together.";
        }

        var (low, high) = Thresholds(vcc);
        for (int n = 1; n <= pins.Length; n++)
        {
            double v = Across(Terminals[n - 1], Ground);
            bool reading = pins[n - 1].Kind == IcPinKind.Input || pins[n - 1].Kind == IcPinKind.Bidirectional && drive[n - 1] == Drive.Off;
            if (reading && Terminals[n - 1].IsJoined && v > low + 0.05 && v < high - 0.05)
                return $"Pin {n} ({pins[n - 1].Name}) is at {Units.Format(v, "V")}: neither low (below {Units.Format(low, "V")}) nor high (above {Units.Format(high, "V")}), so it reads at random. " +
                       (spec.InputPullUp > 0
                           ? "A TTL input pulls itself up: a pull-down resistor must be small (1 kΩ or less)."
                           : pins[n - 1].Kind == IcPinKind.Bidirectional
                               ? "Are two chips driving the bus at once, one high and one low?"
                               : "Check what drives it: a resistor divider or a weak pull-up?");
        }

        {
            for (int n = 1; n <= pins.Length; n++)
            {
                var pin = pins[n - 1];
                if (pin.Kind == IcPinKind.Input && !HasPullUp(n) && !Terminals[n - 1].IsJoined && SectionIsUsed(pin.Section))
                    return $"Pin {n} ({pin.Name}) is not connected. A CMOS input left floating picks up noise and can read either way: " +
                           "tie it to + or − (through a resistor if a button drives it).";
            }
        }
        return null;
    }

    /// <summary>True when an output of the section (or, for section 0, any output) goes somewhere.</summary>
    private bool SectionIsUsed(int section)
    {
        for (int i = 0; i < pins.Length; i++)
            if (pins[i].Kind is IcPinKind.Output or IcPinKind.Bidirectional && (section == 0 || pins[i].Section == section) && Terminals[i].IsJoined)
                return true;
        return false;
    }

    public override void Reset()
    {
        base.Reset();
        powered = false;
        Array.Fill(drive, Drive.Off);
        Array.Clear(level);
        Array.Clear(previous);
        PowerOn();
    }

    // ---- Panel information ------------------------------------------------------------------

    public override IEnumerable<ChipPinState> PinStates
    {
        get
        {
            for (int n = 1; n <= pins.Length; n++)
            {
                var pin = pins[n - 1];
                string state = pin.Kind switch
                {
                    IcPinKind.Supply => "Supply (+)",
                    IcPinKind.Ground => "Ground (−)",
                    _ when !powered => $"{pin.Description} (chip off)",
                    IcPinKind.NotConnected => "Not connected inside",
                    IcPinKind.Analog => $"{pin.Description}",
                    IcPinKind.Input when !HasPullUp(n) && !Terminals[n - 1].IsJoined => $"{pin.Description}: floating",
                    IcPinKind.Input => $"{pin.Description}: {(level[n - 1] ? "high" : "low")}",
                    IcPinKind.Bidirectional => drive[n - 1] switch
                    {
                        Drive.High => $"{pin.Description}: driving high",
                        Drive.Low => $"{pin.Description}: driving low",
                        _ when !Terminals[n - 1].IsJoined => $"{pin.Description}: not connected",
                        _ => $"{pin.Description}: reading {(level[n - 1] ? "high" : "low")}",
                    },
                    _ => drive[n - 1] switch
                    {
                        Drive.High => $"{pin.Description}: high",
                        Drive.Low => $"{pin.Description}: low",
                        _ => $"{pin.Description}: off",
                    },
                };
                yield return new ChipPinState(n, pin.Name, state, Across(Terminals[n - 1], Ground));
            }
        }
    }

    public override IEnumerable<Reading> Readings =>
    [
        new("Supply (VCC − GND)", Units.Format(SupplyVoltage, "V")),
        new("Supply current", Units.Format(Math.Max(0, SupplyVoltage / Spec.QuiescentResistance
            + Enumerable.Range(1, pins.Length).Sum(n => Math.Max(0, OutputCurrent(n)))), "A")),
    ];

    // ---- Properties and state ---------------------------------------------------------------

    public override IEnumerable<PropertyDescriptor> GetProperties()
    {
        foreach (var p in base.GetProperties()) yield return p;
        if (HasFamily) yield return FamilyProperty;
    }

    public override string GetProperty(string name) =>
        HasFamily && name == FamilyProperty.Name ? (Family == LogicFamily.HC ? "74HC" : "74LS") : base.GetProperty(name);

    public override void SetProperty(string name, string value)
    {
        if (HasFamily && name == FamilyProperty.Name) Family = value == "74LS" ? LogicFamily.LS : LogicFamily.HC;
        else base.SetProperty(name, value);
    }

    /// <summary>
    /// Saves the input levels and output drive as well as the chip's own state, so undo and reloading never fabricate a
    /// clock edge or lose a count.
    /// </summary>
    public override void SaveState(IDictionary<string, string> state)
    {
        state["power"] = powered ? "1" : "0";
        state["in"] = new string(level.Select(l => l ? '1' : '0').ToArray());
        state["out"] = new string(drive.Select(d => d switch { Drive.High => 'H', Drive.Low => 'L', _ => '-' }).ToArray());
        SaveChipState(state);
    }

    public override void LoadState(IReadOnlyDictionary<string, string> state)
    {
        powered = state.GetValueOrDefault("power") == "1";
        if (state.GetValueOrDefault("in") is { } inputs && inputs.Length == level.Length)
            for (int i = 0; i < level.Length; i++) level[i] = previous[i] = inputs[i] == '1';
        if (state.GetValueOrDefault("out") is { } outputs && outputs.Length == drive.Length)
            for (int i = 0; i < drive.Length; i++) drive[i] = outputs[i] switch { 'H' => Drive.High, 'L' => Drive.Low, _ => Drive.Off };
        LoadChipState(state);
    }

    protected virtual void SaveChipState(IDictionary<string, string> state) { }

    protected virtual void LoadChipState(IReadOnlyDictionary<string, string> state) { }

    protected static int ParseState(IReadOnlyDictionary<string, string> state, string key) =>
        int.TryParse(state.GetValueOrDefault(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;

    protected static string FormatState(int value) => value.ToString(CultureInfo.InvariantCulture);

    // ---- Pin helpers for subclasses ---------------------------------------------------------

    protected static IcPin Input(string name, string description, int section = 0) => new(name, IcPinKind.Input, description, section);
    protected static IcPin Output(string name, string description, int section = 0) => new(name, IcPinKind.Output, description, section);
    protected static IcPin Both(string name, string description, int section = 0) => new(name, IcPinKind.Bidirectional, description, section);
    protected static IcPin NoConnection => new("NC", IcPinKind.NotConnected, "Not connected");
    protected static IcPin Vcc => new("VCC", IcPinKind.Supply, "Supply (+)");
    protected static IcPin Gnd => new("GND", IcPinKind.Ground, "Ground (−)");

    /// <summary>A name with a bar over it, for an active-low pin (CLR̅ is low to clear).</summary>
    protected static string Bar(string name) => string.Concat(name.Select(c => char.IsLetter(c) ? $"{c}\u0305" : c.ToString()));
}

// ---- Gates ----------------------------------------------------------------------------------

/// <summary>Four 2-input gates in the 14-pin layout shared by the 7400, 7408, 7432 and 7486.</summary>
public abstract class QuadGateIc(string typeId, string number, string gate)
    : LogicIc(typeId, number, GatePins(gate))
{
    private static IcPin[] GatePins(string gate) =>
    [
        Input("1A", "Gate 1 input A", 1), Input("1B", "Gate 1 input B", 1), Output("1Y", $"Gate 1 {gate} output", 1),
        Input("2A", "Gate 2 input A", 2), Input("2B", "Gate 2 input B", 2), Output("2Y", $"Gate 2 {gate} output", 2),
        Gnd,
        Output("3Y", $"Gate 3 {gate} output", 3), Input("3A", "Gate 3 input A", 3), Input("3B", "Gate 3 input B", 3),
        Output("4Y", $"Gate 4 {gate} output", 4), Input("4A", "Gate 4 input A", 4), Input("4B", "Gate 4 input B", 4),
        Vcc,
    ];

    protected abstract bool Apply(bool a, bool b);

    protected override void Evaluate()
    {
        Out(3, Apply(In(1), In(2)));
        Out(6, Apply(In(4), In(5)));
        Out(8, Apply(In(9), In(10)));
        Out(11, Apply(In(12), In(13)));
    }
}

/// <summary>7400: four 2-input NAND gates. Any logic can be built from NANDs alone.</summary>
public sealed class Ic7400() : QuadGateIc("IC7400", "00", "NAND")
{
    protected override bool Apply(bool a, bool b) => !(a && b);
}

/// <summary>7408: four 2-input AND gates.</summary>
public sealed class Ic7408() : QuadGateIc("IC7408", "08", "AND")
{
    protected override bool Apply(bool a, bool b) => a && b;
}

/// <summary>7432: four 2-input OR gates.</summary>
public sealed class Ic7432() : QuadGateIc("IC7432", "32", "OR")
{
    protected override bool Apply(bool a, bool b) => a || b;
}

/// <summary>7486: four 2-input XOR gates.</summary>
public sealed class Ic7486() : QuadGateIc("IC7486", "86", "XOR")
{
    protected override bool Apply(bool a, bool b) => a != b;
}

/// <summary>7402: four 2-input NOR gates. Unlike the 7400, each gate's output comes before its inputs.</summary>
public sealed class Ic7402() : LogicIc("IC7402", "02",
[
    Output("1Y", "Gate 1 NOR output", 1), Input("1A", "Gate 1 input A", 1), Input("1B", "Gate 1 input B", 1),
    Output("2Y", "Gate 2 NOR output", 2), Input("2A", "Gate 2 input A", 2), Input("2B", "Gate 2 input B", 2),
    Gnd,
    Input("3A", "Gate 3 input A", 3), Input("3B", "Gate 3 input B", 3), Output("3Y", "Gate 3 NOR output", 3),
    Input("4A", "Gate 4 input A", 4), Input("4B", "Gate 4 input B", 4), Output("4Y", "Gate 4 NOR output", 4),
    Vcc,
])
{
    protected override void Evaluate()
    {
        Out(1, !(In(2) || In(3)));
        Out(4, !(In(5) || In(6)));
        Out(10, !(In(8) || In(9)));
        Out(13, !(In(11) || In(12)));
    }
}

/// <summary>7404: six inverters (NOT gates).</summary>
public sealed class Ic7404() : LogicIc("IC7404", "04",
[
    Input("1A", "Inverter 1 input", 1), Output("1Y", "Inverter 1 output", 1),
    Input("2A", "Inverter 2 input", 2), Output("2Y", "Inverter 2 output", 2),
    Input("3A", "Inverter 3 input", 3), Output("3Y", "Inverter 3 output", 3),
    Gnd,
    Output("4Y", "Inverter 4 output", 4), Input("4A", "Inverter 4 input", 4),
    Output("5Y", "Inverter 5 output", 5), Input("5A", "Inverter 5 input", 5),
    Output("6Y", "Inverter 6 output", 6), Input("6A", "Inverter 6 input", 6),
    Vcc,
])
{
    protected override void Evaluate()
    {
        Out(2, !In(1));
        Out(4, !In(3));
        Out(6, !In(5));
        Out(8, !In(9));
        Out(10, !In(11));
        Out(12, !In(13));
    }
}

// ---- Flip-flops, counters, shift registers --------------------------------------------------

/// <summary>
/// 7474: two D flip-flops. On a rising clock edge Q takes the level of D. PRE̅ (low) sets Q and CLR̅ (low) clears it
/// at once, whatever the clock does; both low at the same time makes Q and Q̅ both high.
/// </summary>
public sealed class Ic7474() : LogicIc("IC7474", "74",
[
    Input(Bar("1CLR"), "Flip-flop 1 clear (active low)", 1), Input("1D", "Flip-flop 1 data", 1),
    Input("1CLK", "Flip-flop 1 clock (rising edge)", 1), Input(Bar("1PRE"), "Flip-flop 1 preset (active low)", 1),
    Output("1Q", "Flip-flop 1 Q", 1), Output(Bar("1Q"), "Flip-flop 1 Q inverted", 1),
    Gnd,
    Output(Bar("2Q"), "Flip-flop 2 Q inverted", 2), Output("2Q", "Flip-flop 2 Q", 2),
    Input(Bar("2PRE"), "Flip-flop 2 preset (active low)", 2), Input("2CLK", "Flip-flop 2 clock (rising edge)", 2),
    Input("2D", "Flip-flop 2 data", 2), Input(Bar("2CLR"), "Flip-flop 2 clear (active low)", 2),
    Vcc,
])
{
    private bool q1, q2;

    public bool Q1 => q1;
    public bool Q2 => q2;

    protected override void PowerOn() => q1 = q2 = false;

    protected override void Evaluate()
    {
        q1 = FlipFlop(q1, clear: 1, data: 2, clock: 3, preset: 4, q: 5, notQ: 6);
        q2 = FlipFlop(q2, clear: 13, data: 12, clock: 11, preset: 10, q: 9, notQ: 8);
    }

    private bool FlipFlop(bool state, int clear, int data, int clock, int preset, int q, int notQ)
    {
        bool clearing = !In(clear), presetting = !In(preset);
        if (clearing && presetting)
        {
            Out(q, true);
            Out(notQ, true);
            return state;
        }
        if (clearing) state = false;
        else if (presetting) state = true;
        else if (Rising(clock)) state = In(data);
        Out(q, state);
        Out(notQ, !state);
        return state;
    }

    protected override void SaveChipState(IDictionary<string, string> state) => state["q"] = FormatState((q1 ? 1 : 0) | (q2 ? 2 : 0));

    protected override void LoadChipState(IReadOnlyDictionary<string, string> state)
    {
        int q = ParseState(state, "q");
        q1 = (q & 1) != 0;
        q2 = (q & 2) != 0;
    }
}

/// <summary>
/// 74161: 4-bit binary counter. On each rising clock edge it counts up while ENP and ENT are both high, or loads
/// A-D while LOAD̅ is low. CLR̅ (low) clears it at once. RCO goes high at 15 while ENT is high, to chain counters.
/// </summary>
public sealed class Ic74161() : LogicIc("IC74161", "161",
[
    Input(Bar("CLR"), "Clear (active low)"), Input("CLK", "Clock (rising edge)"),
    Input("A", "Load input A (bit 0)"), Input("B", "Load input B (bit 1)"), Input("C", "Load input C (bit 2)"), Input("D", "Load input D (bit 3)"),
    Input("ENP", "Count enable P"), Gnd,
    Input(Bar("LOAD"), "Load (active low)"), Input("ENT", "Count enable T"),
    Output("QD", "Count bit 3"), Output("QC", "Count bit 2"), Output("QB", "Count bit 1"), Output("QA", "Count bit 0"),
    Output("RCO", "Ripple carry out"), Vcc,
])
{
    private int count;

    /// <summary>The value held, 0-15.</summary>
    public int Count => count;

    protected override void PowerOn() => count = 0;

    protected override void Evaluate()
    {
        if (!In(1)) count = 0;
        else if (Rising(2))
        {
            if (!In(9)) count = Read(3, 4, 5, 6);
            else if (In(7) && In(10)) count = (count + 1) & 15;
        }
        Write(count, 14, 13, 12, 11);
        Out(15, In(10) && count == 15);
    }

    protected override void SaveChipState(IDictionary<string, string> state) => state["count"] = FormatState(count);

    protected override void LoadChipState(IReadOnlyDictionary<string, string> state) => count = ParseState(state, "count") & 15;
}

/// <summary>
/// 74595: 8-bit shift register with an output latch. Each rising SRCLK edge shifts SER into QA's stage and every bit
/// one place along (QH' is the last stage, for chaining chips); a rising RCLK edge copies the stages to QA-QH. OE̅ high
/// lets go of QA-QH (high impedance); SRCLR̅ low clears the stages. Three pins drive eight LEDs.
/// </summary>
public sealed class Ic74595() : LogicIc("IC74595", "595",
[
    Output("QB", "Output B (bit 1)"), Output("QC", "Output C (bit 2)"), Output("QD", "Output D (bit 3)"), Output("QE", "Output E (bit 4)"),
    Output("QF", "Output F (bit 5)"), Output("QG", "Output G (bit 6)"), Output("QH", "Output H (bit 7)"), Gnd,
    Output("QH'", "Serial out, to the next chip's SER"), Input(Bar("SRCLR"), "Shift register clear (active low)"),
    Input("SRCLK", "Shift clock (rising edge)"), Input("RCLK", "Latch clock (rising edge)"),
    Input(Bar("OE"), "Output enable (active low)"), Input("SER", "Serial data in"), Output("QA", "Output A (bit 0)"), Vcc,
])
{
    private int stages, latch;

    /// <summary>What QA-QH show (bit 0 = QA).</summary>
    public int Latch => latch;

    protected override void PowerOn() => stages = latch = 0;

    protected override void Evaluate()
    {
        // With both clocks tied together the latch takes the stages from before this shift, as on the real chip.
        if (Rising(12)) latch = stages;
        if (!In(10)) stages = 0;
        else if (Rising(11)) stages = ((stages << 1) | (In(14) ? 1 : 0)) & 0xFF;

        int[] outputs = [15, 1, 2, 3, 4, 5, 6, 7];
        if (In(13))
            foreach (var pin in outputs) Release(pin);
        else
            Write(latch, outputs);
        Out(9, (stages & 0x80) != 0);
    }

    protected override void SaveChipState(IDictionary<string, string> state)
    {
        state["stages"] = FormatState(stages);
        state["latch"] = FormatState(latch);
    }

    protected override void LoadChipState(IReadOnlyDictionary<string, string> state)
    {
        stages = ParseState(state, "stages") & 0xFF;
        latch = ParseState(state, "latch") & 0xFF;
    }
}
