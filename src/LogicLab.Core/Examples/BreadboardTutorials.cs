using LogicLab.Core.Electronics;
using LogicLab.Core.Model;

namespace LogicLab.Core.Examples;

// ---- The breadboard course ----------------------------------------------------------------------

public static partial class ExampleCircuits
{
    private static Lesson[] BreadboardLessons =>
    [
        new("How a breadboard works", "Which holes are joined together, and how to run a wire.", LessonBreadboard, CheckBreadboard),
        new("Lighting an LED", "Why an LED needs a resistor, and which way round it goes.", LessonLed, CheckLed),
        new("Volts, amps and ohms", "Measure a circuit with a multimeter, and work out what it should say.", LessonOhm, CheckOhm),
        new("A real multimeter", "Turn the dial, place the probes: volts across, ohms with the power off, and current through the meter.", LessonMultimeter, CheckMultimeter),
        new("Buttons and switches", "Two buttons in a row make AND; side by side they make OR.", LessonButtons, CheckButtons),
        new("A dimmer", "Turn a knob to choose any voltage between 0 and 5 V.", LessonDimmer, CheckDimmer),
        new("Capacitors and time", "A part that fills up and empties, and so makes things happen slowly.", LessonCapacitor, CheckCapacitor),
        new("The transistor", "A switch with no moving parts, worked by a tiny current.", LessonTransistor, CheckTransistor),
        new("Gates from transistors", "Build NOT, AND and OR out of transistors.", LessonTransistorGates, CheckTransistorGates),
        new("Gates on a chip", "Four AND gates in one small package, and how to wire it up.", LessonChip, CheckChip),
        new("The 555 timer", "A chip that blinks on its own, at a speed you choose.", LessonTimer, CheckTimer),
        new("Build a counter", "Wire a clock, a counter chip and four lights into a machine that counts.", LessonCounter, CheckCounter),
    ];

    /// <summary>A multimeter to the right of the board, below the battery, its leads on two holes.</summary>
    private static Voltmeter Multimeter(Builder b, Breadboard board, string red, string black)
    {
        var meter = b.At(new Voltmeter(), board.X + board.Width + 60, 90, "Multimeter");
        b.Jumper(meter.Terminals[0], board.Hole(red)!, "Red", new Point2(meter.X - 10, 240));
        b.Jumper(meter.Terminals[1], board.Hole(black)!, "Black", new Point2(meter.X + 60, 250), new Point2(meter.X - 20, 250));
        return meter;
    }

    private const double BelowMeter = 280;

    private static (Builder, Page, Breadboard) BreadboardPage(int number, BreadboardSize size, string goal)
    {
        var b = new Builder(CircuitStyle.Breadboard);
        var p = new Page(b, BreadboardLessons, number);
        p.Heading(goal, AboveBoard);
        p.Y = BelowBoard;
        var board = b.Board(size, 0, 0);
        PowerTheRails(b, board, 5);
        return (b, p, board);
    }

    private static Circuit LessonBreadboard()
    {
        var (b, p, board) = BreadboardPage(1, BreadboardSize.Half,
            "A breadboard lets you build circuits without solder: push a part's legs into the holes. The trick is knowing which holes are joined underneath.");
        void Wire(string from, string to, string color) => b.Jumper(board.Hole(from)!, board.Hole(to)!, color);
        void Resistor(string hole, int spacing) => b.Plug(new Resistor { Resistance = 330 }, board, hole, spacing: spacing);
        void Light(int column, string color) => b.Plug(new LightEmittingDiode { Color = color }, board, $"A{column}", rotation: 3, spacing: 2);

        p.Pointer(board, 5, "1");
        Wire("W3", "A3", "Red");
        Resistor("B3", 4);
        Light(7, "Green");

        p.Pointer(board, 14, "FIX 1");
        Wire("W11", "A11", "Red");
        Resistor("B11", 3);
        Light(17, "Yellow");

        p.Pointer(board, 23, "FIX 2");
        Wire("Z20", "J20", "Red");
        Resistor("H20", 3);
        Light(23, "Blue");

        p.Columns(
        [
            "The holes. Move the mouse over any hole: the holes joined to it light up.\n" +
            "• In the middle, each column of five is joined: A to E is one strip, F to J another. The groove between them joins nothing.\n" +
            "• The long rows at the edges are the rails. They carry the battery's power: red is + and blue is −.",
            "1. A working light. Follow the current: from the red rail, down the red wire to column 3, through the resistor to column 7, through the LED, and into the blue rail. " +
            "It needs a complete loop, all the way back to the battery.",
        ],
        [
            "YOUR TURN: FIX 1. The yellow light is dark, because the loop has a gap. The resistor ends in column 14, but the light is in column 17.\n\n" +
            "Drag from a free hole in one column to a free hole in the other to add a wire. Wrong hole? Click the wire, then drag its end to the right one, or press Delete.",
            "FIX 2. The blue light and its resistor are both in column 23. So why is it dark? Move the mouse over each of them and look at the strips.",
        ]);
        p.Answer("a wire from column 14 to column 17, such as C14 to C17. For the blue light, a wire across the groove, E23 to F23: same column, but two strips.");
        return b.Circuit;
    }

