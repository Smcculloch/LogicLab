using LogicLab.Core.Electronics;
using LogicLab.Core.Model;

namespace LogicLab.Core.Examples;

// ---- The building blocks course -----------------------------------------------------------------
//
// The parts of the logic gates course on a breadboard. The upper board makes each from gate chips, the lower one has the
// chip that does the same job, and something to finish.

public static partial class ExampleCircuits
{
    private static Lesson[] BlockLessons =>
    [
        new("Six kinds of gate", "The gate chips side by side, and the one whose pins are the other way round.", LessonGateChips, CheckGateChips),
        new("An adder", "XOR, AND and OR add three bits. One chip adds whole numbers.", LessonBlockAdder, CheckBlockAdder),
        new("A multiplexer", "Two doors and a NOT choose between two signals. One chip chooses between two numbers.", LessonBlockMux, CheckBlockMux),
        new("A decoder", "One gate waits for each number. The chip version answers with a low instead of a high.", LessonBlockDecoder, CheckBlockDecoder),
        new("A latch", "Two gates that hold each other up remember one bit.", LessonBlockLatch, CheckBlockLatch),
        new("A flip-flop", "It looks only at the moment the clock ticks, and can halve the clock's speed.", LessonBlockFlipFlop, CheckBlockFlipFlop),
        new("A register", "Four flip-flops on one clock keep a number, until you say otherwise.", LessonBlockRegister, CheckBlockRegister),
        new("A counter", "Flip-flops that set each other off, and a chip that can be told where to start again.", LessonBlockCounter, CheckBlockCounter),
        new("An adding machine", "The adder and the register together keep a running total.", LessonBlockAddingMachine, CheckBlockAddingMachine),
    ];

    /// <summary>Where a row of four lights goes, worth 8, 4, 2 and 1.</summary>
    private static readonly int[] NumberLights = [45, 49, 53, 57];

    /// <summary>What a lesson of this course starts with: two boards, one below the other, with power on their rails.</summary>
    private sealed record BlockBoards(Builder B, Page P, Router R, Breadboard Upper, Breadboard Lower)
    {
        /// <summary>A small light in the top half, with its resistor inside. Returns a hole to wire it by.</summary>
        public Pin Light(Breadboard board, int column, string label, string color)
        {
            B.Plug(KitLed(color), board, $"A{column}", rotation: 3, spacing: 2, label: label);
            return board.Hole($"C{column}")!;
        }

        /// <summary>A light that is on while its pin is low: it sits between that pin and +.</summary>
        public Pin LowLight(Breadboard board, int column, string label, string color)
        {
            B.Plug(KitLed(color), board, $"W{column}", rotation: 1, spacing: 3, label: label);
            return board.Hole($"C{column}")!;
        }

        /// <summary>Lights worth 8, 4, 2 and 1 for these bits, bit 0 first. A null leaves a light for the reader to wire.</summary>
        public void Number(Breadboard board, string color, params Pin?[] bits)
        {
            for (int i = 0; i < bits.Length; i++)
            {
                var light = Light(board, NumberLights[^(i + 1)], $"{1 << i}", color);
                if (bits[i] is { } bit) R.Join("Green", bit, light);
            }
        }

        public T Chip<T>(T chip, Breadboard board, int column, string label = "") where T : DipPart
        {
            B.Plug(chip, board, $"F{column}", label: label);
            PowerChips(R, chip);
            return chip;
        }

        public Pin Switch(Breadboard board, int column, string label) => ExampleCircuits.Switch(B, R, board, column, label);
        public Pin Button(Breadboard board, int column, string label, bool activeLow = false) =>
            ExampleCircuits.Button(B, R, board, column, label, activeLow);

        public void Tie(DipPart chip, bool high, params int[] pins)
        {
            foreach (int pin in pins) R.Rail(chip.PinNumber(pin), plus: high);
        }
    }

    private static BlockBoards BlockPage(int number, string goal)
    {
        var b = new Builder(CircuitStyle.Breadboard);
        var p = new Page(b, BlockLessons, number);
        p.Heading(goal, AboveBoard);
        var upper = b.Board(BreadboardSize.Full, 0, 0);
        var lower = b.Board(BreadboardSize.Full, 0, 230);
        PowerTheRails(b, upper, 5);
        PowerBoardBelow(b, upper, lower);
        p.Y = lower.Y + BelowBoard;
        return new BlockBoards(b, p, new Router(b), upper, lower);
    }

