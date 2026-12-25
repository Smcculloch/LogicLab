using System.Globalization;

namespace LogicLab.Core.Electronics.Computer;

/// <summary>
/// The Hitachi HD44780U dot-matrix LCD controller as fitted to 16x2 character modules, as pure logic: the
/// instruction set, display data RAM (80 characters), character generator RAM (8 custom 5x8 characters), the A00
/// character ROM (<see cref="LcdFont"/>), the busy time of every instruction at 270 kHz, and the 8-bit/4-bit
/// interface. It knows nothing of pins; a breadboard wrapper feeds it bus cycles and the passing time.
/// </summary>
/// <remarks>
/// <para>How a wrapper drives it:</para>
/// <list type="bullet">
/// <item>On each falling edge of E with RW low: <see cref="Write"/> with RS and the levels of D7-D0 as a byte. In
/// 4-bit mode only D7-D4 (the high nibble) matter; two writes make one byte, high nibble first.</item>
/// <item>While E is high with RW high: drive D7-D0 with <see cref="ReadValue"/> (in 4-bit mode the current nibble is on
/// D7-D4). On the falling edge of E after a read: <see cref="CompleteRead"/>.</item>
/// <item>As simulated time passes: <see cref="Elapse"/>. When the supply comes up: <see cref="PowerOn"/>.</item>
/// <item>To draw: <see cref="DisplayOn"/>, then for each cell <see cref="CodeAt"/> and <see cref="Glyph"/>; the
/// underline cursor goes on row 7 where <see cref="CursorAt"/> and <see cref="CursorOn"/>; where
/// <see cref="CursorAt"/> and <see cref="BlinkShowsBlock"/>, the whole cell is lit instead of the character.</item>
/// </list>
/// <para>Gaps: the 5x10 font (F=1) is remembered but drawn as 5x8. The datasheet's rule that a function set cannot
/// change N or F after initialisation unless DL changes is not modelled (any function set takes effect). On the chip,
/// writes during the busy time corrupt or are lost; here they are ignored. DDRAM addresses that do not exist in
/// two-line mode (0x28-0x3F, 0x68-0x7F) alias the existing ones.</para>
/// </remarks>
public sealed class Hd44780
{
    /// <summary>Most instructions, and writing or reading data, at 270 kHz.</summary>
    public const double InstructionTime = 37e-6;

    /// <summary>Clear display and return home, at 270 kHz.</summary>
    public const double HomeTime = 1.52e-3;

    /// <summary>tADD: after the busy flag drops, the address counter shows its new value this much later.</summary>
    public const double AddressUpdateTime = 4e-6;

    /// <summary>The internal reset circuit keeps the chip busy this long after power-on.</summary>
    public const double PowerOnTime = 10e-3;

    /// <summary>
    /// How long each blink phase lasts. The datasheet gives 409.6 ms intervals at 250 kHz; the chip divides its own
    /// clock, so at 270 kHz the block and the character alternate every 379 ms (a blink about every 0.76 s).
    /// </summary>
    public const double BlinkInterval = 0.4096 * 250e3 / 270e3;

    private const double Epsilon = 1e-12;   // so that summed small time steps end a busy time when they should

    private readonly byte[] ddram = new byte[80];
    private readonly byte[] cgram = new byte[64];
    private int ac, previousAc;
    private bool cgramSelected;
    private bool increment, shiftOnWrite;
    private bool displayOn, cursorOn, blinkOn;
    private bool eightBit, twoLines, tallFont;
    private int displayShift;               // how many places the display has moved left, modulo 80
    private bool secondNibble;
    private int firstNibble;
    private double busyRemaining, addressLagRemaining, time;

    public Hd44780() => PowerOn();

    // ---- State for the panel and the renderer ----------------------------------------------------

    /// <summary>The busy flag: the chip is still executing and ignores writes.</summary>
    public bool Busy => busyRemaining > Epsilon;

    public bool FourBit => !eightBit;
    public bool TwoLines => twoLines;
    public bool TallFont => tallFont;
    public bool DisplayOn => displayOn;
    public bool CursorOn => cursorOn;
    public bool BlinkOn => blinkOn;
    public bool Increment => increment;
    public bool ShiftOnWrite => shiftOnWrite;

    /// <summary>The address counter: a DDRAM address (0x00-0x7F) or, if <see cref="AddressesCgram"/>, a CGRAM one (0-63).</summary>
    public int AddressCounter => ac;

