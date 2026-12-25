using System.Globalization;

namespace LogicLab.Core.Electronics.Computer;

/// <summary>
/// The WDC W65C22S Versatile Interface Adapter as pure logic: two 8-bit ports with data direction registers, four
/// handshake lines (CA1, CA2, CB1, CB2), two 16-bit timers, a shift register and the interrupt logic. It knows nothing
/// of pins or voltages; a breadboard wrapper feeds it pin levels and bus cycles and drives pins from its outputs.
/// </summary>
/// <remarks>
/// <para>How a wrapper drives it, once per PHI2 cycle:</para>
/// <list type="number">
/// <item>Set the input levels (<see cref="SetInputs"/>, or the properties: ports before CA1/CB1, so an input latch
/// captures the new port levels, and CB2 before CB1, so the shift register samples the new data bit).</item>
/// <item>While PHI2 is high and the chip is selected for a read (CS1 high, CS2B low, RWB high), drive D0-D7 with
/// <see cref="Peek"/>, which has no side effects.</item>
/// <item>On the PHI2 falling edge, if selected: <see cref="Write"/> for a write cycle or <see cref="CompleteRead"/> for a
/// read cycle (the side effects of a read, such as clearing flags, happen at the end of the cycle, as on the chip).
/// Then call <see cref="Tick"/>, once per cycle, selected or not. The access must come before the tick of the same
/// cycle: the tick knows not to count down a timer loaded in that cycle.</item>
/// <item>Drive PA/PB pins whose <see cref="DirectionA"/>/<see cref="DirectionB"/> bit is 1 with
/// <see cref="OutputA"/>/<see cref="OutputB"/>; drive CA2/CB2/CB1 when <see cref="CA2Output"/>/<see cref="CB2Output"/>/
/// <see cref="CB1Output"/> are not null; pull IRQB low while <see cref="Irq"/> is true (it is open drain).</item>
/// </list>
/// <para>Timing: a timer loaded with N (by the write to T1C-H or T2C-H) sets its flag at the end of the (N+1)th cycle
/// after the write cycle. The datasheet says N+1.5 cycles; with whole-cycle ticks the flag here comes half a cycle
/// early, which no program can tell apart because the CPU samples IRQB once per cycle. T1 free-running interrupts
/// every N+2 cycles, as on the chip.</para>
/// <para>Gaps: the shift register's internal clock runs at one bit per two PHI2 cycles (CB1 low one cycle, high one
/// cycle) and, under T2, at N+2 cycles per CB1 half period from T2's low latch, kept in its own divider: T2 itself goes
/// on counting as a one-shot meanwhile, so reading T2 in those modes does not show the shift clock. The power-on
/// register contents (random on the chip) are all zero here. Inputs are edge-detected as soon as they are set, not
/// synchronised to PHI2.</para>
/// </remarks>
public sealed class W65C22
{
    // ---- Register numbers (RS3-RS0) and IFR/IER bits ------------------------------------------

    public const int RegOrb = 0, RegOra = 1, RegDdrb = 2, RegDdra = 3;
    public const int RegT1CL = 4, RegT1CH = 5, RegT1LL = 6, RegT1LH = 7, RegT2CL = 8, RegT2CH = 9;
    public const int RegSr = 10, RegAcr = 11, RegPcr = 12, RegIfr = 13, RegIer = 14, RegOraNoHandshake = 15;

    public const byte FlagCA2 = 0x01, FlagCA1 = 0x02, FlagSr = 0x04, FlagCB2 = 0x08, FlagCB1 = 0x10;
    public const byte FlagT2 = 0x20, FlagT1 = 0x40, FlagAny = 0x80;

    /// <summary>Register names as in the datasheet, indexed by register number.</summary>
    public static readonly IReadOnlyList<string> RegisterNames =
        ["ORB", "ORA", "DDRB", "DDRA", "T1C-L", "T1C-H", "T1L-L", "T1L-H",
         "T2C-L", "T2C-H", "SR", "ACR", "PCR", "IFR", "IER", "ORA*"];