    private static Circuit LessonLed()
    {
        var (b, p, board) = BreadboardPage(2, BreadboardSize.Half,
            "LED stands for light-emitting diode. A diode lets current through one way only, and it does nothing to limit that current. A resistor does.");
        foreach (var (column, label, color) in new[] { (4, "R1", "Red"), (15, "R2", "Green") })
        {
            b.Jumper(board.Hole($"W{column}")!, board.Hole($"A{column}")!, "Red");
            b.Plug(new Resistor { Resistance = 330 }, board, $"B{column}", spacing: 4, label: label);
            // The second one is the exercise: it is in backwards.
            if (column == 4) b.Plug(new LightEmittingDiode { Color = color }, board, "A8", rotation: 3, spacing: 2);
            else b.Plug(new LightEmittingDiode { Color = color }, board, "X19", rotation: 1, spacing: 2);
        }
        p.Pointer(board, 6, "1, 2");
        p.Pointer(board, 17, "YOUR TURN");

        p.Columns(
        [
            "1. How much current? The battery gives 5 V. A red LED uses up about 2 V, whatever the current, so 3 V is left for the resistor.\n\n" +
            "Ohm's law: current = volts ÷ ohms. 3 V ÷ 330 Ω = 0.009 A, or 9 mA. Click R1 and read its current in the panel on the right.",
            "2. Now break the rules. With R1 selected, change its resistance to 1k: less current, less light. Then try 47 and watch. " +
            "A warning appears, because an LED is made for 20 mA or so, and after a second or two it burns out. Put the 330 back, then click the LED and choose Replace LED.",
        ],
        [
            "YOUR TURN. The green LED is in backwards, so no current can pass. Click it and press R twice to turn it round.\n\n" +
            "On a real LED the long leg goes towards +. If you forget: it does no harm at this voltage. Turn it round and try again.",
            "Reading resistors. The coloured bands are the value: 330 Ω is orange (3), orange (3), brown (one zero). " +
            "The last band, gold, says it is within 5%. Change R1 and watch its bands change.",
        ]);
        p.Answer("select the green LED and press R twice. With nothing else changed it lights.");
        return b.Circuit;
    }

    private static Circuit LessonOhm()
    {
        var (b, p, board) = BreadboardPage(3, BreadboardSize.Half,
            "Think of water in a pipe. Volts are the pressure, amps the flow, and ohms how narrow the pipe is. A multimeter lets you see the pressure.");
        p.Y = BelowMeter;
        b.Jumper(board.Hole("Z4")!, board.Hole("J4")!, "Red");
        b.Plug(new Resistor { Resistance = 1e3 }, board, "H4", spacing: 6, label: "R1");
        b.Plug(new Resistor { Resistance = 1e3 }, board, "G10", spacing: 6, label: "R2");
        b.Jumper(board.Hole("J16")!, board.Hole("Y16")!, "Black");
        Multimeter(b, board, "J10", "Y22");
        p.Pointer(board, 10, "R1, then R2");

        p.Columns(
        [
            "1. Two resistors in a row. The same current flows through both, since it has nowhere else to go: 5 V ÷ 2000 Ω = 2.5 mA. Click each one to check.",
            "2. The multimeter's black lead is on −, and the red one on the point between them. It shows 2.5 V: two equal resistors share the 5 V equally.\n\n" +
            "This pair is called a voltage divider. You will meet it again as a knob in lesson 6. First, lesson 4 is about a real multimeter and how to hold it.",
        ],
        [
            "YOUR TURN. Change R2, the right-hand one, so the meter shows about 3.3 V. That is a common supply for small computers.\n\n" +
            "Hint: the bigger resistor takes the bigger share. 3.3 V is two thirds of 5 V, so R2 must be two thirds of the total.",
            "Then predict before you look: what if R1 and R2 are both 10k? The voltage? The current?",
        ]);
        p.Answer("2k. R2 is then 2000 of 3000 Ω, two thirds. With both at 10k the meter shows 2.5 V again, with a tenth of the current: 0.25 mA.");
        return b.Circuit;
    }