    public bool AddressesCgram => cgramSelected;

    /// <summary>How many places the display is shifted left (modulo 80; modulo 40 per line in two-line mode).</summary>
    public int DisplayShift => displayShift;

    /// <summary>True between the two nibbles of a byte in 4-bit mode.</summary>
    public bool AwaitingSecondNibble => secondNibble;

    /// <summary>Display data RAM, 80 bytes. In two-line mode line 1 (0x00-0x27) is 0-39 and line 2 (0x40-0x67) is 40-79.</summary>
    public byte[] Ddram => ddram;

    /// <summary>Character generator RAM: 8 characters of 8 rows; the low 5 bits of each row are pixels.</summary>
    public byte[] Cgram => cgram;

    /// <summary>Simulated time since power-on, wrapped to the blink cycle (for the blink phase).</summary>
    public double BlinkTime => time;

    /// <summary>True during the blink phase in which the character under the cursor is replaced by a lit block.</summary>
    public bool BlinkShowsBlock => blinkOn && time < BlinkInterval;

    // ---- Power and time --------------------------------------------------------------------------

    /// <summary>
    /// The internal reset circuit: 8-bit interface, one line, 5x8 font, display, cursor and blink off, increment
    /// without shift, address 0 in DDRAM, DDRAM full of spaces, busy for <see cref="PowerOnTime"/>.
    /// CGRAM (random on the chip) is cleared.
    /// </summary>
    public void PowerOn()
    {
        Array.Fill(ddram, (byte)0x20);
        Array.Clear(cgram);
        ac = previousAc = 0;
        cgramSelected = false;
        increment = true;
        shiftOnWrite = false;
        displayOn = cursorOn = blinkOn = false;
        eightBit = true;
        twoLines = tallFont = false;
        displayShift = 0;
        secondNibble = false;
        firstNibble = 0;
        time = 0;
        busyRemaining = PowerOnTime;
        addressLagRemaining = 0;
    }

    /// <summary>Lets <paramref name="seconds"/> of simulated time pass: the busy time runs out and the blink moves on.</summary>
    public void Elapse(double seconds)
    {
        if (!(seconds > 0)) return;     // also rejects NaN
        busyRemaining = Math.Max(0, busyRemaining - seconds);
        addressLagRemaining = Math.Max(0, addressLagRemaining - seconds);
        time = (time + seconds) % (2 * BlinkInterval);
    }

    // ---- Bus -------------------------------------------------------------------------------------

    /// <summary>
    /// A write cycle (falling edge of E with RW low): an instruction (<paramref name="rs"/> false) or data. In 4-bit
    /// mode only the high nibble of <paramref name="pins"/> counts, and the byte executes on the second write.
    /// </summary>
    public void Write(bool rs, byte pins)
    {
        if (!eightBit)
        {
            // The interface counts E pulses whether or not the chip is busy, so the nibbles stay paired.
            int nibble = pins >> 4;
            if (!secondNibble)
            {
                firstNibble = nibble;
                secondNibble = true;
                return;
            }
            secondNibble = false;
            pins = (byte)((firstNibble << 4) | nibble);
        }
        if (Busy) return;
        if (rs) WriteData(pins);
        else Execute(pins);
    }

    /// <summary>
    /// What the chip drives on D7-D0 while E is high with RW high: with <paramref name="rs"/> false the busy flag
    /// (bit 7) and the address counter, otherwise the data at the address counter. In 4-bit mode, the current nibble
    /// on D7-D4 (high nibble first) and zeros below.
    /// </summary>
    public byte ReadValue(bool rs)
    {
        byte value = rs ? ReadRam() : (byte)((Busy ? 0x80 : 0) | (addressLagRemaining > Epsilon ? previousAc : ac));
        if (eightBit) return value;
        return secondNibble ? (byte)(value << 4) : (byte)(value & 0xF0);
    }

    /// <summary>The end of a read cycle (falling edge of E with RW high). A completed data read moves the address counter.</summary>
    public void CompleteRead(bool rs)
    {
        if (!eightBit)
        {
            secondNibble = !secondNibble;
            if (secondNibble) return;
        }
        if (!rs || Busy) return;
        int before = ac;
        ac = Next(ac, increment);           // reading never shifts the display
        StartBusy(InstructionTime, before);
    }

