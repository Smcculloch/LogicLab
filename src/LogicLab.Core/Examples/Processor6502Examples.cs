using System.Globalization;
using LogicLab.Core.Components;
using LogicLab.Core.Electronics.Computer;
using LogicLab.Core.Model;

namespace LogicLab.Core.Examples;

// ---- A 6502 made of gates -----------------------------------------------------------------------
//
// The same 65C02 as the chip on the breadboard (Electronics/Computer/W65C02.cs): every instruction, in the same number of
// cycles, with the same address on the bus in each. The tests run the two side by side.
//
// A cycle begins just after a clock tick. The step counter says how far the instruction in the instruction register has come;
// from those two the control chip switches on some of its lines (Microcode6502.cs). They put an address on the bus and two
// numbers into the ALU, and at the next tick whatever is told to take a number takes it. Step 0 fetches an instruction.

public static partial class ExampleCircuits
{
    /// <summary>
    /// Wires parts by name: an output called "R3" goes to every input called "R3". A chip's pins can be given other names with
    /// a map such as "D=R,LD=AR", which goes for a single pin and for a bus (D0 becomes R0); a name mapped to nothing is left
    /// unconnected. "R*8" is a bus of eight.
    /// </summary>
    private sealed class Net(Builder b)
    {
        private readonly Dictionary<string, Pin> outputs = [];
        private readonly List<(Pin To, string Name)> waiting = [];

        public Builder Builder => b;

        /// <summary>A column of switches: the inputs of a chip, in the order of its pins.</summary>
        public void In(params string[] names)
        {
            double y = 0;
            foreach (var name in names)
            {
                var (label, bits) = Split(name);
                Component part = bits == 1 ? b.Switch(0, y, label) : b.Switches(0, y, label, bits);
                for (int i = 0; i < bits; i++) Name(bits == 1 ? label : $"{label}{i}", part.Outputs[i]);
                y += Math.Ceiling(part.Height / 20) * 20 + 40;
            }
        }

        /// <summary>A column of lights and displays: the outputs of a chip.</summary>
        public void Out(double x, double y, params string[] names)
        {
            foreach (var name in names)
            {
                var (label, bits) = Split(name);
                Component part = bits == 1 ? b.Led(x, y, label) : Number(b, x, y, bits, label);
                for (int i = 0; i < bits; i++) waiting.Add((part.Inputs[i], bits == 1 ? label : $"{label}{i}"));
                y += Math.Ceiling(part.Height / 20) * 20 + 40;
            }
        }

        public T Part<T>(T part, string map = "") where T : Component
        {
            var names = map.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(m => m.Split('=')).ToDictionary(m => m[0], m => m[1]);
            string NameOf(Pin pin)
            {
                if (names.TryGetValue(pin.Name, out var name)) return name;
                string bus = pin.Name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
                return bus.Length < pin.Name.Length && names.TryGetValue(bus, out name) ? name.Length == 0 ? "" : name + pin.Name[bus.Length..] : pin.Name;
            }
            foreach (var pin in part.Outputs)
                if (NameOf(pin) is { Length: > 0 } name) Name(name, pin);
            foreach (var pin in part.Inputs)
                if (NameOf(pin) is { Length: > 0 } name) waiting.Add((pin, name));
            return part;
        }

        public CustomChip Chip(ChipDefinition chip, double x, double y, string label = "", string map = "") => Part(b.Place(chip, x, y, label), map);

        public Gate Gate(GateKind kind, double x, double y, string output, params string[] inputs)
        {
            var gate = b.At(new Gate(kind), x, y);
            if (inputs.Length > 2) gate.SetProperty("Inputs", inputs.Length.ToString(CultureInfo.InvariantCulture));
            Name(output, gate.Outputs[0]);
            for (int i = 0; i < inputs.Length; i++) waiting.Add((gate.Inputs[i], inputs[i]));
            return gate;
        }

        public Gate Not(double x, double y, string output, string input) => Gate(GateKind.Not, x, y, output, input);
        public Gate And(double x, double y, string output, params string[] inputs) => Gate(GateKind.And, x, y, output, inputs);
        public Gate Or(double x, double y, string output, params string[] inputs) => Gate(GateKind.Or, x, y, output, inputs);
        public Gate Xor(double x, double y, string output, params string[] inputs) => Gate(GateKind.Xor, x, y, output, inputs);

        /// <summary>Another name for an output.</summary>
        public void Name(string name, Pin output)
        {
            if (!outputs.TryAdd(name, output)) throw new ArgumentException($"Two outputs are called {name}.");
        }

        public Pin this[string name] => outputs.TryGetValue(name, out var pin) ? pin : throw new ArgumentException($"Nothing is called {name}.");

        /// <summary>Lays the wires, when everything has its place.</summary>
        public void Join()
        {
            foreach (var (to, name) in waiting) b.Wire(this[name], to);
            waiting.Clear();
        }

        private static (string Label, int Bits) Split(string name) =>
            name.IndexOf('*') is var star and >= 0 ? (name[..star], int.Parse(name[(star + 1)..], CultureInfo.InvariantCulture)) : (name, 1);
    }

    /// <summary>The chips of the 6502, on top of those of the 8-bit processor.</summary>
    private sealed class Chips6502
    {
        private readonly ChipBox box = new();
        private readonly ProcessorChips basics = new();

        public Builder NewBuilder() => box.NewBuilder();

        private ChipDefinition Make(int number, string name, string description, Action<Net> build) => box.Make(number, name, description, b =>
        {
            var net = new Net(b);
            build(net);
            net.Join();
        });

