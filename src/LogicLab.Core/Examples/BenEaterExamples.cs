using LogicLab.Core.Electronics;
using LogicLab.Core.Model;

namespace LogicLab.Core.Examples;

// ---- Ben Eater's first videos -------------------------------------------------------------------
//
// The circuits that open Ben Eater's 8-bit computer series, each on a breadboard: the 555 timer in its three modes and
// the clock module they make together, then the latches and flip-flops that store a bit. Every board has + and − on
// both edges (PowerTheRails); the Router lays the jumper wires between the chips.

public static partial class ExampleCircuits
{
    // ---- Building blocks --------------------------------------------------------------------------------------

    /// <summary>
    /// A push button across the channel at <paramref name="column"/>, joining that column's top strip to the bottom
    /// strip two columns right while pressed. Active high, the top strip goes to + and 10 kΩ pulls the output down;
    /// active low (for a 555), the top strip goes to − and 1 kΩ pulls the output up. Column + 2 needs rail holes.
    /// Returns a hole in the output strip.
    /// </summary>
    private static Pin Button(Builder b, Router r, Breadboard board, int column, string label, bool activeLow = false)
    {
        b.Plug(new TactileButton(), board, $"E{column}", leg: 2, rotation: 1, label: label);
        r.Rail(board.Hole($"A{column}")!, plus: !activeLow);
        b.Plug(new Resistor { Resistance = activeLow ? 1e3 : 10e3 }, board, $"J{column + 2}", rotation: 1, spacing: activeLow ? 3 : 2);
        return board.Hole($"G{column + 2}")!;
    }

    /// <summary>
    /// A slide switch with its pins in row F from <paramref name="column"/>: on, it joins + to the next column's strip,
    /// which 10 kΩ pulls down to − when off. Column + 1 needs rail holes. Returns a hole in the output strip.
    /// </summary>
    private static Pin Switch(Builder b, Router r, Breadboard board, int column, string label)
    {
        b.Plug(new SlideSwitch(), board, $"F{column}", label: label);
        r.Rail(board.Hole($"J{column}")!, plus: true);
        b.Plug(new Resistor { Resistance = 10e3 }, board, $"J{column + 1}", rotation: 1, spacing: 2);
        return board.Hole($"G{column + 1}")!;
    }

    /// <summary>
    /// An LED with its 330 Ω resistor in the bottom half: the resistor from H<paramref name="column"/> three holes
    /// right, the LED from there into the − rail. Column + 3 needs rail holes. Returns a hole in the input strip.
    /// </summary>
    private static Pin Led(Builder b, Breadboard board, int column, string color)
    {
        b.Plug(new Resistor { Resistance = 330 }, board, $"H{column}", spacing: 3);
        b.Plug(new LightEmittingDiode { Color = color }, board, $"J{column + 3}", rotation: 1, spacing: 2);
        return board.Hole($"G{column}")!;
    }

    /// <summary>
    /// A 555 with pin 1 in F<paramref name="column"/>, VCC and GND on the rails and 10 nF steadying CTRL. Pins 1-4
    /// (GND, TRIG, OUT, RESET) are in row F, pins 8-5 (VCC, DIS, THR, CTRL) in row E. Columns column to column + 3
    /// need rail holes.
    /// </summary>
    private static Timer555 Timer(Builder b, Breadboard board, int column, string label)
    {
        var timer = b.Plug(new Timer555(), board, $"F{column}", label: label);
        b.Jumper(board.Hole($"A{column}")!, board.Hole($"W{column}")!, "Red");      // VCC (pin 8) to +
        b.Jumper(board.Hole($"J{column}")!, board.Hole($"Y{column}")!, "Black");    // GND (pin 1) to −
        b.Plug(new Capacitor { Capacitance = 10e-9 }, board, $"A{column + 3}", rotation: 3, spacing: 2); // CTRL to −
        return timer;
    }