    private static Circuit LessonGateChips()
    {
        var k = BlockPage(1, "In the Breadboard course one chip gave you four AND gates. There is a chip for every other gate too. Here are six, all with the same two switches.");
        var r = k.R;
        var a = k.Switch(k.Upper, 3, "A");
        var b = k.Switch(k.Upper, 9, "B");
        var and = k.Chip(new Ic7408(), k.Upper, 15, "AND");
        var or = k.Chip(new Ic7432(), k.Upper, 29, "OR");
        var xor = k.Chip(new Ic7486(), k.Upper, 43, "XOR");
        var nand = k.Chip(new Ic7400(), k.Lower, 15, "NAND");
        k.Chip(new Ic7402(), k.Lower, 29, "NOR");
        var not = k.Chip(new Ic7404(), k.Lower, 43, "NOT");
        r.Join("Yellow", a, and.PinNumber(1), or.PinNumber(1), xor.PinNumber(1));
        r.Join("Blue", b, and.PinNumber(2), or.PinNumber(2), xor.PinNumber(2));
        r.Join("Yellow", and.PinNumber(1), nand.PinNumber(1));
        r.Join("Blue", and.PinNumber(2), nand.PinNumber(2));
        r.Join("Yellow", xor.PinNumber(1), not.PinNumber(1));
        r.Join("Green", and.PinNumber(3), k.Light(k.Upper, 23, "A AND B", "Green"));
        r.Join("Green", or.PinNumber(3), k.Light(k.Upper, 37, "A OR B", "Green"));
        r.Join("Green", xor.PinNumber(3), k.Light(k.Upper, 51, "A XOR B", "Green"));
        r.Join("Green", nand.PinNumber(3), k.Light(k.Lower, 23, "A NAND B", "Red"));
        k.Light(k.Lower, 37, "A NOR B", "Red");
        r.Join("Green", not.PinNumber(2), k.Light(k.Lower, 51, "NOT A", "Red"));

        k.P.Columns(
        [
            "1. Six chips. The upper board has AND, OR and XOR, the lower one NAND, NOR and NOT. Yellow wires carry A, blue ones B, and green ones an answer.\n\n" +
            "Try A and B in all four ways. With both off only red lights are on: those are the gates with a NOT in them.",
            "2. Nearly all of them have the same pins: 1 and 2 are the inputs of the first gate, and 3 is its output. So you can pull out an AND, push in an OR, and the wires still fit. " +
            "The NOT chip has six gates of one input each: pin 1 in, pin 2 out.",
        ],
        [
            "3. The odd one is the NOR chip, the 7402. Its first gate has the output on pin 1 and the inputs on 2 and 3. " +
            "Always look at the pin list before you wire a chip. Click a chip and the list is on the right.",
            "On a real board, join the inputs of the gates you do not use to + or −. Left loose they pick up noise, and the chip gets restless and warm.",
        ],
        [
            "YOUR TURN. The NOR chip has power, but no signals. Its pin 1 is at the bottom of column 29, and pins 2 and 3 are beside it. Three wires, all on the lower board:\n" +
            "• A, from the bottom of column 15, to pin 2\n• B, from the bottom of column 16, to pin 3\n• pin 1 to the light, at the top of column 37\n\n" +
            "It should be on only while both switches are off.",
        ]);
        k.P.Answer("on the lower board, H15 to H30 (A), I16 to I31 (B) and G29 to D37 (the light).");
        return k.B.Circuit;
    }