    private static Circuit LessonMultimeter()
    {
        var (b, p, board) = BreadboardPage(4, BreadboardSize.Half,
            "This meter looks and works like a real one, the UNI-T UT33A. Others have the same signs on them in other places. What you do here, you can do with the one in your hand.");
        b.Jumper(board.Hole("Z4")!, board.Hole("J4")!, "Red");
        b.Plug(new SlideSwitch { IsOn = true }, board, "F4", label: "Power");
        b.Plug(new Resistor { Resistance = 1e3 }, board, "H5", spacing: 6, label: "R1");
        b.Plug(new Resistor { Resistance = 1e3 }, board, "G11", spacing: 6, label: "R2");
        b.Jumper(board.Hole("J17")!, board.Hole("Y17")!, "Black");
        // A light whose loop has a gap, from column 21 to 23, that the meter has to close.
        b.Jumper(board.Hole("Z21")!, board.Hole("J21")!, "Red");
        b.Plug(new Resistor { Resistance = 330 }, board, "H23", spacing: 4, label: "R3");
        b.Plug(new LightEmittingDiode { Color = "Red" }, board, "J27", rotation: 1, spacing: 2);
        p.Pointer(board, 8, "2, 3 and 4");
        p.Pointer(board, 23, "YOUR TURN");

        var meter = b.At(new Multimeter(), board.X + board.Width + 60, 90, "Multimeter");
        double left = meter.X - 20, below = meter.Y + meter.Height;
        b.Jumper(meter.Red, board.Hole("J11")!, "Red", new Point2(meter.Red.WorldPosition.X, below + 15), new Point2(left, below + 15), new Point2(left, 212), new Point2(board.Hole("J11")!.WorldPosition.X, 212));
        b.Jumper(meter.Common, board.Hole("Y19")!, "Black", new Point2(meter.Common.WorldPosition.X, below + 25), new Point2(left - 10, below + 25), new Point2(left - 10, 204), new Point2(board.Hole("Y19")!.WorldPosition.X, 204));

        p.Text(0, BelowBoard, 46,
            "1. The leads. Black goes in COM and stays there. Red goes in VΩmA for all you do here; 10A is only for large currents, such as a motor's.\n\n" +
            "The probes at the other ends go into the holes, as wires do. To move one, click its wire and drag the white dot at its end to another hole.\n\n" +
            "To turn the dial, click one of the words around it. Click the meter, and the panel on the right says how to measure with the dial where it is.");
        p.Y = below + 45;
        p.Columns(
        [
            "2. VOLTS, across. Turn the dial to V⎓: volts that stay the same, as from a battery. V~ is for volts that swing, as in a wall socket.\n\n" +
            "The power stays on, and nothing has to come loose: one probe on each side. Black is on − and red between R1 and R2, so it shows R2's share, 2.500 V.",
            "3. OHMS, with the power off. Click the Power switch, then turn the dial to Ω. The meter now sends a tiny current of its own, and any other current would spoil the count.\n\n" +
            "It shows R2: 1.000 kΩ. OL means too much to show: nothing joins the probes.",
        ],
        [
            "4. CURRENT, through. Volts are between two places, but current has to flow through the meter to be counted. So you open the loop, and the meter closes it.\n\n" +
            "Leave the Power switch off: it is the gap. Turn the dial to mA. Move red to column 4 (I4), and black to column 5 (I5). It shows 2.50 mA: 5 V ÷ 2000 Ω.",
            "5. The mistake everyone makes once. On mA the meter is almost a plain wire. Touch + and − with it, and all the current the battery has goes through. The fuse inside blows to save the meter: it still shows volts, but every current is 0.\n\n" +
            "So turn the dial back to V⎓ as soon as you are done. Try it here, where a new fuse is free: click the meter, then Replace fuse.",
        ],
        [
            "YOUR TURN. How much current does the red light get? It is dark, because there is a gap between column 21 and column 23.\n\n" +
            "Measure it: dial on mA, and the meter in the gap, red on the side towards +. The light comes on, because its current now goes through your meter.",
            "Then check it with the rule from lesson 3. Turn the dial to V⎓, close the gap with a wire, and measure the volts across R3, 330 Ω. Volts ÷ ohms gives the same current.",
        ]);
        p.Answer("dial on mA, red to I21, black to I23. It shows about 9.2 mA. Across R3 there are about 3.06 V, and 3.06 V ÷ 330 Ω is 9.3 mA, as good as the same.");
        return b.Circuit;
    }