        public Chips6502()
        {
            box.Include(basics.HalfAdder, basics.FullAdder, basics.FlipFlop, basics.Choose, basics.MemoryBit, basics.Register, basics.Choose8);

            // ---- Registers that count -------------------------------------------------------

            var countBit = Make(21, "Count Bit", "One bit of a counter. NX is what it is after counting: flipped if IN is on, and OUT tells the next bit when it goes from 1 to 0. " +
                "While EN is on, it takes D if LD is on, or else NX.", n =>
            {
                n.In("D", "LD", "IN", "EN", "CLK");
                n.Chip(basics.HalfAdder, 180, 100, "", "A=Q,B=IN,S=NX,C=OUT");
                n.Chip(basics.Choose, 380, 0, "", "A=NX,B=D,S=LD,Y=next");
                n.Chip(basics.MemoryBit, 580, 60, "", "D=next,LD=EN,CLR=");
                n.Out(800, 60, "Q", "NX", "OUT");
            });
            var countByte = Make(22, "Count Byte", "Eight bits of a counter.", n =>
            {
                n.In("D*8", "LD", "IN", "EN", "CLK");
                for (int i = 0; i < 8; i++)
                    n.Chip(countBit, 320, 160 * i, "", $"D=D{i},IN={(i == 0 ? "IN" : $"c{i}")},Q=Q{i},NX=NX{i},OUT={(i == 7 ? "OUT" : $"c{i + 1}")}");
                n.Out(660, 200, "Q*8", "NX*8", "OUT");
            });
            ProgramCounter = Make(23, "Program Counter 16", "Where in the program: 16 bits, PH and PL. PcInc counts, and the others jump: PL can be taken from R or L, PH from R or D. N is always one more.", n =>
            {
                n.In("R*8", "L*8", "D*8", "PclR", "PclL", "PchR", "PchD", "PcInc", "CLK");
                n.Chip(basics.Choose8, 240, 0, "", "A=R,B=L,S=PclL,Y=l");
                n.Chip(basics.Choose8, 240, 460, "", "A=R,B=D,S=PchD,Y=h");
                n.Or(260, 900, "setL", "PclR", "PclL");
                n.Or(260, 980, "setH", "PchR", "PchD");
                n.Or(420, 920, "goL", "setL", "PcInc");
                n.Or(420, 1000, "goH", "setH", "PcInc");
                n.Name("one", n.Builder.At(new Constant(), 440, 400, "Add 1").Outputs[0]);
                n.Chip(countByte, 600, 40, "Low byte", "D=l,LD=setL,IN=one,EN=goL,Q=PL,NX=NL,OUT=carry");
                n.Chip(countByte, 600, 520, "High byte", "D=h,LD=setH,IN=carry,EN=goH,Q=PH,NX=NH,OUT=");
                n.Out(900, 0, "PL*8", "PH*8", "NL*8", "NH*8");
            });
            var stackBit = Make(24, "Up Down Bit", "One bit of a counter that goes up, or down while DN is on. While LD is on it takes D instead.", n =>
            {
                n.In("D", "LD", "IN", "DN", "CLK");
                n.Xor(180, 100, "flipped", "Q", "IN");
                n.Xor(180, 200, "goes on", "Q", "DN");
                n.And(320, 200, "OUT", "goes on", "IN");
                n.Chip(basics.Choose, 340, 0, "", "A=flipped,B=D,S=LD,Y=next");
                n.Chip(basics.FlipFlop, 540, 40, "", "D=next,CLR=");
                n.Out(760, 40, "Q", "OUT");
            });
            StackPointer = Make(25, "Stack Pointer", "Where the top of the stack is, in page 1. SInc adds 1, SDec takes 1 off, and SR takes R.", n =>
            {
                n.In("R*8", "SR", "SInc", "SDec", "CLK");
                n.Or(180, 260, "step", "SInc", "SDec");
                for (int i = 0; i < 8; i++)
                    n.Chip(stackBit, 360, 160 * i, "", $"D=R{i},LD=SR,IN={(i == 0 ? "step" : $"c{i}")},DN=SDec,Q=S{i},OUT={(i == 7 ? "" : $"c{i + 1}")}");
                n.Out(660, 400, "S*8");
            });

            // ---- Registers that hold --------------------------------------------------------

            Buffer = Make(26, "Buffer", "Holds a byte in between: from the data bus (BD) or the ALU (BR).", n =>
            {
                n.In("D*8", "R*8", "BD", "BR", "CLK");
                n.Chip(basics.Choose8, 200, 40, "", "A=D,B=R,S=BR,Y=next");
                n.Or(220, 460, "take", "BD", "BR");
                n.Chip(basics.Register, 440, 40, "", "D=next,LD=take,CLR=,Q=B");
                n.Out(680, 40, "B*8");
            });
            AddressRegister = Make(27, "Address Register", "The address of the data, H and L, collected byte by byte. Each half is taken from the data bus D or the ALU's answer R. HZero makes H zero.", n =>
            {
                n.In("D*8", "R*8", "LD", "LR", "HD", "HR", "HZero", "CLK");
                n.Chip(basics.Choose8, 700, 0, "", "A=D,B=R,S=LR,Y=l");
                n.Or(720, 420, "takeL", "LD", "LR");
                n.Or(720, 500, "takeH", "HD", "HR", "HZero");
                for (int i = 0; i < 8; i++)
                {
                    n.And(260, 120 * i, $"hd{i}", $"D{i}", "HD");
                    n.And(260, 120 * i + 50, $"hr{i}", $"R{i}", "HR");
                    n.Or(420, 120 * i + 20, $"h{i}", $"hd{i}", $"hr{i}");
                }
                n.Chip(basics.Register, 960, 0, "", "D=l,LD=takeL,CLR=,Q=L");
                n.Chip(basics.Register, 960, 340, "", "D=h,LD=takeH,CLR=,Q=H");
                n.Out(1220, 0, "L*8", "H*8");
            });
            InstructionRegister = Make(28, "Instruction Register", "Holds the first byte of the instruction, taken at SYNC. For an interrupt (TAKE) or reset it gets 0, which is BRK.", n =>
            {
                n.In("D*8", "SYNC", "TAKE", "RES", "CLK");
                n.Gate(GateKind.Nor, 160, 300, "keep", "TAKE", "RES");
                n.Or(420, 480, "load", "SYNC", "RES");
                for (int i = 0; i < 8; i++) n.And(300, 50 * i, $"d{i}", $"D{i}", "keep");
                n.Chip(basics.Register, 560, 60, "", "D=d,LD=load,CLR=,Q=I");
                n.Out(800, 60, "I*8");
            });

            // ---- Getting numbers to the ALU -------------------------------------------------

            LeftInput = Make(29, "Left Input", "Puts one of the registers on P, the ALU's left side; nothing gives 0. PMask gives the bit that bits 4 to 6 of the instruction name, POnes gives 255.", n =>
            {
                n.In("A*8", "X*8", "Y*8", "S*8", "PL*8", "PH*8", "I*7", "PA", "PX", "PY", "PS", "PPcl", "PPch", "PMask", "POnes");
                for (int k = 0; k < 3; k++) n.Not(180, 1500 + 80 * k, $"!I{k + 4}", $"I{k + 4}");
                (string Bus, string Line)[] sources = [("A", "PA"), ("X", "PX"), ("Y", "PY"), ("S", "PS"), ("PL", "PPcl"), ("PH", "PPch")];
                for (int i = 0; i < 8; i++)
                {
                    double y = 360 * i;
                    for (int k = 0; k < 6; k++) n.And(420, y + 50 * k, $"{sources[k].Bus}{i} gated", $"{sources[k].Bus}{i}", sources[k].Line);
                    n.And(420, y + 300, $"mask{i}", (i & 1) != 0 ? "I4" : "!I4", (i & 2) != 0 ? "I5" : "!I5", (i & 4) != 0 ? "I6" : "!I6", "PMask");
                    n.Or(640, y + 100, $"P{i}", [.. sources.Select(s => $"{s.Bus}{i} gated"), $"mask{i}", "POnes"]);
                }
                n.Out(840, 1200, "P*8");
            });
            RightInput = Make(30, "Right Input", "Puts the data bus, a half of the address or the buffer on Q, the ALU's right side; nothing gives 0. QExt gives 255 if B counts as negative, QFlags the flags as a byte.", n =>
            {
                n.In("D*8", "L*8", "H*8", "B*8", "N", "V", "D", "I", "Z", "C", "INT", "QD", "QL", "QH", "QB", "QExt", "QFlags");
                n.And(420, 2420, "minus", "B7", "QExt");
                n.Not(180, 1500, "BRK", "INT");
                (string Bus, string Line)[] sources = [("D", "QD"), ("L", "QL"), ("H", "QH"), ("B", "QB")];
                string[] flags = ["C", "Z", "I", "D", "BRK", "", "V", "N"];
                for (int i = 0; i < 8; i++)
                {
                    double y = 300 * i;
                    for (int k = 0; k < 4; k++) n.And(420, y + 50 * k, $"{sources[k].Bus}{i} gated", $"{sources[k].Bus}{i}", sources[k].Line);
                    if (i != 5) n.And(420, y + 200, $"flag{i}", flags[i], "QFlags");
                    n.Or(640, y + 60, $"Q{i}", [.. sources.Select(s => $"{s.Bus}{i} gated"), "minus", i == 5 ? "QFlags" : $"flag{i}"]);
                }
                n.Out(840, 1100, "Q*8");
            });

            // ---- Arithmetic and logic -------------------------------------------------------

            var nibble = Make(31, "Nibble Adder", "Adds four bits and a carry. In decimal (DEC) the carry comes on from ten, not sixteen.", n =>
            {
                n.In("A*4", "B*4", "CIN", "DEC");
                for (int i = 0; i < 4; i++) n.Chip(basics.FullAdder, 260, 140 * i, "", $"A=A{i},B=B{i},CIN={(i == 0 ? "CIN" : $"c{i}")},S=S{i},COUT=c{i + 1}");
                n.Or(460, 340, "2 or 4", "S1", "S2");
                n.And(600, 360, "ten", "S3", "2 or 4", "DEC");
                n.Or(740, 400, "COUT", "c4", "ten");
                n.Out(900, 160, "S*4", "COUT");
            });
            var fix = Make(32, "Decimal Fix", "Puts the digits right after decimal arithmetic. After adding (DA), a digit that carried gets 6 more; after subtracting (DS), one that borrowed gets 6 less.", n =>
            {
                n.In("S*8", "DA", "DS", "CL", "CH");
                n.Not(180, 440, "!CL", "CL");
                n.Not(180, 520, "!CH", "CH");
                n.And(320, 260, "more", "DA", "CL");
                n.And(320, 340, "less", "DS", "!CL");
                n.Or(460, 260, "f1", "more", "less");
                n.Chip(basics.HalfAdder, 620, 40, "", "A=S1,B=f1,S=F1,C=k2");
                n.Chip(basics.FullAdder, 780, 100, "", "A=S2,B=more,CIN=k2,S=F2,COUT=k3");
                n.Chip(basics.FullAdder, 940, 180, "", "A=S3,B=less,CIN=k3,S=F3,COUT=k4");
                // Taking 6 off the low digit may borrow from the high one, when it was no decimal digit to begin with.
                n.Not(940, 340, "!k4", "k4");
                n.And(460, 420, "borrow", "less", "!k4");
                n.And(320, 540, "more H", "DA", "CH");
                n.And(320, 620, "less H", "DS", "!CH");
                n.Xor(620, 500, "odd", "borrow", "less H");
                n.Not(460, 660, "!less H", "less H");
                n.And(620, 640, "all", "borrow", "!less H");
                n.Or(760, 500, "g1", "more H", "odd");
                n.Or(760, 600, "g2", "more H", "all");
                n.Or(760, 700, "g3", "less H", "borrow");
                n.Chip(basics.HalfAdder, 940, 440, "", "A=S4,B=borrow,S=F4,C=k5");
                n.Chip(basics.FullAdder, 1100, 500, "", "A=S5,B=g1,CIN=k5,S=F5,COUT=k6");
                n.Chip(basics.FullAdder, 1260, 580, "", "A=S6,B=g2,CIN=k6,S=F6,COUT=k7");
                n.Xor(1420, 680, "F7", "S7", "g3", "k7");
                n.Name("F0", n["S0"]);
                n.Out(1600, 300, "F*8");
            });
            var logicBit = Make(33, "Logic Bit", "One bit of each logical operation, of which one is let through. Shifting takes the bit from below (Shl) or above (Shr) in P OR Q; one of the two is nothing then.", n =>
            {
                n.In("P", "Q", "LOW", "HIGH", "And", "Or", "Eor", "Bic", "Shl", "Shr");
                n.Not(160, 280, "!P", "P");
                n.And(300, 0, "BOTH", "P", "Q");
                n.Or(300, 80, "ANY", "P", "Q");
                n.Xor(300, 160, "one", "P", "Q");
                n.And(300, 240, "without", "Q", "!P");
                (string From, string Line)[] sources = [("BOTH", "And"), ("ANY", "Or"), ("one", "Eor"), ("without", "Bic"), ("LOW", "Shl"), ("HIGH", "Shr")];
                for (int k = 0; k < 6; k++) n.And(480, 80 * k, $"{sources[k].Line} gated", sources[k].From, sources[k].Line);
                n.Or(660, 180, "F", [.. sources.Select(s => $"{s.Line} gated")]);
                n.Out(820, 100, "F", "ANY", "BOTH");
            });
            var logic = Make(34, "Logic Unit", "AND, OR, exclusive OR, Q without the bits of P (Bic), and shifting. SIN is the bit that is shifted in. AZ is on when P and Q have no bit in common.", n =>
            {
                n.In("P*8", "Q*8", "SIN", "And", "Or", "Eor", "Bic", "Shl", "Shr");
                for (int i = 0; i < 8; i++)
                    n.Chip(logicBit, 320, 270 * i, "", $"P=P{i},Q=Q{i},LOW={(i == 0 ? "SIN" : $"O{i - 1}")},HIGH={(i == 7 ? "SIN" : $"O{i + 1}")},F=G{i},ANY=O{i},BOTH=b{i}");
                n.Gate(GateKind.Nor, 600, 1200, "AZ", [.. Enumerable.Range(0, 8).Select(i => $"b{i}")]);
                n.Out(800, 600, "G*8", "O0", "O7", "AZ");
            });
            Alu = Make(35, "ALU 6502", "Arithmetic and logic unit: works out R from P and Q. Inv flips Q for the adder, to subtract. The rest are answers for the flags: carry, overflow, R is zero, P AND Q is zero.", n =>
            {
                n.In("P*8", "Q*8", "Add", "And", "Or", "Eor", "Bic", "Shl", "Shr", "Inv", "C1", "CC", "CK", "Rot", "Dec", "C", "K", "D");
                for (int i = 0; i < 8; i++) n.Xor(260, 60 * i, $"q{i}", $"Q{i}", "Inv");
                n.And(260, 700, "with C", "CC", "C");
                n.And(260, 780, "with K", "CK", "K");
                n.Or(400, 720, "cin", "C1", "with C", "with K");
                n.And(260, 900, "decimal", "Dec", "D");
                n.Not(260, 980, "!Inv", "Inv");
                n.And(400, 880, "DA", "decimal", "!Inv");
                n.And(400, 960, "DS", "decimal", "Inv");
                n.Chip(nibble, 560, 0, "Low digit", "A=P,B=q,CIN=cin,DEC=DA,S=s,COUT=half");
                n.Chip(nibble, 560, 320, "High digit", "A0=P4,A1=P5,A2=P6,A3=P7,B0=q4,B1=q5,B2=q6,B3=q7,CIN=half,DEC=DA,S0=s4,S1=s5,S2=s6,S3=s7");
                n.Chip(fix, 800, 120, "", "S=s,CL=half,CH=COUT,F=sum");
                n.And(260, 1100, "sin", "Rot", "C");
                n.Chip(logic, 560, 760, "", "SIN=sin");
                for (int i = 0; i < 8; i++)
                {
                    n.And(1060, 100 * i, $"sum{i} gated", $"sum{i}", "Add");
                    n.Or(1200, 100 * i + 10, $"R{i}", $"sum{i} gated", $"G{i}");
                }
                n.And(860, 860, "carry", "COUT", "Add");
                n.And(860, 940, "top", "O7", "Shl");
                n.And(860, 1020, "bottom", "O0", "Shr");
                n.Or(1020, 920, "CF", "carry", "top", "bottom");
                n.Xor(860, 1120, "P turned", "P7", "s7");
                n.Xor(860, 1200, "Q turned", "q7", "s7");
                n.And(1020, 1160, "VF", "P turned", "Q turned");
                n.Gate(GateKind.Nor, 1360, 860, "RZ", [.. Enumerable.Range(0, 8).Select(i => $"R{i}")]);
                n.Out(1500, 200, "R*8", "COUT", "CF", "VF", "RZ", "AZ");
            });
            Flags = Make(36, "Flags", "Negative, overflow, decimal, interrupts off, zero and carry: one bit each, taken from the ALU, from Q, or from bit 5 of the instruction (CLC and SEC differ in that bit alone).", n =>
            {
                n.In("R7", "RZ", "AZ", "CF", "VF", "Q*8", "I5", "FNz", "FZand", "FNv", "FC", "FV", "FP", "FlC", "FlI", "FlD", "FlV", "FInt", "CLK");
                (string Flag, string[] Takes, (string From, string Line)[] Sources, string? Always)[] flags =
                [
                    ("N", ["FNz", "FNv", "FP"], [("R7", "FNz"), ("Q7", "FNv"), ("Q7", "FP")], null),
                    ("V", ["FV", "FNv", "FP", "FlV"], [("VF", "FV"), ("Q6", "FNv"), ("Q6", "FP")], null),
                    ("D", ["FP", "FlD", "FInt"], [("Q3", "FP"), ("I5", "FlD")], null),
                    ("I", ["FP", "FlI", "FInt"], [("Q2", "FP"), ("I5", "FlI")], "FInt"),
                    ("Z", ["FNz", "FZand", "FP"], [("RZ", "FNz"), ("AZ", "FZand"), ("Q1", "FP")], null),
                    ("C", ["FC", "FP", "FlC"], [("CF", "FC"), ("Q0", "FP"), ("I5", "FlC")], null),
                ];
                for (int f = 0; f < flags.Length; f++)
                {
                    var (flag, takes, sources, always) = flags[f];
                    double y = 280 * f;
                    for (int k = 0; k < sources.Length; k++) n.And(300, y + 50 * k, $"{flag}{k}", sources[k].From, sources[k].Line);
                    n.Or(460, y + 40, $"{flag} next", [.. sources.Select((_, k) => $"{flag}{k}"), .. always is null ? Array.Empty<string>() : [always]]);
                    n.Or(460, y + 150, $"{flag} take", takes);
                    n.Chip(basics.MemoryBit, 640, y + 60, "", $"D={flag} next,LD={flag} take,CLR=,Q={flag}");
                }
                n.Out(880, 300, "N", "V", "D", "I", "Z", "C");
            });

            // ---- Control --------------------------------------------------------------------

            StepCounter = Make(37, "Step Counter", "How far the instruction is. Goes on by 1, or by 2 to SKIP a step; END goes back to step 0, the FETCH. RES makes it 7, HOLD keeps it where it is.", n =>
            {
                n.In("END", "SKIP", "HOLD", "RES", "CLK");
                n.Not(160, 60, "one", "SKIP");
                n.Not(160, 0, "go", "END");
                n.Not(160, 140, "!HOLD", "HOLD");
                n.Or(480, 420, "move", "!HOLD", "RES");
                n.Xor(320, 0, "n0", "T0", "one");
                n.And(320, 80, "c0", "T0", "one");
                n.Or(320, 160, "two", "c0", "SKIP");
                n.Xor(480, 80, "n1", "T1", "two");
                n.And(480, 160, "c1", "T1", "two");
                n.Xor(480, 260, "n2", "T2", "c1");
                for (int i = 0; i < 3; i++)
                {
                    n.And(640, 160 * i, $"a{i}", $"n{i}", "go");
                    n.Or(780, 160 * i, $"d{i}", $"a{i}", "RES");
                    n.Chip(basics.MemoryBit, 920, 160 * i, "", $"D=d{i},LD=move,CLR=,Q=T{i}");
                }
                n.Gate(GateKind.Nor, 1140, 220, "FETCH", "T0", "T1", "T2");
                n.Out(1280, 60, "T*3", "FETCH");
            });
            LastStep = Make(38, "Last Step", "Whether this is the last step (END), or the next can be left out (SKIP). It knows whether a branch is taken. SAME: the branch stays in its page of 256 bytes.", n =>
            {
                n.In("I5", "I6", "I7", "N", "V", "C", "Z", "D", "COUT", "B7", "AZ", "End", "EndNt", "EndNx", "EndBt", "SkipNc", "Wait", "Stop", "Do", "BR", "Dec", "ONE", "WAKE");
                n.Not(160, 80, "!I6", "I6");
                n.Not(160, 160, "!I7", "I7");
                n.And(320, 60, "minus", "N", "!I7", "!I6");
                n.And(320, 140, "overflow", "V", "!I7", "I6");
                n.And(320, 220, "carry", "C", "I7", "!I6");
                n.And(320, 300, "zero", "Z", "I7", "I6");
                n.Or(480, 160, "flag", "minus", "overflow", "carry", "zero");
                n.Xor(640, 160, "not taken", "flag", "I5");
                n.Gate(GateKind.Xnor, 320, 600, "SAME", "COUT", "B7");
                n.Gate(GateKind.Xnor, 320, 700, "bit fails", "AZ", "I7");
                n.And(800, 180, "end 1", "EndNt", "not taken");
                n.And(800, 260, "end 2", "EndNx", "SAME");
                n.And(800, 340, "end 3", "EndBt", "bit fails");
                n.Not(320, 1080, "!BR", "BR");
                n.Gate(GateKind.Nand, 320, 1160, "no more", "Dec", "D");
                n.And(800, 420, "end 4", "Do", "!BR", "no more");
                n.Or(960, 240, "END", "End", "end 1", "end 2", "end 3", "end 4", "ONE");
                n.Not(320, 800, "!COUT", "COUT");
                n.And(800, 540, "SKIP", "SkipNc", "!COUT");
                n.Not(320, 1300, "!WAKE", "WAKE");
                n.And(480, 1240, "waiting", "Wait", "!WAKE");
                n.Or(800, 640, "HOLD", "waiting", "Stop");
                n.Out(1120, 280, "END", "SKIP", "HOLD", "SAME");
            });
            Interrupts = Make(39, "Interrupts", "IRQ counts as long as it is on and the I flag is off, NMI once each time it goes on. TAKE puts BRK in place of the next instruction. RUN is off from a reset until the program starts.", n =>
            {
                n.In("IRQ", "NMI", "RES", "I", "FETCH", "END", "D*8", "CLK");
                n.Not(160, 160, "!RES", "RES");
                n.Not(160, 240, "!I", "I");
                n.Chip(basics.FlipFlop, 320, 0, "IRQ was on", "D=IRQ,CLR=,Q=irq");
                n.Chip(basics.FlipFlop, 320, 160, "NMI was on", "D=NMI,CLR=,Q=nmi");
                n.And(520, 0, "irq now", "irq", "!I");
                n.Not(520, 200, "!nmi", "nmi");
                n.And(640, 160, "goes on", "NMI", "!nmi");
                n.Not(640, 320, "!SYNC", "SYNC");
                n.And(780, 260, "still", "asked", "!SYNC");
                n.Or(920, 180, "ask", "goes on", "still");
                n.And(1060, 200, "ask on", "ask", "!RES");
                n.Chip(basics.FlipFlop, 1200, 200, "NMI asked for", "D=ask on,CLR=,Q=asked");
                n.Or(1420, 0, "TAKE", "irq now", "asked");
                n.Or(1060, 60, "WAKE", "IRQ", "ask");

                n.And(320, 420, "SYNC", "FETCH", "RUN");
                n.Or(320, 520, "going", "RUN", "END");
                n.And(460, 520, "run", "going", "!RES");
                n.Chip(basics.FlipFlop, 600, 480, "Running", "D=run,CLR=,Q=RUN");
                n.Or(820, 420, "load", "SYNC", "RES");
                n.And(820, 500, "take", "TAKE", "!RES");
                n.And(820, 580, "take nmi", "asked", "!RES");
                n.Chip(basics.MemoryBit, 980, 420, "Interrupt", "D=take,LD=load,CLR=,Q=INT");
                n.Chip(basics.MemoryBit, 980, 580, "It is an NMI", "D=take nmi,LD=load,CLR=,Q=NMIK");

                // The instructions that take one cycle: they do nothing, and end in ...011, except for WAI and STP.
                n.Not(320, 700, "!D2", "D2");
                n.Not(320, 760, "!D5", "D5");
                n.Not(600, 640, "!TAKE", "TAKE");
                n.Gate(GateKind.Nand, 460, 780, "not a halt", "D3", "!D5", "D6", "D7");
                n.And(760, 700, "ONE", "SYNC", "!TAKE", "D0", "D1", "!D2", "not a halt");
                n.Out(1560, 0, "TAKE", "WAKE", "SYNC", "RUN", "INT", "NMIK", "ONE");
            });

            var operation = Make(40, "What To Do", "The operation of each instruction, for the step where it is done. Each AND recognises a group of instructions by some of their bits, and each OR collects the groups that need its line.",
                n => Decoder(n, Decoders6502.Operation, 0));
            var steps = Make(41, "Which Step", "The steps of each instruction. Like What To Do, but the ANDs look at the number of the step too.", n => Decoder(n, Decoders6502.Steps, 3));
            Control = Make(42, "Control 6502", "Switches on the lines for this step of this instruction. What To Do counts only in the step for it, when Do is on.", n =>
            {
                n.In("I*8", "T*3");
                string Mapped(string prefix, ChipDefinition chip) => string.Join(',', chip.OutputNames.Select(o => $"{o}={prefix}{o}"));
                n.Chip(operation, 240, 0, "", Mapped("o.", operation));
                n.Chip(steps, 240, 900, "", Mapped("s.", steps));
                double y = 0;
                var lines = Enum.GetNames<Line>().Where(l => operation.OutputNames.Contains(l) || steps.OutputNames.Contains(l)).ToList();
                foreach (var line in lines)
                {
                    bool both = operation.OutputNames.Contains(line) && steps.OutputNames.Contains(line);
                    if (operation.OutputNames.Contains(line)) n.And(560, y, both ? $"d.{line}" : line, $"o.{line}", "s.Do");
                    else n.Name(line, n[$"s.{line}"]);
                    if (both) n.Or(700, y, line, $"d.{line}", $"s.{line}");
                    if (operation.OutputNames.Contains(line)) y += 60;
                }
                for (int i = 0; i < lines.Count; i++) n.Out(900 + 120 * (i % 2), 60 * (i / 2), lines[i]);
            });

            Address = Make(43, "Address", "Puts an address on the bus: the program counter P, the one after it N, the address register HL, the top of the stack S in page 1, or the place where the address to start from is kept (AdVec).", n =>
            {
                n.In("PL*8", "PH*8", "NL*8", "NH*8", "L*8", "H*8", "S*8", "AdPc", "AdNext", "AdHl", "AdSp", "AdVec", "AdVec1", "Ad7F", "FETCH", "RUN", "NMIK");
                n.Or(200, 1760, "pc", "AdPc", "FETCH");
                n.Not(200, 2360, "!NMIK", "NMIK");
                n.And(200, 2200, "vector 1", "AdVec", "RUN");
                n.And(340, 2300, "vector 2", "AdVec", "!NMIK");
                for (int i = 0; i < 16; i++)
                {
                    double y = 220 * i;
                    string half = i < 8 ? "L" : "H";
                    int k = i % 8;
                    n.And(560, y, $"p{i}", $"P{half}{k}", "pc");
                    n.And(560, y + 50, $"n{i}", $"N{half}{k}", "AdNext");
                    n.And(560, y + 100, $"a{i}", $"{half}{k}", "AdHl");
                    List<string> from = [$"p{i}", $"n{i}", $"a{i}"];
                    if (i < 8)
                    {
                        n.And(560, y + 150, $"s{i}", $"S{k}", "AdSp");
                        from.Add($"s{i}");
                    }
                    if (i == 8) from.Add("AdSp");
                    if (i < 7) from.Add("Ad7F");
                    from.Add(i switch { 0 => "AdVec1", 1 => "vector 1", 2 => "vector 2", _ => "AdVec" });
                    n.Or(760, y + 40, $"AB{i}", [.. from]);
                }
                for (int i = 0; i < 16; i++) n.Out(960, 1200 + 60 * i, $"AB{i}");
            });

            Cpu = Make(44, "6502", "The whole processor: a 65C02 made of nothing but gates. AB is the address bus, D the data coming in and DO the data going out while WR is on. Give it a clock, memory, and a program.", n =>
            {
                n.In("D*8", "CLK", "RES", "IRQ", "NMI");
                Lay(n, 240, 0);
                for (int i = 0; i < 16; i++) n.Out(4100, 60 * i, $"AB{i}");
                n.Out(4100, 1000, "DO*8", "WR", "SYNC", "VP", "ML");
            });
        }

