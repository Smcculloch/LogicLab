using System.Globalization;
using System.Text;
using LogicLab.Core.Electronics.Computer;
using LogicLab.Core.Model;

namespace LogicLab.Core.Electronics;

/// <summary>
/// W65C51N Asynchronous Communications Interface Adapter: a serial port as four registers the 6502 reads and writes
/// (RS1, RS0: data, status, command, control). It answers when CS0 is high and CS1̅ low. TxD sends, RxD receives, and a
/// 1.8432 MHz crystal on XTLI and XTLO times the bits.
/// </summary>
public sealed class W65C51Chip : LogicIc
{
    private static readonly int[] DataPins = [18, 19, 20, 21, 22, 23, 24, 25];
    private const int Cs0 = 2, Cs1 = 3, Res = 4, XtalIn = 6, XtalOut = 7, Rts = 8, Cts = 9, TxDPin = 10, Dtr = 11, RxDPin = 12;
    private const int Rs0 = 13, Rs1 = 14, Dcd = 16, Dsr = 17, IrqPin = 26, Phi2 = 27, Rw = 28;

    /// <summary>The fastest rate the simulation follows: a bit at 19,200 baud is 52 µs.</summary>
    private const double FastestBaud = 19300;

    private readonly W65C51 acia = new();
    private Crystal? crystal;

    public W65C51Chip() : base("W65C51N", "",
    [
        new("VSS", IcPinKind.Ground, "Ground (−)"),
        Input("CS0", "Chip select 0 (active high)"), Input(Bar("CS1"), "Chip select 1 (active low)"),
        Input(Bar("RES"), "Reset (active low)"), Both("RxC", "Receiver clock: leave it open"),
        new("XTLI", IcPinKind.Analog, "Crystal"), new("XTLO", IcPinKind.Analog, "Crystal"),
        Output(Bar("RTS"), "Ready to send (low when ready)"), Input(Bar("CTS"), "Clear to send: low lets it send"),
        Output("TxD", "Serial data out: to RXD of the other end"), Output(Bar("DTR"), "Data terminal ready (low when ready)"),
        Input("RxD", "Serial data in: from TXD of the other end"),
        Input("RS0", "Register select bit 0"), Input("RS1", "Register select bit 1"),
        new("VDD", IcPinKind.Supply, "Supply (+)"),
        Input(Bar("DCD"), "Data carrier detect (active low)"), Input(Bar("DSR"), "Data set ready (active low)"),
        .. Enumerable.Range(0, 8).Select(i => Both($"D{i}", $"Data bit {i}")),
        Output(Bar("IRQ"), "Interrupt request (active low, open drain)"), Input("PHI2", "Clock in"),
        Input("RWB", "Read (high) or write (low)"),
    ])
    {
    }

    public override string PartNumber => "W65C51N";
    public override int RowSpan => 6;
    protected override bool HasFamily => false;
    protected override LogicSpec Spec => CmosTtlInputs;

    public override Pin Supply => PinNumber(15);
    public override Pin Ground => PinNumber(1);

    /// <summary>The registers inside.</summary>
    public W65C51 Acia => acia;

    protected override void PowerOn() => acia.Reset();

    protected override void Evaluate()
    {
        if (!In(Res)) acia.Reset();
        acia.SetInputs(In(Cts), In(Dsr), In(Dcd));

        bool selected = In(Cs0) && !In(Cs1);
        int register = Read(Rs0, Rs1);
        if (Falling(Phi2) && selected && In(Res))
        {
            if (In(Rw)) acia.CompleteRead(register);
            else acia.Write(register, (byte)Read(DataPins));
        }

        if (selected && In(Phi2) && In(Rw)) Write(acia.Peek(register), DataPins);
        else Release(DataPins);

        Out(TxDPin, acia.TxD);
        Out(Rts, acia.RtsPin);
        Out(Dtr, acia.DtrPin);
        if (acia.Irq) Out(IrqPin, false);
        else Release(IrqPin);
    }

    // ---- Time -------------------------------------------------------------------------------

    internal override bool IsDynamic => true;

    internal override void BeginStep(double dt)
    {
        if (IsPowered) acia.Elapse(dt, In(RxDPin));
    }

    /// <summary>While bits go by, eight steps to a bit are enough to find the middle of each.</summary>
    internal override double StepLimitNow => IsPowered && acia.IsBusy ? SerialTerminal.StepFor(acia.Baud) : double.PositiveInfinity;

