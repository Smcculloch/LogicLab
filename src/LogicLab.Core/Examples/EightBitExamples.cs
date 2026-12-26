using LogicLab.Core.Electronics;
using LogicLab.Core.Model;

namespace LogicLab.Core.Examples;

// ---- Ben Eater's 8-bit computer, part by part ---------------------------------------------------
//
// The modules that follow the clock in Ben Eater's 8-bit computer series: the JK flip-flop, the adder, registers that
// share a bus, the ALU and the program counter. His chips and his wiring, except that small LEDs with a resistor inside
// stand in for his bare ones, and a 7404 turns the switches round, so on always means "do it".

public static partial class ExampleCircuits
{
    // ---- Building blocks --------------------------------------------------------------------------------------

    /// <summary>
    /// Where a row of eight LEDs goes, bit 7 first (four use the last four). Every column has rail holes, and the ends
    /// stay clear of the jumpers that carry power from board to board.
    /// </summary>
    private static readonly int[] LightColumns = [37, 40, 43, 46, 49, 52, 55, 58];

    /// <summary>
    /// Shows <paramref name="bits"/> (bit 0 first) on a row of LEDs in the top half, bit 0 on the right. The LEDs have
    /// 1 kΩ inside, so they need no resistors beside them.
    /// </summary>
    private static void Lights(Builder b, Router r, Breadboard board, string color, params Pin[] bits)
    {
        for (int i = 0; i < bits.Length; i++)
        {
            int column = LightColumns[^(i + 1)];
            b.Plug(KitLed(color), board, $"A{column}", rotation: 3, spacing: 2);
            r.Join("Green", bits[i], board.Hole($"C{column}")!);
        }
    }

    /// <summary>
    /// A row of slide switches for a number, bit 0 on the right, six columns apart from <paramref name="column"/>.
    /// Returns their output holes, bit 0 first.
    /// </summary>
    private static Pin[] NumberSwitches(Builder b, Router r, Breadboard board, int column, int bits, string prefix) =>
        [.. Enumerable.Range(0, bits).Select(i => Switch(b, r, board, column + 6 * (bits - 1 - i), $"{prefix}{i}"))];

    /// <summary>
    /// The bus itself: a yellow LED per line above the number switches, and a 10 kΩ pull-down, so it reads 0 while
    /// nobody drives it. Returns a hole on each line, bit 0 first.
    /// </summary>
    private static Pin[] BusLines(Builder b, Router r, Breadboard board, int column, int bits)
    {
        var lines = new Pin[bits];
        for (int i = 0; i < bits; i++)
        {
            int at = column + 6 * (bits - 1 - i);
            b.Plug(KitLed("Yellow"), board, $"A{at}", rotation: 3, spacing: 2);
            b.Plug(new Resistor { Resistance = 10e3 }, board, $"A{at + 2}", rotation: 3, spacing: 2);
            r.Join("Blue", board.Hole($"C{at}")!, board.Hole($"C{at + 2}")!);
            lines[i] = board.Hole($"D{at + 2}")!;
        }
        return lines;
    }

    /// <summary>
    /// A 74HC245 that puts <paramref name="value"/> on the bus while <paramref name="enable"/> is low, and otherwise
    /// keeps out of the way. Lines the value does not have are tied low, as Ben Eater ties them. The bus runs on from
    /// here: <paramref name="bus"/> is left pointing at this chip's pins, since a strip has only five holes.
    /// </summary>
    private static Ic74245 BusDriver(Builder b, Router r, Breadboard board, int column, string label, Pin[] value, Pin[] bus, Pin enable)
    {
        var driver = b.Plug(new Ic74245(), board, $"F{column}", label: label);
        PowerChips(r, driver);
        r.Rail(driver.PinNumber(1), plus: true);    // DIR high: from A to B, always towards the bus
        for (int i = 0; i < 8; i++)
        {
            if (i >= value.Length)
            {
                r.Rail(driver.PinNumber(Ic74245.A[i]), plus: false);
                continue;
            }
            r.Join("Green", value[i], driver.PinNumber(Ic74245.A[i]));
            r.Join("Blue", bus[i], driver.PinNumber(Ic74245.B[i]));
            bus[i] = driver.PinNumber(Ic74245.B[i]);
        }
        r.Join("White", enable, driver.PinNumber(19));
        return driver;
    }

