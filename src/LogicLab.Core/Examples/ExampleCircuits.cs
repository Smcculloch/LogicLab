using LogicLab.Core.Components;
using LogicLab.Core.Model;

namespace LogicLab.Core.Examples;

/// <summary>
/// A ready-made circuit. Examples with a <paramref name="Folder"/> belong together, and are
/// listed by <see cref="ShortName"/>.
/// </summary>
public sealed record Example(string Name, string Category, string Description, Func<Circuit> Build, string? Folder = null)
{
    /// <summary>The name inside its folder: "Ben Eater: D Latch" is "D Latch" in the Ben Eater folder.</summary>
    public string ShortName => Folder is not null && Name.IndexOf(": ", StringComparison.Ordinal) is var colon and >= 0
        ? Name[(colon + 2)..]
        : Name;

    /// <summary>Whether this is a lesson of one of the courses.</summary>
    public bool IsLesson => Category == ExampleCircuits.Tutorials;

    /// <summary>For a lesson: whether its exercise is solved. See <see cref="ExampleCircuits.PrepareCheck"/>.</summary>
    internal Func<Attempt, string>? Check { get; init; }
}

/// <summary>Ready-made circuits for the Library, which shows them on its <see cref="Shelves"/>.</summary>
public static partial class ExampleCircuits
{
    public const string BasicGates = "Basic Gates";
    public const string Combinational = "Combinational Circuits";
    public const string Sequential = "Memory & Counting";
    public const string UsingChips = "Using Chips";
    public const string Breadboard = "Breadboard Electronics";
    public const string BreadboardProjects = "Breadboard Projects";

    // Folders inside Breadboard Projects.
    public const string KitFolder = "HT46R47 Kit";
    public const string ChipsFolder = "Logic Chips";
    public const string BenEaterFolder = "Ben Eater's First Videos";
    public const string EightBitFolder = "Ben Eater's 8-Bit Computer";
    public const string GatesFolder = "Transistors vs Chip";
    public const string ComputerFolder = "6502 Computer";
    public const string NeuronFolder = "Neural Networks";