    private static Circuit LessonButtons()
    {
        var (b, p, board) = BreadboardPage(5, BreadboardSize.Full,
            "A switch is a gap in the loop that you can close. Put two of them in the loop and you have your first logic.");
        void Wire(string from, string to, string color) => b.Jumper(board.Hole(from)!, board.Hole(to)!, color);
        void Button(int column, string label) => b.Plug(new TactileButton(), board, $"E{column}", leg: 2, rotation: 1, label: label);
        void Light(int from, int to, string color)
        {
            b.Plug(new Resistor { Resistance = 330 }, board, $"H{from}", spacing: to - from);
            b.Plug(new LightEmittingDiode { Color = color }, board, $"J{to}", rotation: 1, spacing: 2);
        }

        p.Pointer(board, 5, "1");
        Wire("W4", "A4", "Red");
        Button(4, "Push");
        Light(6, 10, "Green");

        p.Pointer(board, 17, "2");
        Wire("Z15", "J15", "Red");
        b.Plug(new SlideSwitch(), board, "F15", label: "Slide");
        Light(16, 21, "Yellow");

        p.Pointer(board, 34, "3, YOUR TURN");
        Wire("W30", "A30", "Red");
        Button(30, "A");
        Wire("G32", "C36", "Orange");
        Button(36, "B");
        Light(38, 42, "Red");

        p.Columns(
        [
            "1. A push button joins its two sides while you hold it. It has four legs, but the two on each side are always joined, so all it does is join column 4 to column 6. As it sits across the groove, both halves of each column are joined too.",
            "2. A slide switch stays where you put it. Click it. It joins its left leg to its middle one; the third leg is not used here.",
            "3. Two buttons in one loop, A then B. The current must pass both, so the light needs A AND B. " +
            "With one mouse you can press only one of them, so this light stays dark. That is about to change.",
        ],
        [
            "YOUR TURN. Rebuild number 3 so that either button lights it: A OR B. Now each button needs its own way round the other.\n\n" +
            "1. Click the orange wire and press Del.\n2. Give B its own power: red rail to the top of column 36.\n" +
            "3. Join A's other side, the bottom of column 32, to B's other side, the bottom of column 38.\n\nTry each button.",
            "In a row (engineers say in series) is AND. Side by side (in parallel) is OR. All of a computer's logic comes down to these two, as lesson 9 shows.",
        ]);
        p.Answer("delete the orange wire, then add W36 to A36 and G32 to G38.");
        return b.Circuit;
    }

