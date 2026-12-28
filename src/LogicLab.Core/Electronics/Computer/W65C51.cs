using System.Globalization;

namespace LogicLab.Core.Electronics.Computer;

/// <summary>
/// The WDC W65C51N (ACIA) as pure logic: a serial port as four registers. It knows nothing of pins or voltages; the
/// breadboard chip feeds it levels, time and bus cycles.
/// </summary>
/// <remarks>
/// Written from WDC's datasheet of March 2024, which differs from older 6551s in one way that every program must know:
/// the transmitter is not buffered. A character written while the last one is still going out spoils it, and the
/// status bit that would tell (bit 4) is always 1, so a program has to wait long enough by itself.
/// <para>Left out: a receiver clock from outside (on RxC), and parity, which the chip itself does not have.</para>
/// </remarks>
public sealed class W65C51
{
    public const int RegData = 0, RegStatus = 1, RegCommand = 2, RegControl = 3;

    public const byte FramingError = 0x02, Overrun = 0x04, ReceiverFull = 0x08, TransmitterEmpty = 0x10;
    public const byte CarrierDetect = 0x20, DataSetReady = 0x40, Interrupt = 0x80;

    /// <summary>The crystal that gives the baud rates in the table.</summary>
    public const double StandardCrystal = 1.8432e6;

    /// <summary>Baud rates by the low four bits of the control register. The first is the crystal divided by 16.</summary>
    public static readonly IReadOnlyList<double> BaudRates =
        [115200, 50, 75, 109.92, 134.58, 150, 300, 600, 1200, 1800, 2400, 3600, 4800, 7200, 9600, 19200];

    private readonly SerialSender sender = new();
    private readonly SerialReceiver receiver = new();
    private byte received, errors, command, control;
    private bool full, irq, dsr, dcd, modemChanged, clearToSend = true;
    private int? held;

    /// <summary>The crystal's frequency in hertz, 0 without one.</summary>
    public double Crystal { get; set; } = StandardCrystal;

    public byte Command => command;
    public byte Control => control;

    /// <summary>Bits per second, as the control register sets it.</summary>
    public double Baud => BaudRates[control & 15] * Crystal / StandardCrystal;

    /// <summary>True when the receiver uses the chip's own clock (control bit 4), as it must here.</summary>
    public bool ReceiverHasClock => (control & 0x10) != 0;

    private int DataBits => 8 - (control >> 5 & 3);
    private int StopBits => (control & 0x80) != 0 ? 2 : 1;
    private bool Echoes => (command & 0x10) != 0;
    private bool InterruptsOnReceive => (command & 0x03) == 0x01;

    /// <summary>TxD: high at rest.</summary>
    public bool TxD => Echoes ? receiver.Sampled : (command & 0x0C) != 0x0C && sender.Level;

    /// <summary>RTS̅ and DTR̅ as levels on their pins.</summary>
    public bool RtsPin => (command & 0x1C) == 0;
    public bool DtrPin => (command & 0x01) == 0;

    public bool Irq => irq;
    public bool IsBusy => sender.IsBusy || receiver.IsBusy || held is not null;

    /// <summary>Characters written before the last one was out, since the last reset.</summary>
    public int Spoiled { get; private set; }

    /// <summary>Characters sent and received, for the panel.</summary>
    public int SentCount { get; private set; }
    public int ReceivedCount { get; private set; }

    /// <summary>What a read of a register gives, without the effects of reading it.</summary>
    public byte Peek(int register) => (register & 3) switch
    {
        RegData => received,
        RegStatus => (byte)((irq ? Interrupt : 0) | (dsr ? DataSetReady : 0) | (dcd ? CarrierDetect : 0) | TransmitterEmpty | (full ? ReceiverFull : 0) | errors),
        RegCommand => command,
        _ => control,
    };

