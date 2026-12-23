using LogicLab.Core.Electronics.Programming;
using LogicLab.Core.Model;

namespace LogicLab.Core.Electronics;

/// <summary>A programmable chip on the breadboard: it runs a program and drives its pins as voltages.</summary>
public abstract class Microcontroller : ElectricalPart
{
    protected Microcontroller(string typeId) : base(typeId) { }

    /// <summary>The ground pin, used as the reference when nothing else is grounded.</summary>
    public abstract Pin Vss { get; }
}

public enum ChipStatus { NoPower, Reset, Running, Waiting, Halted, Finished, Error, ProgramError }

/// <summary>One row of the chip's pin table in the properties panel.</summary>
public readonly record struct ChipPinState(int Number, string Name, string Function, double Voltage);

/// <summary>
/// Holtek HT46R47: 8-bit OTP microcontroller in an 18-pin DIP with 13 I/O lines (PA0-PA7, PB0-PB3, PD0), a 4-channel
/// 9-bit A/D converter on PB0-PB3, an 8-bit PWM output on PD0, and a 6-level call stack. The real chip is
/// one-time programmable; here its program is a property that can be rewritten at any time.
/// Electrical figures come from the datasheet: 2.2-5.5 V supply at 4 MHz, Schmitt inputs (0.3/0.7 VDD), about 20 mA
/// sink / 10 mA source at 5 V, 30 kΩ pull-ups, RES active low (0.4/0.9 VDD).
/// </summary>
public sealed class Ht46r47 : Microcontroller
{
    public const double MinVoltage = 2.2;
    public const double MaxVoltage = 5.5;
    private const double SinkResistance = 25;     // 20 mA at VOL = 0.5 V (5 V supply)
    private const double SourceResistance = 50;   // 10 mA at VOH = 4.5 V
    private const double PullUpResistance = 30e3;
    private const double QuiescentResistance = 5e3; // about 1 mA of supply current at 5 V
    private const double MaxPinCurrent = 0.025;

    /// <summary>Pin names by pin number (index = number - 1), as in the datasheet's pin assignment.</summary>
    public static readonly string[] PinNames =
    [
        "PA3/PFD", "PA2", "PA1", "PA0", "PB3/AN3", "PB2/AN2", "PB1/AN1", "PB0/AN0", "VSS",
        "PD0/PWM", "RES", "VDD", "OSC1", "OSC2", "PA7", "PA6", "PA5/INT", "PA4/TMR",
    ];

    /// <summary>Terminal index of each I/O line (see <see cref="ChipIo"/>).</summary>
    private static readonly int[] IoTerminal = [3, 2, 1, 0, 17, 16, 15, 14, 7, 6, 5, 4, 9];

    private static readonly PropertyDescriptor ProgramProperty = new("Program", "Program", PropertyKind.Code);

    private readonly ChipPinMode[] modes = new ChipPinMode[ChipIo.Count];
    private readonly bool[] latch = new bool[ChipIo.Count];
    private readonly bool[] level = new bool[ChipIo.Count];
    private readonly ChipCpu cpu = new();
    private string source = "";
    private int pwmDuty;
    private double pwmAccumulator;
    private bool pwmHigh;
    private bool powered;
    private bool inReset;

    /// <summary>A pin's drive changed since the last solve, so inputs read now would be out of date.</summary>
    private bool stale;

    public Ht46r47() : base("HT46R47")
    {
        Width = 160;
        Height = 220;
        for (int n = 1; n <= 18; n++)
        {
            bool left = n <= 9;
            double y = 40 + 20 * (left ? n - 1 : 18 - n);
            AddTerminal(PinNames[n - 1], left ? 0 : Width, y, left ? PinSide.Left : PinSide.Right);
        }
        Program = ExamplePrograms.Default.Source;
    }

