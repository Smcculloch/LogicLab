using LogicLab.Core.Electronics;
using LogicLab.Core.Electronics.Computer;
using LogicLab.Core.Model;

namespace LogicLab.Core.Examples;

// ---- The breadboard 6502 computer ---------------------------------------------------------------
//
// Ben Eater's 6502 computer, as he builds it in his video series: a W65C02S with a 555 clock, a 28C256 EEPROM for the
// program, a 62256 RAM, a 65C22 VIA driving a 16x2 LCD, and one 74HC00 doing the address decoding. The memory map:
//   $0000-$3FFF  RAM      (A15 low, A14 low)
//   $6000-$7FFF  VIA      (A15 low, A14 high, A13 high; registers at $6000-$600F)
//   $8000-$FFFF  EEPROM   (A15 high)

public static partial class ExampleCircuits
{
    /// <summary>
    /// Lays jumper wires for a crowded build: each wire goes from a free hole in one pin's strip to a free hole in
    /// another's, never into a hole that a part covers or another wire already uses.
    /// </summary>
    private sealed class Router(Builder b)
    {
        private readonly HashSet<Pin> used = [];

        /// <summary>A free hole joined to <paramref name="terminal"/> (a part's leg or a hole), nearest it first.</summary>
        public Pin Free(Pin terminal)
        {
            var hole = FreeHoles(terminal)[0].Hole;
            used.Add(hole);
            return hole;
        }

        /// <summary>
        /// Joins the pins one to the next with jumpers of one colour, in holes near the pins that keep each jumper from
        /// lying along another: a bus should look like eight wires, not one.
        /// </summary>
        public void Join(string color, params Pin[] pins)
        {
            for (int i = 0; i + 1 < pins.Length; i++)
            {
                var ends = FreeHoles(pins[i + 1]);
                var (from, to) = FreeHoles(pins[i]).SelectMany(f => ends.Select(t => (From: f, To: t)))
                    .Where(p => p.From.Hole != p.To.Hole)
                    .MinBy(p => p.From.Distance + p.To.Distance + 100 * Crowding(p.From.Hole.WorldPosition, p.To.Hole.WorldPosition));
                used.Add(from.Hole);
                used.Add(to.Hole);
                b.Jumper(from.Hole, to.Hole, color);
            }
        }

        private List<(Pin Hole, double Distance)> FreeHoles(Pin terminal)
        {
            var hole = HoleAt(terminal);
            var at = hole.WorldPosition;
            var free = ((Breadboard)hole.Owner).StripOf(hole)
                .Where(h => !used.Contains(h) && !Covered(h))
                .Select(h => (Hole: h, Distance: (h.WorldPosition - at).Length))
                .OrderBy(h => h.Distance).ToList();
            return free.Count > 0 ? free : throw new InvalidOperationException($"No free hole left in the strip of {hole.Name}.");
        }

        /// <summary>How many jumpers a new one would hide or be hidden by: those running within 5 units of it, on average.</summary>
        private double Crowding(Point2 a, Point2 b2)
        {
            if (a.X > b2.X) (a, b2) = (b2, a);
            static double HeightAt(Point2 p, Point2 q, double x) => p.Y + (q.Y - p.Y) * (x - p.X) / (q.X - p.X);
            double crowding = 0;
            foreach (var wire in b.Circuit.Wires)
            {
                if (wire.Bends.Count > 0) continue;
                var (p, q) = (wire.From.WorldPosition, wire.To.WorldPosition);
                if (p.X > q.X) (p, q) = (q, p);
                double left = Math.Max(a.X, p.X), right = Math.Min(b2.X, q.X);
                if (right - left < 15) continue;
                double gap = (Math.Abs(HeightAt(a, b2, left) - HeightAt(p, q, left)) + Math.Abs(HeightAt(a, b2, right) - HeightAt(p, q, right))) / 2;
                crowding += Math.Max(0, 1 - gap / 5);
            }
            return crowding;
        }

        /// <summary>Joins a pin to the nearest free hole of the + or − rail on its side of the board.</summary>
        public void Rail(Pin terminal, bool plus)
        {
            var hole = HoleAt(terminal);
            var board = (Breadboard)hole.Owner;
            bool topHalf = string.CompareOrdinal(hole.Name[..1], "E") <= 0 || hole.Name[0] is 'W' or 'X';
            char rail = (topHalf, plus) switch { (true, true) => 'W', (true, false) => 'X', (false, true) => 'Z', _ => 'Y' };
            var at = hole.WorldPosition;
            var target = board.Terminals
                .Where(t => t.Name[0] == rail && !used.Contains(t) && !Covered(t))
                .MinBy(t => Math.Abs(t.WorldPosition.X - at.X))
                ?? throw new InvalidOperationException($"No free hole left on rail {rail}.");
            used.Add(target);
            b.Jumper(Free(terminal), target, plus ? "Red" : "Black");
        }