    // ---- Instructions ----------------------------------------------------------------------------

    private void Execute(byte code)
    {
        int before = ac;
        double busy = InstructionTime;
        if (code >= 0x80)
        {
            ac = code & 0x7F;                       // set DDRAM address
            cgramSelected = false;
        }
        else if (code >= 0x40)
        {
            ac = code & 0x3F;                       // set CGRAM address
            cgramSelected = true;
        }
        else if (code >= 0x20)
        {
            eightBit = (code & 0x10) != 0;          // function set: DL, N, F
            twoLines = (code & 0x08) != 0;
            tallFont = (code & 0x04) != 0;
            secondNibble = false;
        }
        else if (code >= 0x10)
        {
            bool right = (code & 0x04) != 0;
            if ((code & 0x08) != 0) ShiftDisplay(left: !right);  // display shift: the address counter stays
            else ac = Next(ac, right);              // cursor move
        }
        else if (code >= 0x08)
        {
            displayOn = (code & 0x04) != 0;
            cursorOn = (code & 0x02) != 0;
            blinkOn = (code & 0x01) != 0;
        }
        else if (code >= 0x04)
        {
            increment = (code & 0x02) != 0;
            shiftOnWrite = (code & 0x01) != 0;
        }
        else if (code >= 0x02)
        {
            ac = 0;                                 // return home: DDRAM unchanged
            cgramSelected = false;
            displayShift = 0;
            busy = HomeTime;
        }
        else if (code == 0x01)
        {
            Array.Fill(ddram, (byte)0x20);          // clear display; sets I/D but leaves S alone
            ac = 0;
            cgramSelected = false;
            displayShift = 0;
            increment = true;
            busy = HomeTime;
        }
        else return;                                // 0x00 is not an instruction
        StartBusy(busy, before);
    }

    private void WriteData(byte value)
    {
        int before = ac;
        if (cgramSelected) cgram[ac & 0x3F] = value;
        else ddram[DdramIndex(ac)] = value;
        ac = Next(ac, increment);
        if (shiftOnWrite && !cgramSelected) ShiftDisplay(left: increment);
        StartBusy(InstructionTime, before);
    }

    private byte ReadRam() => cgramSelected ? cgram[ac & 0x3F] : ddram[DdramIndex(ac)];

    private void StartBusy(double seconds, int acBefore)
    {
        busyRemaining = seconds;
        previousAc = acBefore;
        addressLagRemaining = seconds + AddressUpdateTime;
    }

    private void ShiftDisplay(bool left) => displayShift = (displayShift + (left ? 1 : 79)) % 80;

    // ---- Addressing ------------------------------------------------------------------------------

    // The address counter wraps as the chip's does: in one-line mode round 0x00-0x4F; in two-line mode from the end of
    // line 1 (0x27) to the start of line 2 (0x40) and from the end of line 2 (0x67) back to 0x00. CGRAM wraps at 64.
    private int Next(int address, bool up)
    {
        if (cgramSelected) return (address + (up ? 1 : -1)) & 0x3F;
        if (!twoLines) return up ? (address >= 0x4F ? 0 : address + 1) : (address == 0 ? 0x4F : Math.Min(address - 1, 0x4F));
        if (up) return address == 0x27 ? 0x40 : address >= 0x67 ? 0 : address + 1;
        return address == 0x40 ? 0x27 : address == 0 ? 0x67 : address - 1;
    }

    private int DdramIndex(int address) =>
        twoLines ? ((address & 0x40) != 0 ? 40 : 0) + (address & 0x3F) % 40 : (address & 0x7F) % 80;

    /// <summary>
    /// The DDRAM address shown at a visible position, display shift included, or -1 for a position the chip does not
    /// drive (rows past the first in one-line mode). Rows 2 and 3 of a 4-line module continue lines 1 and 2 from
    /// <paramref name="columns"/> on (0x14/0x54 on a 20x4, 0x10/0x50 on a 16x4).
    /// </summary>
    public int AddressAt(int row, int column, int columns = 16)
    {
        if (row < 0 || column < 0) return -1;
        if (!twoLines) return row == 0 ? (displayShift + column) % 80 : -1;
        if (row > 3) return -1;
        int position = (displayShift + (row >= 2 ? columns : 0) + column) % 40;
        return ((row & 1) != 0 ? 0x40 : 0) + position;
    }