    public static IReadOnlyList<Example> All { get; } =
    [
        .. Courses.SelectMany(c => c.Examples),

        new("Logic Gates Tour", BasicGates, "Two switches drive every gate type side by side: flip them to see each truth table.", GatesTour),
        new("NAND Is Universal", BasicGates, "NOT, AND and OR built using nothing but NAND gates.", NandUniversal),
        new("Majority Vote", BasicGates, "The LED lights when at least two of three switches are on.", MajorityVote),

        new("Half Adder", Combinational, "Adds two bits with an XOR and an AND gate.", HalfAdder),
        new("Full Adder", Combinational, "Adds three bits: two XOR, two AND and an OR gate.", FullAdder),
        new("2-bit Adder", Combinational, "Adds two 2-bit numbers: a half adder for bit 0 and a full adder for bit 1.", TwoBitAdder),
        new("4-bit Ripple-Carry Adder", Combinational, "Four full adders chained carry-to-carry, with the sum shown as a hex digit and in decimal.", RippleCarryAdder),
        new("1-bit Comparator", Combinational, "Tells whether A is greater than, equal to, or less than B.", Comparator),
        new("2-to-1 Multiplexer", Combinational, "A select switch chooses which of two inputs reaches the output.", Multiplexer),
        new("2-to-4 Decoder", Combinational, "A 2-bit number lights exactly one of four outputs.", Decoder),

        new("SR Latch (NOR gates)", Sequential, "Two cross-coupled NOR gates remember one bit.", SrLatch),
        new("3-bit Ripple Counter", Sequential, "Three T flip-flops chained together count clock pulses 0-7 in binary.", RippleCounter),

        new("4-bit Adder", UsingChips, "Two DIP switches added by a 4-bit adder chip, shown in hex.", Adder4Demo),
        new("Counter", UsingChips, "A clock drives a 4-bit counter and hex display.", CounterDemo),
        new("Counter on the Oscilloscope", UsingChips, "Four outputs of a counter drawn over time: each changes half as often as the one before.", CounterOnScope),
        new("ALU Playground", UsingChips, "Pick two numbers and an operation for the 4-bit ALU.", AluDemo),
        new("Accumulator", UsingChips, "A register and adder in a loop: each press adds the input to the total, like a tiny CPU.", Accumulator),
        new("ROM Message", UsingChips, "A counter steps through a ROM whose bytes light the segments of a display: it spells HELLO. Select the ROM to type your own.", RomMessage),

        new("8-Bit Processor: Fibonacci", Processor, "A processor built from gates runs a program that adds the last two numbers to get the next. Double-click its chips to go all the way down.", ProcessorFibonacci),
        new("8-Bit Processor: Multiply", Processor, "The same processor multiplies 12 by 13 the way you do on paper, but in binary: shift, and add.", ProcessorMultiply),
        new("8-Bit Processor: Prime Numbers", Processor, "The same processor at a thousand ticks a second, looking for prime numbers by dividing.", ProcessorPrimes),
        new("6502 from Gates: Fibonacci", Processor, "The processor of the first home computers, with all its instructions, made of gates and laid open: watch each part as it runs a program.", Open6502),
        new("6502 from Gates: Prime Numbers", Processor, "The same 6502 as one chip, in a small computer with memory and a display. It looks for prime numbers.", Primes6502Computer),
        new("6502 from Gates: Dice", Processor, "A button interrupts the 6502 while it counts from six to one, over and over: that is the dice.", Dice6502Computer),
        new("6502 from Gates: Tiny Tapeout", Processor, "A 6502 that shares its pins out, so that it fits on a real chip made by Tiny Tapeout, with memory and a display around it.", Tiny6502Computer),

        new("LED and Resistor", Breadboard, "A battery lights two LEDs; the resistor sets how much current (and light) each gets.", LedAndResistor),
        new("Kit Exercise 1: First Circuit", Breadboard, "The HT46R47 kit's first circuit: an LED glows faintly through 100 kΩ, and a button bypasses the resistor (safe: kit LEDs have 1 kΩ built in).", KitFirstCircuit),
        new("Kit Exercise 1: Fixed", Breadboard, "Kit exercise 1 with an ordinary LED, which has no resistor inside: 220 Ω in the button's path keeps a press safe.", KitFirstCircuitFixed),
        new("Transistor Switch", Breadboard, "A small base current through a push button switches a bigger LED current.", TransistorSwitch),
        new("Capacitor Fade-Out", Breadboard, "A capacitor keeps a transistor on for a few seconds after the switch opens, so the LED fades.", CapacitorFade),
        new("Two-Transistor Flasher", Breadboard, "The classic astable multivibrator: two transistors and two capacitors take turns lighting the LEDs.", Flasher),
        new("HT46R47 Light Chaser", Breadboard, "A programmed microcontroller runs eight LEDs; a select resistor on AN0 picks the pattern, like on a kit.", LightChaser),

        new("Kit Exercise 1", BreadboardProjects, "The kit's first circuit, hole for hole on the kit's 270-hole breadboard: a kit LED, 100 kΩ, and a button that bypasses it.", KitFirstCircuitOnBreadboard, KitFolder),
        new("Kit Exercise 1 (Fixed)", BreadboardProjects, "Kit exercise 1 with an ordinary LED: a 220 Ω resistor replaces the B15–B19 jumper, so a press is safe.", KitFirstCircuitOnBreadboardFixed, KitFolder),
        new("Kit Game: Heads or Tails", BreadboardProjects, "The games kit's chip on the breadboard: a red and a green LED flicker until the button stops them on one colour.", KitHeadsOrTails, KitFolder),
        new("Kit Game: Slot Machine", BreadboardProjects, "Four LEDs spin like slot-machine reels until the button stops them; all four off wins.", KitSlotMachine, KitFolder),
        new("Chip: AND Gate", BreadboardProjects, "A 74HC08 logic chip on a breadboard: two buttons and an LED that lights only while both are pressed.", ChipAndGate, ChipsFolder),
        new("Chip: Binary Counter", BreadboardProjects, "A 555 clock ticking a 74LS161 counter: four LEDs count 0 to 15 in binary.", ChipBinaryCounter, ChipsFolder),
        new("Chip: 555 on the Oscilloscope", BreadboardProjects, "The oscilloscope shows what makes a 555 tick: a capacitor filling and emptying between ⅓ and ⅔ of the supply.", TimerOnScope, ChipsFolder),
        new("Ben Eater: 555 Astable", BreadboardProjects, "Clock module part 1: a 555 timer that blinks an LED about 1.5 times a second on its own.", ChipTimerBlinker, BenEaterFolder),
        new("Ben Eater: 555 Monostable", BreadboardProjects, "Clock module part 2: each press of the button gives one clean pulse, a quarter of a second long, for stepping the clock by hand.", TimerMonostable, BenEaterFolder),
        new("Ben Eater: 555 Bistable", BreadboardProjects, "Clock module part 3: a 555 as a flip-flop. Set turns the LED on and it stays on until Reset.", TimerBistable, BenEaterFolder),
        new("Ben Eater: Clock Module", BreadboardProjects, "Clock module part 4: the three 555s and a 74HC04, 74HC08 and 74HC32 make one clock: automatic or stepped by hand, with a halt switch.", ClockModuleComplete, BenEaterFolder),
        new("Ben Eater: SR Latch", BreadboardProjects, "Two cross-coupled NOR gates (a 74HC02) remember one bit: Set turns Q on, Reset turns it off, and it stays put in between.", SrLatchOnBreadboard, BenEaterFolder),
        new("Ben Eater: D Latch", BreadboardProjects, "An SR latch with two AND gates and an inverter in front: while Enable is held, Q follows the D switch; let go and it keeps its value.", DLatchOnBreadboard, BenEaterFolder),
        new("Ben Eater: D Flip-Flop", BreadboardProjects, "The D latch with an RC edge detector on its clock button: Q takes D only at the moment the button goes down.", DFlipFlopOnBreadboard, BenEaterFolder),
        new("Ben Eater: JK Flip-Flop", BreadboardProjects, "A 74HC76: J sets, K resets, both together flip it when the clock falls. Its second half makes it a 2-bit counter.", JkFlipFlopOnBreadboard, EightBitFolder),
        new("Ben Eater: 4-Bit Adder", BreadboardProjects, "Adds two 4-bit numbers with twenty XOR, AND and OR gates, carrying from bit to bit as you would on paper.", AdderFromGates, EightBitFolder),
        new("Ben Eater: Registers on a Bus", BreadboardProjects, "Two 8-bit registers and a row of switches share eight wires: put a number on the bus, load it, and move it across.", RegistersOnABus, EightBitFolder),
        new("Ben Eater: ALU", BreadboardProjects, "Two registers and an adder that also subtracts, all on one bus. Feed the sum back into A to add over and over.", AluOnBreadboard, EightBitFolder),
        new("Ben Eater: Program Counter", BreadboardProjects, "A 74HC161 counts with the 555 clock, puts its count on the bus, and jumps to an address set on the switches.", ProgramCounterOnBreadboard, EightBitFolder),
        new("Transistors vs Chip: NOT", BreadboardProjects, "Ben Eater style: a NOT gate (inverter) from one transistor, beside a 74HC04. One switch drives both; their LEDs agree.", TransistorsVersusChipNot, GatesFolder),
        new("Transistors vs Chip: AND", BreadboardProjects, "Ben Eater style: an AND gate from two transistors in series (the LED in their path), beside a 74HC08. Switches drive both; their LEDs agree.", TransistorsVersusChipAnd, GatesFolder),
        new("Transistors vs Chip: OR", BreadboardProjects, "Ben Eater style: an OR gate from two transistors side by side (the LED in their path), beside a 74HC32. Switches drive both; their LEDs agree.", TransistorsVersusChipOr, GatesFolder),
        new("Transistors vs Chip: NAND", BreadboardProjects, "Ben Eater style: a NAND gate from two transistors in series, beside a 74HC00. Switches drive both; their LEDs agree.", TransistorsVersusChipNand, GatesFolder),
        new("Transistors vs Chip: NOR", BreadboardProjects, "Ben Eater style: a NOR gate from two transistors side by side, beside a 74HC02. Switches drive both; their LEDs agree.", TransistorsVersusChipNor, GatesFolder),
        new("6502 Computer: Hello, World", BreadboardProjects, "Ben Eater's 6502 computer on three boards: CPU, EEPROM, RAM, VIA and a 16x2 LCD that says hello.", ComputerHelloWorld, ComputerFolder),
        new("6502 Computer: Serial Terminal", BreadboardProjects, "The 6502 computer with a serial port: it greets you on a terminal and sends back what you type.", ComputerEcho, ComputerFolder),
        new("6502 Computer: Memory Monitor", BreadboardProjects, "Type commands to the 6502 computer: look at its memory, light its LEDs, and write and run a program byte by byte.", ComputerMonitor, ComputerFolder),
        new("Neural Net: One Neuron", BreadboardProjects, "An artificial neuron from an op-amp: two switches, a knob for each weight and one for the threshold. Turn it from OR into AND.", OneNeuron, NeuronFolder),
        new("Neural Net: XOR Network", BreadboardProjects, "Three neurons in two layers on one LM324 work out XOR, which no single neuron can.", XorNetwork, NeuronFolder),
        new("Neural Net: A Neuron That Learns", BreadboardProjects, "A program on the 6502 computer finds the weights of a neuron by itself. You set the right answers on four switches.", LearningNeuron, NeuronFolder),
        new("Neural Net: Multiply and Add", BreadboardProjects, "Five chips multiply an input by its weight and add it to a total, all in one tick. A 6502 needs a loop for that.", MultiplyAndAdd, NeuronFolder),
    ];