        // ---- With fewer pins, for Tiny Tapeout ------------------------------------------------

        private ChipDefinition? tinyCpu;

        /// <summary>The processor behind shared pins. Made when it is first asked for, so that other projects do not carry it along.</summary>
        public ChipDefinition TinyCpu => tinyCpu ??= MakeTinyCpu();

        private ChipDefinition MakeTinyCpu()
        {
            var turns = Make(45, "Turns", "Shares the pins out: every four ticks of CLK are one step of the processor. LOW, HIGH and DATA say what is on the pins, LO, HI and WRITE when to take it. " +
                "STEP is the clock of the processor.", n =>
            {
                n.In("CLK", "WR");
                n.Not(160, 0, "!CLK", "CLK");
                // Counts 00, 10, 11, 01: only one of the two changes at a time, so no gate behind them sees anything in between.
                n.Chip(basics.FlipFlop, 320, 120, "", "D=!b,CLR=,Q=a");
                n.Chip(basics.FlipFlop, 320, 260, "", "D=a,CLR=,Q=b");
                n.Not(500, 120, "!a", "a");
                n.Not(500, 260, "!b", "b");
                n.And(640, 40, "LOW", "!a", "!b");
                n.And(640, 120, "HIGH", "a", "!b");
                n.And(640, 200, "third", "a", "b", "WR");
                n.And(640, 300, "last", "!a", "b");
                n.Not(500, 420, "!WR", "WR");
                n.And(640, 400, "READ", "b", "!WR");
                n.And(640, 480, "DATA", "b", "WR");
                // These change when CLK goes off, halfway through a turn: what is on the pins came half a tick before, and stays half a tick after.
                n.Chip(basics.FlipFlop, 820, 0, "", "D=LOW,CLK=!CLK,CLR=,Q=LO");
                n.Chip(basics.FlipFlop, 820, 140, "", "D=HIGH,CLK=!CLK,CLR=,Q=HI");
                n.Chip(basics.FlipFlop, 820, 280, "", "D=third,CLK=!CLK,CLR=,Q=WRITE");
                n.Chip(basics.FlipFlop, 820, 420, "", "D=last,CLK=!CLK,CLR=,Q=go");
                n.And(1000, 440, "STEP", "CLK", "go");
                n.Name("PHI2", n["b"]);
                n.Out(1160, 0, "LOW", "HIGH", "DATA", "LO", "HI", "READ", "WRITE", "PHI2", "STEP");
            });
            return Make(46, "Tiny 6502", "A 65C02 with few enough pins for Tiny Tapeout. Every step takes four ticks of CLK. First OUT has the low half of the address: take it when LO goes on. " +
                "Then the high half, for HI. In the last two ticks, a byte is read from D while READ is on, or OUT has a byte to write, for when WRITE goes on. " +
                "SYNC is on while it reads an instruction. PHI2 is on in the second half of a step, as on a real 6502.", n =>
            {
                n.In("D*8", "CLK", "IRQ", "NMI");
                n.Chip(turns, 240, 420, "Whose turn is it?");
                n.Chip(Cpu, 520, 0, "Processor", "CLK=STEP,RES=,VP=,ML=");
                for (int i = 0; i < 8; i++)
                {
                    n.And(860, 200 * i, $"l{i}", $"AB{i}", "LOW");
                    n.And(860, 200 * i + 60, $"h{i}", $"AB{i + 8}", "HIGH");
                    n.And(860, 200 * i + 120, $"d{i}", $"DO{i}", "DATA");
                    n.Or(1020, 200 * i + 50, $"OUT{i}", $"l{i}", $"h{i}", $"d{i}");
                }
                n.Out(1200, 400, "OUT*8", "LO", "HI", "READ", "WRITE", "SYNC", "PHI2");
            });
        }

