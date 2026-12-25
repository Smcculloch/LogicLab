using LogicLab.Core.Electronics.Computer;
using LogicLab.Core.Model;

namespace LogicLab.Core.Electronics;

/// <summary>One completed bus cycle, as a bus monitor (Ben Eater's Arduino) would print it.</summary>
public readonly record struct BusRecord(long Cycle, ushort Address, byte Data, bool IsRead, bool Sync);

/// <summary>
/// W65C02S: the 6502 microprocessor in its modern CMOS form, in a 40-pin wide DIP. Every PHI2 clock cycle is one bus
/// cycle: when PHI2 falls the processor takes the byte on the data lines (if it was reading), then puts the next
/// address on A0-A15 and sets RWB (high to read, low to write); while PHI2 is high it drives the data lines for a write.
/// RESB low holds it in reset; releasing it runs the 7-cycle reset sequence, which fetches the start address from
/// $FFFC/$FFFD. IRQB and NMIB (low) interrupt it, RDY low pauses it, BE low lets go of the buses.
/// </summary>
public sealed class W65C02Chip : LogicIc
{
    private static readonly int[] AddressPins = [9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 22, 23, 24, 25];
    private static readonly int[] DataPins = [33, 32, 31, 30, 29, 28, 27, 26];
    private const int Vpb = 1, Rdy = 2, Phi1Out = 3, Irq = 4, Mlb = 5, Nmi = 6, SyncPin = 7, Rw = 34, Be = 36, Phi2 = 37, Phi2Out = 39, Res = 40;

    /// <summary>How many bus cycles the monitor keeps.</summary>
    public const int HistoryLength = 64;

    private readonly W65C02 cpu = new();
    private readonly BusRecord[] history = new BusRecord[HistoryLength];
    private int historyCount, historyNext;

    // The instruction being fetched: its address and the bytes read so far, for the panel's disassembly. The one
    // before it is kept too, since the panel may look while only the opcode of the next one has been read.
    private ushort fetchAddress, completeAddress;
    private byte[] fetched = new byte[3], complete = new byte[3];
    private int fetchedCount, completeCount;

    public W65C02Chip() : base("W65C02S", "",
    [
        Output(Bar("VP"), "Vector pull (low while reading a vector)"), Input("RDY", "Ready: low pauses the processor"),
        Output("PHI1O", "Clock out, inverted"), Input(Bar("IRQ"), "Interrupt request (active low)"),
        Output(Bar("ML"), "Memory lock (low during read-modify-write)"), Input(Bar("NMI"), "Non-maskable interrupt (active low)"),
        Output("SYNC", "High while fetching an instruction"), new("VDD", IcPinKind.Supply, "Supply (+)"),
        .. Enumerable.Range(0, 12).Select(i => Output($"A{i}", $"Address bit {i}")),
        new("VSS", IcPinKind.Ground, "Ground (−)"),
        .. Enumerable.Range(12, 4).Select(i => Output($"A{i}", $"Address bit {i}")),
        .. Enumerable.Range(0, 8).Select(i => Both($"D{7 - i}", $"Data bit {7 - i}")),
        Output("RWB", "Read (high) or write (low)"), NoConnection, Input("BE", "Bus enable: low lets go of the buses"),
        Input("PHI2", "Clock in"), Input(Bar("SO"), "Set overflow (falling edge)"), Output("PHI2O", "Clock out"),
        Input(Bar("RES"), "Reset (active low)"),
    ])
    {
    }

    public override string PartNumber => "W65C02S";
    public override int RowSpan => 6;
    protected override bool HasFamily => false;
    protected override LogicSpec Spec => CmosTtlInputs;

    public override Pin Supply => PinNumber(8);
    public override Pin Ground => PinNumber(21);

    /// <summary>The processor inside: registers and the bus cycle in progress.</summary>
    public W65C02 Cpu => cpu;

    /// <summary>The last bus cycles, oldest first.</summary>
    public IEnumerable<BusRecord> History
    {
        get
        {
            for (int i = 0; i < historyCount; i++)
                yield return history[(historyNext - historyCount + i + HistoryLength) % HistoryLength];
        }
    }