    private sealed partial class Builder
    {
        public Builder(CircuitStyle style = CircuitStyle.Schematic) => Circuit.Style = style;

        public Circuit Circuit { get; } = new();

        public T At<T>(T c, double x, double y, string label = "") where T : Component
        {
            c.X = x;
            c.Y = y;
            c.Label = label;
            return Circuit.Add(c);
        }

        public Gate Gate(GateKind kind, double x, double y, string label = "") => At(new Gate(kind), x, y, label);

        public ToggleSwitch Switch(double x, double y, string label) => At(new ToggleSwitch(), x, y, label);

        public Led Led(double x, double y, string label, string color = "Green") => At(new Led { Color = color }, x, y, label);

        public void Wire(Pin a, Pin b) => Circuit.Connect(a, b);

        /// <summary>
        /// The circuit so far as a chip. Its id and those of its parts are the same every time, so it is recognised as the
        /// same chip when the example is opened again.
        /// </summary>
        public ChipDefinition Chip(int number, string name, string description)
        {
            int part = 0;
            foreach (var c in Circuit.Components) c.Id = NumberedId(++part);
            return ChipDefinition.FromCircuit(Circuit, new ChipIdentity(NumberedId(number), name, description));

            static Guid NumberedId(int n) => new(n, 0x4C61, 0x4C6F, 0x67, 0x69, 0x63, 0x4C, 0x61, 0x62, 0, 0);
        }