    /// <summary>
    /// Ben Eater's 8-bit register: two 74HC173s that load from the bus on the clock edge while <paramref name="load"/>
    /// is low, LEDs that always show what they hold, and a 74HC245 to put it back on the bus. Returns the pins holding
    /// the value, bit 0 first.
    /// </summary>
    private static Pin[] Register(Builder b, Router r, Breadboard board, string name, string color, Pin[] bus, Pin load, Pin enable, Pin clock, Pin clear)
    {
        var high = b.Plug(new Ic74173(), board, "F4", label: $"{name} 7-4");
        var low = b.Plug(new Ic74173(), board, "F14", label: $"{name} 3-0");
        PowerChips(r, high, low);
        foreach (var chip in new[] { high, low })
        {
            r.Rail(chip.PinNumber(1), plus: false);     // M and N low: the outputs are always on, for the LEDs
            r.Rail(chip.PinNumber(2), plus: false);
        }
        r.Join("White", load, high.PinNumber(9), high.PinNumber(10), low.PinNumber(9), low.PinNumber(10));
        r.Join("Orange", clock, high.PinNumber(7), low.PinNumber(7));
        r.Join("Purple", clear, high.PinNumber(15), low.PinNumber(15));
        var value = new Pin[8];
        for (int i = 0; i < 8; i++)
        {
            var chip = i < 4 ? low : high;
            r.Join("Blue", bus[i], chip.PinNumber(Ic74173.D[i % 4]));
            bus[i] = chip.PinNumber(Ic74173.D[i % 4]);
            value[i] = chip.PinNumber(Ic74173.Q[i % 4]);
        }
        BusDriver(b, r, board, 24, $"{name} to bus", value, bus, enable);
        Lights(b, r, board, color, value);
        return value;
    }

    // ---- The modules --------------------------------------------------------------------------------------------

    private static Circuit JkFlipFlopOnBreadboard()
    {
        var b = new Builder(CircuitStyle.Breadboard);
        var board = b.Board(BreadboardSize.Full, 0, 0);
        PowerTheRails(b, board, 5);
        var r = new Router(b);
        var j = Switch(b, r, board, 3, "J");
        var k = Switch(b, r, board, 8, "K");
        var clock = Button(b, r, board, 13, "CLK");
        var chip = b.Plug(new Ic7476(), board, "F20", label: "JK");
        PowerChips(r, chip);
        Pin Jk(int n) => chip.PinNumber(n);
        foreach (int pin in new[] { 2, 3, 7, 8 }) r.Rail(Jk(pin), plus: true);   // presets and clears not used
        r.Rail(Jk(9), plus: true);                                               // the second one: J and K both high,
        r.Rail(Jk(12), plus: true);                                              // so it flips every time
        r.Join("Yellow", j, Jk(4));
        r.Join("Yellow", k, Jk(16));
        r.Join("White", clock, Jk(1));
        r.Join("Green", Jk(15), Jk(6), Led(b, board, 31, "Green"));              // Q, which also clocks the second
        r.Join("Purple", Jk(14), Led(b, board, 37, "Red"));                      // Q̅
        r.Join("Orange", Jk(11), Led(b, board, 43, "Yellow"));
        b.Note(0, 220, "A JK flip-flop (half of a 74HC76). J sets Q, the green LED, and K resets it, but only when the clock\n" +
                       "falls: here, when you let go of CLK. With both switches off it keeps its value. With both on it flips\n" +
                       "every time, the input an SR latch does not allow.\n\n" +
                       "Q clocks the chip's second flip-flop, which always flips. So leave J and K on and keep clicking CLK:\n" +
                       "green changes every click, yellow every second click. Together they count 0, 1, 2, 3 in binary, and\n" +
                       "a longer chain counts further. Program counters are made of these.", 11);
        return b.Circuit;
    }