    internal override void NetworkBuilt(IReadOnlyList<ElectricalPart> parts)
    {
        int a = PinNumber(XtalIn).NetworkNode, b = PinNumber(XtalOut).NetworkNode;
        crystal = parts.OfType<Crystal>().FirstOrDefault(c =>
            c.Terminals[0].NetworkNode is var x && c.Terminals[1].NetworkNode is var y && x != y && (x == a && y == b || x == b && y == a));
    }

    internal override void Stamp(Stamper s)
    {
        base.Stamp(s);
        // The oscillator is far too fast to follow. It rests in the middle, where the two crystal pins swing around.
        foreach (int pin in (ReadOnlySpan<int>)[XtalIn, XtalOut])
        {
            s.Conductance(PinNumber(pin), Supply, 1e-6);
            s.Conductance(PinNumber(pin), Ground, 1e-6);
        }
        acia.Crystal = crystal?.Frequency ?? 0;
    }

    protected override string? ChipProblem() =>
        crystal is null ? $"There is no crystal between XTLI (pin {XtalIn}) and XTLO (pin {XtalOut}). It times the bits with one of 1.8432 MHz: without it, nothing is sent or received."
        : acia.Control != 0 && !acia.ReceiverHasClock ? "The receiver waits for a clock on RxC, since bit 4 of the control register is 0. Set that bit to use the chip's own."
        : acia.Control != 0 && acia.Baud > FastestBaud ? $"{acia.Baud:N0} baud is faster than LogicLab can follow. Use 19,200 at most; 300 suits a slow clock."
        : acia.Spoiled > 0 ? "The program sent a character while the last one was still going out, which spoils both. Let it wait longer after each: a character takes 10 bits. (Bit 4 of the status is always 1 on this chip, so it cannot tell.)"
        : null;

    protected override void SaveChipState(IDictionary<string, string> state) => state["acia"] = acia.SaveState();

    protected override void LoadChipState(IReadOnlyDictionary<string, string> state)
    {
        if (state.GetValueOrDefault("acia") is { } saved) acia.LoadState(saved);
    }

    public override IEnumerable<Reading> Readings =>
    [
        .. base.Readings,
        new("Baud rate", acia.Control == 0 ? "not set" : acia.Baud.ToString("0.##", CultureInfo.InvariantCulture)),
        new("Sent / received", $"{acia.SentCount} / {acia.ReceivedCount}"),
        new("Status", $"${acia.Peek(W65C51.RegStatus):X2}"),
        new("Command / control", $"${acia.Command:X2} / ${acia.Control:X2}"),
    ];
}

/// <summary>
/// A quartz crystal: it rings at one exact frequency, and a chip with an oscillator (the W65C51N) keeps time by it. The
/// ringing itself is far too fast to simulate, so the chip asks which crystal is on its pins.
/// </summary>
public sealed class Crystal : ElectricalPart
{
    private static readonly PropertyDescriptor FrequencyProperty =
        new("Frequency", "Frequency (Hz)", PropertyKind.Text) { Hint = "e.g. 1.8432M, which gives a serial port its usual speeds" };

    public Crystal() : base("CRYSTAL")
    {
        Width = 60;
        Height = 40;
        AddTerminal("1", 0, 20, PinSide.Left);
        AddTerminal("2", 60, 20, PinSide.Right);
    }

    public double Frequency { get; set; } = W65C51.StandardCrystal;

    // The tall can (HC-49) has its legs 4.9 mm apart: two holes.
    protected override int DefaultLeadSpacing => 2;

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

    protected override Rect2 PhysicalBody => new(Width / 2 - 20, Height / 2 - 8, 40, 16);

    /// <summary>To a steady voltage it is an open circuit.</summary>
    internal override void Stamp(Stamper s) => s.Conductance(Terminals[0], Terminals[1], 1e-9);

    public string FrequencyText => (Frequency / 1e6).ToString("0.####", CultureInfo.InvariantCulture) + " MHz";

    public override IEnumerable<PropertyDescriptor> GetProperties() => [.. base.GetProperties(), FrequencyProperty];

    public override string GetProperty(string name) => name == FrequencyProperty.Name
        ? (Frequency / 1e6).ToString("0.######", CultureInfo.InvariantCulture) + "M" : base.GetProperty(name);

    public override void SetProperty(string name, string value)
    {
        if (name == FrequencyProperty.Name) Frequency = Units.Parse(value, Frequency, 32e3, 100e6);
        else base.SetProperty(name, value);
    }
}

