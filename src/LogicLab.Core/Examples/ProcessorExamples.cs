using System.Globalization;
using LogicLab.Core.Components;
using LogicLab.Core.Model;

namespace LogicLab.Core.Examples;

// ---- An 8-bit processor made of gates -----------------------------------------------------------
//
// Everything but the ROM and the RAM is gates, in chips inside chips. An instruction is two bytes and takes two ticks of
// the clock: the first fetches byte 1 (what to do) into the instruction register, the second does it with byte 2 (a number
// or an address) straight from the ROM. The bits of byte 1 each switch on one part of the machine, so there is hardly any
// control logic:
//
//   bits 0-2  what the ALU does: 0 load, 1 add, 2 subtract, 3 and, 4 or, 5 exclusive or, 6 shift right, 7 add with carry
//             (for a jump: 0 always, 1 if A is zero, 2 if carry, 3 if A is negative, and 4 more for "if not")
//   bit 3     take the number from the RAM at address byte 2, instead of byte 2 itself
//   bit 4     put the ALU's answer in A       bit 5  write A to the RAM
//   bit 6     put A in the output register    bit 7  jump to byte 2

public static partial class ExampleCircuits
{
    public const string Processor = "Processor from Gates";

    /// <summary>Builds the chips once each, inner ones first, and keeps them for the next.</summary>
    private sealed class ChipBox
    {
        private readonly Circuit chips = new();

        public ChipSet Chips => chips.Chips;

        public ChipDefinition Make(int number, string name, string description, Action<Builder> build)
        {
            var b = NewBuilder();
            build(b);
            var chip = b.Chip(number, name, description);
            chips.UseChips([chip]);
            return chip;
        }

        public void Include(params ChipDefinition[] made) => chips.UseChips(made);

        /// <summary>A builder that can place every chip made so far.</summary>
        public Builder NewBuilder()
        {
            var b = new Builder();
            b.Circuit.UseChips([.. Chips.All]);
            return b;
        }
    }

    private sealed partial class Builder
    {
        public CustomChip Place(ChipDefinition chip, double x, double y, string label = "") => At(new CustomChip(Circuit.Chips, chip.Id), x, y, label);

        public Gate Gate(GateKind kind, double x, double y, params Pin[] inputs)
        {
            var gate = At(new Gate(kind), x, y);
            if (inputs.Length > 2) gate.SetProperty("Inputs", inputs.Length.ToString(CultureInfo.InvariantCulture));
            for (int i = 0; i < inputs.Length; i++) Wire(inputs[i], gate.Inputs[i]);
            return gate;
        }

        /// <summary>A row of switches: a bus of inputs when the circuit becomes a chip.</summary>
        public DipSwitch Switches(double x, double y, string label, int bits = 8)
        {
            var dip = At(new DipSwitch(), x, y, label);
            dip.SetProperty("Bits", bits.ToString(CultureInfo.InvariantCulture));
            return dip;
        }

        public void Light(double x, double y, string label, Pin from, string color = "Green") => Wire(from, Led(x, y, label, color).Inputs[0]);

        /// <summary>Joins pins named "Q0", "Q1"... to "D0", "D1"...</summary>
        public void Join(Component from, string output, Component to, string input, int count = 8)
        {
            for (int i = 0; i < count; i++) Wire(Out(from, output + i), In(to, input + i));
        }
    }

    private static Pin In(Component c, string name) => c.Inputs.First(p => p.Name == name);
    private static Pin Out(Component c, string name) => c.Outputs.First(p => p.Name == name);

    // ---- Its chips --------------------------------------------------------------------------