        /// <summary>The parts of the processor, in place. They need "D0" to "D7", "CLK", "RES", "IRQ" and "NMI", and give "AB0" to "AB15", "DO0" to "DO7", "WR", "SYNC", "VP" and "ML".</summary>
        public void Lay(Net n, double x, double y)
        {
            n.Chip(Interrupts, x, y + 700, "Interrupts and reset");
            n.Chip(InstructionRegister, x, y + 1140, "Instruction");
            n.Chip(StepCounter, x + 420, y + 700, "Step");
            n.Chip(LastStep, x + 420, y + 980, "Is this the last step?");
            n.Chip(Control, x + 900, y, "What to do now");

            n.Chip(ProgramCounter, x + 1500, y, "Where in the program", "PclR=pclr,PcInc=pcinc");
            n.Chip(AddressRegister, x + 1500, y + 820, "Where the data is");
            n.Chip(StackPointer, x + 1500, y + 1420, "Top of the stack");
            n.Chip(basics.Register, x + 2000, y, "A", "D=R,LD=AR,CLR=,Q=A");
            n.Chip(basics.Register, x + 2000, y + 340, "X", "D=R,LD=XR,CLR=,Q=X");
            n.Chip(basics.Register, x + 2000, y + 680, "Y", "D=R,LD=YR,CLR=,Q=Y");
            n.Chip(Buffer, x + 2000, y + 1020, "In between");
            n.Chip(Flags, x + 2000, y + 1520, "Flags");
            n.Chip(LeftInput, x + 2520, y, "Left number");
            n.Chip(RightInput, x + 2520, y + 1360, "Right number");
            n.Chip(Alu, x + 3000, y + 820, "Arithmetic and logic");
            n.Chip(basics.FlipFlop, x + 3460, y + 1560, "Carry of the last step", "D=COUT,CLR=,Q=K");
            n.Chip(Address, x + 3460, y, "Address");

            // What still depends on more than the instruction and the step.
            n.Not(x + 420, y + 1700, "!INT", "INT");
            n.Not(x + 420, y + 1780, "!TAKE", "TAKE");
            n.And(x + 580, y + 1700, "next byte", "PcInc", "!INT", "RUN");
            n.And(x + 580, y + 1780, "after fetch", "SYNC", "!TAKE");
            n.Or(x + 740, y + 1740, "pcinc", "next byte", "after fetch");
            n.And(x + 580, y + 1880, "stay", "PclRx", "SAME");
            n.Or(x + 740, y + 1860, "pclr", "PclR", "stay");
            n.Or(x + 580, y + 1960, "store", "Write", "St");
            n.And(x + 740, y + 1960, "WR", "store", "RUN");
            n.Name("VP", n["AdVec"]);
            n.Name("ML", n["Lock"]);
            for (int i = 0; i < 8; i++) n.Name($"ABH{i}", n[$"AB{i + 8}"]);
            for (int i = 0; i < 8; i++) n.Name($"DO{i}", n[$"R{i}"]);
        }