    private static Circuit LessonBlockAdder()
    {
        var k = BlockPage(2, "Adding is done column by column, with a carry. The upper board has the gates for one column, and the lower board a chip with four of them inside.");
        var r = k.R;
        var a = k.Switch(k.Upper, 3, "A");
        var b = k.Switch(k.Upper, 9, "B");
        var carryIn = k.Switch(k.Upper, 15, "Carry in");
        var xor = k.Chip(new Ic7486(), k.Upper, 21, "XOR");
        var and = k.Chip(new Ic7408(), k.Upper, 29, "AND");
        var or = k.Chip(new Ic7432(), k.Upper, 37, "OR");
        r.Join("Yellow", a, xor.PinNumber(1), and.PinNumber(1));
        r.Join("Blue", b, xor.PinNumber(2), and.PinNumber(2));
        r.Join("White", xor.PinNumber(3), xor.PinNumber(4), and.PinNumber(4));
        r.Join("Orange", carryIn, xor.PinNumber(5), and.PinNumber(5));
        r.Join("Purple", and.PinNumber(3), or.PinNumber(1));
        r.Join("Purple", and.PinNumber(6), or.PinNumber(2));
        r.Join("Green", xor.PinNumber(6), k.Light(k.Upper, 57, "Sum", "Green"));
        r.Join("Green", or.PinNumber(3), k.Light(k.Upper, 51, "Carry", "Yellow"));

        var (first, second) = TwoNumbers(k);
        var adder = k.Chip(new Ic74283(), k.Lower, 33, "Adder");
        for (int i = 0; i < 3; i++)
        {
            r.Join("Yellow", first[i], adder.PinNumber(Ic74283.A[i]));
            r.Join("Blue", second[i], adder.PinNumber(Ic74283.B[i]));
        }
        k.Tie(adder, false, Ic74283.A[3], Ic74283.B[3], 7);
        k.Number(k.Lower, "Red", null, null, null, null);

        k.P.Columns(
        [
            "1. One column, from gates. The first XOR compares A and B. The second takes that answer (white wire) and the carry in, and gives the sum.\n\n" +
            "The two AND gates look for a carry: from A and B, or from the first sum and the carry in. The OR says whether there was one.",
            "Turn on all three switches. 1 + 1 + 1 is 3, which is 11 in binary: both lights on.",
        ],
        [
            "2. The 74283 holds four such columns, with the carries already joined inside. On the lower board are two numbers, each with switches worth 4, 2 and 1.\n\n" +
            "The chip's fourth column and its carry in are not needed here, so they are tied to −.",
        ],
        [
            "YOUR TURN. Bring out the answer. The four sums are spread all over the chip, so look at the pin list:\n" +
            "• S1, pin 4 (bottom of column 36), to light 1\n• S2, pin 1 (bottom of column 33), to light 2\n" +
            "• S3, pin 13 (top of column 36), to light 4\n• S4, pin 10 (top of column 39), to light 8\n\n" +
            "The lights are at the top of columns 57, 53, 49 and 45. Then try 5 + 3, and 7 + 7.",
        ]);
        k.P.Answer("on the lower board, G36 to D57 (S1), G33 to D53 (S2), C36 to C49 (S3) and D39 to D45 (S4). 7 + 7 lights 8, 4 and 2: 14.");
        return k.B.Circuit;
    }

    /// <summary>Two three-bit numbers on switches at the left of the lower board. Returns their holes, bit 0 first.</summary>
    private static (Pin[] First, Pin[] Second) TwoNumbers(BlockBoards k)
    {
        int[] columns = [3, 8, 12, 17, 21, 26];
        var pins = columns.Select((c, i) => k.Switch(k.Lower, c, $"{(i < 3 ? 'A' : 'B')}{4 >> i % 3}")).ToArray();
        return ([pins[2], pins[1], pins[0]], [pins[5], pins[4], pins[3]]);
    }