    private sealed class ProcessorChips
    {
        public ProcessorChips()
        {
            var half = HalfAdderChip();
            var full = FullAdderChip(half);
            box = new ChipBox();
            box.Include(half, full);

            var flipFlop = box.Make(10, "Flip-Flop", "Takes the value of D at the moment CLK goes on, and holds it until the next time. CLR sets it to 0. Six NAND gates.", b =>
            {
                Pin d = b.Switch(0, 300, "D").Outputs[0], clock = b.Switch(0, 160, "CLK").Outputs[0], clear = b.Switch(0, 420, "CLR").Outputs[0];
                // The left four decide at the clock edge; the right two remember.
                // When the power comes on, nothing says which way they should fall: the simulator breaks the tie in the order
                // the gates are in the circuit, and in this order that gives 0.
                Gate n1 = Nand(b, 260, 0, 2), n2 = Nand(b, 440, 60, 3), n3 = Nand(b, 440, 200, 3), n4 = Nand(b, 260, 300, 3);
                Gate q = Nand(b, 640, 60, 2), notQ = Nand(b, 640, 200, 3);
                var keep = b.Gate(GateKind.Not, 120, 420, clear);
                Feed(b, n1, n4, n2);
                Feed(b, n2, n1, clock, keep);
                Feed(b, n3, n2, clock, n4);
                Feed(b, n4, n3, d, keep);
                Feed(b, q, n2, notQ);
                Feed(b, notQ, q, n3, keep);
                b.Light(820, 60, "Q", q.Outputs[0]);
            });
            var choose = box.Make(11, "Choose", "Passes A on while S is off, and B while S is on.", b =>
            {
                Pin a = b.Switch(0, 0, "A").Outputs[0], c = b.Switch(0, 80, "B").Outputs[0], s = b.Switch(0, 180, "S").Outputs[0];
                var not = b.Gate(GateKind.Not, 120, 120, s);
                var or = b.Gate(GateKind.Or, 420, 40, b.Gate(GateKind.And, 260, 0, a, not.Outputs[0]).Outputs[0], b.Gate(GateKind.And, 260, 80, c, s).Outputs[0]);
                b.Light(580, 40, "Y", or.Outputs[0]);
            });
            var bit = box.Make(12, "Memory Bit", "One bit of a register: takes D at the clock tick if LD is on, and otherwise keeps what it has.", b =>
            {
                Pin d = b.Switch(0, 0, "D").Outputs[0], load = b.Switch(0, 80, "LD").Outputs[0];
                Pin clock = b.Switch(0, 160, "CLK").Outputs[0], clear = b.Switch(0, 240, "CLR").Outputs[0];
                var next = b.Place(choose, 180, 0);
                var memory = b.Place(flipFlop, 380, 0);
                b.Wire(Out(memory, "Q"), In(next, "A"));
                b.Wire(d, In(next, "B"));
                b.Wire(load, In(next, "S"));
                b.Wire(Out(next, "Y"), In(memory, "D"));
                b.Wire(clock, In(memory, "CLK"));
                b.Wire(clear, In(memory, "CLR"));
                b.Light(600, 20, "Q", Out(memory, "Q"));
            });
            Register = box.Make(13, "Register", "Holds a number of eight bits. Takes D at the clock tick if LD is on. CLR sets it to 0.", b =>
            {
                var d = b.Switches(0, 0, "D");
                Pin load = b.Switch(0, 240, "LD").Outputs[0], clock = b.Switch(0, 320, "CLK").Outputs[0], clear = b.Switch(0, 400, "CLR").Outputs[0];
                var q = ByteDisplay(b, 640, 280, "Q");
                for (int i = 0; i < 8; i++)
                {
                    var cell = b.Place(bit, 320, 140 * i);
                    b.Wire(d.Outputs[i], In(cell, "D"));
                    b.Wire(load, In(cell, "LD"));
                    b.Wire(clock, In(cell, "CLK"));
                    b.Wire(clear, In(cell, "CLR"));
                    b.Wire(Out(cell, "Q"), q.Inputs[i]);
                }
            });
            var countBit = box.Make(14, "Counter Bit", "One bit of a counter: flips when IN is on, and tells the next bit when it goes from 1 to 0. While JUMP is on it takes D instead.", b =>
            {
                Pin d = b.Switch(0, 0, "D").Outputs[0], jump = b.Switch(0, 80, "JUMP").Outputs[0], carry = b.Switch(0, 160, "IN").Outputs[0];
                Pin clock = b.Switch(0, 240, "CLK").Outputs[0], clear = b.Switch(0, 320, "CLR").Outputs[0];
                var add = b.Place(half, 180, 100);
                var next = b.Place(choose, 380, 60);
                var memory = b.Place(flipFlop, 580, 60);
                b.Wire(Out(memory, "Q"), In(add, "A"));
                b.Wire(carry, In(add, "B"));
                b.Wire(Out(add, "S"), In(next, "A"));
                b.Wire(d, In(next, "B"));
                b.Wire(jump, In(next, "S"));
                b.Wire(Out(next, "Y"), In(memory, "D"));
                b.Wire(clock, In(memory, "CLK"));
                b.Wire(clear, In(memory, "CLR"));
                b.Light(800, 80, "Q", Out(memory, "Q"));
                b.Light(800, 220, "OUT", Out(add, "C"));
            });
            Counter = box.Make(15, "Program Counter", "Adds 1 at every clock tick, so the program is read byte by byte. While JUMP is on it takes the address on D instead. CLR sets it to 0.", b =>
            {
                var d = b.Switches(0, 0, "D");
                Pin jump = b.Switch(0, 240, "JUMP").Outputs[0], clock = b.Switch(0, 320, "CLK").Outputs[0], clear = b.Switch(0, 400, "CLR").Outputs[0];
                var one = b.At(new Constant(), 200, 0, "Add 1");
                var q = ByteDisplay(b, 700, 340, "Q");
                Pin carry = one.Outputs[0];
                for (int i = 0; i < 8; i++)
                {
                    var cell = b.Place(countBit, 340, 170 * i);
                    b.Wire(d.Outputs[i], In(cell, "D"));
                    b.Wire(jump, In(cell, "JUMP"));
                    b.Wire(carry, In(cell, "IN"));
                    b.Wire(clock, In(cell, "CLK"));
                    b.Wire(clear, In(cell, "CLR"));
                    b.Wire(Out(cell, "Q"), q.Inputs[i]);
                    carry = Out(cell, "OUT");
                }
            });
            var aluBit = box.Make(16, "ALU Bit", "One bit of every operation at once. One of the inputs LOAD to SHR is on, and lets its answer through. SUB flips M, to subtract by adding.", b =>
            {
                string[] names = ["A", "M", "CIN", "UP", "SUB", "SUM", "LOAD", "AND", "OR", "XOR", "SHR"];
                var pins = names.Select((n, i) => b.Switch(0, 80 * i, n).Outputs[0]).ToDictionary(p => p.Owner.Label);
                Pin a = pins["A"], m = pins["M"];
                var adder = b.Place(full, 340, 0);
                b.Wire(a, In(adder, "A"));
                b.Wire(b.Gate(GateKind.Xor, 180, 60, m, pins["SUB"]).Outputs[0], In(adder, "B"));
                b.Wire(pins["CIN"], In(adder, "CIN"));
                (string Name, Pin Answer)[] answers =
                [
                    ("SUM", Out(adder, "S")), ("LOAD", m), ("AND", b.Gate(GateKind.And, 340, 270, a, m).Outputs[0]), ("OR", b.Gate(GateKind.Or, 340, 370, a, m).Outputs[0]),
                    ("XOR", b.Gate(GateKind.Xor, 340, 470, a, m).Outputs[0]), ("SHR", pins["UP"]),
                ];
                var gated = answers.Select((x, i) => b.Gate(GateKind.And, 560, 100 * i + 60, x.Answer, pins[x.Name]).Outputs[0]).ToArray();
                b.Light(920, 290, "F", b.Gate(GateKind.Or, 760, 270, gated).Outputs[0]);
                b.Light(920, 40, "COUT", Out(adder, "COUT"));
            });
            var decoder = box.Make(17, "ALU Decoder", "Turns the number of an operation, 0 to 7, into one wire that is on.", b =>
            {
                var op = b.Switches(0, 160, "OP", 3);
                var not = op.Outputs.Select((p, i) => b.Gate(GateKind.Not, 160, 40 + 140 * i, p).Outputs[0]).ToArray();
                string[] names = ["LOAD", "ADD", "SUB", "AND", "OR", "XOR", "SHR", "ADC"];
                for (int i = 0; i < 8; i++)
                    b.Light(500, 80 * i, names[i], b.Gate(GateKind.And, 340, 80 * i - 10, (i & 1) != 0 ? op.Outputs[0] : not[0], (i & 2) != 0 ? op.Outputs[1] : not[1], (i & 4) != 0 ? op.Outputs[2] : not[2]).Outputs[0]);
            });
            Alu = box.Make(18, "ALU", "Arithmetic and logic unit: works out F from A and M. OP: 0 M, 1 A + M, 2 A - M, 3 AND, 4 OR, 5 XOR, 6 A shifted right, 7 A + M + carry. C is the new carry.", b =>
            {
                var a = b.Switches(0, 0, "A");
                var m = b.Switches(0, 260, "M");
                var op = b.Switches(0, 520, "OP", 3);
                Pin old = b.Switch(0, 680, "CF").Outputs[0];
                var which = b.Place(decoder, 180, 520);
                b.Join(op, "B", which, "OP", 3);
                // Carry into bit 0: subtracting is adding the flipped number and 1.
                var adc = b.Gate(GateKind.And, 420, 760, old, Out(which, "ADC"));
                var first = b.Gate(GateKind.Or, 580, 740, Out(which, "SUB"), adc.Outputs[0]);
                var sum = b.Gate(GateKind.Or, 420, 640, Out(which, "ADD"), Out(which, "SUB"), Out(which, "ADC"));
                var f = ByteDisplay(b, 1160, 900, "F");
                Pin carry = first.Outputs[0];
                for (int i = 0; i < 8; i++)
                {
                    var cell = b.Place(aluBit, 820, 290 * i);
                    b.Wire(a.Outputs[i], In(cell, "A"));
                    b.Wire(m.Outputs[i], In(cell, "M"));
                    b.Wire(carry, In(cell, "CIN"));
                    if (i < 7) b.Wire(a.Outputs[i + 1], In(cell, "UP"));
                    b.Wire(sum.Outputs[0], In(cell, "SUM"));
                    foreach (var name in new[] { "SUB", "LOAD", "AND", "OR", "XOR", "SHR" }) b.Wire(Out(which, name), In(cell, name));
                    b.Wire(Out(cell, "F"), f.Inputs[i]);
                    carry = Out(cell, "COUT");
                }
                // Carry out: from the adder, or the bit that falls off when shifting. Other operations leave it as it was.
                var changes = b.Gate(GateKind.Nor, 1160, 2240, sum.Outputs[0], Out(which, "SHR"));
                var c = b.Gate(GateKind.Or, 1500, 2100,
                    b.Gate(GateKind.And, 1340, 2000, carry, sum.Outputs[0]).Outputs[0],
                    b.Gate(GateKind.And, 1340, 2110, a.Outputs[0], Out(which, "SHR")).Outputs[0],
                    b.Gate(GateKind.And, 1340, 2220, old, changes.Outputs[0]).Outputs[0]);
                b.Light(1660, 2110, "C", c.Outputs[0]);
            });
            Choose8 = box.Make(19, "Choose 8", "Passes the number A on while S is off, and B while S is on.", b =>
            {
                DipSwitch a = b.Switches(0, 0, "A"), c = b.Switches(0, 260, "B");
                Pin s = b.Switch(0, 520, "S").Outputs[0];
                var y = ByteDisplay(b, 560, 340, "Y");
                for (int i = 0; i < 8; i++)
                {
                    var cell = b.Place(choose, 280, 120 * i);
                    b.Wire(a.Outputs[i], In(cell, "A"));
                    b.Wire(c.Outputs[i], In(cell, "B"));
                    b.Wire(s, In(cell, "S"));
                    b.Wire(Out(cell, "Y"), y.Inputs[i]);
                }
            });
            Control = box.Make(20, "Control", "Tick by tick: first FETCH, then whatever the bits of the instruction say. JUMP only if its condition holds.", b =>
            {
                var i = b.Switches(0, 0, "I");
                Pin zero = b.Switch(0, 240, "Z").Outputs[0], carry = b.Switch(0, 320, "C").Outputs[0], negative = b.Switch(0, 400, "N").Outputs[0];
                Pin clock = b.Switch(0, 520, "CLK").Outputs[0], clear = b.Switch(0, 600, "CLR").Outputs[0];
                // Which tick is this? It changes its mind every time.
                var tick = b.Place(flipFlop, 340, 520, "Second tick");
                var fetch = b.Gate(GateKind.Not, 180, 520, Out(tick, "Q"));
                Pin second = Out(tick, "Q");
                b.Wire(fetch.Outputs[0], In(tick, "D"));
                b.Wire(clock, In(tick, "CLK"));
                b.Wire(clear, In(tick, "CLR"));

                Pin i0 = i.Outputs[0], i1 = i.Outputs[1];
                Pin not0 = b.Gate(GateKind.Not, 180, 80, i0).Outputs[0], not1 = b.Gate(GateKind.Not, 180, 160, i1).Outputs[0];
                var holds = b.Gate(GateKind.Or, 540, 160,
                    b.Gate(GateKind.And, 360, 40, not0, not1).Outputs[0],
                    b.Gate(GateKind.And, 360, 140, i0, not1, zero).Outputs[0],
                    b.Gate(GateKind.And, 360, 250, not0, i1, carry).Outputs[0],
                    b.Gate(GateKind.And, 360, 360, i0, i1, negative).Outputs[0]);
                var condition = b.Gate(GateKind.Xor, 700, 180, holds.Outputs[0], i.Outputs[2]);

                b.Light(1060, 640, "FETCH", fetch.Outputs[0], "Yellow");
                b.Light(1060, 540, "LDA", b.Gate(GateKind.And, 900, 540, i.Outputs[4], second).Outputs[0]);
                b.Light(1060, 440, "WE", b.Gate(GateKind.And, 900, 440, i.Outputs[5], second).Outputs[0], "Red");
                b.Light(1060, 340, "SHOW", b.Gate(GateKind.And, 900, 340, i.Outputs[6], second).Outputs[0]);
                b.Light(1060, 190, "JUMP", b.Gate(GateKind.And, 900, 180, condition.Outputs[0], i.Outputs[7], second).Outputs[0], "Orange");
            });
            MemoryBit = bit;
            (HalfAdder, FullAdder, FlipFlop, Choose) = (half, full, flipFlop, choose);
        }