    /// <summary>
    /// The instruction the processor is running, disassembled, with its address: the last one whose bytes have all
    /// been read, so its operand is never shown half fetched. Null before the first.
    /// </summary>
    public (ushort Address, string Text)? CurrentInstruction
    {
        get
        {
            if (fetchedCount == 0) return null;
            var current = Disassemble(fetchAddress, fetched, fetchedCount);
            if (current.Length <= fetchedCount || completeCount == 0) return (fetchAddress, current.Text);
            return (completeAddress, Disassemble(completeAddress, complete, completeCount).Text);
        }
    }

    private static (string Text, int Length) Disassemble(ushort address, byte[] bytes, int count) =>
        W65C02.Disassemble(a => (ushort)(a - address) is var i && i < count ? bytes[i] : (byte)0, address);

    protected override void PowerOn()
    {
        cpu.PowerOn();
        historyCount = historyNext = fetchedCount = completeCount = 0;
    }

    protected override void Evaluate()
    {
        bool phi2 = In(Phi2);
        cpu.ResetLine = !In(Res);
        cpu.IrqLine = !In(Irq);
        cpu.NmiLine = !In(Nmi);

        // RDY low stretches a read cycle (the processor waits for slow memory); writes go ahead.
        if (Falling(Phi2) && (In(Rdy) || !cpu.Bus.IsRead))
        {
            var bus = cpu.Bus;
            byte data = bus.IsRead ? (byte)Read(DataPins) : bus.Data;
            Remember(bus, data);
            cpu.Clock(data);
        }

        var now = cpu.Bus;
        if (In(Be))
        {
            Write(now.Address, AddressPins);
            Out(Rw, now.IsRead);
            if (!now.IsRead && phi2) Write(now.Data, DataPins);
            else Release(DataPins);
        }
        else
        {
            Release(AddressPins);
            Release(Rw);
            Release(DataPins);
        }
        Out(SyncPin, now.Sync);
        Out(Vpb, !now.VectorPull);
        Out(Mlb, !now.MemoryLock);
        Out(Phi1Out, !phi2);
        Out(Phi2Out, phi2);
    }

    private void Remember(BusCycle bus, byte data)
    {
        history[historyNext] = new BusRecord(cpu.Cycles, bus.Address, data, bus.IsRead, bus.Sync);
        historyNext = (historyNext + 1) % HistoryLength;
        historyCount = Math.Min(historyCount + 1, HistoryLength);

        if (bus.IsRead && bus.Sync)
        {
            if (fetchedCount > 0)
            {
                (complete, fetched) = (fetched, complete);
                (completeAddress, completeCount) = (fetchAddress, fetchedCount);
            }
            fetchAddress = bus.Address;
            fetched[0] = data;
            fetchedCount = 1;
        }
        else if (bus.IsRead && fetchedCount is > 0 and < 3 && bus.Address == (ushort)(fetchAddress + fetchedCount))
        {
            fetched[fetchedCount++] = data;
        }
    }

    protected override void SaveChipState(IDictionary<string, string> state) => state["cpu"] = cpu.SaveState();

    protected override void LoadChipState(IReadOnlyDictionary<string, string> state)
    {
        if (state.GetValueOrDefault("cpu") is { } saved) cpu.LoadState(saved);
        historyCount = historyNext = fetchedCount = completeCount = 0;
    }

    public override IEnumerable<Reading> Readings =>
    [
        .. base.Readings,
        new("Clock cycles", cpu.Cycles.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)),
    ];
}

/// <summary>
/// W65C22S Versatile Interface Adapter: two 8-bit ports (PA, PB) whose pins are inputs or outputs bit by bit (DDRA,
/// DDRB), two timers, a shift register and interrupt logic, all as 16 registers the processor reads and writes.
/// It answers when CS1 is high and CS2̅ low; RS0-RS3 pick the register. In Ben Eater's computer it drives the LCD.
/// </summary>
public sealed class W65C22Chip : LogicIc
{
    private static readonly int[] PortAPins = [2, 3, 4, 5, 6, 7, 8, 9];
    private static readonly int[] PortBPins = [10, 11, 12, 13, 14, 15, 16, 17];
    private static readonly int[] DataPins = [33, 32, 31, 30, 29, 28, 27, 26];
    private static readonly int[] RegisterPins = [38, 37, 36, 35];
    private const int Cb1 = 18, Cb2 = 19, IrqPin = 21, Rw = 22, Cs2 = 23, Cs1 = 24, Phi2 = 25, Res = 34, Ca2 = 39, Ca1 = 40;