        public void Bus(Component from, int fromStart, Component to, int toStart, int count)
        {
            for (int i = 0; i < count; i++) Circuit.Connect(from.Outputs[fromStart + i], to.Inputs[toStart + i]);
        }

        public Note Note(double x, double y, string text, int size = 13)
        {
            var note = At(new Note(), x, y);
            note.Text = text;
            note.FontSize = size;
            return note;
        }
    }

    // ---- Basic gates -----------------------------------------------------------------------------

    private static Circuit GatesTour()
    {
        var b = new Builder();
        b.Note(60, -60, "Every basic gate, fed by the same two switches.\nFlip A and B and watch which LEDs light up.");
        var a = b.Switch(60, 220, "A");
        var bb = b.Switch(60, 320, "B");
        (GateKind Kind, string Label)[] gates =
        [
            (GateKind.And, "A AND B"), (GateKind.Or, "A OR B"), (GateKind.Xor, "A XOR B"),
            (GateKind.Nand, "A NAND B"), (GateKind.Nor, "A NOR B"), (GateKind.Xnor, "A XNOR B"),
        ];
        for (int i = 0; i < gates.Length; i++)
        {
            double y = 40 + 80 * i;
            var gate = b.Gate(gates[i].Kind, 260, y);
            b.Wire(a.Outputs[0], gate.Inputs[0]);
            b.Wire(bb.Outputs[0], gate.Inputs[1]);
            b.Wire(gate.Outputs[0], b.Led(420, y, gates[i].Label).Inputs[0]);
        }
        var not = b.Gate(GateKind.Not, 270, 520);
        b.Wire(a.Outputs[0], not.Inputs[0]);
        b.Wire(not.Outputs[0], b.Led(420, 520, "NOT A").Inputs[0]);
        return b.Circuit;
    }

    private static Circuit NandUniversal()
    {
        var b = new Builder();
        b.Note(60, -60, "NAND is universal: any circuit can be built from NAND gates alone.\nHere NOT, AND and OR are each made only of NANDs.");
        var a = b.Switch(60, 160, "A");
        var bb = b.Switch(60, 320, "B");

        // NOT A = A NAND A
        var not = b.Gate(GateKind.Nand, 260, 40);
        b.Wire(a.Outputs[0], not.Inputs[0]);
        b.Wire(a.Outputs[0], not.Inputs[1]);
        b.Wire(not.Outputs[0], b.Led(600, 40, "NOT A").Inputs[0]);

        // A AND B = NOT (A NAND B)
        var nand = b.Gate(GateKind.Nand, 260, 160);
        var invert = b.Gate(GateKind.Nand, 420, 160);
        b.Wire(a.Outputs[0], nand.Inputs[0]);
        b.Wire(bb.Outputs[0], nand.Inputs[1]);
        b.Wire(nand.Outputs[0], invert.Inputs[0]);
        b.Wire(nand.Outputs[0], invert.Inputs[1]);
        b.Wire(invert.Outputs[0], b.Led(600, 160, "A AND B").Inputs[0]);

        // A OR B = (NOT A) NAND (NOT B)
        var notA = b.Gate(GateKind.Nand, 260, 280);
        var notB = b.Gate(GateKind.Nand, 260, 360);
        var or = b.Gate(GateKind.Nand, 420, 320);
        b.Wire(a.Outputs[0], notA.Inputs[0]);
        b.Wire(a.Outputs[0], notA.Inputs[1]);
        b.Wire(bb.Outputs[0], notB.Inputs[0]);
        b.Wire(bb.Outputs[0], notB.Inputs[1]);
        b.Wire(notA.Outputs[0], or.Inputs[0]);
        b.Wire(notB.Outputs[0], or.Inputs[1]);
        b.Wire(or.Outputs[0], b.Led(600, 320, "A OR B").Inputs[0]);
        return b.Circuit;
    }

    private static Circuit MajorityVote()
    {
        var b = new Builder();
        b.Note(60, -40, "Majority vote: the LED lights when at least two of the three switches are on.\nOutput = AB + BC + AC");
        var a = b.Switch(60, 80, "A");
        var bb = b.Switch(60, 180, "B");
        var c = b.Switch(60, 280, "C");
        var ab = b.Gate(GateKind.And, 260, 80);
        var bc = b.Gate(GateKind.And, 260, 190);
        var ac = b.Gate(GateKind.And, 260, 300);
        var or = b.Gate(GateKind.Or, 440, 170);
        or.SetProperty("Inputs", "3");
        var led = b.Led(600, 180, "Majority");
        b.Wire(a.Outputs[0], ab.Inputs[0]);
        b.Wire(bb.Outputs[0], ab.Inputs[1]);
        b.Wire(bb.Outputs[0], bc.Inputs[0]);
        b.Wire(c.Outputs[0], bc.Inputs[1]);
        b.Wire(a.Outputs[0], ac.Inputs[0]);
        b.Wire(c.Outputs[0], ac.Inputs[1]);
        b.Wire(ab.Outputs[0], or.Inputs[0]);
        b.Wire(bc.Outputs[0], or.Inputs[1]);
        b.Wire(ac.Outputs[0], or.Inputs[2]);
        b.Wire(or.Outputs[0], led.Inputs[0]);
        return b.Circuit;
    }