    // ---- State -------------------------------------------------------------------------------

    private byte orb, ora, ddrb, ddra, acr, pcr, ifr, ier;
    private byte latchA, latchB;            // port levels captured on the active CA1/CB1 edge
    private int t1Counter, t1Latch, t2Counter, t2LatchLow;
    private bool t1Armed, t1Reload, t1Fresh, pb7 = true;
    private bool t2Armed, t2Fresh;
    private byte sr;
    private int srBits, srDivider;
    private bool srActive, srFresh, cb1Out = true, cb2ShiftOut = true;
    private bool ca2Out = true, cb2Out = true;
    private int ca2Pulse, cb2Pulse;
    private byte portAPins, portBPins;
    private bool ca1, ca2, cb1, cb2;

    // ---- Inputs ------------------------------------------------------------------------------

    /// <summary>Levels on PA0-PA7 (bit 0 = PA0). Pass the real pin levels, outputs included: IRA reads the pins.</summary>
    public byte PortAPins
    {
        get => portAPins;
        set => portAPins = value;
    }

    /// <summary>Levels on PB0-PB7. A falling edge on PB6 counts T2 down in pulse-counting mode (ACR5 set).</summary>
    public byte PortBPins
    {
        get => portBPins;
        set
        {
            bool pb6Fell = (portBPins & 0x40) != 0 && (value & 0x40) == 0;
            portBPins = value;
            if (pb6Fell && (acr & 0x20) != 0) CountPulse();
        }
    }

    /// <summary>CA1 input level. Its active edge (PCR0: 0 falling, 1 rising) sets the CA1 flag.</summary>
    public bool CA1
    {
        get => ca1;
        set
        {
            if (value == ca1) return;
            ca1 = value;
            if (value != ((pcr & 0x01) != 0)) return;
            ifr |= FlagCA1;
            if ((acr & 0x01) != 0) latchA = portAPins;
            if (Ca2Mode == 4) ca2Out = true;    // handshake: the peripheral has answered
        }
    }

    /// <summary>CA2 input level; used only while PCR makes CA2 an input.</summary>
    public bool CA2
    {
        get => ca2;
        set
        {
            if (value == ca2) return;
            ca2 = value;
            if (Ca2Mode < 4 && value == ((Ca2Mode & 2) != 0)) ifr |= FlagCA2;
        }
    }

    /// <summary>CB1 input level; ignored while the shift register drives CB1 as its clock.</summary>
    public bool CB1
    {
        get => cb1;
        set
        {
            if (value == cb1) return;
            cb1 = value;
            if (Cb1IsOutput) return;
            if (value == ((pcr & 0x10) != 0))
            {
                ifr |= FlagCB1;
                if ((acr & 0x02) != 0) latchB = portBPins;
                if (Cb2Mode == 4) cb2Out = true;
            }
            if (ShiftMode is 3 or 7) ShiftClockEdge(value);
        }
    }

    /// <summary>CB2 input level: the data input when shifting in, otherwise an interrupt input if PCR says so.</summary>
    public bool CB2
    {
        get => cb2;
        set
        {
            if (value == cb2) return;
            cb2 = value;
            if (ShiftMode == 0 && Cb2Mode < 4 && value == ((Cb2Mode & 2) != 0)) ifr |= FlagCB2;
        }
    }

    /// <summary>Sets every input level in a safe order: ports, then CA2/CB2, then CA1/CB1.</summary>
    public void SetInputs(byte portA, byte portB, bool ca1Level, bool ca2Level, bool cb1Level, bool cb2Level)
    {
        PortAPins = portA;
        PortBPins = portB;
        CA2 = ca2Level;
        CB2 = cb2Level;
        CA1 = ca1Level;
        CB1 = cb1Level;
    }

    // ---- Outputs -----------------------------------------------------------------------------

    /// <summary>The port A output register (drive the pins whose <see cref="DirectionA"/> bit is 1).</summary>
    public byte OutputA => ora;