        private Pin HoleAt(Pin terminal) =>
            terminal.Owner is Breadboard ? terminal
            : Electronics.Breadboard.FindHole(b.Circuit, terminal.WorldPosition) ?? throw new InvalidOperationException($"{terminal.Name} is not in a hole.");

        /// <summary>True when a part sits over the hole or has a leg in it, or a wire already goes into it.</summary>
        private bool Covered(Pin hole)
        {
            var p = hole.WorldPosition;
            foreach (var c in b.Circuit.Components)
            {
                if (c is not ElectricalPart { PlugsIn: true } part) continue;
                var r = c.Bounds;
                if (p.X > r.X + 1 && p.X < r.Right - 1 && p.Y > r.Y + 1 && p.Y < r.Bottom - 1) return true;
                foreach (var leg in part.Legs)
                    if ((part.LocalToWorld(leg.Local.X, leg.Local.Y) - p).Length < 1) return true;
            }
            return b.Circuit.Wires.Any(w => w.From == hole || w.To == hole);
        }
    }

    /// <summary>
    /// Carries + and − from the bottom rails of one board to the top rails of the board below, then round the left
    /// edge to its bottom rails. The jumpers between the boards are at the right, or at column <paramref name="at"/>.
    /// </summary>
    private static void PowerBoardBelow(Builder b, Breadboard above, Breadboard below, int? at = null)
    {
        int first = Enumerable.Range(1, below.Columns).First(below.RailHasColumn);
        int last = at ?? Enumerable.Range(1, below.Columns).Last(below.RailHasColumn);
        b.Jumper(above.Hole($"Z{last}")!, below.Hole($"W{last}")!, "Red");
        b.Jumper(above.Hole($"Y{last - 1}")!, below.Hole($"X{last - 1}")!, "Black");
        Point2 At(string hole, double x) => new(x, below.Hole(hole)!.WorldPosition.Y);
        double outer = below.X - 12, inner = below.X - 6;
        b.Jumper(below.Hole($"W{first}")!, below.Hole($"Z{first}")!, "Red", At($"W{first}", outer), At($"Z{first}", outer));
        b.Jumper(below.Hole($"X{first}")!, below.Hole($"Y{first}")!, "Black", At($"X{first}", inner), At($"Y{first}", inner));
    }

    private static readonly int[] CpuAddressPins = [9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 22, 23, 24, 25];
    private static readonly int[] CpuDataPins = [33, 32, 31, 30, 29, 28, 27, 26];
    private static readonly int[] MemoryAddressPins = [10, 9, 8, 7, 6, 5, 4, 3, 25, 24, 21, 23, 2, 26, 1];
    private static readonly int[] MemoryDataPins = [11, 12, 13, 15, 16, 17, 18, 19];

    /// <summary>What a computer has. All of it by default; the lessons begin with less, and leave some wires to the reader.</summary>
    private sealed record ComputerPlan
    {
        /// <summary>The program in the EEPROM. Without one there is no memory: the middle board is empty.</summary>
        public string? Program { get; init; }
        public bool Ram { get; init; } = true;
        public bool Via { get; init; } = true;
        public bool Lcd { get; init; } = true;

        /// <summary>A serial port on the bottom board, with a terminal beside it. It leaves no room for the LCD.</summary>
        public bool Serial { get; init; }

        /// <summary>The clock's timing: 1 kΩ, this resistor and this capacitor. As given, about 1 kHz.</summary>
        public double Rb { get; init; } = 6.8e3;
        public double Timing { get; init; } = 100e-9;

        /// <summary>A button and a second 555 give the clock instead, a pulse for each press, and Reset is a switch: a mouse cannot hold one and press the other.</summary>
        public bool StepByHand { get; init; }

        /// <summary>False ties the chip's select to +, so that it never answers.</summary>
        public bool RomSelected { get; init; } = true;
        public bool RamSelected { get; init; } = true;

        /// <summary>The processor's IRQ̅ is held high by a resistor and the VIA's CA1 is free, for a button that interrupts.</summary>
        public bool Interrupts { get; init; }
    }