    // ---- Combinational circuits ------------------------------------------------------------------

    private static Circuit TwoBitAdder()
    {
        var b = new Builder();
        b.Note(60, -70, "2-bit adder: A1 A0 + B1 B0 = Carry S1 S0 (read the LEDs as a binary number).\nTry 3 + 1: turn on A0, A1 and B0 to get 100 (4).");
        b.Note(60, 20, "Bit 0: half adder", 11);
        b.Note(60, 225, "Bit 1: full adder", 11);
        var a0 = b.Switch(60, 80, "A0");
        var b0 = b.Switch(60, 160, "B0");
        var a1 = b.Switch(60, 280, "A1");
        var b1 = b.Switch(60, 360, "B1");

        // Bit 0: S0 = A0 XOR B0, carry C0 = A0 AND B0
        var xor0 = b.Gate(GateKind.Xor, 240, 80);
        var and0 = b.Gate(GateKind.And, 240, 160);
        b.Wire(a0.Outputs[0], xor0.Inputs[0]);
        b.Wire(b0.Outputs[0], xor0.Inputs[1]);
        b.Wire(a0.Outputs[0], and0.Inputs[0]);
        b.Wire(b0.Outputs[0], and0.Inputs[1]);

        // Bit 1: S1 = A1 XOR B1 XOR C0, carry = (A1 AND B1) OR ((A1 XOR B1) AND C0)
        var xor1 = b.Gate(GateKind.Xor, 240, 290);
        var and1 = b.Gate(GateKind.And, 240, 360);
        var xor2 = b.Gate(GateKind.Xor, 420, 240);
        var and2 = b.Gate(GateKind.And, 420, 320);
        var or = b.Gate(GateKind.Or, 600, 350);
        b.Wire(a1.Outputs[0], xor1.Inputs[0]);
        b.Wire(b1.Outputs[0], xor1.Inputs[1]);
        b.Wire(a1.Outputs[0], and1.Inputs[0]);
        b.Wire(b1.Outputs[0], and1.Inputs[1]);
        b.Wire(and0.Outputs[0], xor2.Inputs[0]);
        b.Wire(xor1.Outputs[0], xor2.Inputs[1]);
        b.Wire(and0.Outputs[0], and2.Inputs[0]);
        b.Wire(xor1.Outputs[0], and2.Inputs[1]);
        b.Wire(and2.Outputs[0], or.Inputs[0]);
        b.Wire(and1.Outputs[0], or.Inputs[1]);

        b.Wire(xor0.Outputs[0], b.Led(760, 80, "S0").Inputs[0]);
        b.Wire(xor2.Outputs[0], b.Led(760, 240, "S1").Inputs[0]);
        b.Wire(or.Outputs[0], b.Led(760, 350, "Carry", "Orange").Inputs[0]);
        return b.Circuit;
    }

    private static Circuit RippleCarryAdder()
    {
        var b = new Builder();
        b.Note(60, -110,
            "4-bit ripple-carry adder: four full adders, each one's carry-out feeding the next one's carry-in.\n" +
            "The hex digit shows the low 4 bits (S3..S0); the carry out is the 16s place.\n" +
            "The decimal readout shows all 5 bits.  9 + 8 = 17: hex digit 1 with carry = hex 11 = decimal 17.");
        var dipA = b.At(new DipSwitch(), 60, 80, "A");
        var dipB = b.At(new DipSwitch(), 60, 260, "B");
        var carryIn = b.Switch(60, 440, "Carry in");
        dipA.Value = 9;
        dipB.Value = 8;

        // One adder per bit, stacked: each carry-out drops through the gap into the next adder's carry-in.
        var adders = new FullAdder[4];
        for (int i = 0; i < 4; i++)
        {
            adders[i] = b.At(new FullAdder(), 320, 40 + 140 * i, $"Bit {i}");
            b.Wire(dipA.Outputs[i], adders[i].Inputs[0]);
            b.Wire(dipB.Outputs[i], adders[i].Inputs[1]);
            b.Wire(i == 0 ? carryIn.Outputs[0] : adders[i - 1].Outputs[1], adders[i].Inputs[2]);
        }

        var hex = HexDigit(b, 700, 90, "Sum (hex digit)", "Cyan");
        var decimalSum = b.At(new NumberDisplay(), 700, 360, "Sum (decimal)");
        decimalSum.SetProperty("Bits", "5");
        var carryOut = b.Led(700, 560, "Carry out (16s)", "Orange");
        for (int i = 0; i < 4; i++)
        {
            b.Wire(adders[i].Outputs[0], hex.Inputs[i]);
            b.Wire(adders[i].Outputs[0], decimalSum.Inputs[i]);
        }
        b.Wire(adders[3].Outputs[1], decimalSum.Inputs[4]);
        b.Wire(adders[3].Outputs[1], carryOut.Inputs[0]);
        return b.Circuit;
    }

