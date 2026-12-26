using LogicLab.Core.Components;
using LogicLab.Core.Model;

namespace LogicLab.Core.Examples;

// ---- The logic gates course ---------------------------------------------------------------------

public static partial class ExampleCircuits
{
    private static Lesson[] GateLessons =>
    [
        new("On and off", "Start here: switches, wires and lights, and how to connect them.", LessonOnAndOff),
        new("AND, OR, NOT", "The three gates everything else is built from.", LessonAndOrNot),
        new("NAND, NOR, XOR", "Three more gates: two with a twist, and the one that spots a difference.", LessonNandNorXor),
        new("From words to gates", "Turn a sentence such as \"sound the alarm if...\" into a circuit.", LessonWordsToGates),
        new("Counting in binary", "How a handful of on/off wires can hold a number.", LessonBinary),
        new("Adding", "Half adders, full adders, and how a chain of them adds big numbers.", LessonAdding),
        new("Choosing", "Multiplexers and decoders: circuits that pick one of many.", LessonChoosing),
        new("Remembering", "Feed a gate's output back to its input and it remembers.", LessonRemembering),
        new("Clocks and flip-flops", "Making everything happen at the same moment.", LessonFlipFlops),
        new("Counters and registers", "Chips that hold a whole number, and change it on the clock.", LessonCounters),
        new("An adding machine", "Put it all together: a machine that adds up a list of numbers.", LessonAddingMachine),
        new("Your own chips", "Put a circuit in a chip of your own, and chips inside chips.", LessonOwnChips),
    ];

    /// <summary>Two switches into a gate with a light on its output.</summary>
    private static Gate GateWithLight(Builder b, GateKind kind, double x, double y, string light)
    {
        var a = b.Switch(x, y, "A");
        var gate = b.Gate(kind, x + 140, y + 30);
        b.Wire(a.Outputs[0], gate.Inputs[0]);
        b.Wire(b.Switch(x, y + 60, "B").Outputs[0], gate.Inputs[1]);
        b.Wire(gate.Outputs[0], b.Led(x + 290, y + 30, light).Inputs[0]);
        return gate;
    }