    /// <summary>
    /// The 18-pin DIP package as it sits across the breadboard's centre channel, notch to the left: pins 1-9 run left
    /// to right along the front row and 10-18 right to left along the back row, the rows 0.3 inch (3 holes) apart.
    /// </summary>
    protected override void LayOut()
    {
        for (int n = 1; n <= 18; n++)
        {
            var pin = Terminals[n - 1];
            bool first = n <= 9;
            if (IsPhysical)
                PlacePin(pin, Pitch * (first ? n : 19 - n), first ? 40 : 10, first ? PinSide.Bottom : PinSide.Top);
            else
                PlacePin(pin, first ? 0 : 160, 40 + 20 * (first ? n - 1 : 18 - n), first ? PinSide.Left : PinSide.Right);
        }
        (Width, Height) = IsPhysical ? (100.0, 50.0) : (160.0, 220.0);
    }

    protected override Rect2 PhysicalBody => new(4, 15, 92, 20);

    public Pin Vdd => Terminals[11];
    public override Pin Vss => Terminals[8];
    public Pin Res => Terminals[10];

    public ChipCpu Cpu => cpu;

    public string Program
    {
        get => source;
        set
        {
            source = value ?? "";
            Compiled = ChipProgram.Compile(source);
            cpu.Load(Compiled);
            powered = false; // like re-programming and plugging the chip back in: it starts from the top
            ReleasePins();
        }
    }

    public ChipProgram Compiled { get; private set; } = null!;

    public ChipStatus Status { get; private set; } = ChipStatus.NoPower;

    public double SupplyVoltage => Across(Vdd, Vss);

    /// <summary>The terminal for an I/O line.</summary>
    public Pin IoPin(int io) => Terminals[IoTerminal[io]];

    internal override bool IsDynamic => true;

    // ---- Electrical behaviour ---------------------------------------------------------------

    internal override void Stamp(Stamper s)
    {
        s.Conductance(Vdd, Vss, 1 / QuiescentResistance);
        if (!powered || inReset) return; // unpowered or in reset: every I/O pin floats (high impedance)
        for (int io = 0; io < ChipIo.Count; io++)
        {
            var pin = IoPin(io);
            switch (modes[io])
            {
                case ChipPinMode.Output:
                    bool high = OutputHigh(io);
                    s.Conductance(pin, high ? Vdd : Vss, 1 / (high ? SourceResistance : SinkResistance));
                    break;
                case ChipPinMode.PullUp:
                    s.Conductance(pin, Vdd, 1 / PullUpResistance);
                    break;
            }
        }
    }

    private bool OutputHigh(int io) => io == ChipIo.Pd0 && pwmDuty > 0 ? pwmHigh : latch[io];

    internal override void BeginStep(double dt)
    {
        double vdd = SupplyVoltage;
        if (vdd < MinVoltage)
        {
            powered = false;
            inReset = false;
            Status = ChipStatus.NoPower;
            return;
        }
        if (!powered)
        {
            powered = true;
            Restart();
        }

        // RES is active low with Schmitt thresholds. Left unconnected, LogicLab treats it as high (the real chip
        // needs it tied to VDD, usually through 100 kΩ with 0.1 µF to VSS so it starts cleanly).
        if (Res.IsConnected)
        {
            double vr = Across(Res, Vss);
            bool wasReset = inReset;
            inReset = inReset ? vr < 0.9 * vdd : vr < 0.4 * vdd;
            if (inReset)
            {
                Restart();
                Status = ChipStatus.Reset;
                return;
            }
            if (wasReset) Restart();
        }
        else
        {
            inReset = false;
        }

        for (int io = 0; io < ChipIo.Count; io++)
        {
            double v = Across(IoPin(io), Vss);
            if (v > 0.7 * vdd) level[io] = true;
            else if (v < 0.3 * vdd) level[io] = false;
        }
        stale = false;

        cpu.Run(dt * 1e6, new Io(this));

        if (pwmDuty > 0)
        {
            // Spread the duty cycle over the simulation steps (sigma-delta): on average the pin is high
            // pwmDuty/256 of the time, which is what an LED or capacitor responds to.
            pwmAccumulator += pwmDuty / 256.0;
            pwmHigh = pwmAccumulator >= 1;
            if (pwmHigh) pwmAccumulator -= 1;
        }

        Status = cpu.State switch
        {
            CpuState.Running => ChipStatus.Running,
            CpuState.Waiting => ChipStatus.Waiting,
            CpuState.Halted => ChipStatus.Halted,
            CpuState.Finished => ChipStatus.Finished,
            _ => Compiled.IsValid ? ChipStatus.Error : ChipStatus.ProgramError,
        };
    }