    /// <summary>
    /// Ben Eater's clock module, monostable part: a 555 that gives one pulse of 1.1 × 470 kΩ × 470 nF ≈ 0.24 s each
    /// time <paramref name="trigger"/> goes low. 470 kΩ charges the capacitor on THR and DIS from +; when it reaches
    /// ⅔ of the supply the pulse ends and DIS empties it again. (A small film capacitor, so it fits beside the resistor.)
    /// </summary>
    private static Timer555 Monostable(Builder b, Router r, Breadboard board, int column, Pin trigger)
    {
        var timer = Timer(b, board, column, "Monostable");
        b.Jumper(board.Hole($"J{column + 3}")!, board.Hole($"Z{column + 3}")!, "Red");                            // RESET high
        b.Plug(new Resistor { Resistance = 470e3 }, board, $"W{column + 1}", rotation: 1, spacing: 4);           // + to DIS
        b.Plug(new Capacitor { Capacitance = 470e-9 }, board, $"A{column + 2}", rotation: 3, spacing: 2);        // THR to −
        r.Join("Yellow", timer.Discharge, timer.Threshold);
        r.Join("Yellow", trigger, timer.Trigger);
        return timer;
    }

    /// <summary>
    /// Ben Eater's clock module, bistable part: a 555 used as a flip-flop. <paramref name="set"/> going low pulls TRIG
    /// below ⅓ of the supply and turns the output on; <paramref name="reset"/> going low pulls RESET low and turns it
    /// off. THR is tied to −, so nothing else ever ends a high; DIS is not needed.
    /// </summary>
    private static Timer555 Bistable(Builder b, Router r, Breadboard board, int column, Pin set, Pin reset)
    {
        var timer = Timer(b, board, column, "Bistable");
        b.Jumper(board.Hole($"A{column + 2}")!, board.Hole($"X{column + 2}")!, "Black");   // THR (pin 6) to −
        r.Join("Yellow", set, timer.Trigger);
        r.Join("Orange", reset, timer.ResetPin);
        return timer;
    }

    private static void PowerChips(Router r, params DipPart[] chips)
    {
        foreach (var chip in chips)
        {
            r.Rail(chip.Supply, plus: true);
            r.Rail(chip.Ground, plus: false);
        }
    }

    // ---- The clock module ---------------------------------------------------------------------------------------

    private static Circuit TimerMonostable()
    {
        var b = new Builder(CircuitStyle.Breadboard);
        var board = b.Board(BreadboardSize.Half, 0, 0);
        PowerTheRails(b, board, 5);
        var r = new Router(b);
        var step = Button(b, r, board, 7, "Step", activeLow: true);
        var timer = Monostable(b, r, board, 14, step);
        r.Join("Green", timer.PinNumber(3), Led(b, board, 20, "Green"));
        b.Note(0, 220, "A 555 as a monostable: tap the button and the LED lights for about a\n" +
                       "quarter of a second, then goes out. The button pulls TRIG (pin 2) low\n" +
                       "against its 1 kΩ pull-up; the pulse lasts while 470 kΩ charges 470 nF to\n" +
                       "⅔ of the supply: 1.1 × R × C. (Hold the button longer and the LED stays\n" +
                       "on until you let go: a low trigger wins, as on a real 555.) In the clock\n" +
                       "module this steps the computer one clean pulse at a time, free of bounce.", 11);
        return b.Circuit;
    }

    private static Circuit TimerBistable()
    {
        var b = new Builder(CircuitStyle.Breadboard);
        var board = b.Board(BreadboardSize.Half, 0, 0);
        PowerTheRails(b, board, 5);
        var r = new Router(b);
        var set = Button(b, r, board, 3, "Set", activeLow: true);
        var reset = Button(b, r, board, 8, "Reset", activeLow: true);
        var timer = Bistable(b, r, board, 14, set, reset);
        r.Join("Green", timer.PinNumber(3), Led(b, board, 20, "Yellow"));
        b.Note(0, 220, "A 555 as a bistable (a flip-flop): press Set and the LED turns on and\n" +
                       "stays on; press Reset and it turns off and stays off. Set pulls TRIG\n" +
                       "(pin 2) low, Reset pulls RESET (pin 4) low; THR (pin 6) is tied to −, so\n" +
                       "nothing else can end a high. Unlike a bare switch it never bounces:\n" +
                       "the clock module uses it to pick automatic or manual clocking.", 11);
        return b.Circuit;
    }