        /// <summary>A decoder: NOTs for the bits of the instruction and the step, ANDs in columns, and an OR for each line.</summary>
        private static void Decoder(Net n, string table, int stepBits)
        {
            if (stepBits > 0) n.In("I*8", $"T*{stepBits}");
            else n.In("I*8");
            string[] bits = [.. Enumerable.Range(0, stepBits).Reverse().Select(i => $"T{i}"), .. Enumerable.Range(0, 8).Reverse().Select(i => $"I{i}")];
            for (int i = 0; i < bits.Length; i++) n.Not(140, 60 * i, "!" + bits[i], bits[i]);

            const double bottom = 2400;
            double x = 360, y = 0;
            void Place(int inputs, Action<double, double> place)
            {
                double height = 20 * Math.Max(2, inputs) + 10;
                if (y + height > bottom) (x, y) = (x + 160, 0);
                place(x, y);
                y += height;
            }

            var lines = new SortedDictionary<Line, List<string>>();
            foreach (var row in table.Split('\n', StringSplitOptions.TrimEntries))
            {
                var words = row.Split(' ');
                string term = words[0];
                string[] inputs = [.. term.Select((c, i) => c switch { '0' => "!" + bits[i], '1' => bits[i], _ => "" }).Where(s => s.Length > 0)];
                if (inputs.Length == 1) term = inputs[0];
                else if (inputs.Length <= Gate.MaxInputs) Place(inputs.Length, (gx, gy) => n.And(gx, gy, term, inputs));
                else
                {
                    Place(4, (gx, gy) => n.And(gx, gy, term + " first", inputs[..4]));
                    Place(inputs.Length - 3, (gx, gy) => n.And(gx, gy, term, [term + " first", .. inputs[4..]]));
                }
                foreach (var name in words[1..])
                {
                    var line = Enum.Parse<Line>(name);
                    if (!lines.TryGetValue(line, out var terms)) lines[line] = terms = [];
                    terms.Add(term);
                }
            }

            (x, y) = (x + 260, 0);
            foreach (var (line, terms) in lines)
            {
                var names = terms;
                for (int level = 0; names.Count > Gate.MaxInputs; level++)
                {
                    var next = new List<string>();
                    foreach (var group in names.Chunk(Gate.MaxInputs))
                    {
                        if (group.Length == 1) next.Add(group[0]);
                        else
                        {
                            string name = $"{line} {level}.{next.Count}";
                            Place(group.Length, (gx, gy) => n.Or(gx, gy, name, group));
                            next.Add(name);
                        }
                    }
                    names = next;
                }
                if (names.Count == 1) n.Name(line.ToString(), n[names[0]]);
                else Place(names.Count, (gx, gy) => n.Or(gx, gy, line.ToString(), [.. names]));
            }
            int number = 0;
            foreach (var line in lines.Keys) n.Out(x + 260, 60 * number++, line.ToString());
        }