    private static Circuit Comparator()
    {
        var b = new Builder();
        b.Note(60, -50, "1-bit comparator:  A > B = A AND NOT B,  A = B = A XNOR B,  A < B = NOT A AND B");
        var a = b.Switch(60, 90, "A");
        var bb = b.Switch(60, 250, "B");
        var notB = b.Gate(GateKind.Not, 220, 100);
        var notA = b.Gate(GateKind.Not, 220, 180);
        var gt = b.Gate(GateKind.And, 400, 50);
        var eq = b.Gate(GateKind.Xnor, 400, 160);
        var lt = b.Gate(GateKind.And, 400, 270);
        b.Wire(bb.Outputs[0], notB.Inputs[0]);
        b.Wire(a.Outputs[0], notA.Inputs[0]);
        b.Wire(a.Outputs[0], gt.Inputs[0]);
        b.Wire(notB.Outputs[0], gt.Inputs[1]);
        b.Wire(a.Outputs[0], eq.Inputs[0]);
        b.Wire(bb.Outputs[0], eq.Inputs[1]);
        b.Wire(notA.Outputs[0], lt.Inputs[0]);
        b.Wire(bb.Outputs[0], lt.Inputs[1]);
        b.Wire(gt.Outputs[0], b.Led(560, 50, "A > B", "Orange").Inputs[0]);
        b.Wire(eq.Outputs[0], b.Led(560, 160, "A = B").Inputs[0]);
        b.Wire(lt.Outputs[0], b.Led(560, 270, "A < B", "Cyan").Inputs[0]);
        return b.Circuit;
    }

    private static Circuit Multiplexer()
    {
        var b = new Builder();
        b.Note(60, -40, "2-to-1 multiplexer: the select switch S picks which input reaches Y.\nS = 0 passes A, S = 1 passes B.   Y = (A AND NOT S) OR (B AND S)");
        var a = b.Switch(60, 60, "A");
        var bb = b.Switch(60, 220, "B");
        var s = b.Switch(60, 340, "S (select)");
        var notS = b.Gate(GateKind.Not, 240, 340);
        var andA = b.Gate(GateKind.And, 400, 70);
        var andB = b.Gate(GateKind.And, 400, 230);
        var or = b.Gate(GateKind.Or, 560, 150);
        b.Wire(s.Outputs[0], notS.Inputs[0]);
        b.Wire(a.Outputs[0], andA.Inputs[0]);
        b.Wire(notS.Outputs[0], andA.Inputs[1]);
        b.Wire(bb.Outputs[0], andB.Inputs[0]);
        b.Wire(s.Outputs[0], andB.Inputs[1]);
        b.Wire(andA.Outputs[0], or.Inputs[0]);
        b.Wire(andB.Outputs[0], or.Inputs[1]);
        b.Wire(or.Outputs[0], b.Led(720, 150, "Y").Inputs[0]);
        return b.Circuit;
    }

    private static Circuit Decoder()
    {
        var b = new Builder();
        b.Note(60, -50, "2-to-4 decoder: the 2-bit number A1 A0 lights exactly one output.\nEach AND gate recognises one combination.");
        var a0 = b.Switch(60, 100, "A0");
        var a1 = b.Switch(60, 260, "A1");
        var not0 = b.Gate(GateKind.Not, 200, 160);
        var not1 = b.Gate(GateKind.Not, 200, 320);
        b.Wire(a0.Outputs[0], not0.Inputs[0]);
        b.Wire(a1.Outputs[0], not1.Inputs[0]);
        for (int i = 0; i < 4; i++)
        {
            double y = 40 + 100 * i;
            var and = b.Gate(GateKind.And, 400, y);
            b.Wire(((i & 1) != 0 ? a0 : (Component)not0).Outputs[0], and.Inputs[0]);
            b.Wire(((i & 2) != 0 ? a1 : (Component)not1).Outputs[0], and.Inputs[1]);
            string bits = Convert.ToString(i, 2).PadLeft(2, '0');
            b.Wire(and.Outputs[0], b.Led(560, y, $"Y{i} ({bits})", "Yellow").Inputs[0]);
        }
        return b.Circuit;
    }

    // ---- Memory & counting -----------------------------------------------------------------------

    private static Circuit RippleCounter()
    {
        var b = new Builder();
        b.Note(60, -70, "Ripple counter: each T flip-flop toggles when the previous stage's output falls.\nThe LEDs count clock pulses in binary (Q2 Q1 Q0) and wrap from 7 back to 0.");
        var clock = b.At(new ClockSource { Frequency = 2 }, 120, 140, "Clock");
        var stageClock = clock.Outputs[0];
        for (int i = 0; i < 3; i++)
        {
            double x = 260 + 220 * i;
            var ff = b.At(new TFlipFlop(), x, 100);
            var one = b.At(new Constant(), x - 60, 120);
            b.Wire(one.Outputs[0], ff.Inputs[0]);   // T = 1: toggle on every edge
            b.Wire(stageClock, ff.Inputs[1]);       // CLK
            b.Wire(ff.Outputs[0], b.Led(x + 160, 20, $"Q{i} ({1 << i}s)", "Red").Inputs[0]);
            stageClock = ff.Outputs[1];             // ~Q rises when Q falls
        }
        return b.Circuit;
    }

    // ---- Classic examples ------------------------------------------------------------------------