/// <summary>
/// The screen and keyboard at the other end of a serial line: a computer running a terminal program, joined to the board
/// by a USB serial adapter for 5 V. What is typed goes out of TXD a character at a time; what comes in on RXD appears on
/// the screen. TXD goes to the other side's RxD, and the other way round.
/// </summary>
public sealed class SerialTerminal : ElectricalPart
{
    public const int Columns = 40, Rows = 16;

    /// <summary>Lines kept, to scroll back to.</summary>
    public const int KeptLines = 200;

    private const double Level = 5, OutputResistance = 330, PullUp = 100e3;

    private static readonly PropertyDescriptor BaudProperty = new("Baud", "Baud rate", PropertyKind.Choice)
    {
        Choices = ["50", "75", "150", "300", "600", "1200", "2400", "4800", "9600", "19200"],
        Hint = "Bits per second. It must be the same at both ends. A character is 10 bits.",
    };

    private static readonly PropertyDescriptor PauseProperty = new("Pause", "Pause after each character (ms)", PropertyKind.Integer)
    {
        Min = 0,
        Max = 2000,
        Hint = "Gives a slow computer time to deal with each character, also when you paste many. Terminal programs have the same setting.",
    };

    private readonly SerialSender sender = new();
    private readonly SerialReceiver receiver = new();
    private readonly Queue<char> typed = [];
    private readonly List<StringBuilder> lines = [new()];
    private int column;
    private double rest;
    private bool garbled;

    public SerialTerminal() : base("TERMINAL")
    {
        AddTerminal("GND", 0, 0, PinSide.Bottom);
        AddTerminal("RXD", 0, 0, PinSide.Bottom);
        AddTerminal("TXD", 0, 0, PinSide.Bottom);
        LayOut();
    }

    public Pin GroundPin => Terminals[0];
    public Pin RxD => Terminals[1];
    public Pin TxD => Terminals[2];

    public int Baud { get; set; } = 300;

    /// <summary>Milliseconds between characters.</summary>
    public int Pause { get; set; } = 100;

    // It stands beside the board: its three wires go to the holes.
    public override bool PlugsIn => false;

    protected override void LayOut()
    {
        (Width, Height) = (300, 260);
        for (int i = 0; i < 3; i++) PlacePin(Terminals[i], 110 + 40 * i, 260, PinSide.Bottom);
    }

    // ---- The screen and the keyboard ----------------------------------------------------------

    /// <summary>What has arrived, line by line.</summary>
    public IReadOnlyList<string> Lines => [.. lines.Select(l => l.ToString())];

    /// <summary>The lines on the screen: the last ones.</summary>
    public IEnumerable<string> VisibleLines => lines.Skip(lines.Count - Rows).Select(l => l.ToString());

    /// <summary>Where the next character goes in the last line.</summary>
    public int CursorColumn => column;

    /// <summary>Goes up whenever the screen changes.</summary>
    public int Revision { get; private set; }

    /// <summary>Typed characters that have not gone out yet.</summary>
    public int Waiting => typed.Count;

    public bool IsSending => sender.IsBusy;
    public bool IsReceiving => receiver.IsBusy;

    /// <summary>Types text. It goes out as the baud rate allows. A new line is the Enter key; what is not plain ASCII is left out.</summary>
    public void Type(string text)
    {
        foreach (char c in text.Replace("\r\n", "\r").Replace('\n', '\r'))
            if (c < 128 && typed.Count < 4000) typed.Enqueue(c);
    }

    public void ClearScreen()
    {
        lines.Clear();
        lines.Add(new());
        column = 0;
        garbled = false;
        Revision++;
    }

    private void Show(int character)
    {
        var line = lines[^1];
        switch (character)
        {
            case '\r':
                column = 0;
                break;
            case '\n':
                NewLine();
                break;
            case '\b':
                column = Math.Max(0, column - 1);
                break;
            case '\f':
                ClearScreen();
                break;
            case < 32 or 127:
                return; // bells and other signals
            default:
                if (column >= Columns)
                {
                    NewLine();
                    column = 0;
                    line = lines[^1];
                }
                while (line.Length <= column) line.Append(' ');
                line[column++] = character < 127 ? (char)character : '▒';
                break;
        }
        Revision++;
    }

    private void NewLine()
    {
        lines.Add(new());
        if (lines.Count > KeptLines) lines.RemoveAt(0);
    }

    // ---- Electrical behaviour -----------------------------------------------------------------