    private static Circuit LessonDimmer()
    {
        var (b, p, board) = BreadboardPage(6, BreadboardSize.Half,
            "A potentiometer is a voltage divider you can turn: one long resistor with a contact, the wiper, that slides along it.");
        p.Y = BelowMeter;
        b.Plug(new Potentiometer { Resistance = 1e3, Position = 60 }, board, "F7", label: "Knob");
        b.Jumper(board.Hole("J7")!, board.Hole("Y7")!, "Black");
        b.Jumper(board.Hole("J9")!, board.Hole("Z9")!, "Red");
        b.Plug(new Resistor { Resistance = 330 }, board, "I8", spacing: 5);
        b.Plug(new LightEmittingDiode { Color = "Red" }, board, "J13", rotation: 1, spacing: 2);
        Multimeter(b, board, "G8", "Y22");
        p.Pointer(board, 8, "Knob");

        p.Columns(
        [
            "1. Click the right half of the knob to turn it up, the left half to turn it down. The meter shows the wiper's voltage.\n\n" +
            "The knob's outer legs are on − and +, and the wiper is the middle one. At 0% it is right at −, at 100% right at +.",
            "2. Turn it all the way down, then up a step at a time. When does the light come on? Not at once: a red LED needs nearly 2 V before any current flows.",
        ],
        [
            "YOUR TURN. Turn the knob down until the red light just goes out, and note the percentage. Now click the LED, change its colour to Blue, and find the same point again.\n\n" +
            "Which colour needs more voltage?",
            "Why? The colour of light is its energy. Each electron pays for one speck of light with its voltage, and blue costs more than red.",
        ]);
        p.Answer("blue. Red starts to glow at around 40%, blue only at around 60%, because it needs nearly 3 V.");
        return b.Circuit;
    }

    private static Circuit LessonCapacitor()
    {
        var (b, p, board) = BreadboardPage(7, BreadboardSize.Half,
            "A capacitor stores charge, like a bucket stores water. Filling and emptying it takes time, and that is how circuits measure time.");
        p.Y = BelowMeter;
        p.Pointer(board, 6, "1, YOUR TURN");
        b.Jumper(board.Hole("W3")!, board.Hole("A3")!, "Red");
        b.Plug(new TactileButton(), board, "E3", leg: 2, rotation: 1, label: "Fill");
        b.Plug(new Resistor { Resistance = 100 }, board, "H5", spacing: 4);
        b.Plug(new Capacitor { Capacitance = 1000e-6 }, board, "J9", rotation: 1, spacing: 2, label: "C1");
        b.Plug(new Resistor { Resistance = 1e3 }, board, "G9", spacing: 4);
        b.Plug(new LightEmittingDiode { Color = "Green" }, board, "J13", rotation: 1, spacing: 2);

        p.Pointer(board, 20, "2");
        b.Jumper(board.Hole("Z17")!, board.Hole("J17")!, "Red");
        b.Plug(new SlideSwitch(), board, "F17", label: "Charge");
        b.Plug(new Resistor { Resistance = 10e3 }, board, "H18", spacing: 4);
        b.Plug(new Capacitor { Capacitance = 470e-6 }, board, "J22", rotation: 1, spacing: 2, label: "C2");
        Multimeter(b, board, "G22", "Y25");

        p.Columns(
        [
            "1. Press Fill and let go. The light fades over a few seconds: C1 filled up while you pressed, and now empties through the light.",
            "2. Now slowly. Turn on Charge and watch the meter. C2 fills through 10 kΩ, a much narrower pipe: fast at first, then slower and slower as it gets full.\n\n" +
            "Turn Charge off. The meter stays put: a capacitor remembers. (Memory chips store each bit in a tiny one.)",
        ],
        [
            "How long? Multiply: resistance × capacitance gives the time to get about two thirds of the way. For C2: 10 000 Ω × 0.00047 F = 4.7 seconds. " +
            "Press Ctrl+R to empty everything, and time it: two thirds of 5 V is about 3.2 V.",
            "YOUR TURN. Make the green light take twice as long to fade, without changing its brightness.\n\n" +
            "Hint: a different resistor would change the brightness, so it has to be the bucket.",
        ]);
        p.Answer("click C1 and change its capacitance from 1000u to 2000u. Twice the bucket at the same flow lasts twice as long.");
        return b.Circuit;
    }