        public ChipDefinition ProgramCounter { get; }
        public ChipDefinition StackPointer { get; }
        public ChipDefinition Buffer { get; }
        public ChipDefinition AddressRegister { get; }
        public ChipDefinition InstructionRegister { get; }
        public ChipDefinition LeftInput { get; }
        public ChipDefinition RightInput { get; }
        public ChipDefinition Alu { get; }
        public ChipDefinition Flags { get; }
        public ChipDefinition StepCounter { get; }
        public ChipDefinition LastStep { get; }
        public ChipDefinition Interrupts { get; }
        public ChipDefinition Control { get; }
        public ChipDefinition Address { get; }
        public ChipDefinition Cpu { get; }
        public ChipDefinition Register => basics.Register;
        public ChipDefinition Choose8 => basics.Choose8;
        public ChipSet All => box.Chips;
    }

    // ---- The computer -----------------------------------------------------------------------

    private const string Origin6502 = """
        low  = $0200     ; the two digits on the right
        high = $0201     ; the two on the left

                .org $ff00

        """;

    /// <summary>
    /// The 6502 with memory: RAM in pages 00 (data) and 01 (the stack), the output at 0200 and 0201, and the program in
    /// page FF. Only four of the address lines are looked at to tell them apart, so each shows up in other places too.
    /// </summary>
    /// <param name="open">Whether the parts of the processor are laid out, with displays, or in one chip.</param>
    /// <param name="button">What the button for an interrupt (NMI) is called, if there is one.</param>
    private static Net Computer6502(string program, double frequency, bool open, int digits, string shows, string? button)
    {
        var chips = new Chips6502();
        var b = chips.NewBuilder();
        var n = new Net(b);
        double x = open ? 4500 : 900, gatesX = open ? x - 300 : 300, gatesY = open ? 1100 : 760;

        n.Name("CLK", b.At(new ClockSource { Frequency = frequency }, 0, 0, "Clock").Outputs[0]);
        n.Name("RES", b.At(new PushButton(), 0, 100, "Reset").Outputs[0]);
        if (button is not null) n.Name("NMI", b.At(new PushButton(), 0, 200, button).Outputs[0]);
        if (open)
        {
            n.Name("IRQ", b.At(new ToggleSwitch(), 0, 300, "IRQ").Outputs[0]);
            chips.Lay(n, 240, 0);
            Readouts(n);
        }
        else n.Chip(chips.Cpu, 300, 0, "Processor", button is null ? "IRQ=,NMI=" : "IRQ=");

        MemoryAndDisplay(n, chips, x, gatesX, gatesY, program, digits, shows, tiny: false);
        return n;
    }

    /// <summary>The same around the Tiny 6502: two registers put the address together again.</summary>
    private static Net TinyComputer6502(string program, double frequency, int digits, string shows, string button)
    {
        var chips = new Chips6502();
        var processor = chips.TinyCpu; // before the builder, which takes the chips there are
        var b = chips.NewBuilder();
        var n = new Net(b);
        n.Name("CLK", b.At(new ClockSource { Frequency = frequency }, 0, 0, "Clock").Outputs[0]);
        n.Name("NMI", b.At(new PushButton(), 0, 100, button).Outputs[0]);
        n.Chip(processor, 300, 0, "Processor", "IRQ=,SYNC=,PHI2=,READ=");
        n.Name("one", b.At(new Constant(), 480, 400, "Always").Outputs[0]);
        n.Chip(chips.Register, 640, 0, "Low half", "D=OUT,LD=one,CLK=LO,CLR=,Q=AB");
        n.Chip(chips.Register, 640, 360, "High half", $"D=OUT,LD=one,CLK=HI,CLR=,{string.Join(',', Enumerable.Range(0, 8).Select(i => $"Q{i}=AB{i + 8}"))}");
        MemoryAndDisplay(n, chips, 1300, 700, 760, program, digits, shows, tiny: true);
        return n;
    }