    private static Circuit LessonBlockMux()
    {
        var k = BlockPage(3, "A multiplexer, or mux, passes on one of its inputs and ignores the other. Above it is made of gates, for one signal. Below, a chip does it for whole numbers.");
        var r = k.R;
        var first = k.Switch(k.Upper, 3, "First");
        var second = k.Switch(k.Upper, 9, "Second");
        var select = k.Switch(k.Upper, 15, "Select");
        var not = k.Chip(new Ic7404(), k.Upper, 21, "NOT");
        var and = k.Chip(new Ic7408(), k.Upper, 29, "Doors");
        var or = k.Chip(new Ic7432(), k.Upper, 37, "OR");
        r.Join("White", select, not.PinNumber(1));
        r.Join("Yellow", first, and.PinNumber(1));
        r.Join("White", not.PinNumber(2), and.PinNumber(2));
        r.Join("Blue", second, and.PinNumber(4));
        r.Join("White", not.PinNumber(1), and.PinNumber(5));
        r.Join("Purple", and.PinNumber(3), or.PinNumber(1));
        r.Join("Purple", and.PinNumber(6), or.PinNumber(2));
        r.Join("Green", or.PinNumber(3), k.Light(k.Upper, 51, "Chosen", "Green"));

        var (a, b) = TwoNumbers(k);
        var mux = k.Chip(new Ic74157(), k.Lower, 33, "Mux");
        r.Join("White", select, mux.PinNumber(1));
        k.Tie(mux, false, 15);
        for (int i = 1; i < 3; i++)
        {
            r.Join("Yellow", a[i], mux.PinNumber(Ic74157.A[i]));
            r.Join("Blue", b[i], mux.PinNumber(Ic74157.B[i]));
        }
        k.Number(k.Lower, "Red", null, mux.PinNumber(Ic74157.Chosen[1]), mux.PinNumber(Ic74157.Chosen[2]));

        k.P.Columns(
        [
            "1. From gates. Two AND gates are the doors. Select opens the second one, and through the NOT it opens the first when it is off. So one door is always open, never both. " +
            "The OR takes whatever comes through.",
            "Turn on First only, and flip Select. The light goes off, because now you are looking at Second.",
        ],
        [
            "2. The 74157 has four of these, and one Select for all of them (pin 1). So it chooses between two numbers in one go. The white wire brings Select down from the upper board.\n\n" +
            "Pin 15, G, turns the whole chip on when it is low. A line over a name in the pin list always means that: low is on.",
        ],
        [
            "YOUR TURN. The bits worth 4 and 2 are wired. Add the bit worth 1, on the lower board:\n" +
            "• switch A1, the bottom of column 13, to 1A, pin 2 (bottom of column 34)\n• switch B1, the bottom of column 27, to 1B, pin 3 (column 35)\n" +
            "• 1Y, pin 4 (column 36), to the light at the top of column 57\n\n" +
            "Set A to 5 and B to 3, and flip Select. A computer uses this to decide where a number comes from.",
        ]);
        k.P.Answer("on the lower board, H13 to H34 (A1), I27 to I35 (B1) and G36 to D57 (the light). With Select off the lights show 5, with it on 3.");
        return k.B.Circuit;
    }

    private static Circuit LessonBlockDecoder()
    {
        var k = BlockPage(4, "A decoder turns a number into one signal out of many. That is how a computer finds the right place in its memory.");
        var r = k.R;
        k.Switch(k.Upper, 3, "A2");
        var a1 = k.Switch(k.Upper, 9, "A1");
        var a0 = k.Switch(k.Upper, 15, "A0");
        var not = k.Chip(new Ic7404(), k.Upper, 21, "NOT");
        var and = k.Chip(new Ic7408(), k.Upper, 30, "AND");
        r.Join("Yellow", a0, not.PinNumber(1));
        r.Join("Blue", a1, not.PinNumber(3));
        (int A, int B, int Y)[] gates = [(1, 2, 3), (4, 5, 6), (9, 10, 8), (12, 13, 11)];
        Pin[] zero = [not.PinNumber(2), not.PinNumber(4)], one = [not.PinNumber(1), not.PinNumber(3)];
        for (int i = 0; i < 4; i++)
        {
            foreach (var (bit, pin, color) in new[] { (0, gates[i].A, "Yellow"), (1, gates[i].B, "Blue") })
            {
                var from = (i >> bit & 1) != 0 ? one : zero;
                r.Join(color, from[bit], and.PinNumber(pin));
                from[bit] = and.PinNumber(pin);     // each strip has five holes, so go on from here
            }
            r.Join("Green", and.PinNumber(gates[i].Y), k.Light(k.Upper, NumberLights[i], $"Gate {i}", "Green"));
        }

        var decoder = k.Chip(new Ic74139(), k.Lower, 5, "Decoder");
        r.Join("Yellow", a0, decoder.PinNumber(2), decoder.PinNumber(14));
        r.Join("Blue", a1, decoder.PinNumber(3), decoder.PinNumber(13));
        k.Tie(decoder, false, 1, 15);
        int[] columns = [18, 23, 28, 34, 40, 46, 52, 57], outputs = [.. Ic74139.Y1, .. Ic74139.Y2];
        for (int i = 0; i < 8; i++) r.Join("Green", decoder.PinNumber(outputs[i]), k.LowLight(k.Lower, columns[i], $"{i}", "Yellow"));

        k.P.Columns(
        [
            "1. From gates. A1 is worth 2 and A0 is worth 1. There is an AND gate for each number, and each gets both bits: as they are, or turned round by a NOT.\n\n" +
            "Gate 2 wants A1 on and A0 off. No other number gives it that. Try all four.",
        ],
        [
            "2. The 74139 has two decoders like that. But its outputs are the other way round: the chosen one goes low, and the others stay high. " +
            "So the lights sit between the pin and +, and shine when the pin is low.\n\n" +
            "Many chips are like this, because most memories want a low to say \"you\". The enable, G, works the same way: low is on.",
        ],
        [
            "YOUR TURN. Both halves are on, so two lights shine. With A2, worth 4, you can choose one of all eight. A2 must turn on the first half while it is off, and the second while it is on.\n\n" +
            "On the lower board, click the black wires at the bottom of column 5 (pin 1) and the top of column 6 (pin 15), and delete them. Then:\n" +
            "• A2 (upper board, bottom of column 4) to pin 1\n• A2 also to a NOT that is free: pin 5, the bottom of column 25\n• that NOT's output, pin 6, to pin 15",
        ]);
        k.P.Answer("G4 on the upper board to H5 on the lower one (pin 1), H4 to G25 on the upper board (the NOT), and G26 on the upper board to C6 on the lower one (pin 15).");
        return k.B.Circuit;
    }