    /// <summary>
    /// A 4-bit ripple-carry adder from gates. For each bit: half = A XOR B, sum = half XOR carry in, and
    /// carry out = (A AND B) OR (half AND carry in).
    /// </summary>
    private static Circuit AdderFromGates()
    {
        var b = new Builder(CircuitStyle.Breadboard);
        var top = b.Board(BreadboardSize.Full, 0, 0);
        var bottom = b.Board(BreadboardSize.Full, 0, 230);
        PowerTheRails(b, top, 5);
        PowerBoardBelow(b, top, bottom);
        var r = new Router(b);
        var a = NumberSwitches(b, r, top, 4, 4, "A");
        var bb = NumberSwitches(b, r, top, 30, 4, "B");

        DipPart[] xor = [b.Plug(new Ic7486(), bottom, "F4", label: "XOR 1-0"), b.Plug(new Ic7486(), bottom, "F12", label: "XOR 3-2")];
        DipPart[] and = [b.Plug(new Ic7408(), bottom, "F20", label: "AND 1-0"), b.Plug(new Ic7408(), bottom, "F28", label: "AND 3-2")];
        var or = b.Plug(new Ic7432(), bottom, "F36", label: "OR");
        PowerChips(r, [.. xor, .. and, or]);
        (int A, int B, int Y)[] gates = [(1, 2, 3), (4, 5, 6), (9, 10, 8), (12, 13, 11)];

        var sum = new Pin[5];
        Pin? carry = null;                       // nothing carries into bit 0
        for (int bit = 0; bit < 4; bit++)
        {
            var (x, n) = (xor[bit / 2], and[bit / 2]);
            var (first, second, last) = (gates[bit % 2 * 2], gates[bit % 2 * 2 + 1], gates[bit]);
            r.Join("Yellow", a[bit], x.PinNumber(first.A), n.PinNumber(first.A));
            r.Join("Blue", bb[bit], x.PinNumber(first.B), n.PinNumber(first.B));
            r.Join("White", x.PinNumber(first.Y), x.PinNumber(second.A), n.PinNumber(second.A));
            if (carry is null)
            {
                r.Rail(x.PinNumber(second.B), plus: false);
                r.Rail(n.PinNumber(second.B), plus: false);
            }
            else r.Join("Orange", carry, x.PinNumber(second.B), n.PinNumber(second.B));
            r.Join("Purple", n.PinNumber(first.Y), or.PinNumber(last.A));
            r.Join("Purple", n.PinNumber(second.Y), or.PinNumber(last.B));
            carry = or.PinNumber(last.Y);
            sum[bit] = x.PinNumber(second.Y);
        }
        sum[4] = carry!;
        Lights(b, r, bottom, "Red", sum);

        b.Note(top.X + top.Width + 40, bottom.Y, "A 4-bit adder made of gates.\n\n" +
                       "Set two numbers on the switches, A3-A0 and B3-B0\n" +
                       "(worth 8, 4, 2, 1). The five LEDs show A + B, the\n" +
                       "leftmost being the carry, worth 16.\n\n" +
                       "Each bit takes five gates: two XORs make the sum, two\n" +
                       "ANDs and an OR the carry (orange wires), which goes to\n" +
                       "the next bit as you would carry the one on paper.\n\n" +
                       "All of this fits in one chip, the 74283: see ALU.", 11);
        return b.Circuit;
    }