    /// <summary>The rest of the computer. With the Tiny 6502, bytes are written when WRITE goes on, and come from the pins the address came from.</summary>
    private static void MemoryAndDisplay(Net n, Chips6502 chips, double x, double gatesX, double gatesY, string program, int digits, string shows, bool tiny)
    {
        var b = n.Builder;
        string[] write = tiny ? [] : ["WR"];
        string written = tiny ? "D=OUT,CLK=WRITE" : "D=DO", cleared = tiny ? "" : "RES";

        // Which part an address is in.
        n.Not(gatesX, gatesY, "!A15", "AB15");
        n.Not(gatesX, gatesY + 80, "!A9", "AB9");
        n.Not(gatesX, gatesY + 160, "!A8", "AB8");
        n.And(gatesX + 180, gatesY, "WE0", [.. write, "!A15", "!A9", "!A8"]);
        n.And(gatesX + 180, gatesY + 100, "WE1", [.. write, "!A15", "!A9", "AB8"]);
        if (digits > 2)
        {
            n.Not(gatesX, gatesY + 240, "!A0", "AB0");
            n.And(gatesX + 180, gatesY + 200, "WL", [.. write, "!A15", "AB9", "!A0"]);
            n.And(gatesX + 180, gatesY + 300, "WH", [.. write, "!A15", "AB9", "AB0"]);
        }
        else n.And(gatesX + 180, gatesY + 200, "WL", [.. write, "!A15", "AB9"]);

        n.Part(b.At(new Rom256x8 { Contents = RomFor6502(program) }, x, 0, "Page FF: the program"), "A=AB,Q=rom");
        n.Part(b.At(new Ram256x8(), x, 320, "Page 00: data"), $"A=AB,{written},WE=WE0,Q=ram");
        n.Part(b.At(new Ram256x8(), x, 800, "Page 01: the stack"), $"A=AB,{written},WE=WE1,Q=stack");
        n.Chip(chips.Choose8, x + 340, 560, "Data or stack?", "A=ram,B=stack,S=AB8,Y=mem");
        n.Chip(chips.Choose8, x + 600, 280, "Memory or program?", "A=mem,B=rom,S=AB15,Y=D");

        if (digits > 2)
        {
            n.Chip(chips.Register, x + 860, 640, "Address 0201", $"{written},LD=WH,CLR={cleared},Q=high");
            n.Chip(chips.Register, x + 860, 980, "Address 0200", $"{written},LD=WL,CLR={cleared},Q=low");
            n.Part(Hex(b, x + 1100, 340, 8, shows), "D=high");
            n.Part(Hex(b, x + 1280, 340, 8, ""), "D=low");
        }
        else
        {
            n.Chip(chips.Register, x + 860, 640, "Address 0200", $"{written},LD=WL,CLR={cleared},Q=low");
            n.Part(Hex(b, x + 1100, 340, 4, shows), "D=low");
        }
    }

    /// <summary>A row of displays above the open processor, and a light for each flag.</summary>
    private static void Readouts(Net n)
    {
        const double y = -420;
        void Show(double x, string label, string pins, int bits = 8, string color = "Yellow") => n.Part(Hex(n.Builder, x, y, bits, label, color), $"D={pins}");
        Show(240, "Instruction", "I");
        Show(660, "Step", "T", 3);
        Show(1660, "Program", "PH");
        Show(1840, "counter", "PL");
        Show(2240, "A", "A");
        Show(2440, "X", "X");
        Show(2640, "Y", "Y");
        Show(2840, "S", "S");
        Show(3240, "Result", "R");
        Show(3600, "Address", "ABH", color: "Blue");
        Show(3780, "bus", "AB", color: "Blue");
        Show(4060, "Data in", "D", color: "Blue");
        string[] flags = ["N", "V", "D", "I", "Z", "C"];
        for (int i = 0; i < flags.Length; i++) n.Part(n.Builder.At(new Led { Color = "Yellow" }, 2400, 1780 + 70 * i, flags[i]), $"A={flags[i]}");
    }

    /// <summary>Hexadecimal digits, with the wires along the bottom.</summary>
    private static NumberDisplay Hex(Builder b, double x, double y, int bits, string label, string color = "Red")
    {
        var display = Number(b, x, y, bits, label);
        display.SetProperty("Base", NumberDisplay.Hexadecimal);
        display.SetProperty("InputSide", nameof(PinSide.Bottom));
        display.Color = color;
        return display;
    }

    /// <summary>The last page of a program in 6502 assembly as the contents of a ROM, with the source as comments.</summary>
    private static string RomFor6502(string source)
    {
        var program = AssembledProgram.Assemble(source);
        if (!program.IsValid) throw new ArgumentException(program.Errors[0].ToString());
        var lines = source.Split('\n');
        return string.Join('\n', program.Listing.Select(l =>
            $"{l.Address & 255:X2}: {string.Join(' ', l.Bytes.Select(v => v.ToString("X2", CultureInfo.InvariantCulture))),-8}  ; {lines[l.Line - 1].Trim()}"));
    }

    private const string Fibonacci6502 = Origin6502 + """
        this = $00       ; this number: two digits here, and two in 01
        next = $02       ; the next one, in 02 and 03

        reset:  ldx #$ff
                txs          ; the stack starts at the top
                sed          ; count in tens
        start:  stz this
                stz this+1
                stz next+1
                lda #$01
                sta next
        loop:   jsr show
                clc
                lda this     ; add the two on the right
                adc next
                tax
                lda this+1   ; then the two on the left
                adc next+1
                bcs last     ; more than 9999
                ldy next
                sty this
                ldy next+1
                sty this+1
                stx next
                sta next+1
                bra loop
        last:   lda next     ; show the last one, and start again
                sta this
                lda next+1
                sta this+1
                jsr show
                bra start

        show:   lda this
                sta low
                lda this+1
                sta high
                rts

                .org $fffa   ; where the processor looks for the address of:
                .word reset    ; the code for an NMI
                .word reset    ; the start
                .word reset    ; the code for an IRQ
        """;

    private const string Primes6502 = Origin6502 + """
        number  = $00    ; the number to try
        divisor = $01    ; what to divide it by
        digits  = $02    ; the number again, counted in tens

        reset:  ldx #$ff
                txs          ; the stack starts at the top
        start:  lda #$02
                sta number
                sta digits
                stz digits+1
        try:    jsr prime
                bcc after    ; the carry says whether it is
                lda digits
                sta low
                lda digits+1
                sta high
        after:  sed          ; one more, in tens
                clc
                lda digits
                adc #$01
                sta digits
                lda digits+1
                adc #$00
                sta digits+1
                cld
                inc number   ; and in binary
                bne try
                bra start    ; past 255

        prime:  lda #$02
                sta divisor
        divide: ldy #$00     ; how many times it goes
                lda number
                sec
        take:   sbc divisor
                beq exact
                iny
                bcs take
                cpy divisor  ; fewer times than the divisor:
                bcc yes      ; a larger one won't do either
                inc divisor
                bra divide
        exact:  cpy #$00     ; the first time: it is the number itself
                beq yes
                clc
                rts
        yes:    sec
                rts

                .org $fffa   ; where the processor looks for the address of:
                .word reset    ; the code for an NMI
                .word reset    ; the start
                .word reset    ; the code for an IRQ
        """;

    private const string Dice6502 = Origin6502 + """
        die = $00        ; one to six, always changing

        reset:  ldx #$ff
                txs          ; the stack starts at the top
        roll:   ldx #$06
        turn:   stx die
                dex
                bne turn
                bra roll     ; round and round

        press:  pha          ; the button: keep A for the program
                lda die
                sta low
                pla
                rti          ; carry on where it was

                .org $fffa   ; where the processor looks for the address of:
                .word press    ; the code for an NMI
                .word reset    ; the start
                .word reset    ; the code for an IRQ
        """;