    private static NumberDisplay Number(Builder b, double x, double y, int bits, string label)
    {
        var display = b.At(new NumberDisplay(), x, y, label);
        display.SetProperty("Bits", bits.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return display;
    }

    /// <summary>One hexadecimal digit, for four wires.</summary>
    private static NumberDisplay HexDigit(Builder b, double x, double y, string label, string color)
    {
        var display = Number(b, x, y, 4, label);
        display.SetProperty("Base", NumberDisplay.Hexadecimal);
        display.Color = color;
        return display;
    }

    private static Circuit LessonOnAndOff()
    {
        var b = new Builder();
        var p = new Page(b, GateLessons, 1);
        p.Heading("Everything a computer does is made of signals that are either on or off. In this lesson you make some, and carry them along wires.");
        const double x = Page.CircuitX;

        double y = p.Step("1. A switch and a light. Click the switch. The wire turns green, which means the signal is on, and the light comes on. " +
                          "Click again to turn it off.\n\nOn is also written 1, and off 0. You will see both.", 60);
        b.Wire(b.Switch(x, y, "Switch").Outputs[0], b.Led(x + 290, y, "Light").Inputs[0]);

        y = p.Step("2. One switch, three lights. A signal can go to as many places as you like: drag from the same dot again for each new wire. " +
                   "But each light listens to just one wire.", 180);
        var one = b.Switch(x, y + 60, "Switch");
        for (int i = 0; i < 3; i++) b.Wire(one.Outputs[0], b.Led(x + 290, y + 60 * i, "", "Yellow").Inputs[0]);

        y = p.Step("3. Other ways to make a signal. A button is on only while you hold it. A clock turns itself on and off, here once a second. " +
                   "Press F5 to stop all clocks, and again to start them.", 120);
        b.Wire(b.At(new PushButton(), x, y, "Button").Outputs[0], b.Led(x + 290, y, "", "Cyan").Inputs[0]);
        b.Wire(b.At(new ClockSource { Frequency = 1 }, x, y + 70, "Clock").Outputs[0], b.Led(x + 290, y + 70, "", "Cyan").Inputs[0]);

        y = p.Step("YOUR TURN. This light has no wire. Drag from the dot on the right of the switch to the dot on the left of the light, then try the switch.\n\n" +
                   "Went wrong? Ctrl+Z undoes it. To remove a wire, click it and press Del.", 60);
        b.Switch(x, y, "My switch");
        b.Led(x + 290, y, "My light", "Orange");

        p.Answer("one wire, from My switch to My light.");
        return b.Circuit;
    }

    private static Circuit LessonAndOrNot()
    {
        var b = new Builder();
        var p = new Page(b, GateLessons, 2);
        p.Heading("A gate looks at its inputs, on the left, and decides its output, on the right. These three are enough to build any computer.");
        const double x = Page.CircuitX;

        double y = p.Step("1. AND: on only when both inputs are on. Try all four ways to set A and B, and check them against this list, called a truth table:\n" +
                          "0 AND 0 = 0\n0 AND 1 = 0\n1 AND 0 = 0\n1 AND 1 = 1", 110);
        GateWithLight(b, GateKind.And, x, y, "A AND B");

        y = p.Step("2. OR: on when at least one input is on. Before you touch it, write down what you expect for the four rows:\n" +
                   "0 OR 0, 0 OR 1, 1 OR 0, 1 OR 1\nThen check.", 110);
        GateWithLight(b, GateKind.Or, x, y, "A OR B");

        y = p.Step("3. NOT: the opposite of its one input. The light is on now, although the switch is off. The little circle on its nose means \"the other way round\".", 60);
        var not = b.Gate(GateKind.Not, x + 150, y);
        b.Wire(b.Switch(x, y, "A").Outputs[0], not.Inputs[0]);
        b.Wire(not.Outputs[0], b.Led(x + 290, y, "NOT A").Inputs[0]);

        y = p.Step("YOUR TURN. Make the light come on only when A is on and B is off. The gates are here; add the four missing wires.\n\n" +
                   "Hint: say it as \"A AND (NOT B)\". Which gate must B go through first?", 120);
        b.Switch(x, y, "My A");
        b.Switch(x, y + 70, "My B");
        b.Gate(GateKind.Not, x + 100, y + 70, "My NOT");
        b.Gate(GateKind.And, x + 200, y + 20, "My AND");
        b.Led(x + 340, y + 20, "A but not B", "Orange");

        p.Answer("A to the AND's top input; B to the NOT; the NOT to the AND's bottom input; the AND to the light.");
        return b.Circuit;
    }

    private static Circuit LessonNandNorXor()
    {
        var b = new Builder();
        var p = new Page(b, GateLessons, 3);
        p.Heading("Three more gates. The first two are gates you know with a NOT on the end. The third is new, and very useful.");
        const double x = Page.CircuitX;

        double y = p.Step("1. NAND: \"not AND\". Off only when both inputs are on. Spot the circle on its nose, the same as on a NOT.\n\n" +
                          "It is the easiest gate to make from transistors, so real chips are full of them.", 110);
        GateWithLight(b, GateKind.Nand, x, y, "A NAND B");

        y = p.Step("2. NOR: \"not OR\". On only when both inputs are off.", 110);
        GateWithLight(b, GateKind.Nor, x, y, "A NOR B");

        y = p.Step("3. XOR: \"exclusive or\". On when the inputs are different.\n\nIt works like a light on the stairs, with a switch at the top and one at the " +
                   "bottom: whichever you flip, the light changes. Try it.", 110);
        GateWithLight(b, GateKind.Xor, x, y, "A XOR B");

        y = p.Step("YOUR TURN. Turn a NAND into a NOT: make the light show the opposite of the switch, using only this gate. You need three wires.\n\n" +
                   "Hint: look at the first and last rows of NAND, 0 NAND 0 = 1 and 1 NAND 1 = 0. What do their inputs have in common?", 80);
        b.Switch(x, y + 10, "My switch");
        b.Gate(GateKind.Nand, x + 140, y + 10, "My NAND");
        b.Led(x + 290, y + 10, "NOT", "Orange");

        p.Answer("the switch to both inputs of the NAND, and the NAND to the light. See the example \"NAND Is Universal\" for how far this goes.");
        return b.Circuit;
    }

    private static Circuit LessonWordsToGates()
    {
        var b = new Builder();
        var p = new Page(b, GateLessons, 4);
        p.Heading("Designing a circuit starts with a sentence. Look for the words and, or and not: each one becomes a gate.");
        const double x = Page.CircuitX;

        double y = p.Step("1. A burglar alarm. \"Sound the alarm if it is armed AND (the door OR the window is open).\"\n\n" +
                          "The part in brackets goes first, just as in arithmetic, so the OR comes before the AND. Follow the green wires as you flip the switches.", 180);
        var armed = b.Switch(x, y, "Armed");
        var door = b.Switch(x, y + 70, "Door open");
        var window = b.Switch(x, y + 140, "Window open");
        var or = b.Gate(GateKind.Or, x + 130, y + 100);
        var and = b.Gate(GateKind.And, x + 260, y + 50);
        b.Wire(door.Outputs[0], or.Inputs[0]);
        b.Wire(window.Outputs[0], or.Inputs[1]);
        b.Wire(armed.Outputs[0], and.Inputs[0]);
        b.Wire(or.Outputs[0], and.Inputs[1]);
        b.Wire(and.Outputs[0], b.Led(x + 390, y + 50, "Alarm", "Red").Inputs[0]);

        y = p.Step("2. A safe machine. \"Run if the left button AND the right button are pressed, AND NOT stop.\"\n\n" +
                   "Needing both hands on the buttons keeps them out of the machine. Real presses work this way.", 180);
        var left = b.Switch(x, y, "Left hand");
        var right = b.Switch(x, y + 70, "Right hand");
        var stop = b.Switch(x, y + 140, "Stop");
        var both = b.Gate(GateKind.And, x + 130, y + 30);
        var not = b.Gate(GateKind.Not, x + 140, y + 140);
        var run = b.Gate(GateKind.And, x + 260, y + 70);
        b.Wire(left.Outputs[0], both.Inputs[0]);
        b.Wire(right.Outputs[0], both.Inputs[1]);
        b.Wire(stop.Outputs[0], not.Inputs[0]);
        b.Wire(both.Outputs[0], run.Inputs[0]);
        b.Wire(not.Outputs[0], run.Inputs[1]);
        b.Wire(run.Outputs[0], b.Led(x + 390, y + 70, "Run").Inputs[0]);

        y = p.Step("YOUR TURN. A greenhouse fan. \"Turn on if (automatic is on AND it is hot), OR if manual is on.\"\n\n" +
                   "Both gates are here. Add the five wires, then test it: write the table of all eight ways to set the switches and check every row.", 180);
        b.Switch(x, y, "Automatic");
        b.Switch(x, y + 70, "Hot");
        b.Switch(x, y + 140, "Manual");
        b.Gate(GateKind.And, x + 130, y + 30, "My AND");
        b.Gate(GateKind.Or, x + 260, y + 90, "My OR");
        b.Led(x + 390, y + 90, "Fan", "Orange");

        p.Answer("Automatic and Hot to the AND; the AND and Manual to the OR; the OR to the fan. It is on in five of the eight rows.");
        return b.Circuit;
    }

    private static Circuit LessonBinary()
    {
        var b = new Builder();
        var p = new Page(b, GateLessons, 5);
        p.Heading("One wire can only say 0 or 1. Several wires together can hold a number, if each one is worth twice the one before.");
        const double x = Page.CircuitX;

        double y = p.Step("1. Four wires, worth 1, 2, 4 and 8. The number is the sum of those that are on: 4 and 1 make 5.\n\n" +
                          "Make 3, then 10, then the biggest number you can. Then count up from 0 and watch how often each switch has to move.\n\n" +
                          "YOUR TURN. Wire up the fifth switch, worth 16, to the display's free input. What is the biggest number now?", 330);
        var display = Number(b, x + 260, y + 60, 5, "Number");
        for (int i = 0; i < 5; i++)
        {
            var bit = b.Switch(x, y + 70 * i, $"{1 << i}");
            if (i < 4) b.Wire(bit.Outputs[0], display.Inputs[i]);
        }

        y = p.Step("2. Hexadecimal. People write four bits as one digit: 0 to 9, then A to F for 10 to 15. " +
                   "Set the switches (the top one is worth 1) and compare the two displays.\n\nEach digit is exactly four wires, which is why programmers like it.", 130);
        var dip = b.At(new DipSwitch { Value = 12 }, x, y + 5, "Bits");
        var hex = HexDigit(b, x + 160, y, "Hex", "Cyan");
        var plain = Number(b, x + 300, y, 4, "Decimal");
        b.Bus(dip, 0, hex, 0, 4);
        b.Bus(dip, 0, plain, 0, 4);

        p.Answer("a wire from switch 16 to the display's lowest input. With all five on it shows 31: each extra wire doubles how far you can count.");
        return b.Circuit;
    }

    private static Circuit LessonAdding()
    {
        var b = new Builder();
        var p = new Page(b, GateLessons, 6);
        p.Heading("Adding in binary works as on paper: add a column, write down one digit, and carry the rest to the next column.");
        const double x = Page.CircuitX;

        double y = p.Step("1. The half adder adds two bits. In binary 1\u00a0+\u00a01 is 10: write 0, carry 1.\n" +
                          "The sum is on when just one input is: that is XOR. The carry is on when both are: that is AND.", 120);
        var a = b.Switch(x, y, "A");
        var bb = b.Switch(x, y + 70, "B");
        var sum = b.Gate(GateKind.Xor, x + 150, y);
        var carry = b.Gate(GateKind.And, x + 150, y + 70);
        foreach (var gate in new[] { sum, carry })
        {
            b.Wire(a.Outputs[0], gate.Inputs[0]);
            b.Wire(bb.Outputs[0], gate.Inputs[1]);
        }
        b.Wire(sum.Outputs[0], b.Led(x + 300, y, "Sum (worth 1)").Inputs[0]);
        b.Wire(carry.Outputs[0], b.Led(x + 300, y + 70, "Carry (worth 2)", "Yellow").Inputs[0]);

        y = p.Step("2. The full adder also takes the carry from the column before (Cin), so it adds three bits. Inside are two half adders and an OR gate; here it is a chip.\n\n" +
                   "Two of them in a row add 2-bit numbers. Follow the carry from Cout of the first to Cin of the second. Try 3 + 3.\n\n" +
                   "YOUR TURN. Add a third column, so it can add up to 7\u00a0+\u00a07. The adder is waiting. Wire up:\n" +
                   "• A4 and B4 to A and B\n• the second adder's Cout to Cin\n• S and Cout to the display's last two inputs\n" +
                   "One of those inputs is taken. That is fine: a new wire replaces the old one.", 400);
        var total = Number(b, x + 380, y + 130, 4, "Total");
        Component? before = null;
        for (int i = 0; i < 3; i++)
        {
            double row = y + 140 * i;
            int worth = 1 << i;
            var first = b.Switch(x, row, $"A{worth}");
            var second = b.Switch(x, row + 60, $"B{worth}");
            var adder = b.At(new FullAdder(), x + 150, row, $"Column worth {worth}");
            if (i == 2) break;
            b.Wire(first.Outputs[0], adder.Inputs[0]);
            b.Wire(second.Outputs[0], adder.Inputs[1]);
            if (before is not null) b.Wire(before.Outputs[1], adder.Inputs[2]);
            b.Wire(adder.Outputs[0], total.Inputs[i]);
            before = adder;
        }
        b.Wire(before!.Outputs[1], total.Inputs[2]);

        p.Answer("A4 to A, B4 to B, the middle adder's Cout to Cin; then S to the display's third input and Cout to its fourth. 7\u00a0+\u00a07 shows 14.");
        return b.Circuit;
    }

    private static Circuit LessonChoosing()
    {
        var b = new Builder();
        var p = new Page(b, GateLessons, 7);
        p.Heading("A computer is always choosing: which number to add, which part of memory to read. These circuits do the choosing.");
        const double x = Page.CircuitX;

        double y = p.Step("1. A multiplexer (mux) passes on one of its inputs. When Select is off you see the first input; when it is on, the second. " +
                          "The other one is ignored.\n\nThe AND gates act as doors, and the NOT makes sure only one is open. Set the inputs differently and flip Select.", 180);
        var first = b.Switch(x, y, "First");
        var second = b.Switch(x, y + 70, "Second");
        var select = b.Switch(x, y + 140, "Select");
        var not = b.Gate(GateKind.Not, x + 110, y + 40);
        var door1 = b.Gate(GateKind.And, x + 210, y + 10);
        var door2 = b.Gate(GateKind.And, x + 210, y + 110);
        var or = b.Gate(GateKind.Or, x + 320, y + 60);
        b.Wire(select.Outputs[0], not.Inputs[0]);
        b.Wire(first.Outputs[0], door1.Inputs[0]);
        b.Wire(not.Outputs[0], door1.Inputs[1]);
        b.Wire(second.Outputs[0], door2.Inputs[0]);
        b.Wire(select.Outputs[0], door2.Inputs[1]);
        b.Wire(door1.Outputs[0], or.Inputs[0]);
        b.Wire(door2.Outputs[0], or.Inputs[1]);
        b.Wire(or.Outputs[0], b.Led(x + 440, y + 60, "Chosen").Inputs[0]);

        y = p.Step("2. A decoder does the reverse: a number goes in, and the one output with that number turns on. Memory uses one to find the right row.\n\n" +
                   "Set the number to 0, 1, 2 and 3. EN (enable) must be on, or no output is.", 180);
        var decoder = b.At(new Decoder2To4(), x + 160, y);
        b.Wire(b.Switch(x, y, "1").Outputs[0], decoder.Inputs[0]);
        b.Wire(b.Switch(x, y + 70, "2").Outputs[0], decoder.Inputs[1]);
        b.Wire(b.Switch(x, y + 140, "Enable").Outputs[0], decoder.Inputs[2]);
        for (int i = 0; i < 4; i++) b.Wire(decoder.Outputs[i], b.Led(x + 340 + i % 2 * 60, y + 45 * i, "", "Yellow").Inputs[0]);

        y = p.Step("YOUR TURN. One mux can be any gate! A and B choose one of the four switches, so the switches are the gate's truth table: " +
                   "the one marked 0,1 is the answer for A = 0, B = 1.\n\nThey are all off now. Set them so the light shows A XOR B. No wires needed.\n\n" +
                   "Chips called FPGAs are built from thousands of these, and can become any circuit.", 340);
        var mux = b.At(new Mux4(), x + 220, y + 50);
        string[] rows = ["0,0", "0,1", "1,0", "1,1"];
        for (int i = 0; i < 4; i++) b.Wire(b.Switch(x, y + 60 * i, rows[i]).Outputs[0], mux.Inputs[i]);
        b.Wire(b.Switch(x + 110, y + 230, "B").Outputs[0], mux.Inputs[4]);
        b.Wire(b.Switch(x + 110, y + 300, "A").Outputs[0], mux.Inputs[5]);
        b.Wire(mux.Outputs[0], b.Led(x + 400, y + 70, "Any gate", "Orange").Inputs[0]);

        p.Answer("turn on 0,1 and 1,0. XOR is on when the inputs differ, and those are the two rows where they do. For AND, turn on only 1,1.");
        return b.Circuit;
    }

    private static Circuit LessonRemembering()
    {
        var b = new Builder();
        var p = new Page(b, GateLessons, 8);
        p.Heading("So far the lights depended only on the switches right now. Join an output back to an input and a circuit can remember what happened before.");
        const double x = Page.CircuitX;

        double y = p.Step("1. A loop. Press the button and let go. The light stays on: the OR gate's own output now keeps it on.\n\n" +
                          "It remembers that you pressed, but can never forget. Only cutting the loop turns it off: click the wire that leads back into the gate and press Del.", 80);
        var set = b.At(new PushButton(), x, y, "Press me");
        var loop = b.Gate(GateKind.Or, x + 140, y);
        b.Wire(set.Outputs[0], loop.Inputs[0]);
        b.Wire(loop.Outputs[0], loop.Inputs[1]);
        b.Wire(loop.Outputs[0], b.Led(x + 290, y, "Stuck on").Inputs[0]);

        y = p.Step("2. The SR latch. Two NOR gates, each feeding the other. Set turns Q on, Reset turns it off, and in between it holds.\n\n" +
                   "That is one bit of memory. The fast memory in a processor is made of loops like this.", 160);
        var reset = b.At(new PushButton(), x, y, "Reset");
        var s = b.At(new PushButton(), x, y + 100, "Set");
        var top = b.Gate(GateKind.Nor, x + 140, y + 10);
        var bottom = b.Gate(GateKind.Nor, x + 140, y + 90);
        b.Wire(reset.Outputs[0], top.Inputs[0]);
        b.Wire(bottom.Outputs[0], top.Inputs[1]);
        b.Wire(top.Outputs[0], bottom.Inputs[0]);
        b.Wire(s.Outputs[0], bottom.Inputs[1]);
        b.Wire(top.Outputs[0], b.Led(x + 290, y + 10, "Q").Inputs[0]);
        b.Wire(bottom.Outputs[0], b.Led(x + 290, y + 90, "NOT Q", "Red").Inputs[0]);

        y = p.Step("3. The D latch is easier to use. While EN (enable) is on, Q copies D. Turn EN off and Q keeps its value, whatever D does.", 110);
        var latch = b.At(new DLatch(), x + 130, y);
        b.Wire(b.Switch(x, y, "D").Outputs[0], latch.Inputs[0]);
        b.Wire(b.Switch(x, y + 60, "EN").Outputs[0], latch.Inputs[1]);
        b.Wire(latch.Outputs[0], b.Led(x + 340, y + 20, "Q").Inputs[0]);

        y = p.Step("YOUR TURN. Give the loop from step 1 an Off button. The signal now goes through an AND gate, which can break the loop. Three wires are missing.\n\n" +
                   "Hint: the loop should hold while Off is NOT pressed.", 130);
        var on = b.At(new PushButton(), x, y, "On");
        b.At(new PushButton(), x, y + 80, "Off");
        var myOr = b.Gate(GateKind.Or, x + 110, y, "My OR");
        b.Gate(GateKind.Not, x + 110, y + 80, "My NOT");
        var myAnd = b.Gate(GateKind.And, x + 240, y + 20, "My AND");
        b.Wire(on.Outputs[0], myOr.Inputs[0]);
        b.Wire(myOr.Outputs[0], myAnd.Inputs[0]);
        b.Wire(myAnd.Outputs[0], b.Led(x + 370, y + 20, "Lamp", "Orange").Inputs[0]);

        p.Answer("Off to the NOT; the NOT to the AND's free input; and the AND's output back to the OR's free input, which closes the loop.");
        return b.Circuit;
    }

    private static Circuit LessonFlipFlops()
    {
        var b = new Builder();
        var p = new Page(b, GateLessons, 9);
        p.Heading("With thousands of latches it must be clear when each one may change. The answer is a clock, and memory that only looks at the moment it ticks.");
        const double x = Page.CircuitX;

        double y = p.Step("1. Latch or flip-flop? Both chips get the same D and the same clock, here a switch.\n\n" +
                          "Turn Clock on, then flip D a few times. The latch follows along. The flip-flop does not: it copied D at the instant the clock " +
                          "went from off to on, and now waits for the next time.", 240);
        var d = b.Switch(x, y + 30, "D");
        var tick = b.Switch(x, y + 130, "Clock");
        var latch = b.At(new DLatch(), x + 140, y);
        var flip = b.At(new DFlipFlop(), x + 140, y + 120);
        foreach (var chip in new Component[] { latch, flip })
        {
            b.Wire(d.Outputs[0], chip.Inputs[0]);
            b.Wire(tick.Outputs[0], chip.Inputs[1]);
        }
        b.Wire(latch.Outputs[0], b.Led(x + 370, y + 20, "Latch", "Yellow").Inputs[0]);
        b.Wire(flip.Outputs[0], b.Led(x + 370, y + 140, "Flip-flop").Inputs[0]);

        y = p.Step("2. A flip-flop that disagrees with itself. Its opposite output (~Q, drawn as a Q with a line over it) goes back into D, so at every tick it changes its mind. " +
                   "Half blinks at half the speed of the clock.\n\n" +
                   "YOUR TURN. Do the same with the second flip-flop, but let the first one's ~Q be its clock. Then light Quarter with its Q. That is three wires.\n\n" +
                   "Now read Quarter as worth 2 and Half as worth 1. What are the lights doing?", 290);
        var clock = b.At(new ClockSource { Frequency = 1 }, x, y + 40, "1 per second");
        var half = b.At(new DFlipFlop(), x + 140, y, "First");
        b.Wire(clock.Outputs[0], half.Inputs[1]);
        b.Wire(half.Outputs[1], half.Inputs[0]);
        b.Wire(half.Outputs[0], b.Led(x + 370, y + 20, "Half").Inputs[0]);
        b.At(new DFlipFlop(), x + 140, y + 180, "Second");
        b.Led(x + 370, y + 200, "Quarter", "Orange");

        p.Answer("the second flip-flop's ~Q to its own D, the first one's ~Q to its CLK, and its Q to Quarter. The lights count 0, 1, 2, 3 in binary, over and over.");
        return b.Circuit;
    }

    private static Circuit LessonCounters()
    {
        var b = new Builder();
        var p = new Page(b, GateLessons, 10);
        p.Heading("Put four flip-flops side by side on one clock and you can store a number from 0 to 15. Two chips do this, for two different jobs.");
        const double x = Page.CircuitX;

        double y = p.Step("1. The register keeps a number until you give it another. Set the switches, turn on Load and press Store. " +
                          "Change the switches: the number stays. Turn Load off and even Store does nothing.\n\nA processor does its work in a few registers.", 240);
        var dip = b.At(new DipSwitch { Value = 6 }, x, y, "Input");
        var register = b.At(new Register4(), x + 170, y);
        var load = b.Switch(x, y + 140, "Load");
        var store = b.At(new PushButton(), x, y + 200, "Store");
        b.Bus(dip, 0, register, 0, 4);
        b.Wire(load.Outputs[0], register.Inputs[4]);
        b.Wire(store.Outputs[0], register.Inputs[5]);
        b.Bus(register, 0, Number(b, x + 390, y + 10, 4, "Stored"), 0, 4);

        y = p.Step("2. The counter adds 1 at every tick while EN (enable) is on. After 15 it starts again at 0. CLR (clear) sets it to 0 at any time.\n\n" +
                   "YOUR TURN. Make it count 0 to 9 and start again, as each digit of a clock does. It must clear itself when it reaches 10, " +
                   "which is 8 and 2: the first moment that Q3 and Q1 are both on.\n\nThe AND gate is there. Add three wires.", 280);
        var counter = b.At(new Counter4(), x + 170, y);
        b.Wire(b.At(new ToggleSwitch { IsOn = true }, x, y + 60, "Enable").Outputs[0], counter.Inputs[5]);
        b.Wire(b.At(new ClockSource { Frequency = 2 }, x, y + 130, "Clock").Outputs[0], counter.Inputs[6]);
        b.Bus(counter, 0, Number(b, x + 390, y + 10, 4, "Count"), 0, 4);
        b.Gate(GateKind.And, x + 200, y + 230, "My AND");

        p.Answer("Q1 and Q3 to the AND gate's inputs, and the AND to CLR. The 10 is there for only an instant, too short to see.");
        return b.Circuit;
    }

    private static Circuit LessonAddingMachine()
    {
        var b = new Builder();
        var p = new Page(b, GateLessons, 11);
        p.Heading("Your first computer, nearly. It keeps a running total: set a number, press Add, set another, press Add. All its parts are from earlier lessons.");
        double y = p.Y;
        p.Text(0, y, 25, "INPUT (lesson 5)\nThe number to add, with the top switch worth 1.", 11);
        p.Text(200, y, 31, "ADDER (lesson 6)\nFour full adders in one chip. A is the total so far, B the input. It always shows their sum on S.", 11);
        p.Text(450, y, 31, "REGISTER (lesson 10)\nHolds the total. At each press of Add it takes whatever is on its D inputs.", 11);
        p.Text(700, y, 25, "DISPLAY\nThe total. After 15 it starts again at 0.", 11);
        y += 130;

        var input = b.At(new DipSwitch { Value = 3 }, 40, y + 80, "Input");
        var adder = b.At(new Adder4(), 230, y);
        var register = b.At(new Register4(), 520, y);
        var total = Number(b, 740, y + 10, 4, "Total");
        b.Bus(input, 0, adder, 4, 4);
        b.Bus(register, 0, total, 0, 4);
        b.Wire(b.At(new Constant(), 420, y + 110).Outputs[0], register.Inputs[4]);
        b.Wire(b.At(new PushButton(), 410, y + 180, "Add").Outputs[0], register.Inputs[5]);
        b.Wire(b.At(new PushButton(), 410, y + 240, "Clear").Outputs[0], register.Inputs[6]);

        p.Y = y + 300;
        p.Columns(
        [
            "YOUR TURN. Two sets of four wires are missing, and each makes half of a loop:\n\n" +
            "1. The sum must reach the register: S0-S3 of the adder to D0-D3 of the register.\n" +
            "2. The total must come back to be added to: Q0-Q3 of the register to A0-A3 of the adder.",
        ],
        [
            "Then test it. Press Clear, set 3 and press Add, set 5 and press Add. You should see 8.\n\n" +
            "Why does the loop not run away? Because the register only looks at the moment you press Add. That is what lesson 9 was for.",
        ],
        [
            "TAKE IT FURTHER. Swap the adder for an ADD / SUB chip and a switch, so it can subtract too. Or replace the Add button by a clock and " +
            "watch it count in threes.\n\nA processor is this loop, plus a list of instructions saying what to do at each tick.",
        ]);
        p.Answer("S0 to D0, S1 to D1, S2 to D2, S3 to D3; Q0 to A0, Q1 to A1, Q2 to A2, Q3 to A3. The finished machine is the example \"Accumulator\", under Using Chips.");
        return b.Circuit;
    }

    // ---- Lesson 12: chips made of circuits ------------------------------------------------------
    //
    // Their ids are fixed, and so are those of the parts inside, so that opening the lesson again gives the same chips.

    private static ChipDefinition HalfAdderChip()
    {
        var b = new Builder();
        var a = b.Switch(0, 0, "A");
        var c = b.Switch(0, 100, "B");
        var sum = b.Gate(GateKind.Xor, 160, 0);
        var carry = b.Gate(GateKind.And, 160, 100);
        foreach (var gate in new[] { sum, carry })
        {
            b.Wire(a.Outputs[0], gate.Inputs[0]);
            b.Wire(c.Outputs[0], gate.Inputs[1]);
        }
        b.Wire(sum.Outputs[0], b.Led(340, 0, "S").Inputs[0]);
        b.Wire(carry.Outputs[0], b.Led(340, 100, "C").Inputs[0]);
        return b.Chip(1, "Half Adder", "Adds two bits: S is their sum, C the carry. An XOR gate and an AND gate.");
    }

    private static ChipDefinition FullAdderChip(ChipDefinition half)
    {
        var b = new Builder();
        b.Circuit.UseChips([half]);
        var first = b.At(new CustomChip(b.Circuit.Chips, half.Id), 180, 0);
        var second = b.At(new CustomChip(b.Circuit.Chips, half.Id), 400, 60);
        var or = b.Gate(GateKind.Or, 620, 160);
        b.Wire(b.Switch(0, 0, "A").Outputs[0], first.Inputs[0]);
        b.Wire(b.Switch(0, 80, "B").Outputs[0], first.Inputs[1]);
        b.Wire(b.Switch(0, 180, "CIN").Outputs[0], second.Inputs[1]);
        b.Wire(first.Outputs[0], second.Inputs[0]);
        b.Wire(first.Outputs[1], or.Inputs[1]);
        b.Wire(second.Outputs[1], or.Inputs[0]);
        b.Wire(second.Outputs[0], b.Led(780, 80, "S").Inputs[0]);
        b.Wire(or.Outputs[0], b.Led(780, 160, "COUT").Inputs[0]);
        return b.Chip(2, "Full Adder", "Adds two bits and a carry. Two half adders and an OR gate.");
    }

    private static Circuit LessonOwnChips()
    {
        var b = new Builder();
        var p = new Page(b, GateLessons, 12);
        ChipDefinition half = HalfAdderChip(), full = FullAdderChip(half);
        b.Circuit.UseChips([half, full]);
        CustomChip Half(double x, double y, string label = "") => b.At(new CustomChip(b.Circuit.Chips, half.Id), x, y, label);

        p.Heading("Nobody can keep a thousand gates in their head. The trick is to build something small, put it in a box, and from then on think only of the box.");
        const double x = Page.CircuitX;

        double y = p.Step("1. A chip with a circuit inside. This is the half adder of lesson 6: S is the sum of A and B, and C the carry. Try the switches.\n\n" +
                          "Now double-click the chip. A tab opens with its inside: just two gates. The switches there are the chip's inputs and the lights its outputs, " +
                          "named by their labels. Close the tab to come back.", 130);
        var one = Half(x + 150, y);
        b.Wire(b.Switch(x, y, "A").Outputs[0], one.Inputs[0]);
        b.Wire(b.Switch(x, y + 80, "B").Outputs[0], one.Inputs[1]);
        b.Wire(one.Outputs[0], b.Led(x + 340, y, "S").Inputs[0]);
        b.Wire(one.Outputs[1], b.Led(x + 340, y + 80, "C").Inputs[0]);

        y = p.Step("YOUR TURN. Two half adders and an OR make a full adder, which adds three bits. It needs three more wires:\n\n" +
                   "The sum of the first goes on to be added to Carry in, by the second. The second's sum is the answer.\n\n" +
                   "Does it work? Then put it in a chip. Drag a box around this whole circuit, from above the switch P to below the last light, and press Ctrl+M. Give it a name. " +
                   "It is now in the Chips menu on the left, under My Chips, for this circuit and every other.", 240);
        var first = Half(x + 150, y, "First");
        var second = Half(x + 340, y + 60, "Second");
        var or = b.Gate(GateKind.Or, x + 520, y + 160);
        b.Wire(b.Switch(x, y, "P").Outputs[0], first.Inputs[0]);
        b.Wire(b.Switch(x, y + 80, "Q").Outputs[0], first.Inputs[1]);
        b.Switch(x, y + 180, "Carry in");
        b.Wire(first.Outputs[1], or.Inputs[1]);
        b.Wire(second.Outputs[1], or.Inputs[0]);
        b.Led(x + 680, y + 60, "Sum", "Orange");
        b.Wire(or.Outputs[0], b.Led(x + 680, y + 160, "Carry out", "Orange").Inputs[0]);

        y = p.Step("2. Chips inside chips. Four full adders in a row add numbers up to 15, each handing its carry to the next. " +
                   "Double-click one, and then a half adder inside it.\n\n" +
                   "Counted all the way down there are dozens of parts here, yet at every level you see only a few. A real processor is made the same way: " +
                   "gates in adders, adders in a calculating unit, and that beside a few registers. There is one in the examples, under Processor from Gates.\n\n" +
                   "To change a chip, change its inside and press Ctrl+S. Every copy in your open circuits changes with it.", 480);
        var left = b.At(new DipSwitch { Value = 9 }, x, y, "First number");
        var right = b.At(new DipSwitch { Value = 5 }, x, y + 180, "Second number");
        var answer = Number(b, x + 440, y + 120, 5, "Answer");
        CustomChip? before = null;
        for (int i = 0; i < 4; i++)
        {
            var adder = b.At(new CustomChip(b.Circuit.Chips, full.Id), x + 200, y + 110 * i);
            b.Wire(left.Outputs[i], adder.Inputs[0]);
            b.Wire(right.Outputs[i], adder.Inputs[1]);
            if (before is not null) b.Wire(before.Outputs[1], adder.Inputs[2]);
            b.Wire(adder.Outputs[0], answer.Inputs[i]);
            before = adder;
        }
        b.Wire(before!.Outputs[1], answer.Inputs[4]);

        p.Answer("S of the first half adder to A of the second, Carry in to B of the second, and S of the second to Sum.");
        return b.Circuit;
    }

    private static Circuit RomMessage()
    {
        var b = new Builder();
        var clock = b.At(new ClockSource { Frequency = 2 }, 0, 140, "Clock");
        var counter = b.At(new Counter4(), 140, 40);
        b.Wire(b.At(new Constant(), 0, 60).Outputs[0], counter.Inputs[5]);
        b.Wire(clock.Outputs[0], counter.Inputs[6]);
        var rom = b.At(new Rom256x8 { Contents = "76 ; H\n79 ; E\n38 ; L\n38 ; L\n3F ; O" }, 360, 40, "Message");
        b.Bus(counter, 0, rom, 0, 3);
        b.Bus(rom, 0, b.At(new SevenSegmentDisplay(), 620, 60), 0, 8);
        b.Note(0, -110, "The ROM holds one byte for each letter: its eight bits switch the eight segments of the display (bit 0 is a, bit 7 the dot).\n" +
                        "The counter steps through addresses 0 to 7, of which the last three are empty.\n" +
                        "Select the ROM to change its bytes. Try 3F 06 5B 4F 66 6D 7D 07.");
        return b.Circuit;
    }
}