    /// <summary>
    /// The switches, registers A and B and (with <paramref name="alu"/>) the adder, all taking turns on one 8-bit bus.
    /// From the top: the bus with the number switches, register A, register B, the ALU, and the control switches.
    /// </summary>
    private static Circuit SharedBus(bool alu)
    {
        var b = new Builder(CircuitStyle.Breadboard);
        var boards = new List<Breadboard>();
        for (int i = 0; i < (alu ? 5 : 4); i++)
        {
            boards.Add(b.Board(BreadboardSize.Full, 0, 230 * i));
            if (i == 0) PowerTheRails(b, boards[0], 5);
            else PowerBoardBelow(b, boards[i - 1], boards[i]);
        }
        var r = new Router(b);

        // Control: a switch for everything that can happen, inverted since the chips' enables are active low.
        var control = boards[^1];
        var not = b.Plug(new Ic7404(), control, "F42", label: "NOT");
        PowerChips(r, not);
        (int In, int Out)[] inverters = [(1, 2), (3, 4), (5, 6), (9, 8), (11, 10), (13, 12)];
        Pin Enable(int inverter, int column, string label)
        {
            r.Join("White", Switch(b, r, control, column, label), not.PinNumber(inverters[inverter].In));
            return not.PinNumber(inverters[inverter].Out);
        }
        var switchesOut = Enable(0, 3, "Sw out");
        var (loadA, enableA) = (Enable(1, 8, "A in"), Enable(2, 12, "A out"));
        var (loadB, enableB) = (Enable(3, 16, "B in"), Enable(4, 21, "B out"));
        var clock = Button(b, r, control, 34, "CLK");
        var clear = Button(b, r, control, 38, "Clear");

        var bus = BusLines(b, r, boards[0], 4, 8);
        var number = NumberSwitches(b, r, boards[0], 4, 8, "D");
        BusDriver(b, r, boards[0], 51, "Sw to bus", number, bus, switchesOut);
        var a = Register(b, r, boards[1], "A", "Red", bus, loadA, enableA, clock, clear);
        var bb = Register(b, r, boards[2], "B", "Green", bus, loadB, enableB, clock, clear);

        if (alu)
        {
            // B goes through XOR gates: with Subtract on they invert it, and the carry in adds the 1 that makes it −B.
            var board = boards[3];
            var subtract = Switch(b, r, control, 30, "Subtract");
            DipPart[] xor = [b.Plug(new Ic7486(), board, "F4", label: "XOR 3-0"), b.Plug(new Ic7486(), board, "F12", label: "XOR 7-4")];
            DipPart[] adder = [b.Plug(new Ic74283(), board, "F20", label: "Add 3-0"), b.Plug(new Ic74283(), board, "F29", label: "Add 7-4")];
            PowerChips(r, [.. xor, .. adder]);
            (int A, int B, int Y)[] gates = [(1, 2, 3), (4, 5, 6), (9, 10, 8), (12, 13, 11)];
            r.Join("Orange", [subtract, .. xor.SelectMany(x => gates.Select(g => x.PinNumber(g.B))), adder[0].PinNumber(7)]);
            r.Join("Orange", adder[0].PinNumber(9), adder[1].PinNumber(7));   // the carry, from the low half to the high
            var sum = new Pin[8];
            for (int i = 0; i < 8; i++)
            {
                var gate = gates[i % 4];
                r.Join("Yellow", a[i], adder[i / 4].PinNumber(Ic74283.A[i % 4]));
                r.Join("Yellow", bb[i], xor[i / 4].PinNumber(gate.A));
                r.Join("White", xor[i / 4].PinNumber(gate.Y), adder[i / 4].PinNumber(Ic74283.B[i % 4]));
                sum[i] = adder[i / 4].PinNumber(Ic74283.Sum[i % 4]);
            }
            Lights(b, r, board, "Blue", sum);
            BusDriver(b, r, control, 50, "Sum to bus", sum, bus, Enable(5, 26, "Sum out"));
        }

        b.Note(boards[0].X + boards[0].Width + 40, boards[1].Y, alu
            ? "Ben Eater's ALU: it adds and subtracts.\n\n" +
              "From the top: the bus (yellow LEDs) and the number\n" +
              "switches, register A (red), register B (green), the ALU\n" +
              "(blue) and the controls.\n\n" +
              "The blue LEDs always show A + B, or A − B with Subtract\n" +
              "on: 74HC86 XOR gates invert B, and the carry in adds 1.\n\n" +
              "1. Set a number on D7-D0. Turn on Sw out and A in, and\n" +
              "   click CLK. Turn A in off: A holds it.\n" +
              "2. Set another and do the same with B in.\n" +
              "3. To add over and over: turn Sw out and B in off, Sum out\n" +
              "   and A in on, and keep clicking CLK. A grows by B each\n" +
              "   time. Every step a computer takes looks like this.\n\n" +
              "Only one \"out\" at a time: two would fight over the bus."
            : "Two of Ben Eater's 8-bit registers, sharing a bus.\n\n" +
              "From the top: the bus (yellow LEDs) and the number\n" +
              "switches, register A (red), register B (green), and the\n" +
              "controls. \"Out\" puts a value on the bus, \"in\" takes it\n" +
              "from there at the next click of CLK.\n\n" +
              "1. Set a number on D7-D0. Turn on Sw out and A in, and\n" +
              "   click CLK: A holds it.\n" +
              "2. Turn both off, and A out and B in on. Click CLK: the\n" +
              "   number has moved to B, over the same eight wires.\n\n" +
              "The registers are pairs of 74HC173s. The 74HC245s let go\n" +
              "of the bus when they are off, so everyone can share it.\n" +
              "Turn on two \"outs\" with different numbers and see the\n" +
              "warnings: the chips fight over the bus.", 11);
        return b.Circuit;
    }