    /// <summary>The end of a read cycle: reading the data empties the receiver, reading the status lets go of IRQ̅.</summary>
    public void CompleteRead(int register)
    {
        switch (register & 3)
        {
            case RegData:
                full = false;
                errors = 0;
                break;
            case RegStatus:
                irq = modemChanged = false;
                break;
        }
    }

    public void Write(int register, byte value)
    {
        switch (register & 3)
        {
            case RegData:
                if (sender.IsBusy || held is not null) Spoiled++;
                SentCount++;
                if (clearToSend) Send(value);
                else held = value;
                break;
            case RegStatus: // any write: the "programmed reset"
                command &= 0xE0;
                errors &= unchecked((byte)~Overrun);
                break;
            case RegCommand:
                command = value;
                break;
            default:
                control = value;
                break;
        }
    }

    private void Send(int value)
    {
        held = null;
        sender.Baud = Baud;
        sender.Start(value, DataBits, StopBits);
    }

    /// <summary>The inputs from the other end: CTS̅, DSR̅ and DCD̅ as levels on their pins.</summary>
    public void SetInputs(bool cts, bool dsrPin, bool dcdPin)
    {
        clearToSend = !cts;
        if (clearToSend && held is { } waiting) Send(waiting);
        // The status keeps the levels of the first change until it is read.
        if (modemChanged || dsrPin == dsr && dcdPin == dcd) return;
        (dsr, dcd) = (dsrPin, dcdPin);
        if (!InterruptsOnReceive) return;
        irq = modemChanged = true;
    }

    /// <summary>Lets time pass, with the level on RxD at the start of it.</summary>
    public void Elapse(double dt, bool rxd)
    {
        sender.Baud = receiver.Baud = Baud;
        receiver.DataBits = DataBits;
        sender.Elapse(dt);
        if (!ReceiverHasClock) return;
        if (!receiver.Elapse(dt, rxd, out int character, out bool framingError)) return;
        errors = (byte)((full ? Overrun : 0) | (framingError ? FramingError : 0));
        received = (byte)character;
        full = true;
        ReceivedCount++;
        if (InterruptsOnReceive) irq = true;
    }

    /// <summary>RES̅ low.</summary>
    public void Reset()
    {
        sender.Stop();
        receiver.Stop();
        received = errors = command = control = 0;
        full = irq = modemChanged = false;
        held = null;
        Spoiled = SentCount = ReceivedCount = 0;
    }

    public string SaveState() => string.Join(';', string.Create(CultureInfo.InvariantCulture,
        $"{received:X2}{errors:X2}{command:X2}{control:X2},{Flags():X2},{held ?? -1},{Spoiled},{SentCount},{ReceivedCount}"), sender.Save(), receiver.Save());

    private int Flags() => (full ? 1 : 0) | (irq ? 2 : 0) | (dsr ? 4 : 0) | (dcd ? 8 : 0) | (modemChanged ? 16 : 0) | (clearToSend ? 32 : 0);

    public void LoadState(string saved)
    {
        Reset();
        if (saved.Split(';') is not [var own, var sending, var receiving]) return;
        if (own.Split(',') is not [{ Length: 8 } registers, var flags, var waiting, var spoiled, var sent, var got]) return;
        if (!uint.TryParse(registers, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint r)
            || !int.TryParse(flags, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int f)) return;
        (received, errors, command, control) = ((byte)(r >> 24), (byte)(r >> 16), (byte)(r >> 8), (byte)r);
        (full, irq, dsr, dcd, modemChanged, clearToSend) = ((f & 1) != 0, (f & 2) != 0, (f & 4) != 0, (f & 8) != 0, (f & 16) != 0, (f & 32) != 0);
        static int Number(string text) => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0;
        held = Number(waiting) is >= 0 and var h ? h : null;
        (Spoiled, SentCount, ReceivedCount) = (Number(spoiled), Number(sent), Number(got));
        sender.Load(sending);
        receiver.Load(receiving);
    }
}