        private readonly ChipBox box;

        public ChipDefinition Register { get; }
        public ChipDefinition Counter { get; }
        public ChipDefinition Alu { get; }
        public ChipDefinition Choose8 { get; }
        public ChipDefinition Control { get; }
        public ChipDefinition MemoryBit { get; }
        public ChipDefinition HalfAdder { get; }
        public ChipDefinition FullAdder { get; }
        public ChipDefinition FlipFlop { get; }
        public ChipDefinition Choose { get; }

        public Builder NewBuilder() => box.NewBuilder();

        private static Gate Nand(Builder b, double x, double y, int inputs)
        {
            var gate = b.At(new Gate(GateKind.Nand), x, y);
            gate.SetProperty("Inputs", inputs.ToString(CultureInfo.InvariantCulture));
            return gate;
        }

        private static void Feed(Builder b, Gate gate, params object[] from)
        {
            for (int i = 0; i < from.Length; i++) b.Wire(from[i] as Pin ?? ((Gate)from[i]).Outputs[0], gate.Inputs[i]);
        }

        private static NumberDisplay ByteDisplay(Builder b, double x, double y, string label) => Number(b, x, y, 8, label);
    }

    // ---- The machine ------------------------------------------------------------------------

    private static Circuit ProcessorWith(string title, string program, double frequency, string story, string tryThis)
    {
        var chips = new ProcessorChips();
        var b = chips.NewBuilder();

        var clock = b.At(new ClockSource { Frequency = frequency }, 0, 860, "Clock").Outputs[0];
        var reset = b.At(new PushButton(), 0, 960, "Reset").Outputs[0];

        var counter = b.Place(chips.Counter, 200, 260, "Where in the program");
        var rom = b.At(new Rom256x8 { Contents = program }, 500, 260, "Program");
        var instruction = b.Place(chips.Register, 840, 0, "Instruction");
        var control = b.Place(chips.Control, 1160, 0, "What to do now");
        var ram = b.At(new Ram256x8(), 840, 420, "Data");
        var choose = b.Place(chips.Choose8, 1160, 420, "Number or data?");
        var alu = b.Place(chips.Alu, 1460, 400, "Arithmetic");
        var a = b.Place(chips.Register, 1760, 400, "A");
        var carry = b.Place(chips.MemoryBit, 1760, 740, "Carry");
        var zero = b.At(new Gate(GateKind.Nor), 2060, 120, "A is zero");
        zero.SetProperty("Inputs", "8");
        var output = b.Place(chips.Register, 2060, 400, "Output");
        var screen = Number(b, 2320, 400, 8, title);

        foreach (var c in new Component[] { counter, instruction, control, ram, a, carry, output }) b.Wire(clock, In(c, "CLK"));
        foreach (var c in new Component[] { counter, instruction, control, a, carry, output }) b.Wire(reset, In(c, "CLR"));

        b.Join(counter, "Q", rom, "A");
        b.Join(rom, "Q", instruction, "D");
        b.Join(rom, "Q", counter, "D");         // where to jump to
        b.Join(rom, "Q", ram, "A");
        b.Join(rom, "Q", choose, "A");
        b.Join(ram, "Q", choose, "B");
        foreach (var pin in control.Inputs.Where(p => p.Name.StartsWith('I'))) b.Wire(Out(instruction, "Q" + pin.Name[1..]), pin);
        b.Join(instruction, "Q", alu, "OP", 3);
        b.Wire(Out(instruction, "Q3"), In(choose, "S"));

        b.Join(a, "Q", alu, "A");
        b.Join(choose, "Y", alu, "M");
        b.Join(alu, "F", a, "D");
        b.Wire(Out(alu, "C"), In(carry, "D"));
        b.Wire(Out(carry, "Q"), In(alu, "CF"));
        b.Join(a, "Q", ram, "D");
        b.Join(a, "Q", output, "D");
        b.Join(output, "Q", screen, "D");

        for (int i = 0; i < 8; i++) b.Wire(a.Outputs[i], zero.Inputs[i]);
        b.Wire(zero.Outputs[0], In(control, "Z"));
        b.Wire(Out(carry, "Q"), In(control, "C"));
        b.Wire(Out(a, "Q7"), In(control, "N"));

        b.Wire(Out(control, "FETCH"), In(instruction, "LD"));
        b.Wire(Out(control, "JUMP"), In(counter, "JUMP"));
        b.Wire(Out(control, "LDA"), In(a, "LD"));
        b.Wire(Out(control, "LDA"), In(carry, "LD"));
        b.Wire(Out(control, "WE"), In(ram, "WE"));
        b.Wire(Out(control, "SHOW"), In(output, "LD"));

        const int size = 16;
        b.Note(0, -160, "An 8-bit processor, built from 579 gates", 30);
        void Column(int number, params string[] notes)
        {
            double y = 1080;
            foreach (var text in notes)
            {
                var note = b.Note(630 * number, y, Wrap(text, 62), size);
                y += note.Height + 20;
            }
        }
        Column(0,
            "HOW IT WORKS\nAn instruction is two bytes, and takes two ticks of the clock.\n\n" +
            "Tick 1. The counter points at the first byte in the program. It goes into the instruction register, and the counter moves on.\n\n" +
            "Tick 2. The counter points at the second byte: a number, or an address. The instruction says what to do with it. The counter moves on, or jumps.\n\n" +
            "That is all a processor does, over and over.",
            "Press F5 to stop the clock, and F10 for one tick at a time.");
        Column(1,
            "THE INSTRUCTIONS\nThe first byte, in hexadecimal. The second is n.\n\n" +
            "10  LDA   A becomes n\n" +
            "11  ADD   A + n. Carry comes on if it is more than 255\n" +
            "12  SUB   A - n. Carry goes off if it is less than 0\n" +
            "13  AND     14  OR     15  XOR   with n, bit by bit\n" +
            "16  SHR   half of A. The bit that falls off goes to Carry\n" +
            "17  ADC   A + n + Carry, for numbers of more than one byte\n" +
            "18 to 1F   the same eight, with the data at address n\n\n" +
            "20  STA   write A to the data at address n\n" +
            "40  OUT   show A\n\n" +
            "80  JMP   carry on from address n\n" +
            "81  JZ   only if A is 0          85  JNZ   if not\n" +
            "82  JC   only if Carry is on     86  JNC   if not\n" +
            "83  JN   only if A is over 127   87  JNN   if not");
        Column(2, "THIS PROGRAM\n" + story,
            "TRY THIS\nSelect the program and look at its Contents on the right: two bytes to a line, with an explanation after the semicolon.\n\n" + tryThis +
            "\n\nPress Reset to start from the beginning.");
        Column(3,
            "LOOK INSIDE\nDouble-click the ALU, then an ALU Bit in it, then the Full Adder, then a Half Adder: two gates. Everything here comes down to gates like " +
            "those, but for the program and the data. Made of gates, those would be many times the size of all the rest.",
            "WHY THOSE NUMBERS?\nEach bit of an instruction switches on one part. 10 loads A, 20 writes the data, 40 shows A and 80 jumps. The last digit goes " +
            "straight to the ALU, which works out everything at once and picks one answer. So Control has very little to do: look inside it.");
        return b.Circuit;
    }

