using LogicLab.Core.Electronics;
using LogicLab.Core.Electronics.Computer;
using LogicLab.Core.Model;

namespace LogicLab.Core.Examples;

// ---- Neural networks ----------------------------------------------------------------------------
//
// A neuron adds up its inputs, each times a weight, and fires when the sum passes a threshold. On a breadboard: a
// potentiometer turns an input down to a fraction of its voltage (the weight), equal resistors into one strip average
// those voltages (the sum), and an op-amp compares the result with another potentiometer (the threshold).

public static partial class ExampleCircuits
{
    /// <summary>
    /// A 10 kΩ potentiometer in the centre channel, its legs in row F: A (column) to −, B (column + 2) for the voltage
    /// to turn down. The wiper (column + 1) then has <paramref name="percent"/> of it. Returns the wiper.
    /// </summary>
    private static Pin Knob(Builder b, Router r, Breadboard board, int column, string label, int percent, Pin? input)
    {
        var pot = b.Plug(new Potentiometer { Position = percent }, board, $"F{column}", label: label);
        r.Rail(pot.Terminals[0], plus: false);
        if (input is null) r.Rail(pot.Terminals[1], plus: true);
        else r.Join("Yellow", input, pot.Terminals[1]);
        return pot.Terminals[2];
    }

    /// <summary>
    /// One neuron whose two weights and threshold are knobs. The sum strip averages the two weighted inputs, so it is at
    /// 5 V × (w1·A + w2·B) / 2. The threshold knob sits on 2.5 V (10 kΩ in series with its own 10 kΩ), so its wiper is at
    /// 5 V × T / 2 and the neuron fires exactly when w1·A + w2·B > T, all read straight off the knobs.
    /// </summary>
    private static Circuit OneNeuron()
    {
        var b = new Builder(CircuitStyle.Breadboard);
        var board = b.Board(BreadboardSize.Full, 0, 0);
        PowerTheRails(b, board, 5);
        var r = new Router(b);

        // The inputs. The weight knobs themselves pull a switched-off input down to −.
        Pin Input(int column, string label)
        {
            var slide = b.Plug(new SlideSwitch(), board, $"F{column}", label: label);
            r.Rail(slide.Terminals[0], plus: true);
            return slide.Terminals[1];
        }
        var weightA = Knob(b, r, board, 13, "Weight A", 60, Input(3, "A"));
        var weightB = Knob(b, r, board, 19, "Weight B", 60, Input(8, "B"));

        // The sum: 100 kΩ from each wiper, meeting in strip 24.
        b.Plug(new Resistor { Resistance = 100e3 }, board, "G14", spacing: 4);
        b.Plug(new Resistor { Resistance = 100e3 }, board, "G20", spacing: 4);
        var sum = board.Hole("H24")!;
        r.Join("Blue", board.Hole("H18")!, sum);

        // The threshold: 10 kΩ from + in series with the knob's own 10 kΩ.
        var threshold = b.Plug(new Potentiometer { Position = 30 }, board, "F26", label: "Threshold");
        r.Rail(threshold.Terminals[0], plus: false);
        b.Plug(new Resistor { Resistance = 10e3 }, board, "J28", rotation: 1, spacing: 3);

        var amp = b.Plug(new Lm324(), board, "F31", label: "Neuron");
        PowerChips(r, amp);
        r.Join("Blue", sum, amp.Plus(1));
        r.Join("Orange", threshold.Terminals[2], amp.Minus(1));
        r.Join("Green", amp.Output(1), Led(b, board, 42, "Green"));

        b.Note(0, 220, "One artificial neuron. Switches A and B are its inputs. Each weight knob turns its input down to a\n" +
                       "fraction, two 100 kΩ resistors add the results together, and the op-amp lights the LED when the\n" +
                       "sum is above the threshold: it fires when wA × A + wB × B > T, with every knob read as a percentage.\n\n" +
                       "It starts as an OR gate: 60% for either input beats a threshold of 30%. Click the right half of the\n" +
                       "Threshold knob until it reads 90% and it is an AND gate: now it takes 60% + 60%. Same circuit, other\n" +
                       "numbers: that is all a neural network learns. Then try to make it XOR (one input but not both).\n" +
                       "No setting does it, because a second input can only add to the sum. For that, see XOR Network.", 11);
        return b.Circuit;
    }