    /// <summary>The longest step that still finds the middle of a bit.</summary>
    internal static double StepFor(double baud) => baud > 0 ? Math.Max(1 / (8 * baud), 6e-6) : double.PositiveInfinity;

    internal override bool IsDynamic => true;

    internal override double StepLimitNow => sender.IsBusy || receiver.IsBusy || typed.Count > 0 && rest <= 0 ? StepFor(Baud) : double.PositiveInfinity;

    internal override void Stamp(Stamper s)
    {
        s.Conductance(TxD, GroundPin, 1 / OutputResistance);
        if (sender.Level) s.Current(GroundPin, TxD, Level / OutputResistance);
        s.Conductance(RxD, GroundPin, 1 / PullUp);
        s.Current(GroundPin, RxD, Level / PullUp);
    }

    internal override void BeginStep(double dt)
    {
        sender.Baud = receiver.Baud = Baud;
        bool wasBusy = sender.IsBusy;
        sender.Elapse(dt);
        if (wasBusy && !sender.IsBusy) rest = Pause / 1000.0;
        else if (rest > 0) rest -= dt;
        if (!sender.IsBusy && rest <= 0 && typed.TryDequeue(out char next)) sender.Start(next);

        if (receiver.Elapse(dt, Across(RxD, GroundPin) > 1.5, out int character, out bool framingError))
        {
            garbled = framingError || character > 127;
            Show(framingError ? 255 : character);
        }
    }

    internal override void Accept(double dt)
    {
        double wanted = sender.Level ? Level : 0;
        Warning = TxD.IsJoined && Math.Abs(Across(TxD, GroundPin) - wanted) > 1.5
                ? "Something else drives the wire on TXD too. TXD is an output: it goes to the other side's RxD, and RXD to its TxD."
            : garbled ? "What arrives makes no sense. Are both ends set to the same baud rate?"
            : null;
    }

    public override void Reset()
    {
        base.Reset();
        sender.Stop();
        receiver.Stop();
        typed.Clear();
        rest = 0;
        ClearScreen();
    }

    // ---- Settings and state ---------------------------------------------------------------------

    public override IEnumerable<Reading> Readings =>
    [
        new("Waiting to go out", typed.Count.ToString(CultureInfo.InvariantCulture)),
        new("TXD", Units.Format(Across(TxD, GroundPin), "V")),
        new("RXD", Units.Format(Across(RxD, GroundPin), "V")),
    ];

    public override IEnumerable<PropertyDescriptor> GetProperties() => [.. base.GetProperties(), BaudProperty, PauseProperty];

    public override string GetProperty(string name) => name switch
    {
        _ when name == BaudProperty.Name => Baud.ToString(CultureInfo.InvariantCulture),
        _ when name == PauseProperty.Name => Pause.ToString(CultureInfo.InvariantCulture),
        _ => base.GetProperty(name),
    };

    public override void SetProperty(string name, string value)
    {
        if (name == BaudProperty.Name)
        {
            if (BaudProperty.Choices.Contains(value)) Baud = ParseInt(value, Baud, 50, 19200);
            garbled = false;
        }
        else if (name == PauseProperty.Name) Pause = ParseInt(value, Pause, (int)PauseProperty.Min, (int)PauseProperty.Max);
        else base.SetProperty(name, value);
    }

    public override void SaveState(IDictionary<string, string> state)
    {
        base.SaveState(state);
        if (lines.Count > 1 || lines[0].Length > 0) state["screen"] = string.Join('\n', lines);
        if (column > 0) state["column"] = column.ToString(CultureInfo.InvariantCulture);
        if (typed.Count > 0) state["typed"] = new string([.. typed]);
        if (sender.IsBusy) state["sending"] = sender.Save();
        if (receiver.IsBusy) state["receiving"] = receiver.Save();
    }

    public override void LoadState(IReadOnlyDictionary<string, string> state)
    {
        base.LoadState(state);
        ClearScreen();
        if (state.GetValueOrDefault("screen") is { } screen)
        {
            lines.Clear();
            foreach (string line in screen.Split('\n').TakeLast(KeptLines)) lines.Add(new(line.Length > Columns ? line[..Columns] : line));
        }
        column = ParseInt(state.GetValueOrDefault("column") ?? "", 0, 0, Columns);
        typed.Clear();
        Type(state.GetValueOrDefault("typed") ?? "");
        rest = 0;
        sender.Load(state.GetValueOrDefault("sending"));
        receiver.Load(state.GetValueOrDefault("receiving"));
    }
}