    private sealed record Computer(Router Router, Breadboard Top, Breadboard Middle, Breadboard? Bottom,
        W65C02Chip Cpu, Eeprom28C256? Rom, W65C22Chip? Via);

    /// <summary>
    /// The computer on two or three boards: clock, processor and reset button on the top one; EEPROM, RAM and the
    /// address decoder in the middle; the VIA and the LCD at the bottom.
    /// </summary>
    private static Computer BuildComputer(Builder b, ComputerPlan plan)
    {
        var top = b.Board(BreadboardSize.Full, 0, 0);
        var middle = b.Board(BreadboardSize.Full, 0, 230);
        var bottom = plan.Via ? b.Board(BreadboardSize.Full, 0, 460) : null;
        PowerTheRails(b, top, 5);
        PowerBoardBelow(b, top, middle);
        if (bottom is not null) PowerBoardBelow(b, middle, bottom);
        var r = new Router(b);

        // The clock: a 555, its LED blinking too fast to see at 1 kHz.
        var clock = ClockModule(b, top, 46, plan.Rb, plan.Timing);
        if (plan.StepByHand) clock = Monostable(b, r, top, 39, Button(b, r, top, 33, "Step", activeLow: true));

        // The processor, notch to the left, pins 1-20 in row H and 21-40 in row D.
        var cpu = b.Plug(new W65C02Chip(), top, "H3", label: "CPU");
        Pin Cpu(int n) => cpu.PinNumber(n);
        r.Rail(Cpu(8), plus: true);     // VDD
        r.Rail(Cpu(21), plus: false);   // VSS
        foreach (int pin in new[] { 2, 4, 6, 36, 38 }) // RDY, IRQB, NMIB, BE, SOB high
        {
            if (pin == 4 && plan.Interrupts) b.Plug(new Resistor { Resistance = 1e3 }, top, "J6", rotation: 1, spacing: 3);
            else r.Rail(Cpu(pin), plus: true);
        }

        // Reset: a 1 kΩ pull-up holds RESB high; the button pulls it low.
        if (plan.StepByHand) b.Plug(new SlideSwitch(), top, "F28", label: "Reset");
        else b.Plug(new TactileButton(), top, "E27", leg: 2, rotation: 1, label: "Reset");
        b.Plug(new Resistor { Resistance = 1e3 }, top, "J29", rotation: 1, spacing: 3);
        r.Rail(top.Hole(plan.StepByHand ? "J28" : "A27")!, plus: false);

        // Program and data memory, and the address decoder.
        var eeprom = plan.Program is null ? null : b.Plug(new Eeprom28C256 { Program = plan.Program }, middle, "H3", label: "ROM");
        var ram = plan.Ram ? b.Plug(new Sram62256(), middle, "H22", label: "RAM") : null;
        var nand = eeprom is null ? null : b.Plug(new Ic7400(), middle, "F42", label: "Decoder");
        foreach (var chip in new DipPart?[] { eeprom, ram, nand }.OfType<DipPart>())
        {
            r.Rail(chip.Supply, plus: true);
            r.Rail(chip.Ground, plus: false);
        }
        if (eeprom is not null)
        {
            r.Rail(eeprom.PinNumber(22), plus: false);  // OE̅ low: the EEPROM may always output when selected
            r.Rail(eeprom.PinNumber(27), plus: true);   // WE̅ high: never written
            if (!plan.RomSelected) r.Rail(eeprom.PinNumber(20), plus: true);
        }
        if (ram is not null && !plan.RamSelected) r.Rail(ram.PinNumber(20), plus: true);

        // The interface adapter and the display.
        var via = bottom is null ? null : b.Plug(new W65C22Chip(), bottom, "H3", label: "VIA");
        var lcd = bottom is not null && plan.Lcd ? b.Plug(new Lcd1602(), bottom, "J30") : null;
        if (via is not null)
        {
            r.Rail(via.Supply, plus: true);
            r.Rail(via.Ground, plus: false);
            if (!plan.Interrupts) r.Rail(via.PinNumber(40), plus: true); // CA1 unused: tie it high rather than leave a CMOS input floating
        }

        // One wire from chip to chip, passing by those that are not there.
        void Join(string color, params Pin?[] pins) => r.Join(color, [.. pins.OfType<Pin>()]);
        Pin? Rom(int n) => eeprom?.PinNumber(n);
        Pin? Ram(int n) => ram?.PinNumber(n);
        Pin? Nand(int n) => nand?.PinNumber(n);
        Pin? Via(int n) => via?.PinNumber(n);
        var acia = bottom is not null && plan.Serial ? SerialPort(b, r, bottom) : null;
        Pin? Acia(int n) => acia?.PinNumber(n);

        // Buses: the address lines to both memories (A0-A3 also pick the VIA's register), the data lines to all four.
        for (int bit = 0; bit < 15; bit++)
        {
            var pins = new List<Pin?> { Cpu(CpuAddressPins[bit]), Rom(MemoryAddressPins[bit]), Ram(MemoryAddressPins[bit]) };
            if (bit < 4) pins.Add(Via(38 - bit));       // RS0-RS3
            if (bit < 2) pins.Add(Acia(13 + bit));      // RS0-RS1
            if (bit == 12) pins.Add(Acia(2));           // CS0: A12 high
            if (bit == 13) pins.Add(Via(24));           // CS1: A13 high
            if (bit == 14)
            {
                pins.Add(Ram(22));                      // the RAM outputs only for $0000-$3FFF
                if (via is not null) pins.Add(Nand(9)); // 3A: A14, for the VIA's select
            }
            Join("Yellow", [.. pins]);
        }
        for (int bit = 0; bit < 8; bit++)
            Join("Blue", Cpu(CpuDataPins[bit]), Rom(MemoryDataPins[bit]), Ram(MemoryDataPins[bit]), Via(33 - bit), Acia(18 + bit));

        // Address decoding with three NAND gates:
        //   gate 1: NOT A15                   → EEPROM CE̅ (selected for $8000-$FFFF)
        //   gate 2: NAND(PHI2, NOT A15)       → RAM CS̅ (selected for $0000-$7FFF, only while the clock is high)
        //   gate 3: NAND(A14, NOT A15)        → VIA CS2̅ (selected for $4000-$7FFF; CS1 adds A13)
        Join("Yellow", Cpu(25), Nand(1), Nand(2));
        Join("Orange", Nand(3), plan.RomSelected ? Rom(20) : null, ram is null ? null : Nand(5), via is null ? null : Nand(10));
        if (plan.RamSelected && ram is not null) Join("Orange", Nand(6), Ram(20));
        if (via is not null) Join("Orange", Nand(8), Via(23), Acia(3)); // the serial port adds A12: $5000

        // Control lines: the clock, read/write and reset.
        Join("White", clock.PinNumber(3), Cpu(37), ram is null ? null : Nand(4), Via(25), Acia(27));
        Join("Purple", Cpu(34), Ram(27), Via(22), Acia(28));
        Join("Green", top.Hole("I29")!, Cpu(40), Via(34), Acia(4));

        // The LCD: data on port B, RS/RW/E on PA5-PA7, contrast fully up, backlight on.
        if (lcd is not null)
        {
            r.Rail(lcd.PinNumber(1), plus: false);
            r.Rail(lcd.PinNumber(2), plus: true);
            r.Rail(lcd.PinNumber(3), plus: false);
            r.Rail(lcd.PinNumber(15), plus: true);
            r.Rail(lcd.PinNumber(16), plus: false);
            for (int bit = 0; bit < 8; bit++) Join("Green", Via(10 + bit), lcd.PinNumber(7 + bit));
            for (int bit = 0; bit < 3; bit++) Join("Purple", Via(7 + bit), lcd.PinNumber(4 + bit));
        }
        return new Computer(r, top, middle, bottom, cpu, eeprom, via);
    }