    private static Circuit ProcessorFibonacci() => ProcessorWith("Fibonacci", AssembleForProcessor("""
        start: LDA 1
        STA [1]      ; the number after this one
        LDA 0
        STA [0]      ; this number
        loop: LDA [0]
        OUT
        ADD [1]
        JC last      ; more than 255: start again
        STA [2]
        LDA [1]
        STA [0]
        LDA [2]
        STA [1]
        JMP loop
        last: LDA [1]
        OUT
        JMP start
        """), 20,
        "Every number is the sum of the two before it: 0, 1, 1, 2, 3, 5, 8... Two numbers are kept in the data at addresses 0 and 1. The next one, 377, does not fit in eight bits: the addition sets Carry, and it starts again.",
        "The first line says 10 01: the second number to start from is 1. Make it 10 03.");

    private static Circuit ProcessorMultiply() => ProcessorWith("12 x 13", AssembleForProcessor("""
        LDA 12
        STA [0]      ; the first number
        LDA 13
        STA [1]      ; the second
        LDA 0
        STA [2]      ; the total so far
        loop: LDA [1]
        JZ done
        SHR          ; its lowest bit goes to the carry
        STA [1]
        JNC skip
        LDA [2]
        ADD [0]
        STA [2]
        skip: LDA [0]
        ADD [0]      ; twice as much for the next bit
        STA [0]
        JMP loop
        done: LDA [2]
        OUT
        stop: JMP stop
        """), 10,
        "There is no instruction to multiply, but adding is enough. 13 is 8 + 4 + 1, so the answer is 96 + 48 + 12. The program looks at the bits of 13 one by one, doubles 12 each time, and adds it when the bit is 1. On paper you do the same with tens.",
        "The numbers are in the first and the third line, in hexadecimal: 0C is 12 and 0D is 13. Make them 07 and 09.");