    private readonly W65C22 via = new();

    public W65C22Chip() : base("W65C22S", "",
    [
        new("VSS", IcPinKind.Ground, "Ground (−)"),
        .. Enumerable.Range(0, 8).Select(i => Both($"PA{i}", $"Port A bit {i}")),
        .. Enumerable.Range(0, 8).Select(i => Both($"PB{i}", $"Port B bit {i}")),
        Both("CB1", "Port B control line 1"), Both("CB2", "Port B control line 2"), new("VDD", IcPinKind.Supply, "Supply (+)"),
        Output(Bar("IRQ"), "Interrupt request (active low, open drain)"), Input("RWB", "Read (high) or write (low)"),
        Input(Bar("CS2"), "Chip select 2 (active low)"), Input("CS1", "Chip select 1 (active high)"), Input("PHI2", "Clock in"),
        .. Enumerable.Range(0, 8).Select(i => Both($"D{7 - i}", $"Data bit {7 - i}")),
        Input(Bar("RES"), "Reset (active low)"),
        Input("RS3", "Register select bit 3"), Input("RS2", "Register select bit 2"), Input("RS1", "Register select bit 1"),
        Input("RS0", "Register select bit 0"), Both("CA2", "Port A control line 2"), Input("CA1", "Port A control line 1"),
    ])
    {
    }

    public override string PartNumber => "W65C22S";
    public override int RowSpan => 6;
    protected override bool HasFamily => false;
    protected override LogicSpec Spec => CmosTtlInputs;

    public override Pin Supply => PinNumber(20);
    public override Pin Ground => PinNumber(1);

    /// <summary>The registers inside.</summary>
    public W65C22 Via => via;

    protected override void PowerOn() => via.Reset();

    protected override void Evaluate()
    {
        if (!In(Res)) via.Reset();
        via.SetInputs((byte)Read(PortAPins), (byte)Read(PortBPins), In(Ca1), In(Ca2), In(Cb1), In(Cb2));

        bool selected = In(Cs1) && !In(Cs2);
        int register = Read(RegisterPins);
        if (Falling(Phi2))
        {
            if (selected)
            {
                if (In(Rw)) via.CompleteRead(register);
                else via.Write(register, (byte)Read(DataPins));
            }
            via.Tick();
        }

        if (selected && In(Phi2) && In(Rw)) Write(via.Peek(register), DataPins);
        else Release(DataPins);

        DrivePort(PortAPins, via.OutputA, via.DirectionA);
        DrivePort(PortBPins, via.OutputB, via.DirectionB);
        DriveControl(Ca2, via.CA2Output);
        DriveControl(Cb1, via.CB1Output);
        DriveControl(Cb2, via.CB2Output);
        if (via.Irq) Out(IrqPin, false);
        else Release(IrqPin);
    }

    private void DrivePort(int[] pins, byte output, byte direction)
    {
        for (int bit = 0; bit < 8; bit++)
        {
            if ((direction >> bit & 1) != 0) Out(pins[bit], (output >> bit & 1) != 0);
            else Release(pins[bit]);
        }
    }

    private void DriveControl(int pin, bool? level)
    {
        if (level is { } high) Out(pin, high);
        else Release(pin);
    }

    protected override void SaveChipState(IDictionary<string, string> state) => state["via"] = via.SaveState();

    protected override void LoadChipState(IReadOnlyDictionary<string, string> state)
    {
        if (state.GetValueOrDefault("via") is { } saved) via.LoadState(saved);
    }

    public override IEnumerable<Reading> Readings =>
    [
        .. base.Readings,
        new("Port A (DDRA)", $"${via.OutputA:X2} (${via.DirectionA:X2})"),
        new("Port B (DDRB)", $"${via.OutputB:X2} (${via.DirectionB:X2})"),
        new("Interrupts (IFR/IER)", $"${via.Ifr:X2} / ${via.Ier:X2}"),
    ];
}