    /// <summary>The character code shown at a visible position, or -1 where nothing is shown (see <see cref="AddressAt"/>).</summary>
    public int CodeAt(int row, int column, int columns = 16)
    {
        int address = AddressAt(row, column, columns);
        return address < 0 ? -1 : ddram[DdramIndex(address)];
    }

    /// <summary>True where the address counter points: the cursor's cell (if <see cref="CursorOn"/> or <see cref="BlinkOn"/>).</summary>
    public bool CursorAt(int row, int column, int columns = 16) =>
        !cgramSelected && AddressAt(row, column, columns) is >= 0 and var address
                       && DdramIndex(address) == DdramIndex(ac);

    /// <summary>
    /// The pattern for a character code: 8 rows, top first, low 5 bits as pixels (bit 4 leftmost). Codes 0-15 come
    /// from CGRAM (code &amp; 7, all 8 rows shown); the rest from the A00 ROM.
    /// </summary>
    public ReadOnlySpan<byte> Glyph(int code)
    {
        code &= 0xFF;
        if (code >= 16) return LcdFont.Glyph(code);
        var rows = new byte[LcdFont.Rows];
        for (int i = 0; i < rows.Length; i++) rows[i] = (byte)(cgram[(code & 7) * 8 + i] & 0x1F);
        return rows;
    }

    // ---- Save and load ---------------------------------------------------------------------------

    /// <summary>The complete internal state as an invariant-culture string, for <see cref="LoadState"/>.</summary>
    public string SaveState()
    {
        int flags = (cgramSelected ? 1 : 0) | (increment ? 2 : 0) | (shiftOnWrite ? 4 : 0) | (displayOn ? 8 : 0)
                    | (cursorOn ? 16 : 0) | (blinkOn ? 32 : 0) | (eightBit ? 64 : 0) | (twoLines ? 128 : 0)
                    | (tallFont ? 256 : 0) | (secondNibble ? 512 : 0);
        string[] fields =
        [
            Format(flags), Format(ac), Format(previousAc), Format(displayShift), Format(firstNibble),
            Format(busyRemaining), Format(addressLagRemaining), Format(time),
        ];
        return string.Join(",", fields) + ";" + Convert.ToHexString(ddram) + ";" + Convert.ToHexString(cgram);
    }

    /// <summary>Restores a state from <see cref="SaveState"/>. Anything unreadable leaves the chip unchanged.</summary>
    public void LoadState(string? state)
    {
        var parts = state?.Split(';') ?? [];
        if (parts.Length != 3 || parts[1].Length != 160 || parts[2].Length != 128) return;
        var fields = parts[0].Split(',');
        if (fields.Length != 8) return;
        var ints = new int[5];
        for (int i = 0; i < 5; i++)
            if (!int.TryParse(fields[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out ints[i])) return;
        var doubles = new double[3];
        for (int i = 0; i < 3; i++)
            if (!double.TryParse(fields[5 + i], NumberStyles.Float, CultureInfo.InvariantCulture, out doubles[i])
                || !double.IsFinite(doubles[i]) || doubles[i] < 0) return;
        byte[] dd, cg;
        try
        {
            dd = Convert.FromHexString(parts[1]);
            cg = Convert.FromHexString(parts[2]);
        }
        catch (FormatException)
        {
            return;
        }

        int f = ints[0];
        cgramSelected = (f & 1) != 0; increment = (f & 2) != 0; shiftOnWrite = (f & 4) != 0;
        displayOn = (f & 8) != 0; cursorOn = (f & 16) != 0; blinkOn = (f & 32) != 0;
        eightBit = (f & 64) != 0; twoLines = (f & 128) != 0; tallFont = (f & 256) != 0; secondNibble = (f & 512) != 0;
        ac = ints[1] & 0x7F;
        previousAc = ints[2] & 0x7F;
        displayShift = ((ints[3] % 80) + 80) % 80;
        firstNibble = ints[4] & 0x0F;
        busyRemaining = doubles[0];
        addressLagRemaining = doubles[1];
        time = doubles[2] % (2 * BlinkInterval);
        dd.CopyTo(ddram, 0);
        cg.CopyTo(cgram, 0);
    }

    private static string Format(int value) => value.ToString(CultureInfo.InvariantCulture);
    private static string Format(double value) => value.ToString("R", CultureInfo.InvariantCulture);
}