    /// <summary>
    /// The serial port: a W65C51N with its crystal, told that the other end is always ready, and a terminal beside the
    /// board. The buses still have to be joined to it.
    /// </summary>
    private static W65C51Chip SerialPort(Builder b, Router r, Breadboard board)
    {
        var acia = b.Plug(new W65C51Chip(), board, "H23", label: "Serial");
        r.Rail(acia.Supply, plus: true);
        r.Rail(acia.Ground, plus: false);
        foreach (int pin in new[] { 9, 16, 17 }) r.Rail(acia.PinNumber(pin), plus: false); // CTS, DCD, DSR low: ready
        // The crystal's circuit, as the datasheet draws it: 1 MΩ across it, and 30 pF from XTLO to −.
        b.Plug(new Crystal(), board, "F42", label: "1.8432 MHz");
        b.Plug(new Resistor { Resistance = 1e6 }, board, "H42", spacing: 2);
        b.Plug(new Capacitor { Capacitance = 30e-12 }, board, "I44", spacing: 2);
        r.Join("White", acia.PinNumber(6), board.Hole("G42")!);
        r.Join("White", acia.PinNumber(7), board.Hole("G44")!);
        r.Rail(board.Hole("G46")!, plus: false);

        var terminal = b.At(new SerialTerminal(), board.X + board.Width + 40, board.Y - 60, "Terminal");
        b.Jumper(terminal.GroundPin, board.Hole($"Y{Enumerable.Range(1, board.Columns).Last(board.RailHasColumn)}")!, "Black");
        b.Jumper(terminal.RxD, r.Free(acia.PinNumber(10)), "Green");
        b.Jumper(terminal.TxD, r.Free(acia.PinNumber(12)), "White");
        return acia;
    }