    private static Circuit LessonTransistor()
    {
        var (b, p, board) = BreadboardPage(8, BreadboardSize.Half,
            "A transistor is a switch with no moving parts. A tiny current into its middle leg lets a big one through. Your computer has billions of them.");
        void Wire(string from, string to, string color) => b.Jumper(board.Hole(from)!, board.Hole(to)!, color);
        void SwitchedLight(int column, string label, string color)
        {
            // Legs from the left: emitter, base, collector. The light hangs from + to the collector; the emitter goes to −.
            b.Plug(new Transistor(pnp: false), board, $"C{column + 2}", label: label);
            b.Plug(new Resistor { Resistance = 330 }, board, $"B{column + 2}", spacing: 2);
            b.Plug(new LightEmittingDiode { Color = color }, board, $"W{column + 4}", rotation: 1, spacing: 3);
            b.Plug(new Resistor { Resistance = 10e3 }, board, $"E{column + 1}", rotation: 1, spacing: 3);
            Wire($"A{column}", $"X{column}", "Black");
        }

        SwitchedLight(3, "Q1", "Red");
        Wire("Z9", "J9", "Red");
        b.Plug(new SlideSwitch(), board, "F9", label: "Switch");
        Wire("H10", "H4", "Yellow");
        p.Pointer(board, 5, "1, 2");

        SwitchedLight(17, "Q2", "Green");
        Wire("W23", "A23", "Red");
        b.Plug(new TactileButton(), board, "E23", leg: 2, rotation: 1, label: "Button");
        p.Pointer(board, 20, "YOUR TURN");

        p.Columns(
        [
            "1. Turn on the switch. It is not in the light's loop at all! It only feeds Q1's middle leg, the base, through 10 kΩ. That lets the light's own current through, " +
            "from the collector (right leg) to the emitter (left leg).",
            "2. Click Q1 and compare: about 0.4 mA into the base controls about 9 mA through the light. That is why a transistor can also amplify: " +
            "a small signal in, a bigger copy out.",
        ],
        [
            "YOUR TURN. Q2 and its light are ready, and so is the button, but nothing joins them. Add one wire so the button works the light.\n\n" +
            "Hint: the button's far side is the bottom of column 25. Which strip leads to Q2's base, through its 10 kΩ?",
            "Why the 10 kΩ? From base to emitter a transistor is a diode, like an LED: with nothing to limit it, far too much current would flow.\n\n" +
            "The transistors in the course How a Transistor Works do without. That kind, the MOSFET, listens to a voltage, and nothing flows into its gate. " +
            "This older kind, called bipolar, listens to a current.",
        ]);
        p.Answer("G25 to G18: the bottom of column 18 leads up through the 10 kΩ to the base in the top of column 18.");
        return b.Circuit;
    }

    private static Circuit LessonTransistorGates()
    {
        var (b, p, board) = BreadboardPage(9, BreadboardSize.Full,
            "Switches worked by other switches: that is all a logic gate is. Here are the three from the logic gates course, made from transistors.");
        void Wire(string from, string to, string color) => b.Jumper(board.Hole(from)!, board.Hole(to)!, color);
        void Input(int column, int baseColumn, string row, string label, string color)
        {
            b.Plug(new SlideSwitch(), board, $"F{column}", label: label);
            Wire($"J{column}", $"Z{column}", "Red");
            Wire($"{row}{column + 1}", $"{row}{baseColumn}", color);
        }
        void Transistor(int column, string label)
        {
            b.Plug(new Transistor(pnp: false), board, $"C{column + 2}", label: label);
            b.Plug(new Resistor { Resistance = 10e3 }, board, $"E{column + 1}", rotation: 1, spacing: 3);
        }
        void Light(int column, string color)
        {
            b.Plug(new LightEmittingDiode { Color = color }, board, $"W{column + 4}", rotation: 1, spacing: 3);
            b.Plug(new Resistor { Resistance = 330 }, board, $"B{column + 2}", spacing: 2);
        }

        p.Pointer(board, 7, "1. NOT");
        Transistor(5, "Q1");
        b.Plug(new LightEmittingDiode { Color = "Red" }, board, "A7", rotation: 3, spacing: 2);
        Wire("A5", "X5", "Black");
        b.Plug(new Resistor { Resistance = 470 }, board, "B7", spacing: 3);
        Wire("A10", "W10", "Red");
        Input(11, 6, "H", "NOT in", "Yellow");

        p.Pointer(board, 22, "2. AND");
        Transistor(17, "Q2");
        Transistor(23, "Q3");
        Light(17, "Green");
        Wire("A23", "X23", "Black");
        Wire("D17", "D25", "Orange");
        Input(27, 18, "G", "AND A", "Yellow");
        Input(31, 24, "I", "AND B", "Blue");

        p.Pointer(board, 43, "YOUR TURN: OR");
        Transistor(37, "Q4");
        Transistor(43, "Q5");
        Light(37, "Yellow");
        Wire("A37", "X37", "Black");
        Wire("A43", "X43", "Black");
        Input(47, 38, "G", "OR A", "Yellow");
        Input(51, 44, "I", "OR B", "Blue");

        p.Columns(
        [
            "1. NOT. The light is on by itself, fed through 470 Ω. When the switch turns Q1 on, Q1 gives the current an easier way to −, past the light, which goes out. On becomes off.",
            "2. AND. The light's current must go through Q2 and then through Q3, just like the two buttons in a row in lesson 5. Follow the orange wire between them.",
        ],
        [
            "YOUR TURN: OR. Two transistors side by side, so that either can let the current through. OR A works already. OR B does turn Q5 on, but Q5 is not in the light's loop yet. One wire will do it.\n\n" +
            "Hint: Q4 and Q5 both have their left legs on −. What about their right legs?",
            "A real chip holds circuits like these, only smaller, and mostly made of MOSFETs. In the next lesson you use one. To compare the two, open the folder Transistors vs Chip.",
        ]);
        p.Answer("join the right legs (the collectors): D39 to D45. Either transistor can now complete the loop.");
        return b.Circuit;
    }