    /// <summary>
    /// Three neurons on one LM324. The hidden two share a sum: 100 kΩ from A, from B and to −, so the strip is at a third of
    /// the supply for each input that is on. One fires for either input (OR), the other only for both (AND). The output
    /// neuron weighs OR on its + input and AND on its − input, which makes that weight negative: OR but not AND is XOR.
    /// </summary>
    private static Circuit XorNetwork()
    {
        var b = new Builder(CircuitStyle.Breadboard);
        var board = b.Board(BreadboardSize.Full, 0, 0);
        PowerTheRails(b, board, 5);
        var r = new Router(b);
        void Weight(string hole, int spacing, int rotation = 0) =>
            b.Plug(new Resistor { Resistance = 100e3 }, board, hole, rotation: rotation, spacing: spacing);

        // The hidden layer's sum, in strip 13.
        Switch(b, r, board, 3, "A");
        Switch(b, r, board, 9, "B");
        Weight("H4", 3);
        Weight("H10", 3);
        Weight("J13", 2, rotation: 1);
        var sum = board.Hole("G13")!;
        r.Join("Blue", board.Hole("G7")!, sum);

        var orThreshold = Knob(b, r, board, 16, "OR at", 20, input: null);
        var andThreshold = Knob(b, r, board, 21, "AND at", 50, input: null);
        var amp = b.Plug(new Lm324(), board, "F28", label: "3 neurons");
        PowerChips(r, amp);
        r.Join("Blue", sum, amp.Plus(1), amp.Plus(2));
        r.Join("Orange", orThreshold, amp.Minus(1));
        r.Join("Orange", andThreshold, amp.Minus(2));

        // The output neuron, above the channel: OR and − into strip 40 (its + input), AND and its threshold into 47.
        r.Join("Yellow", amp.Output(1), Led(b, board, 36, "Yellow"), board.Hole("B37")!);
        r.Join("White", amp.Output(2), Led(b, board, 42, "Yellow"), board.Hole("B44")!);
        Weight("C37", 3);
        Weight("A40", 2, rotation: 3);
        Weight("C44", 3);
        var outThreshold = Knob(b, r, board, 54, "Out at", 20, input: null);
        Weight("G55", 4);
        r.Join("Orange", board.Hole("H59")!, board.Hole("D47")!);
        r.Join("Blue", board.Hole("D40")!, amp.Plus(3));
        r.Join("Purple", board.Hole("D47")!, amp.Minus(3));
        r.Join("Green", amp.Output(3), Led(b, board, 48, "Green"));

        b.Note(0, 220, "A neural network with two layers: the green LED is A XOR B, on when exactly one switch is on. One neuron\n" +
                       "cannot do that; three can, and they fit on one LM324.\n\n" +
                       "Hidden layer: 100 kΩ resistors add A and B, and two neurons judge the same sum. The first has a low\n" +
                       "threshold and fires for either input (OR, left yellow LED); the second has a high one and fires only for\n" +
                       "both (AND, right yellow LED).\n\n" +
                       "Output neuron: OR goes to the op-amp's + input and argues for firing; AND goes to the − input and argues\n" +
                       "against, a negative weight. So it fires for OR but not AND: XOR. Turn a threshold knob and watch which\n" +
                       "input combination goes wrong first.", 11);
        return b.Circuit;
    }

    /// <summary>
    /// The neuron of <see cref="OneNeuron"/> as a program on the 6502 computer, which sets its own weights and threshold by
    /// the perceptron rule. Four switches on a board of their own hold the truth table to learn.
    /// </summary>
    private static Circuit LearningNeuron() => Computer6502(ExampleRoms.Neuron,
        "A neuron that learns. In One Neuron you turned the knobs for the weights and the threshold. Here a program\n" +
        "on the 6502 finds them by itself. All you do is give the right answers.\n\n" +
        "The four switches at the bottom are the answers: should it fire when neither input is on, only B, only A, or\n" +
        "both? They start as OR. The LCD shows what it is doing:\n\n" +
        "    A+1 B+1 T+0  #04     the weights of A and B, the threshold, and the round\n" +
        "    only B  1  right     what it tried, its answer, and whether that was right\n\n" +
        "As before, it fires when A × its weight + B × its weight is more than T. When it is wrong, it moves T and\n" +
        "the weights of the inputs that were on by 1, in the direction that would have helped. When it is right, it\n" +
        "changes nothing. That is the whole trick, and it is from 1957. The green LED lights after a round without\n" +
        "a mistake.\n\n" +
        "Now switch \"only B\" and \"only A\" off: that is AND. The LED goes out, and it learns again.\n\n" +
        "Then try XOR: only the middle two on. The numbers go round and round and the LED stays off, for a single\n" +
        "neuron cannot do it. Of the sixteen ways to set the switches it learns all but two.\n\n" +
        "Double-click the ROM to read the program. Press Reset to make it forget everything.",
        timing: 47e-9, // about 2 kHz, for the simulation gets more done per second with a faster clock
        more: (b, r, bottom, via) =>
        {
            var board = b.Board(BreadboardSize.Half, 0, 780);
            PowerBoardBelow(b, bottom, board, at: 11);
            string[] answers = ["neither", "only B", "only A", "both"];
            for (int i = 0; i < 4; i++) r.Join("Yellow", via.PinNumber(2 + i), Switch(b, r, board, 3 + 6 * i, answers[i]));
            foreach (var slide in b.Circuit.Components.OfType<SlideSwitch>()) slide.IsOn = slide.Label != answers[0];
            r.Join("Green", via.PinNumber(6), Led(b, board, 25, "Green"));
        });