    private static Circuit HalfAdder()
    {
        var b = new Builder();
        b.Note(80, 10, "Half adder\nSum = A XOR B, Carry = A AND B.  Click the switches!");
        var a = b.At(new ToggleSwitch(), 80, 100, "A");
        var bb = b.At(new ToggleSwitch(), 80, 200, "B");
        var xor = b.Gate(GateKind.Xor, 260, 110);
        var and = b.Gate(GateKind.And, 260, 190);
        var sum = b.At(new Led { Color = "Green" }, 420, 110, "Sum");
        var carry = b.At(new Led { Color = "Orange" }, 420, 190, "Carry");
        b.Wire(a.Outputs[0], xor.Inputs[0]);
        b.Wire(bb.Outputs[0], xor.Inputs[1]);
        b.Wire(a.Outputs[0], and.Inputs[0]);
        b.Wire(bb.Outputs[0], and.Inputs[1]);
        b.Wire(xor.Outputs[0], sum.Inputs[0]);
        b.Wire(and.Outputs[0], carry.Inputs[0]);
        return b.Circuit;
    }

    private static Circuit FullAdder()
    {
        var b = new Builder();
        b.Note(60, 10, "Full adder: adds A + B + carry-in.\nTwo half adders plus an OR gate for the carry.");
        var a = b.At(new ToggleSwitch(), 60, 100, "A");
        var bb = b.At(new ToggleSwitch(), 60, 180, "B");
        var cin = b.At(new ToggleSwitch(), 60, 300, "Cin");
        var xor1 = b.Gate(GateKind.Xor, 220, 110);
        var and1 = b.Gate(GateKind.And, 220, 190);
        var xor2 = b.Gate(GateKind.Xor, 400, 130);
        var and2 = b.Gate(GateKind.And, 400, 230);
        var or = b.Gate(GateKind.Or, 560, 210);
        var sum = b.At(new Led { Color = "Green" }, 720, 130, "Sum");
        var cout = b.At(new Led { Color = "Orange" }, 720, 210, "Cout");
        b.Wire(a.Outputs[0], xor1.Inputs[0]);
        b.Wire(bb.Outputs[0], xor1.Inputs[1]);
        b.Wire(a.Outputs[0], and1.Inputs[0]);
        b.Wire(bb.Outputs[0], and1.Inputs[1]);
        b.Wire(xor1.Outputs[0], xor2.Inputs[0]);
        b.Wire(cin.Outputs[0], xor2.Inputs[1]);
        b.Wire(xor1.Outputs[0], and2.Inputs[0]);
        b.Wire(cin.Outputs[0], and2.Inputs[1]);
        b.Wire(and1.Outputs[0], or.Inputs[0]);
        b.Wire(and2.Outputs[0], or.Inputs[1]);
        b.Wire(xor2.Outputs[0], sum.Inputs[0]);
        b.Wire(or.Outputs[0], cout.Inputs[0]);
        return b.Circuit;
    }

    private static Circuit SrLatch()
    {
        var b = new Builder();
        b.Note(60, 10, "SR latch: press S to set Q, R to reset it.\nThe feedback loop remembers the last press.");
        var r = b.At(new PushButton(), 60, 100, "R (reset)");
        var s = b.At(new PushButton(), 60, 240, "S (set)");
        var top = b.Gate(GateKind.Nor, 240, 110);
        var bottom = b.Gate(GateKind.Nor, 240, 230);
        var q = b.At(new Led { Color = "Green" }, 420, 110, "Q");
        var nq = b.At(new Led { Color = "Red" }, 420, 230, "NOT Q");
        b.Wire(r.Outputs[0], top.Inputs[0]);
        b.Wire(bottom.Outputs[0], top.Inputs[1]);
        b.Wire(top.Outputs[0], bottom.Inputs[0]);
        b.Wire(s.Outputs[0], bottom.Inputs[1]);
        b.Wire(top.Outputs[0], q.Inputs[0]);
        b.Wire(bottom.Outputs[0], nq.Inputs[0]);
        return b.Circuit;
    }

    private static Circuit Adder4Demo()
    {
        var b = new Builder();
        b.Note(60, 0, "Set A and B with the DIP switches (bit 0 at the top).\nThe adder chip shows A + B in hex; Carry lights on overflow.");
        var dipA = b.At(new DipSwitch(), 60, 80, "A");
        var dipB = b.At(new DipSwitch(), 60, 230, "B");
        var cin = b.At(new ToggleSwitch(), 60, 380, "Carry in");
        var adder = b.At(new Adder4(), 260, 70);
        var hex = HexDigit(b, 460, 80, "A + B", "Cyan");
        var carry = b.At(new Led { Color = "Orange" }, 470, 230, "Carry");
        b.Bus(dipA, 0, adder, 0, 4);
        b.Bus(dipB, 0, adder, 4, 4);
        b.Wire(cin.Outputs[0], adder.Inputs[8]);
        b.Bus(adder, 0, hex, 0, 4);
        b.Wire(adder.Outputs[4], carry.Inputs[0]);
        dipA.Value = 5;
        dipB.Value = 3;
        return b.Circuit;
    }