    private static Circuit LessonChip()
    {
        var (b, p, board) = BreadboardPage(10, BreadboardSize.Full,
            "The 74HC08 holds four AND gates, ready made. A chip needs power of its own, and every input it uses must be told what it is: high or low.");
        var r = new Router(b);
        var a = Button(b, r, board, 3, "A");
        var bb = Button(b, r, board, 9, "B");
        Button(b, r, board, 15, "C");
        var chip = b.Plug(new Ic7408(), board, "F24", label: "Four AND gates");
        PowerChips(r, chip);
        r.Join("Yellow", a, chip.PinNumber(1));
        r.Join("Blue", bb, chip.PinNumber(2));
        r.Join("Green", chip.PinNumber(3), Led(b, board, 34, "Green"));
        Led(b, board, 42, "Red");
        p.Pointer(board, 10, "Buttons");
        p.Pointer(board, 27, "Chip");
        p.Pointer(board, 43, "Lights");

        p.Columns(
        [
            "1. The pins. With the notch on the left, pin 1 is at the bottom left (F24). They count along the bottom, then back along the top. " +
            "Click the chip for the full list, live.\n\nPower first, always: pin 14 to +, pin 7 to −.",
            "2. Gate 1 is pins 1 and 2 in, 3 out. A and B go in, and the green light shows A AND B. You cannot hold two buttons with one mouse, but you can look: " +
            "hold A, and pin 1 in the list goes high.",
        ],
        [
            "3. Why the resistor by each button? A button joins its pin to +, but when you let go, nothing would be joined to it at all. A real chip then reads whatever noise the pin picks up. " +
            "10 kΩ to − keeps it low until the button wins. This is called a pull-down.",
            "Only one mouse? Run a wire from the red rail to the strip of button A, the bottom of column 5 (Z4 to H5, say). A is now always on, and B alone works the light.",
        ],
        [
            "YOUR TURN. Use gate 2 (pins 4 and 5 in, 6 out) to make a three-way AND: the red light should need A and B and C. Three wires:\n" +
            "• gate 1's answer, pin 3, to pin 4\n• button C (bottom of column 17) to pin 5\n• pin 6 to the red light's resistor (column 42)\n\n" +
            "If the chip shows a warning on the way, click it and read why.",
        ]);
        p.Answer("H26 to H27 (pin 3 to pin 4), G17 to G28 (C to pin 5), G29 to G42 (pin 6 to the light). Any free hole in the same strips will do.");
        return b.Circuit;
    }