    private static Circuit ProcessorPrimes() => ProcessorWith("Prime", AssembleForProcessor("""
        start: LDA 2
        STA [0]      ; the number to try
        next: LDA 2
        STA [1]      ; what to divide it by
        try: LDA [1]
        SUB [0]
        JZ prime     ; nothing smaller divides it
        LDA [0]
        divide: SUB [1]
        JZ no        ; divides exactly
        JC divide
        LDA [1]
        ADD 1
        STA [1]
        JMP try
        prime: LDA [0]
        OUT
        no: LDA [0]
        ADD 1
        STA [0]
        JNZ next
        JMP start
        """), 1000,
        "It takes each number in turn, and divides it by 2, 3, 4 and so on, by subtracting over and over. If nothing divides it before the number itself is reached, it is a prime and is shown. The clock ticks a thousand times a second, and larger numbers still take a while.",
        "The first line says to start from 2. Make it 10 64, which is 100. Or slow the clock down to 5 Hz, and watch it divide.");

    /// <summary>
    /// Assembles a program for the processor into the text of its ROM: hexadecimal, with the source as comments. A line is
    /// "label: ADD [5] ; comment"; a number in brackets is an address in the RAM.
    /// </summary>
    internal static string AssembleForProcessor(string source)
    {
        var labels = new Dictionary<string, int>();
        var lines = new List<(int Address, string Op, string Operand, string Text)>();
        foreach (var raw in source.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string code = raw.Split(';')[0].Trim();
            if (code.IndexOf(':') is var colon and >= 0)
            {
                labels[code[..colon]] = 2 * lines.Count;
                code = code[(colon + 1)..].Trim();
            }
            var words = code.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            lines.Add((2 * lines.Count, words[0], words.Length > 1 ? words[1] : "0", raw));
        }
        return string.Join('\n', lines.Select(l =>
        {
            bool memory = l.Operand.StartsWith('[');
            string operand = l.Operand.Trim('[', ']');
            int value = labels.TryGetValue(operand, out int address) ? address : int.Parse(operand, CultureInfo.InvariantCulture);
            int code = l.Op switch
            {
                "LDA" => 0x10, "ADD" => 0x11, "SUB" => 0x12, "AND" => 0x13, "OR" => 0x14, "XOR" => 0x15, "SHR" => 0x16, "ADC" => 0x17,
                "STA" => 0x20, "OUT" => 0x40,
                "JMP" => 0x80, "JZ" => 0x81, "JC" => 0x82, "JN" => 0x83, "JNZ" => 0x85, "JNC" => 0x86, "JNN" => 0x87,
                _ => throw new ArgumentException($"Unknown instruction {l.Op}"),
            };
            if (memory && code is >= 0x10 and < 0x18) code |= 8;
            return $"{l.Address:X2}: {code:X2} {value:X2}  ; {l.Text}";
        }));
    }
}