    private static Circuit CounterDemo()
    {
        var b = new Builder();
        b.Note(60, 0, "The clock ticks the counter up once per cycle (0-F).\nF5 pauses the clock, F10 steps one pulse, CLR resets.");
        var enable = b.At(new ToggleSwitch { IsOn = true }, 120, 130, "Enable");
        var clock = b.At(new ClockSource { Frequency = 2 }, 120, 200, "Clock");
        var clear = b.At(new PushButton(), 130, 270, "Clear");
        var counter = b.At(new Counter4(), 300, 60);
        var hex = HexDigit(b, 500, 70, "Count", "Green");
        var carry = b.At(new Led { Color = "Yellow" }, 500, 230, "Carry out");
        b.Wire(enable.Outputs[0], counter.Inputs[5]);
        b.Wire(clock.Outputs[0], counter.Inputs[6]);
        b.Wire(clear.Outputs[0], counter.Inputs[7]);
        b.Bus(counter, 0, hex, 0, 4);
        b.Wire(counter.Outputs[4], carry.Inputs[0]);
        return b.Circuit;
    }

    private static Circuit CounterOnScope()
    {
        var b = new Builder();
        var clock = b.At(new ClockSource { Frequency = 4 }, 60, 200, "Clock");
        var on = b.At(new ToggleSwitch { IsOn = true }, 60, 130, "Enable");
        var counter = b.At(new Counter4(), 240, 60, "Counter");
        var number = b.At(new NumberDisplay(), 440, 70, "Count");
        b.Wire(on.Outputs[0], counter.Inputs[5]);
        b.Wire(clock.Outputs[0], counter.Inputs[6]);
        b.Bus(counter, 0, number, 0, 4);
        b.Circuit.AddProbe(clock.Outputs[0]);
        for (int i = 0; i < 4; i++) b.Circuit.AddProbe(counter.Outputs[i]);
        b.Note(580, 60, "The oscilloscope below draws signals over time: high is 1, low is 0,\nand the newest is at the right.\n\n" +
                        "Channel 1 is the clock, 4 ticks a second (4 Hz). Channels 2 to 5 are\nthe bits of the count. Q0 changes at every tick, so it takes two ticks\nto go up and down: 2 Hz. Each next bit takes twice as long again.\n\n" +
                        "- The mouse wheel over the oscilloscope shows more or less time.\n- Point at it to read the count at any moment: Q3 down there is worth\n  8, then 4, 2 and 1.\n" +
                        "- Drag it to the right to look back in time.\n- Trigger: channel 5 makes the picture stand still.\n- Right-click any pin or wire to probe it.", 12);
        return b.Circuit;
    }

    private static Circuit AluDemo()
    {
        var b = new Builder();
        b.Note(60, 0, "ALU operations (OP switches, bit 0 at the top):\n0 ADD  1 SUB  2 AND  3 OR  4 XOR  5 NOT A  6 SHL A  7 SHR A");
        var dipA = b.At(new DipSwitch(), 100, 70, "A");
        var dipB = b.At(new DipSwitch(), 100, 210, "B");
        var op = b.At(new DipSwitch(), 100, 350, "OP");
        op.SetProperty("Bits", "3");
        var alu = b.At(new Alu4(), 300, 60);
        var hex = HexDigit(b, 520, 70, "Result", "Cyan");
        string[] flags = ["C", "Z", "N", "V"];
        for (int i = 0; i < 4; i++)
        {
            var led = b.At(new Led { Color = i == 1 ? "Green" : "Orange" }, 530, 210 + 60 * i, flags[i]);
            b.Wire(alu.Outputs[4 + i], led.Inputs[0]);
        }
        b.Bus(dipA, 0, alu, 0, 4);
        b.Bus(dipB, 0, alu, 4, 4);
        b.Bus(op, 0, alu, 8, 3);
        b.Bus(alu, 0, hex, 0, 4);
        dipA.Value = 6;
        dipB.Value = 3;
        return b.Circuit;
    }

    private static Circuit Accumulator()
    {
        var b = new Builder();
        b.Note(60, -90, "Accumulator: every press of Add stores Total + Input back into the register.\nThe register feeds the adder and the adder feeds the register: the heart of a CPU.");
        var input = b.At(new DipSwitch(), 100, 150, "Input");
        var adder = b.At(new Adder4(), 300, 60);
        var register = b.At(new Register4(), 560, 60);
        var total = HexDigit(b, 760, 70, "Total", "Yellow");
        var load = b.At(new Constant(), 490, 170);
        var add = b.At(new PushButton(), 470, 260, "Add");
        var clear = b.At(new PushButton(), 470, 330, "Clear");
        input.Value = 1;
        b.Bus(input, 0, adder, 4, 4);
        b.Bus(adder, 0, register, 0, 4);
        b.Wire(load.Outputs[0], register.Inputs[4]);
        b.Wire(add.Outputs[0], register.Inputs[5]);
        b.Wire(clear.Outputs[0], register.Inputs[6]);
        b.Bus(register, 0, adder, 0, 4);
        b.Bus(register, 0, total, 0, 4);
        return b.Circuit;
    }
}