    private static Circuit LessonTimer()
    {
        var (b, p, board) = BreadboardPage(11, BreadboardSize.Half,
            "The 555 is one of the best-selling chips ever made. Give it two resistors and a capacitor, and it switches on and off for ever.");
        p.Y = BelowMeter;
        ClockModule(b, board, 7);
        Multimeter(b, board, "B9", "Y22");
        p.Pointer(board, 9, "555");

        p.Columns(
        [
            "1. It is lesson 7 on repeat. The capacitor fills through the resistors. At two thirds of the supply the 555 notices, turns its output off and starts to empty the capacitor. " +
            "At one third it turns on again and lets it fill.",
            "2. Watch it: the meter is on the capacitor. It swings between about 1.7 V and 3.3 V while the light blinks. Slow down the simulation with Speed, in the toolbar, to see it better.",
        ],
        [
            "3. How fast? Blinks per second = 1.44 ÷ ((RA + 2 × RB) × C). Here RA is 1 kΩ, RB 47 kΩ and C 10 µF, which makes about 1.5. Click the parts to find out which is which.",
            "YOUR TURN. Make it blink about twice as fast by changing one part. There are two good answers.\n\n" +
            "And if you made C a hundred times smaller? The light would seem to stay on, and with a loudspeaker you would hear a note.",
        ]);
        p.Answer("RB (yellow, purple, orange bands) to 22k, or the 10 µF capacitor to 4.7u or 5u. Changing RA makes hardly any difference: it is so small beside RB.");
        return b.Circuit;
    }

    private static Circuit LessonCounter()
    {
        var (b, p, board) = BreadboardPage(12, BreadboardSize.Full,
            "Time to build something. A 555 ticks, a 74HC161 counts the ticks, and four lights show the number in binary. The parts are in; the wiring is yours.");
        void Wire(string from, string to, string color) => b.Jumper(board.Hole(from)!, board.Hole(to)!, color);
        ClockModule(b, board, 4);
        b.Plug(new Ic74161(), board, "F30", label: "Counter");
        Wire("A30", "W30", "Red");      // VCC
        Wire("J37", "Y37", "Black");    // GND
        Wire("J30", "Z30", "Red");      // CLR̅ high: do not clear
        Wire("J36", "Z36", "Red");      // ENP and ENT high: count
        Wire("A36", "W36", "Red");
        Wire("A37", "W37", "Red");      // LOAD̅ high: do not load
        Wire("I32", "I33", "Black");    // the load inputs, not used, low
        foreach (int column in new[] { 33, 34, 35 }) Wire($"J{column}", $"Y{column}", "Black");
        foreach (var (column, worth) in new[] { (42, 8), (47, 4), (52, 2), (57, 1) })
        {
            b.Plug(KitLed("Red"), board, $"A{column}", rotation: 3, spacing: 2);
            p.Pointer(board, column, $"{worth}");
        }
        p.Pointer(board, 6, "Clock");
        p.Pointer(board, 33, "Counter");

        p.Columns(
        [
            "What is there. The clock from lesson 11, already blinking. The counter chip, with its power and the pins this circuit does not use tied to + or −. " +
            "And four lights, worth 8, 4, 2 and 1, which have their resistors built in.",
            "STEP 1. The clock's output is pin 3 of the 555: the bottom of column 6. Take it to the counter's clock input, pin 2: the bottom of column 31. " +
            "Click the counter. You can already see it counting in the pin list.",
        ],
        [
            "STEP 2. Bring out the number. In the top half:\n• QA (column 32) is worth 1\n• QB (column 33) is worth 2\n• QC (column 34) is worth 4\n• QD (column 35) is worth 8\n" +
            "Join each to its light. Any free hole in the strip will do.",
            "Watch it count from 0 to 15 and start again. If it does something else, two wires are swapped. Which two? Look for the light that changes at every tick: that must be the 1.",
        ],
        [
            "TAKE IT FURTHER. Make it start again after 9. When 8 and 2 are both on, CLR (pin 1) must go low. A 7400 NAND gate does just that, and there is room for one to the left of the counter. " +
            "First remove the red wire from pin 1, at the bottom of column 30.\n\nThen explore Ben Eater's folders: a whole computer is made of modules like this one.",
        ]);
        p.Answer("G6 to G31. Then B35 to B42 (8), C34 to C47 (4), D33 to D52 (2) and B32 to B57 (1). " +
                 "Up to 9: a 7400 with pin 1 in F20 and power on pins 14 and 7; QB and QD to its pins 1 and 2, and its pin 3 to H30.");
        return b.Circuit;
    }
}