    /// <summary>The whole computer with a note beside it. Its EEPROM holds <paramref name="rom"/>.</summary>
    /// <param name="timing">The clock's timing capacitor: 100 nF for about 1 kHz.</param>
    /// <param name="more">Adds to it, given the bottom board and the VIA. The first five pins of port A are free.</param>
    private static Circuit Computer6502(RomExample rom, string note, double timing = 100e-9, Action<Builder, Router, Breadboard, W65C22Chip>? more = null)
    {
        var b = new Builder(CircuitStyle.Breadboard);
        var computer = BuildComputer(b, new ComputerPlan { Program = rom.Source, Timing = timing });
        more?.Invoke(b, computer.Router, computer.Bottom!, computer.Via!);
        b.Note(computer.Top.X + computer.Top.Width + 40, computer.Middle.Y, note, 11);
        return b.Circuit;
    }

    /// <summary>The computer with a serial port in the LCD's place, and eight lights on the VIA's port B.</summary>
    private static Circuit SerialComputer(RomExample rom, string note)
    {
        var b = new Builder(CircuitStyle.Breadboard);
        var computer = BuildComputer(b, new ComputerPlan { Program = rom.Source, Lcd = false, Serial = true });
        Lights(b, computer.Router, computer.Bottom!, "Red", [.. Enumerable.Range(10, 8).Select(computer.Via!.PinNumber)]);
        b.Note(computer.Top.X + computer.Top.Width + 40, computer.Top.Y + 90, note, 11);
        return b.Circuit;
    }

    private static Circuit ComputerEcho() => SerialComputer(ExampleRoms.Echo, "A computer that you can type to.\n\n" +
                       "Double-click the terminal, wait for the greeting, and type.\n" +
                       "Each character goes down one wire to the serial port (W65C51),\n" +
                       "bit after bit. The 6502 reads it at $5000, sends it back, and\n" +
                       "shows its code on the lights: a is 01100001.\n" +
                       "Put the oscilloscope on RXD or TXD to see the bits go by.\n\n" +
                       "There is no clock on those wires, so both ends must know the\n" +
                       "speed: 300 baud, 300 bits a second. Set the terminal to 600\n" +
                       "and see what becomes of your words.");

    private static Circuit ComputerMonitor() => SerialComputer(ExampleRoms.Monitor, "A monitor: commands to look into the computer, typed on a\n" +
                       "terminal. Double-click it, wait for the >, and try these:\n\n" +
                       "r 8000             the first bytes of this very program\n" +
                       "w 6002 ff          port B of the VIA drives its lights\n" +
                       "w 6000 55          every other light\n\n" +
                       "And a program of your own, which turns on four lights:\n\n" +
                       "w 1000 a9 0f 8d 00 60 60\n" +
                       "g 1000\n\n" +
                       "a9 0f is lda #$0f, 8d 00 60 is sta $6000, and 60 is rts.\n" +
                       "It is slow: the computer runs a thousand steps a second.");

    private static Circuit ComputerHelloWorld() => Computer6502(ExampleRoms.HelloWorld, "A 6502 computer, as Ben Eater builds it.\n\n" +
                       "Top: the 555 clock (about 1 kHz), the W65C02S and its\nreset button.\n" +
                       "Middle: the 28C256 EEPROM ($8000-$FFFF) holding the\nprogram, the 62256 RAM ($0000-$3FFF) and a 74HC00\ndecoding the address.\n" +
                       "Bottom: the 65C22 VIA ($6000) driving the 16x2 LCD.\n\n" +
                       "Click the CPU to watch its registers and bus. Double-click\nthe EEPROM to change the program, then press Reset.");
}