    /// <summary>
    /// The one thing a neural network does over and over, in hardware: a 2-bit multiplier (four ANDs and an adder) into an
    /// 8-bit adder and a register, which adds input × weight to a total at every click.
    /// </summary>
    private static Circuit MultiplyAndAdd()
    {
        var b = new Builder(CircuitStyle.Breadboard);
        var numbers = b.Board(BreadboardSize.Full, 0, 0);
        var multiply = b.Board(BreadboardSize.Full, 0, 230);
        var add = b.Board(BreadboardSize.Full, 0, 460);
        PowerTheRails(b, numbers, 5);
        PowerBoardBelow(b, numbers, multiply);
        PowerBoardBelow(b, multiply, add);
        var r = new Router(b);

        var x = NumberSwitches(b, r, numbers, 4, 2, "Input ");
        var w = NumberSwitches(b, r, numbers, 16, 2, "Weight ");
        var clock = Button(b, r, numbers, 31, "Add");
        var clear = Button(b, r, numbers, 37, "Clear", activeLow: true);

        // Multiplying as on paper: the input times each bit of the weight, the second row one place to the left.
        //         x1w0  x0w0
        //   x1w1  x0w1
        var and = b.Plug(new Ic7408(), multiply, "F4", label: "AND");
        var rows = b.Plug(new Ic74283(), multiply, "F15", label: "Multiply");
        PowerChips(r, and, rows);
        r.Join("Yellow", x[0], and.PinNumber(1), and.PinNumber(9));
        r.Join("Yellow", x[1], and.PinNumber(4), and.PinNumber(12));
        r.Join("Blue", w[0], and.PinNumber(2), and.PinNumber(5));
        r.Join("Blue", w[1], and.PinNumber(10), and.PinNumber(13));
        r.Join("White", and.PinNumber(6), rows.PinNumber(Ic74283.A[0]));     // x1w0
        r.Join("White", and.PinNumber(8), rows.PinNumber(Ic74283.B[0]));     // x0w1
        r.Join("White", and.PinNumber(11), rows.PinNumber(Ic74283.A[1]));    // x1w1
        foreach (int pin in new[] { Ic74283.B[1], Ic74283.A[2], Ic74283.B[2], Ic74283.A[3], Ic74283.B[3], 7 }) r.Rail(rows.PinNumber(pin), plus: false);
        Pin[] product = [and.PinNumber(3), .. Ic74283.Sum[..3].Select(rows.PinNumber)];
        Lights(b, r, multiply, "Yellow", product);

        // The total, and what it will be after the next click.
        DipPart[] adder = [b.Plug(new Ic74283(), add, "F4", label: "Add 3-0"), b.Plug(new Ic74283(), add, "F13", label: "Add 7-4")];
        var total = b.Plug(new Ic74273(), add, "F23", label: "Total");
        PowerChips(r, [.. adder, total]);
        r.Rail(adder[0].PinNumber(7), plus: false);
        r.Join("Orange", adder[0].PinNumber(9), adder[1].PinNumber(7));      // the carry
        for (int i = 0; i < 8; i++)
        {
            var part = adder[i / 4];
            if (i < 4) r.Join("White", product[i], part.PinNumber(Ic74283.B[i]));
            else r.Rail(part.PinNumber(Ic74283.B[i - 4]), plus: false);
            r.Join("Green", total.PinNumber(Ic74273.Q[i]), part.PinNumber(Ic74283.A[i % 4]));
            r.Join("Blue", part.PinNumber(Ic74283.Sum[i % 4]), total.PinNumber(Ic74273.D[i]));
        }
        r.Join("Orange", clock, total.PinNumber(11));
        r.Join("Purple", clear, total.PinNumber(1));
        Lights(b, r, add, "Green", [.. Ic74273.Q.Select(total.PinNumber)]);

        b.Note(numbers.X + numbers.Width + 40, multiply.Y - 100,
            "Multiply and add: the one thing a neural network does,\nover and over.\n\n" +
            "A neuron takes each input times its weight, and adds\nthem all up. Say its inputs are 3, 1 and 2, and their\nweights 2, 3 and 1:\n\n" +
            "1. Press Clear.\n" +
            "2. Set Input to 3 (both switches on) and Weight to 2\n   (only Weight 1). The yellow LEDs show 3 × 2 = 6, in\n   binary: 0110. Click Add: the green LEDs show 6.\n" +
            "3. Set 1 and 3, and click Add. Now they show 9.\n" +
            "4. Set 2 and 1, and click Add: 11, or 00001011.\n\n" +
            "Middle board: multiplying as you do on paper, but with\nonly 0s and 1s each step is an AND. The 74HC283 adds the\ntwo rows.\n\n" +
            "Bottom board: two more 74HC283s add that to the total,\nand at the click the 74HC273 takes the answer. Each\nmultiply-and-add takes one tick of a clock.\n\n" +
            "The 6502 has no circuit to multiply. For two 8-bit numbers\nit needs a loop, and more than a hundred ticks. Graphics\nchips have thousands of circuits like this one side by\nside, for larger numbers. That is why neural networks run\non them.", 11);
        return b.Circuit;
    }
}