    /// <summary>Data direction register A: 1 = output.</summary>
    public byte DirectionA => ddra;

    /// <summary>The port B output register, with PB7 replaced by the T1 output while ACR7 is set.</summary>
    public byte OutputB => (acr & 0x80) != 0 ? (byte)((orb & 0x7F) | (pb7 ? 0x80 : 0)) : orb;

    /// <summary>Data direction register B: 1 = output. Bit 7 counts as output while T1 drives PB7 (ACR7).</summary>
    public byte DirectionB => (acr & 0x80) != 0 ? (byte)(ddrb | 0x80) : ddrb;

    /// <summary>The level CA2 drives, or null while it is an input.</summary>
    public bool? CA2Output => Ca2Mode switch
    {
        < 4 => null,
        6 => false,
        7 => true,
        _ => ca2Out,
    };

    /// <summary>The level CB2 drives, or null while it is an input. Shifting out makes it the data output.</summary>
    public bool? CB2Output => ShiftMode switch
    {
        >= 4 => cb2ShiftOut,
        > 0 => null,
        _ => Cb2Mode switch
        {
            < 4 => null,
            6 => false,
            7 => true,
            _ => cb2Out,
        },
    };

    /// <summary>The shift clock CB1 drives (high when idle), or null while CB1 is an input.</summary>
    public bool? CB1Output => Cb1IsOutput ? cb1Out : null;

    /// <summary>True while IRQB is pulled low: an enabled interrupt flag is set.</summary>
    public bool Irq => (ifr & ier & 0x7F) != 0;

    // ---- For the panel -----------------------------------------------------------------------

    /// <summary>Interrupt flags; bit 7 is set while any enabled flag is.</summary>
    public byte Ifr => (byte)(ifr | (Irq ? FlagAny : 0));

    /// <summary>Interrupt enables (bits 0-6).</summary>
    public byte Ier => ier;

    public byte Acr => acr;
    public byte Pcr => pcr;
    public byte ShiftRegister => sr;
    public int Timer1 => t1Counter;
    public int Timer1Latch => t1Latch;
    public int Timer2 => t2Counter;
    public int Timer2LatchLow => t2LatchLow;

    // ---- Bus access --------------------------------------------------------------------------

    /// <summary>The value a read of <paramref name="register"/> (0-15) returns now, without side effects.</summary>
    public byte Peek(int register) => (register & 15) switch
    {
        RegOrb => ReadPortB(),
        RegOra or RegOraNoHandshake => ReadPortA(),
        RegDdrb => ddrb,
        RegDdra => ddra,
        RegT1CL => (byte)t1Counter,
        RegT1CH => (byte)(t1Counter >> 8),
        RegT1LL => (byte)t1Latch,
        RegT1LH => (byte)(t1Latch >> 8),
        RegT2CL => (byte)t2Counter,
        RegT2CH => (byte)(t2Counter >> 8),
        RegSr => sr,
        RegAcr => acr,
        RegPcr => pcr,
        RegIfr => Ifr,
        _ => (byte)(ier | 0x80),        // IER reads with bit 7 set
    };

    /// <summary>The side effects of a CPU read of <paramref name="register"/>, at the end of the read cycle.</summary>
    public void CompleteRead(int register)
    {
        switch (register & 15)
        {
            case RegOrb:
                ClearPortBFlags();                      // CB2 handshake answers writes only
                break;
            case RegOra:
                ClearPortAFlags();
                StartCa2Handshake();
                break;
            case RegT1CL:
                ifr &= unchecked((byte)~FlagT1);
                break;
            case RegT2CL:
                ifr &= unchecked((byte)~FlagT2);
                break;
            case RegSr:
                StartShift();
                break;
        }
    }