    /// <summary>A title, and below the machine the notes, in columns.</summary>
    private static Circuit Explain(Net n, double titleY, double notesY, int size, string title, params string[][] columns)
    {
        n.Join();
        var b = n.Builder;
        b.Note(0, titleY, title, 2 * size);
        double x = 0;
        foreach (var column in columns)
        {
            double y = notesY, right = x;
            foreach (var text in column)
            {
                var note = b.Note(x, y, Wrap(text, 56), size);
                y += note.Height + 20;
                right = Math.Max(right, x + note.Width);
            }
            x = Math.Ceiling(right / 20) * 20 + 40;
        }
        return b.Circuit;
    }

    private const string EditingTheRom = "Select the program and look at its Contents on the right: the address, the bytes, and what they mean after the semicolon. ";

    private static Circuit Open6502() => Explain(Computer6502(Fibonacci6502, 20, true, 4, "Fibonacci", "NMI"), -620, 2640, 28,
        "A 6502 processor, built from 2286 gates",
        [
            "WHAT IT IS\nThe 6502 came out in 1975, and was in the Apple II and, with small changes, in the Commodore 64 and the Nintendo Entertainment System. " +
            "This is the 65C02, a later version, with all of its instructions. Each takes as many ticks here as in the real one.",
            "The first was drawn by hand, with about 3,500 transistors. Drawing with transistors saves a lot over whole gates.",
        ],
        [
            "HOW IT WORKS\nEvery tick of the clock is one step. In each:\n\n" +
            "An address goes out, and a byte comes in from the memory there, or goes out to it.\n\n" +
            "Two numbers go into the ALU, and an answer comes out. Often it only passes a number on.\n\n" +
            "At the tick, the registers that are told to take a number take it.\n\n" +
            "What to do now looks at the instruction and the number of the step, and tells every part what to do.",
            "Press F5 to stop the clock, and F10 for one tick at a time.",
        ],
        [
            "FOLLOW ONE INSTRUCTION\nA5 00 is LDA 00: load A from address 0000. It has three steps.\n\n" +
            "Step 0. The program counter is on the address bus. A5 comes in, and goes to the instruction register.\n\n" +
            "Step 1. The next byte, 00, comes in. It is where the data is.\n\n" +
            "Step 2. That address goes out: 0000. The byte there comes in, goes through the ALU as it is, and into A.\n\n" +
            "Then step 0 of the next one. Others take two to eight steps, and a few that do nothing only one.",
        ],
        [
            "THIS PROGRAM\nEvery number is the sum of the two before it: 0, 1, 1, 2, 3, 5, 8... After sed the 6502 counts in tens, so the display shows ordinary numbers. " +
            "The last is 6765: the next one has five digits, and it starts again.",
            "TRY THIS\n" + EditingTheRom + "One line says A9 01: the second number to start from is 1. Make it A9 03.\n\n" +
            "Press NMI: the processor stops what it is doing, and goes where the program says. This one says: to the beginning.\n\n" +
            "The IRQ switch asks the same, but the I flag is on, and that means no.",
        ],
        [
            "LOOK INSIDE\nDouble-click What to do now, and then What To Do in it. Each AND knows a group of instructions by some of their bits. Each OR gathers the groups that need " +
            "its line. The real one works in the same way.",
            "In the ALU, one chip puts the digits right after decimal arithmetic, and another does the logic and shifting. Every register is made of flip-flops, and those of NANDs.",
        ]);

    private static readonly string TheComputer = "THE COMPUTER\nAn address has four digits, and the first two are the page.\n\n" +
        "Page 00   the data of the program\n" +
        "Page 01   the stack: where to go back to, and other things to keep for a while\n" +
        "Page 02   the display. Writing there shows the number\n" +
        "Page FF   the program\n\n" +
        "The gates below the processor look at the address, and tell the right part to take the byte.";

    private const string InTheChip = "LOOK INSIDE\nThe processor is a chip of 2286 gates. Double-click it, and go on down. The Fibonacci example has the same one laid open, with displays on its registers.";

    private static Circuit Primes6502Computer() => Explain(Computer6502(Primes6502, 1000, false, 4, "Prime", null), -180, 1360, 16,
        "A computer with a 6502 made of gates",
        [TheComputer],
        [
            "THIS PROGRAM\nIt divides each number by 2, 3, 4 and so on, by subtracting over and over. When the answer gets smaller than what it divides by, it can stop: nothing will divide it any more. " +
            "Then it is a prime, and is shown.\n\nIt keeps the number twice: in binary to divide, and in tens to show. After 251 it starts again.",
        ],
        [
            "TRY THIS\n" + EditingTheRom + "One line says A9 02: the number to start from. Make it A9 07.\n\n" +
            "The clock asks for a thousand ticks a second, which may be more than your computer can manage: it has to work out more than two thousand gates at every tick. The real one did a million a second.",
        ],
        [InTheChip]);

    private static Circuit Dice6502Computer() => Explain(Computer6502(Dice6502, 500, false, 1, "Dice", "Throw"), -180, 1360, 16,
        "Dice, with a 6502 made of gates",
        [
            "THIS PROGRAM\nThe processor does nothing but count from 6 to 1, over and over, much too fast to follow. Press Throw to see where it was.",
            "INTERRUPTS\nThe program never looks at the button. The button is wired to NMI, and interrupts the processor: it finishes its instruction, puts away where it was on the stack, " +
            "and goes to the address kept at FFFA. The code there shows the number. Its last instruction, rti, goes back to counting as if nothing had happened.",
        ],
        [TheComputer],
        [
            "TRY THIS\n" + EditingTheRom + "One line says A2 06: count from 6. Make it A2 09, for a die with nine sides.",
        ],
        [InTheChip]);

    private static Circuit Tiny6502Computer() => Explain(TinyComputer6502(Fibonacci6502, 400, 4, "Fibonacci", "NMI"), -180, 1360, 16,
        "A 6502 for a chip of your own",
        [
            "WHAT IT IS FOR\nTiny Tapeout puts the designs of hundreds of people together on one chip, and has it made. Each design gets 8 pins in, 8 out, and 8 that can be either. " +
            "The 6502 needs 16 for the address alone, so this one takes turns.",
            "TO SEND IT IN\nDouble-click the processor to open it, and choose File > Export Verilog. The button Tiny Tapeout makes the files they ask for.",
        ],
        [
            "TAKING TURNS\nEvery step of the processor takes four ticks of the clock:\n\n" +
            "1. OUT has the low half of the address. LO goes on, and the register Low half takes it.\n\n" +
            "2. OUT has the high half. HI goes on, for the other register.\n\n" +
            "3 and 4. The byte comes in, or OUT has the byte to write. WRITE goes on, and the memory takes it.",
            "Press F5 to stop the clock, and F10 for one tick at a time.",
        ],
        [
            "HALFWAY\nLO, HI and WRITE go on halfway through a tick. The byte has been on the pins for half a tick by then, and stays for another half. " +
            "Real chips need that: a byte that changes just as it is taken may be taken wrong.",
            "The rest is the same computer as in Prime Numbers, with the program that counts Fibonacci numbers.",
        ],
        [
            "LOOK INSIDE\nIn the processor is the 6502 of the other examples, unchanged. Whose turn is it? counts the four ticks, and lets every fourth tick through to its clock. " +
            "The gates on the right put the right byte on OUT.",
        ]);

    /// <summary>The inside of the Tiny 6502, for the tests.</summary>
    internal static Circuit Tiny6502()
    {
        var chips = new Chips6502();
        var processor = chips.TinyCpu;
        return processor.ToCircuit(chips.All);
    }

    /// <summary>The inside of the 6502 chip, for the tests: its switches are the chip's inputs.</summary>
    internal static (Circuit Inside, ChipDefinition Chip, ChipSet Chips) Processor6502()
    {
        var chips = new Chips6502();
        return (chips.Cpu.ToCircuit(chips.All), chips.Cpu, chips.All);
    }
}