    private static Circuit LessonBlockLatch()
    {
        var k = BlockPage(5, "Until now a light showed what the switches said. A latch goes on showing what they said before. That is memory.");
        var r = k.R;
        var reset = k.Button(k.Upper, 3, "Reset");
        var set = k.Button(k.Upper, 9, "Set");
        var nor = k.Chip(new Ic7402(), k.Upper, 17, "NOR");
        r.Join("Yellow", reset, nor.PinNumber(2));
        r.Join("Blue", set, nor.PinNumber(6));
        r.Join("Purple", nor.PinNumber(4), nor.PinNumber(3));
        r.Join("Orange", nor.PinNumber(1), nor.PinNumber(5));
        r.Join("Green", nor.PinNumber(1), k.Light(k.Upper, 31, "Q", "Green"));
        r.Join("Green", nor.PinNumber(4), k.Light(k.Upper, 36, "NOT Q", "Red"));

        var d = k.Switch(k.Lower, 3, "D");
        var enable = k.Switch(k.Lower, 9, "EN");
        var not = k.Chip(new Ic7404(), k.Lower, 15, "NOT");
        var and = k.Chip(new Ic7408(), k.Lower, 24, "Doors");
        k.Chip(new Ic7402(), k.Lower, 33, "NOR");
        r.Join("Yellow", d, not.PinNumber(1));
        r.Join("White", not.PinNumber(2), and.PinNumber(1));
        r.Join("Yellow", not.PinNumber(1), and.PinNumber(4));
        r.Join("Blue", enable, and.PinNumber(2), and.PinNumber(5));
        k.Light(k.Lower, 47, "Copy of D", "Green");

        k.P.Columns(
        [
            "1. The SR latch, on the upper board. Two NOR gates, and each one's output goes back into the other: the orange and the purple wire.\n\n" +
            "Press Set, and Q comes on. Let go, and it stays on. Reset turns it off. When the power comes on it may fall either way, so a real machine starts with a reset.",
        ],
        [
            "2. The D latch, on the lower board, has two doors in front. While EN is on, D goes through one of them to Set, or its opposite goes through the other to Reset. " +
            "So Q copies D. Turn EN off, and Q keeps what it had.\n\nThe doors are ready. The NOR chip has only its power.",
        ],
        [
            "YOUR TURN. Build the loop of the upper board again on the lower one. The NOR chip's pin 1 is at the bottom of column 33. Five wires:\n" +
            "• the first door, bottom of column 26, to pin 2\n• the second door, bottom of column 29, to pin 6\n" +
            "• pin 4 to pin 3, and pin 1 to pin 5: the loop\n• pin 1 to the light, at the top of column 47",
        ]);
        k.P.Answer("on the lower board, G26 to G34 (Reset), H29 to H38 (Set), H36 to H35 and I33 to I37 (the loop), and G33 to D47 (the light).");
        return k.B.Circuit;
    }