    /// <summary>A CPU write of <paramref name="value"/> to <paramref name="register"/> (0-15).</summary>
    public void Write(int register, byte value)
    {
        switch (register & 15)
        {
            case RegOrb:
                orb = value;
                ClearPortBFlags();
                if (Cb2Mode == 4) cb2Out = false;
                else if (Cb2Mode == 5) StartPulse(ref cb2Out, ref cb2Pulse);
                break;
            case RegOra:
                ora = value;
                ClearPortAFlags();
                StartCa2Handshake();
                break;
            case RegDdrb: ddrb = value; break;
            case RegDdra: ddra = value; break;
            case RegT1CL:
            case RegT1LL:
                t1Latch = (t1Latch & 0xFF00) | value;
                break;
            case RegT1CH:
                t1Latch = (t1Latch & 0x00FF) | (value << 8);
                t1Counter = t1Latch;
                ifr &= unchecked((byte)~FlagT1);
                t1Armed = true;
                t1Fresh = true;
                t1Reload = false;
                pb7 = false;                            // PB7 goes low for the duration of the count
                break;
            case RegT1LH:
                t1Latch = (t1Latch & 0x00FF) | (value << 8);
                ifr &= unchecked((byte)~FlagT1);
                break;
            case RegT2CL:
                t2LatchLow = value;
                break;
            case RegT2CH:
                t2Counter = (value << 8) | t2LatchLow;
                ifr &= unchecked((byte)~FlagT2);
                t2Armed = true;
                t2Fresh = true;
                break;
            case RegSr:
                sr = value;
                StartShift();
                break;
            case RegAcr:
                if (((acr ^ value) & 0x1C) != 0) StopShift();
                acr = value;
                break;
            case RegPcr:
                if (((pcr ^ value) & 0x0E) != 0) { ca2Out = true; ca2Pulse = 0; }
                if (((pcr ^ value) & 0xE0) != 0) { cb2Out = true; cb2Pulse = 0; }
                pcr = value;
                break;
            case RegIfr:
                ifr &= (byte)~(value & 0x7F);           // writing a 1 clears that flag
                break;
            case RegIer:
                if ((value & 0x80) != 0) ier |= (byte)(value & 0x7F);
                else ier &= (byte)~(value & 0x7F);
                break;
            case RegOraNoHandshake:
                ora = value;
                break;
        }
    }

    /// <summary>One PHI2 cycle: the timers count, CA2/CB2 pulses end and the shift register clocks.</summary>
    public void Tick()
    {
        TickTimer1();
        TickTimer2();
        if (ca2Pulse > 0 && --ca2Pulse == 0) ca2Out = true;
        if (cb2Pulse > 0 && --cb2Pulse == 0) cb2Out = true;
        TickShift();
    }

    /// <summary>
    /// RESB: clears every register except the timer counters and latches and the shift register (as the datasheet
    /// says), so the ports become inputs, interrupts are disabled and CA2/CB2 become inputs.
    /// </summary>
    public void Reset()
    {
        orb = ora = ddrb = ddra = acr = pcr = ifr = ier = 0;
        latchA = latchB = 0;
        ca2Out = cb2Out = true;
        ca2Pulse = cb2Pulse = 0;
        pb7 = true;
        StopShift();
    }

    // ---- Ports and handshaking -----------------------------------------------------------------

    // IRA reads the pins themselves, outputs included; IRB reads the output register for output bits, as the
    // datasheet says, so a heavily loaded output pin still reads back what was written.
    private byte ReadPortA() => (acr & 0x01) != 0 ? latchA : portAPins;

    private byte ReadPortB()
    {
        byte inputs = (acr & 0x02) != 0 ? latchB : portBPins;
        byte value = (byte)((orb & ddrb) | (inputs & ~ddrb));
        if ((acr & 0x80) != 0) value = (byte)((value & 0x7F) | (pb7 ? 0x80 : 0));
        return value;
    }

    private int Ca2Mode => (pcr >> 1) & 7;
    private int Cb2Mode => (pcr >> 5) & 7;