    /// <summary>Starts the program again from the top, with every pin an input (what RES or power-on does).</summary>
    public void Restart()
    {
        cpu.Reset();
        ReleasePins();
    }

    private void ReleasePins()
    {
        Array.Clear(modes);
        Array.Clear(latch);
        pwmDuty = 0;
        pwmAccumulator = 0;
        pwmHigh = false;
    }

    internal override void Accept(double dt)
    {
        double vdd = SupplyVoltage;
        if (vdd < -0.3)
        {
            Warning = "The supply is connected backwards: VDD (pin 12) must go to +, VSS (pin 9) to −.";
            return;
        }
        if (vdd > MaxVoltage + 0.25)
        {
            Warning = $"{Units.Format(vdd, "V")} is more than the {Units.Format(MaxVoltage, "V")} the HT46R47 can take. Use a 3-5 V supply.";
            return;
        }
        if (powered && !inReset)
        {
            for (int io = 0; io < ChipIo.Count; io++)
            {
                if (modes[io] != ChipPinMode.Output) continue;
                double current = Math.Abs(PinCurrent(io));
                if (current > MaxPinCurrent)
                {
                    Warning = $"{ChipIo.PinNames[io]} is carrying {Units.Format(current, "A")}. An HT46R47 pin can only drive about 10-20 mA: add a resistor (220 Ω or more) in series with the LED.";
                    return;
                }
            }
        }
        Warning = null;
    }

    /// <summary>Current flowing out of an output pin into the circuit.</summary>
    private double PinCurrent(int io)
    {
        if (!powered || inReset || modes[io] != ChipPinMode.Output) return 0;
        bool high = OutputHigh(io);
        return high
            ? Across(Vdd, IoPin(io)) / SourceResistance
            : -Across(IoPin(io), Vss) / SinkResistance;
    }

    public override void Reset()
    {
        base.Reset();
        powered = false;
        inReset = false;
        Status = ChipStatus.NoPower;
        Restart();
    }

    // ---- Panel information ------------------------------------------------------------------

    /// <summary>A sentence describing what the chip is doing.</summary>
    public string StatusText
    {
        get
        {
            double vdd = SupplyVoltage;
            return Status switch
            {
                ChipStatus.NoPower when vdd > 0.2 => $"Supply too low ({Units.Format(vdd, "V")}). The HT46R47 needs 2.2-5.5 V.",
                ChipStatus.NoPower => "No power. Connect VDD (pin 12) to + and VSS (pin 9) to −.",
                ChipStatus.Reset => "Held in reset: RES (pin 11) is low.",
                ChipStatus.Running => $"Running · line {cpu.CurrentLine}",
                ChipStatus.Waiting => $"Waiting · line {cpu.CurrentLine}",
                ChipStatus.Halted => $"Halted · line {cpu.CurrentLine}",
                ChipStatus.Finished => "The program has finished.",
                ChipStatus.ProgramError => $"The program has {Compiled.Errors.Count} error{(Compiled.Errors.Count == 1 ? "" : "s")}. Fix it in the editor.",
                _ => cpu.Error ?? "Stopped with an error.",
            };
        }
    }

    public bool IsExecuting => Status is ChipStatus.Running or ChipStatus.Waiting or ChipStatus.Halted or ChipStatus.Error;

    public IEnumerable<ChipPinState> PinStates
    {
        get
        {
            for (int n = 1; n <= 18; n++)
            {
                var pin = Terminals[n - 1];
                int io = Array.IndexOf(IoTerminal, n - 1);
                string function = n switch
                {
                    9 => "Ground (−)",
                    12 => "Supply (+)",
                    11 => Res.IsConnected ? (inReset ? "Reset (held low)" : "Reset (high: run)") : "Reset (not connected)",
                    13 or 14 => "Oscillator (4 MHz)",
                    _ => IoFunction(io),
                };
                yield return new ChipPinState(n, pin.Name, function, Across(pin, Vss));
            }
        }
    }