    /// <summary>
    /// The whole clock module: the astable, monostable and bistable 555s on the top board, and the clock logic on the
    /// one below. The bistable picks the mode (Manual sets it, Auto resets it):
    ///   CLK = ((astable AND NOT manual) OR (monostable AND manual)) AND NOT HLT
    /// with a 74HC04 for the two NOTs, a 74HC08 for the three ANDs and a 74HC32 for the OR.
    /// </summary>
    private static Circuit ClockModuleComplete()
    {
        var b = new Builder(CircuitStyle.Breadboard);
        var top = b.Board(BreadboardSize.Full, 0, 0);
        var bottom = b.Board(BreadboardSize.Full, 0, 230);
        PowerTheRails(b, top, 5);
        PowerBoardBelow(b, top, bottom);
        var r = new Router(b);

        var astable = ClockModule(b, top, 3);
        var step = Button(b, r, top, 13, "Step", activeLow: true);
        var monostable = Monostable(b, r, top, 21, step);
        r.Join("Green", monostable.PinNumber(3), Led(b, top, 27, "Green"));
        var manualButton = Button(b, r, top, 33, "Manual", activeLow: true);
        var autoButton = Button(b, r, top, 39, "Auto", activeLow: true);
        var bistable = Bistable(b, r, top, 45, manualButton, autoButton);
        r.Join("Green", bistable.PinNumber(3), Led(b, top, 51, "Yellow"));

        var inverter = b.Plug(new Ic7404(), bottom, "F5", label: "NOT");
        var and = b.Plug(new Ic7408(), bottom, "F17", label: "AND");
        var or = b.Plug(new Ic7432(), bottom, "F29", label: "OR");
        PowerChips(r, inverter, and, or);
        Pin Not(int n) => inverter.PinNumber(n);
        Pin And(int n) => and.PinNumber(n);
        Pin Or(int n) => or.PinNumber(n);
        var halt = Switch(b, r, bottom, 45, "HLT");

        r.Join("White", astable.PinNumber(3), And(1));          // the astable, passed by gate 1 in auto mode
        r.Join("Blue", bistable.PinNumber(3), Not(1), And(5));   // manual mode: to the inverter, and enables gate 2
        r.Join("Blue", Not(2), And(2));                          // NOT manual enables gate 1
        r.Join("Green", monostable.PinNumber(3), And(4));        // the monostable, passed by gate 2 in manual mode
        r.Join("Orange", And(3), Or(1));
        r.Join("Orange", And(6), Or(2));
        r.Join("Orange", Or(3), And(9));                         // either clock, into gate 3
        r.Join("Purple", halt, Not(3));
        r.Join("Purple", Not(4), And(10));                       // NOT HLT enables gate 3
        r.Join("Yellow", And(8), Led(b, bottom, 51, "Red"));     // CLK

        b.Note(top.X + top.Width + 40, bottom.Y, "Ben Eater's clock module.\n\n" +
                       "Top, left to right: the astable 555 (blue LED, about 1.5 Hz),\n" +
                       "the Step button and the monostable 555 (green LED), the\n" +
                       "Manual and Auto buttons and the bistable 555 (yellow LED:\n" +
                       "manual mode).\n\n" +
                       "Bottom: a 74HC04, 74HC08 and 74HC32 choose the clock:\n" +
                       "CLK = ((astable AND NOT manual) OR (step AND manual))\n" +
                       "      AND NOT HLT\n" +
                       "and the red LED shows it. Press Manual, then Step to clock\n" +
                       "by hand; press Auto to run again. HLT stops the clock.", 11);
        return b.Circuit;
    }

    // ---- Latches and flip-flops ---------------------------------------------------------------------------------