    // Modes 001 and 011 are "independent interrupt input": port accesses leave the CA2/CB2 flag alone, so a routine
    // can service the port without losing a pending CA2/CB2 interrupt.
    private void ClearPortAFlags() => ifr &= (byte)~(FlagCA1 | (Ca2Mode is 1 or 3 ? 0 : FlagCA2));
    private void ClearPortBFlags() => ifr &= (byte)~(FlagCB1 | (Cb2Mode is 1 or 3 ? 0 : FlagCB2));

    private void StartCa2Handshake()
    {
        if (Ca2Mode == 4) ca2Out = false;               // "data taken"/"data ready" until CA1 answers
        else if (Ca2Mode == 5) StartPulse(ref ca2Out, ref ca2Pulse);
    }

    // The pulse lasts the cycle after the access: the tick of the access cycle itself counts 2 → 1.
    private static void StartPulse(ref bool line, ref int ticks)
    {
        line = false;
        ticks = 2;
    }

    // ---- Timers ------------------------------------------------------------------------------

    private void TickTimer1()
    {
        if (t1Fresh)
        {
            t1Fresh = false;                            // loaded at the end of this very cycle
            return;
        }
        if (t1Reload)
        {
            // Free-running: the counter shows 0xFFFF for one cycle, then reloads, so a period is N+2 cycles.
            t1Reload = false;
            t1Counter = t1Latch;
            return;
        }
        t1Counter = (t1Counter - 1) & 0xFFFF;
        if (t1Counter != 0xFFFF) return;
        if ((acr & 0x40) != 0)
        {
            ifr |= FlagT1;
            pb7 = !pb7;
            t1Reload = true;
        }
        else if (t1Armed)
        {
            // One-shot: interrupt once, then the counter rolls on down without interrupting again.
            ifr |= FlagT1;
            pb7 = true;
            t1Armed = false;
        }
    }

    private void TickTimer2()
    {
        bool fresh = t2Fresh;
        t2Fresh = false;
        if (fresh || (acr & 0x20) != 0) return;         // pulse counting counts PB6, not PHI2
        t2Counter = (t2Counter - 1) & 0xFFFF;
        if (t2Counter == 0xFFFF && t2Armed)
        {
            ifr |= FlagT2;
            t2Armed = false;
        }
    }

    // Pulse counting: loaded with N, T2 interrupts on the Nth falling edge of PB6 (when it reaches zero), then goes
    // on counting down without interrupting again.
    private void CountPulse()
    {
        t2Counter = (t2Counter - 1) & 0xFFFF;
        if (t2Counter == 0 && t2Armed)
        {
            ifr |= FlagT2;
            t2Armed = false;
        }
    }

    // ---- Shift register ----------------------------------------------------------------------

    // ACR4-2: 0 off; 1 in under T2; 2 in under PHI2; 3 in under external CB1; 4 out free-running at the T2 rate;
    // 5 out under T2; 6 out under PHI2; 7 out under external CB1.
    private int ShiftMode => (acr >> 2) & 7;
    private bool Cb1IsOutput => ShiftMode is 1 or 2 or 4 or 5 or 6;

    // Reading or writing SR clears its flag and starts eight more shifts.
    private void StartShift()
    {
        ifr &= unchecked((byte)~FlagSr);
        srBits = 0;
        if (ShiftMode == 0) return;
        srActive = true;
        srFresh = true;
        srDivider = t2LatchLow + 2;
        cb1Out = true;
    }

    private void StopShift()
    {
        srActive = false;
        srBits = 0;
        cb1Out = true;
    }

    private void TickShift()
    {
        if (!srActive || !Cb1IsOutput) return;
        if (srFresh)
        {
            srFresh = false;
            return;
        }
        if (ShiftMode is 1 or 4 or 5)
        {
            if (--srDivider > 0) return;
            srDivider = t2LatchLow + 2;
        }
        cb1Out = !cb1Out;
        ShiftClockEdge(cb1Out);
    }