    private string IoFunction(int io)
    {
        if (!powered || inReset) return "Input (chip off)";
        if (io == ChipIo.Pd0 && pwmDuty > 0) return $"PWM {pwmDuty * 100 / 256} %";
        return modes[io] switch
        {
            ChipPinMode.Output => latch[io] ? "Output 1 (high)" : "Output 0 (low)",
            ChipPinMode.PullUp => $"Input, pull-up: {(level[io] ? 1 : 0)}",
            ChipPinMode.Analog => "A/D input",
            _ => $"Input: {(level[io] ? 1 : 0)}",
        };
    }

    public override IEnumerable<Reading> Readings =>
    [
        new("Supply (VDD − VSS)", Units.Format(SupplyVoltage, "V")),
        new("Supply current", Units.Format(Math.Max(0, Enumerable.Range(0, ChipIo.Count).Sum(PinCurrentFromSupply) + SupplyVoltage / QuiescentResistance), "A")),
        new("Chip time", Units.Format(cpu.Time / 1e6, "s", 4)),
    ];

    private double PinCurrentFromSupply(int io) => PinCurrent(io) > 0 ? PinCurrent(io) : 0;

    public override IEnumerable<PropertyDescriptor> GetProperties()
    {
        foreach (var p in base.GetProperties()) yield return p;
        yield return ProgramProperty;
    }

    public override string GetProperty(string name) =>
        name == ProgramProperty.Name ? Program : base.GetProperty(name);

    public override void SetProperty(string name, string value)
    {
        if (name == ProgramProperty.Name) Program = value;
        else base.SetProperty(name, value);
    }

    /// <summary>How a pin loads the circuit; when this changes, the circuit must be solved again.</summary>
    private int Drive(int io) => modes[io] switch
    {
        ChipPinMode.Output when io == ChipIo.Pd0 && pwmDuty > 0 => 3,
        ChipPinMode.Output => latch[io] ? 2 : 1,
        ChipPinMode.PullUp => 4,
        _ => 0,
    };

    /// <summary>The chip's pins and peripherals as the CPU sees them.</summary>
    private readonly struct Io(Ht46r47 chip) : IChipIo
    {
        public bool IsStale => chip.stale;

        public bool ReadPin(int io) => chip.level[io];

        public bool OutputLatch(int io) => chip.latch[io];

        public void WritePin(int io, bool high)
        {
            int before = chip.Drive(io);
            chip.latch[io] = high;
            chip.modes[io] = ChipPinMode.Output;
            if (io == ChipIo.Pd0) chip.pwmDuty = 0;
            chip.stale |= chip.Drive(io) != before;
        }

        public void SetMode(int io, ChipPinMode mode)
        {
            int before = chip.Drive(io);
            chip.modes[io] = mode;
            if (io == ChipIo.Pd0 && mode != ChipPinMode.Output) chip.pwmDuty = 0;
            chip.stale |= chip.Drive(io) != before;
        }

        public int ReadAdc(int channel)
        {
            int io = 8 + channel; // AN0-AN3 are PB0-PB3
            chip.modes[io] = ChipPinMode.Analog; // selecting a channel disables the pin's I/O and pull-up
            double vdd = chip.SupplyVoltage;
            double ratio = vdd > 0 ? Across(chip.IoPin(io), chip.Vss) / vdd : 0;
            return (int)Math.Round(Math.Clamp(ratio, 0, 1) * 511);
        }

        public void SetPwm(int duty)
        {
            chip.stale |= (duty > 0) != (chip.pwmDuty > 0);
            chip.pwmDuty = duty;
            chip.pwmAccumulator = 0;
            if (duty > 0) chip.modes[ChipIo.Pd0] = ChipPinMode.Output;
            else chip.latch[ChipIo.Pd0] = false;
        }
    }
}