    private static Circuit SrLatchOnBreadboard()
    {
        var b = new Builder(CircuitStyle.Breadboard);
        var board = b.Board(BreadboardSize.Half, 0, 0);
        PowerTheRails(b, board, 5);
        var r = new Router(b);
        var set = Button(b, r, board, 3, "S");
        var reset = Button(b, r, board, 8, "R");
        var nor = b.Plug(new Ic7402(), board, "F12", label: "NOR");
        PowerChips(r, nor);
        Pin Nor(int n) => nor.PinNumber(n);
        // Gate 1: Q = NOR(R, Q̅). Gate 2: Q̅ = NOR(S, Q). The 7402 has each gate's output first: 1Y, 1A, 1B.
        r.Join("Blue", reset, Nor(2));
        r.Join("Yellow", set, Nor(5));
        r.Join("Green", Nor(1), Nor(6), Led(b, board, 20, "Green"));
        r.Join("Orange", Nor(4), Nor(3), Led(b, board, 25, "Red"));
        b.Note(0, 220, "An SR latch: two NOR gates, each one's output fed back into the other.\n" +
                       "Press S (set) and Q, the green LED, turns on; let go and it stays on.\n" +
                       "Press R (reset) and it turns off, with Q̅ (red) on. The latch remembers\n" +
                       "the last button pressed: one bit of memory. Pressing both at once\n" +
                       "turns both LEDs off, which is why that input is not allowed.", 11);
        return b.Circuit;
    }

    /// <summary>
    /// The D latch, and with an edge detector on the clock the D flip-flop: S = D AND E, R = NOT D AND E feed an SR
    /// latch of two NOR gates. A slide switch sets D; the button is E (the latch) or the clock (the flip-flop).
    /// </summary>
    private static Circuit DLatch(bool edgeTriggered)
    {
        var b = new Builder(CircuitStyle.Breadboard);
        var board = b.Board(BreadboardSize.Full, 0, 0);
        PowerTheRails(b, board, 5);
        var r = new Router(b);
        var d = Switch(b, r, board, 3, "D");
        var enable = Button(b, r, board, 8, edgeTriggered ? "CLK" : "E");
        if (edgeTriggered)
        {
            // The edge detector: 1 µF passes the press as a jump on strip 12, which 10 kΩ drains back to − within a
            // few milliseconds. So E is high only for a moment after the button goes down, however long it is held.
            b.Plug(new Capacitor { Capacitance = 1e-6 }, board, "H10", spacing: 2);
            b.Plug(new Resistor { Resistance = 10e3 }, board, "J12", rotation: 1, spacing: 2);
            enable = board.Hole("G12")!;
        }

        var inverter = b.Plug(new Ic7404(), board, "F15", label: "NOT");
        var and = b.Plug(new Ic7408(), board, "F25", label: "AND");
        var nor = b.Plug(new Ic7402(), board, "F35", label: "NOR");
        PowerChips(r, inverter, and, nor);
        Pin Not(int n) => inverter.PinNumber(n);
        Pin And(int n) => and.PinNumber(n);
        Pin Nor(int n) => nor.PinNumber(n);

        r.Join("Yellow", d, Not(1), And(1));         // D into gate 1, and inverted into gate 2
        r.Join("Yellow", Not(2), And(4));
        r.Join("Blue", enable, And(2), And(5));      // E (or the clock's edge) enables both
        r.Join("Orange", And(3), Nor(5));            // S = D AND E
        r.Join("Orange", And(6), Nor(2));            // R = NOT D AND E
        r.Join("Green", Nor(1), Nor(6), Led(b, board, 46, "Green"));   // Q
        r.Join("Purple", Nor(4), Nor(3), Led(b, board, 52, "Red"));    // Q̅

        b.Note(0, 220, edgeTriggered
            ? "A D flip-flop: the D latch with an edge detector on its clock. The 1 µF capacitor\n" +
              "and 10 kΩ turn a press of CLK into a pulse a few milliseconds long, so Q (green)\n" +
              "takes the value of the D switch only at the moment CLK goes down. Hold CLK and\n" +
              "flip D: Q stays put. On a real board the pulse is far shorter (a smaller capacitor);\n" +
              "this one is slowed down so the simulation can show it. Registers are built from these."
            : "A D latch: an SR latch (the 74HC02) with two AND gates and an inverter in front.\n" +
              "D, the slide switch, is the bit to store; E, the button, lets it in. While E is held,\n" +
              "Q (green) follows D: flip it and watch. Let go of E and Q keeps its value, whatever\n" +
              "D does. S = D AND E sets the latch, R = NOT D AND E resets it, so S and R are never\n" +
              "both high.", 11);
        return b.Circuit;
    }

    private static Circuit DLatchOnBreadboard() => DLatch(edgeTriggered: false);
    private static Circuit DFlipFlopOnBreadboard() => DLatch(edgeTriggered: true);
}