    private static Circuit RegistersOnABus() => SharedBus(alu: false);
    private static Circuit AluOnBreadboard() => SharedBus(alu: true);

    private static Circuit ProgramCounterOnBreadboard()
    {
        var b = new Builder(CircuitStyle.Breadboard);
        var top = b.Board(BreadboardSize.Full, 0, 0);
        var bottom = b.Board(BreadboardSize.Full, 0, 230);
        PowerTheRails(b, top, 5);
        PowerBoardBelow(b, top, bottom);
        var r = new Router(b);

        var clock = ClockModule(b, top, 4);
        var reset = Button(b, r, top, 15, "Reset", activeLow: true);
        var count = Switch(b, r, top, 20, "Count");
        var output = Switch(b, r, top, 24, "Out");
        var jump = Switch(b, r, top, 28, "Jump");
        var not = b.Plug(new Ic7404(), top, "F33", label: "NOT");
        var counter = b.Plug(new Ic74161(), top, "F41", label: "Counter");
        PowerChips(r, not, counter);
        Pin Counter(int n) => counter.PinNumber(n);
        r.Join("White", jump, not.PinNumber(1));
        r.Join("White", output, not.PinNumber(3));
        r.Join("Orange", clock.PinNumber(3), Counter(2));
        r.Join("Purple", reset, Counter(1));
        r.Join("Yellow", count, Counter(7), Counter(10));       // ENP and ENT
        r.Join("White", not.PinNumber(2), Counter(9));          // LOAD̅

        var bus = BusLines(b, r, bottom, 4, 4);
        var address = NumberSwitches(b, r, bottom, 4, 4, "D");
        Pin[] value = [Counter(14), Counter(13), Counter(12), Counter(11)];
        Lights(b, r, top, "Red", value);
        int[] load = [3, 4, 5, 6];
        for (int i = 0; i < 4; i++) r.Join("Blue", bus[i], Counter(load[i]));   // the counter loads from the bus
        BusDriver(b, r, bottom, 28, "Sw to bus", address, bus, not.PinNumber(2));
        BusDriver(b, r, bottom, 41, "Counter to bus", value, bus, not.PinNumber(4));

        b.Note(top.X + top.Width + 40, bottom.Y, "Ben Eater's program counter: it remembers which\n" +
                       "instruction comes next.\n\n" +
                       "Turn on Count and the 74HC161 steps through 0-15 with\n" +
                       "the 555 clock (red LEDs). Turn on Out and a 74HC245\n" +
                       "puts the count on the bus (yellow LEDs), where the\n" +
                       "memory would read it as an address.\n\n" +
                       "To jump: turn Out off, set an address on D3-D0 and\n" +
                       "turn Jump on. At the next tick the counter loads it\n" +
                       "from the bus. Turn Jump off and it counts on from\n" +
                       "there. That is how a program loops.", 11);
        return b.Circuit;
    }
}