    private static Circuit LessonBlockFlipFlop()
    {
        var k = BlockPage(6, "A latch follows its input for as long as it is open. A flip-flop looks only once, at the instant its clock goes from low to high.");
        var r = k.R;
        var d = k.Switch(k.Upper, 3, "D");
        var clock = k.Button(k.Upper, 9, "Clock");
        var one = k.Chip(new Ic7474(), k.Upper, 17, "Flip-flop");
        r.Join("Yellow", d, one.PinNumber(2));
        r.Join("Orange", clock, one.PinNumber(3));
        k.Tie(one, true, 1, 4);
        r.Join("Green", one.PinNumber(5), k.Light(k.Upper, 31, "Q", "Green"));

        var timer = ClockModule(k.B, k.Lower, 4);
        var two = k.Chip(new Ic7474(), k.Lower, 17, "Two flip-flops");
        r.Join("Orange", timer.PinNumber(3), two.PinNumber(3));
        r.Join("Purple", two.PinNumber(6), two.PinNumber(2));
        k.Tie(two, true, 1, 4);
        r.Join("Green", two.PinNumber(5), k.Light(k.Lower, 37, "Half", "Yellow"));
        k.Light(k.Lower, 31, "Quarter", "Red");

        k.P.Columns(
        [
            "1. The 7474 has two flip-flops, and the upper board uses one. Turn on D: nothing happens. Press Clock: now Q takes it. Then flip D as often as you like, even while you hold the button. Q does not care until the next press.",
            "PRE and CLR set and clear it at once, without a clock. They are on when low, so they are tied to +, out of the way.",
        ],
        [
            "2. Half the speed. On the lower board a 555 ticks, with the blue light. The flip-flop's opposite output (6) goes back into D (purple wire). So at every tick it becomes what it was not.\n\n" +
            "It takes two ticks to go on and off again. That is why Half blinks half as often as the clock.",
        ],
        [
            "YOUR TURN. Halve it again with the second flip-flop, whose pins are along the top of the chip. Five wires, on the lower board:\n" +
            "• pin 12 (D, column 19) to pin 8 (its own opposite, column 23)\n• pin 11 (clock, column 20) to pin 6 (the first one's opposite, bottom of column 22)\n" +
            "• pin 13 (CLR, column 18) and pin 10 (PRE, column 21) to the red rail\n• pin 9 (Q, column 22) to the light, at the top of column 31\n\n" +
            "Red is worth 2 and yellow 1. What do they do?",
        ]);
        k.P.Answer("on the lower board, D19 to D23, C20 to H22, A18 to W18, A21 to W21 and C22 to C31. Together the two lights count 0, 1, 2, 3 in binary.");
        return k.B.Circuit;
    }