    // Data leaves on CB1's falling edge and is taken in on its rising edge, which also counts the bit. Shifting out
    // rotates, so after eight bits SR holds its original value again (free-running mode recirculates it for ever).
    private void ShiftClockEdge(bool rising)
    {
        int mode = ShiftMode;
        if (!rising)
        {
            if (mode >= 4)
            {
                cb2ShiftOut = (sr & 0x80) != 0;
                sr = (byte)((sr << 1) | (sr >> 7));
            }
            return;
        }
        if (mode < 4) sr = (byte)((sr << 1) | (cb2 ? 1 : 0));
        if (++srBits < 8) return;
        srBits = 0;
        if (mode == 4) return;                          // free-running: no interrupt, never stops
        ifr |= FlagSr;
        // The internal clock stops after eight bits; an external one goes on, the counter just interrupts every 8.
        if (mode is not (3 or 7)) srActive = false;
    }

    // ---- Save and load -----------------------------------------------------------------------

    /// <summary>The complete internal state as an invariant-culture string, for <see cref="LoadState"/>.</summary>
    public string SaveState()
    {
        int flags = (t1Armed ? 1 : 0) | (t1Reload ? 2 : 0) | (t1Fresh ? 4 : 0) | (pb7 ? 8 : 0)
                    | (t2Armed ? 16 : 0) | (t2Fresh ? 32 : 0) | (srActive ? 64 : 0) | (srFresh ? 128 : 0)
                    | (cb1Out ? 256 : 0) | (cb2ShiftOut ? 512 : 0) | (ca2Out ? 1024 : 0) | (cb2Out ? 2048 : 0)
                    | (ca1 ? 4096 : 0) | (ca2 ? 8192 : 0) | (cb1 ? 16384 : 0) | (cb2 ? 32768 : 0);
        int[] values =
        [
            orb, ora, ddrb, ddra, acr, pcr, ifr, ier, latchA, latchB,
            t1Counter, t1Latch, t2Counter, t2LatchLow, sr, srBits, srDivider, ca2Pulse, cb2Pulse,
            portAPins, portBPins, flags,
        ];
        return string.Join(",", values.Select(v => v.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>Restores a state from <see cref="SaveState"/>. Anything unreadable leaves the chip unchanged.</summary>
    public void LoadState(string? state)
    {
        var parts = state?.Split(',') ?? [];
        if (parts.Length != 22) return;
        var v = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++)
            if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out v[i])) return;

        orb = (byte)v[0]; ora = (byte)v[1]; ddrb = (byte)v[2]; ddra = (byte)v[3];
        acr = (byte)v[4]; pcr = (byte)v[5]; ifr = (byte)(v[6] & 0x7F); ier = (byte)(v[7] & 0x7F);
        latchA = (byte)v[8]; latchB = (byte)v[9];
        t1Counter = v[10] & 0xFFFF; t1Latch = v[11] & 0xFFFF; t2Counter = v[12] & 0xFFFF; t2LatchLow = v[13] & 0xFF;
        sr = (byte)v[14]; srBits = Math.Clamp(v[15], 0, 7); srDivider = Math.Clamp(v[16], 0, 257);
        ca2Pulse = Math.Clamp(v[17], 0, 2); cb2Pulse = Math.Clamp(v[18], 0, 2);
        portAPins = (byte)v[19]; portBPins = (byte)v[20];
        int f = v[21];
        t1Armed = (f & 1) != 0; t1Reload = (f & 2) != 0; t1Fresh = (f & 4) != 0; pb7 = (f & 8) != 0;
        t2Armed = (f & 16) != 0; t2Fresh = (f & 32) != 0; srActive = (f & 64) != 0; srFresh = (f & 128) != 0;
        cb1Out = (f & 256) != 0; cb2ShiftOut = (f & 512) != 0; ca2Out = (f & 1024) != 0; cb2Out = (f & 2048) != 0;
        ca1 = (f & 4096) != 0; ca2 = (f & 8192) != 0; cb1 = (f & 16384) != 0; cb2 = (f & 32768) != 0;
    }
}