    private static Circuit LessonBlockRegister()
    {
        var k = BlockPage(7, "One flip-flop keeps one bit. Put four of them on the same clock, and they keep a number: that is a register.");
        var r = k.R;
        int[] columns = [17, 12, 8, 3];
        var number = columns.Select((c, i) => k.Switch(k.Upper, c, $"{1 << i}")).ToArray();
        var store = k.Button(k.Upper, 21, "Store");
        var chips = new[] { k.Chip(new Ic7474(), k.Upper, 28, "Bits 2, 1"), k.Chip(new Ic7474(), k.Upper, 36, "Bits 8, 4") };
        (int D, int Clock, int Q)[] half = [(2, 3, 5), (12, 11, 9)];
        var bits = new Pin[4];
        var clock = store;
        for (int i = 0; i < 4; i++)
        {
            var (chip, pins) = (chips[i / 2], half[i % 2]);
            r.Join("Yellow", number[i], chip.PinNumber(pins.D));
            r.Join("Orange", clock, chip.PinNumber(pins.Clock));
            clock = chip.PinNumber(pins.Clock);
            bits[i] = chip.PinNumber(pins.Q);
        }
        foreach (var chip in chips) k.Tie(chip, true, 1, 4, 10, 13);
        k.Number(k.Upper, "Green", bits);

        var load = k.Switch(k.Lower, 9, "Load");
        var not = k.Chip(new Ic7404(), k.Lower, 15, "NOT");
        r.Join("White", load, not.PinNumber(1));
        var register = k.Chip(new Ic74173(), k.Lower, 28, "Register");
        for (int i = 0; i < 4; i++) r.Join("Yellow", number[i], register.PinNumber(Ic74173.D[i]));
        r.Join("Orange", store, register.PinNumber(7));
        k.Tie(register, false, 1, 2, 9, 10, 15);
        k.Number(k.Lower, "Red", [.. Ic74173.Q.Select(q => register.PinNumber(q))]);

        k.P.Columns(
        [
            "1. From flip-flops. Two 7474s make four. Each gets a switch on its D, and the orange wire gives all of them the same clock. Set a number, press Store, and change the switches. The green lights keep the number.",
        ],
        [
            "2. The 74173 has the four in one chip, and two extras.\n\n" +
            "G1 and G2 (pins 9 and 10) say whether to listen to the clock. Both must be low. Here they are tied to −, so it stores at every press.\n\n" +
            "M and N (pins 1 and 2) can switch the outputs off, so that many registers can share the same wires. Ben Eater's computer lives by that.",
        ],
        [
            "YOUR TURN. In a computer the clock never stops, so a register must be told when to load. Make the Load switch do that.\n\n" +
            "G is on when low, so the switch goes through a NOT, which is ready. On the lower board, delete the black wire at pin 9 (the top of column 35), " +
            "and join the NOT's output (the bottom of column 16) to pin 9.\n\nNow the red number changes only while Load is on.",
        ]);
        k.P.Answer("on the lower board, take out the wire at the top of column 35, then G16 to C35.");
        return k.B.Circuit;
    }

    private static Circuit LessonBlockCounter()
    {
        var k = BlockPage(8, "A flip-flop that turns round at every tick halves the clock. Four in a row do more than that: they count.");
        var r = k.R;
        var timer = ClockModule(k.B, k.Upper, 4);
        var reset = k.Button(k.Upper, 13, "Reset", activeLow: true);
        var chips = new[] { k.Chip(new Ic7474(), k.Upper, 17, "Bits 2, 1"), k.Chip(new Ic7474(), k.Upper, 27, "Bits 8, 4") };
        (int D, int Clock, int Q, int NotQ)[] half = [(2, 3, 5, 6), (12, 11, 9, 8)];
        var clock = timer.PinNumber(3);
        var bits = new Pin[4];
        for (int i = 0; i < 4; i++)
        {
            var (chip, pins) = (chips[i / 2], half[i % 2]);
            r.Join("Orange", clock, chip.PinNumber(pins.Clock));
            r.Join("Purple", chip.PinNumber(pins.NotQ), chip.PinNumber(pins.D));
            clock = chip.PinNumber(pins.NotQ);
            bits[i] = chip.PinNumber(pins.Q);
        }
        foreach (var chip in chips) k.Tie(chip, true, 4, 10);
        k.Number(k.Upper, "Green", bits);

        var counter = k.Chip(new Ic74161(), k.Lower, 17, "Counter");
        k.Chip(new Ic7400(), k.Lower, 28, "NAND");
        r.Join("Orange", chips[0].PinNumber(3), counter.PinNumber(2));
        r.Join("White", reset, chips[0].PinNumber(1), chips[0].PinNumber(13), chips[1].PinNumber(13), chips[1].PinNumber(1), counter.PinNumber(1));
        k.Tie(counter, true, 7, 10, 9);
        k.Tie(counter, false, 3, 4, 5, 6);
        k.Number(k.Lower, "Red", counter.PinNumber(14), counter.PinNumber(13), counter.PinNumber(12), counter.PinNumber(11));

        k.P.Columns(
        [
            "1. From flip-flops. Each turns round when its clock goes high, and that clock is the opposite output of the one before (orange). " +
            "So the light worth 2 changes when the 1 goes off, the 4 when the 2 goes off, and so on. Read together, they count from 0 to 15.",
            "It is called a ripple counter: the change runs down the row, one flip-flop after another. In a fast machine that takes too long.",
        ],
        [
            "2. The 74161 gives all four the same clock, so they change together. When the power comes on, flip-flops wake up as they like, so the two numbers may differ. " +
            "Press Reset, which clears them all (white wires). Now they agree.\n\n" +
            "It can also be given a number. While LOAD (pin 9) is low, the next tick takes the number on A, B, C and D instead of adding 1. Here they are all tied to −: that is 0.",
        ],
        [
            "YOUR TURN. Make the chip count 0 to 9, for a clock with digits. When it shows 9, LOAD must go low, and the next tick loads 0. 9 is 8 and 1, so watch QD and QA with the NAND gate, which goes low when both are high.\n\n" +
            "On the lower board, delete the red wire at pin 9 (the top of column 24). Then:\n• QA (top of column 19) to the bottom of column 28\n• QD (top of column 22) to the bottom of column 29\n" +
            "• the gate's output, the bottom of column 30, to pin 9",
        ]);
        k.P.Answer("on the lower board, take out the wire at the top of column 24, then C19 to G28 (QA), C22 to G29 (QD) and G30 to C24 (LOAD).");
        return k.B.Circuit;
    }

    private static Circuit LessonBlockAddingMachine()
    {
        var k = BlockPage(9, "Join the adder to the register, and you have a machine that keeps a running total. It is the heart of a processor.");
        var r = k.R;
        int[] columns = [17, 12, 8, 3];
        var number = columns.Select((c, i) => k.Switch(k.Upper, c, $"{1 << i}")).ToArray();
        var adder = k.Chip(new Ic74283(), k.Upper, 27, "Adder");
        var add = k.Button(k.Lower, 3, "Add");
        var clear = k.Button(k.Lower, 9, "Clear");
        var register = k.Chip(new Ic74173(), k.Lower, 25, "Register");
        k.Tie(adder, false, 7);
        k.Tie(register, false, 1, 2, 9, 10);
        r.Join("Orange", add, register.PinNumber(7));
        r.Join("White", clear, register.PinNumber(15));
        for (int i = 0; i < 4; i++)
        {
            r.Join("Yellow", number[i], adder.PinNumber(Ic74283.B[i]));
            r.Join("Purple", adder.PinNumber(Ic74283.Sum[i]), register.PinNumber(Ic74173.D[i]));
        }
        k.Tie(adder, false, Ic74283.A);
        k.Number(k.Lower, "Red", [.. Ic74173.Q.Select(q => register.PinNumber(q))]);

        k.P.Columns(
        [
            "1. What is there. The number on the switches goes to the adder's B side. The sum (purple wires) goes down to the register, which takes it when you press Add. The red lights show what it holds.",
            "But the adder's A side is tied to −, so it only ever adds 0. Set 3 and press Add: it shows 3. Press again, and it still shows 3.",
        ],
        [
            "YOUR TURN. Give the adder the total to add to. First delete the four black wires at the A pins on the upper board: 5, 3, 14 and 12. Those are the bottom of columns 31 and 29, and the top of columns 29 and 31.\n\n" +
            "Then join the register's outputs to them. 1Q to 4Q are pins 3 to 6, the bottom of columns 27 to 30 on the lower board:\n• 1Q to A1, pin 5\n• 2Q to A2, pin 3\n• 3Q to A3, pin 14\n• 4Q to A4, pin 12",
        ],
        [
            "Press Clear, set 3 and press Add three times: 3, 6, 9. It does not run away, because the register looks only at the instant you press.\n\n" +
            "TAKE IT FURTHER. Ben Eater's ALU, in the examples, is this machine with eight bits, a second register, and subtraction. " +
            "And the next course builds a whole computer round a processor that is ready made.",
        ]);
        k.P.Answer("take out the four black wires, then from the lower board to the upper one: G27 to I31 (1Q), G28 to I29 (2Q), G29 to B29 (3Q) and I30 to B31 (4Q).");
        return k.B.Circuit;
    }
}
