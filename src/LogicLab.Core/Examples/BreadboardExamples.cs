using LogicLab.Core.Electronics;
using LogicLab.Core.Electronics.Programming;
using LogicLab.Core.Model;

namespace LogicLab.Core.Examples;

// ---- Breadboard electronics ---------------------------------------------------------------------
//
// Positions are worked out from each part's terminal layout. A part rotated a quarter turn (Rotation = 1) has its
// first terminal on top: a resistor at (x, y) then joins (x + 10, y) and (x + 10, y + 80), an LED (x + 20, y) and
// (x + 20, y + 60), a capacitor (x + 20, y) and (x + 20, y + 60).

public static partial class ExampleCircuits
{
    private static T Upright<T>(T part) where T : Component
    {
        part.Rotation = 1;
        return part;
    }

    private static Circuit LedAndResistor()
    {
        var b = new Builder();
        b.Note(40, -100, "Current flows from the battery's + through the switch, a resistor and the LED, back to −.\n" +
                         "The LED drops about 2 V, so the resistor gets the other 2.5 V: I = 2.5 V / 220 Ω ≈ 11 mA.\n" +
                         "With 1 kΩ only 2.5 mA flows and the green LED is dimmer. Click the switch, or change a resistor.");
        var battery = b.At(new Battery { Voltage = 4.5 }, 40, 80, "4.5 V");
        var sw = b.At(new SlideSwitch { IsOn = true }, 140, 40);
        var r1 = b.At(new Resistor { Resistance = 220 }, 260, 30, "220 Ω");
        var r2 = b.At(new Resistor { Resistance = 1000 }, 260, 150, "1 kΩ");
        var red = b.At(new LightEmittingDiode { Color = "Red" }, 400, 20);
        var green = b.At(new LightEmittingDiode { Color = "Green" }, 400, 140);
        var meter = b.At(new Voltmeter(), 380, 240, "LED voltage");

        b.Wire(battery.Positive, sw.Terminals[0]);
        b.Wire(sw.Terminals[1], r1.Terminals[0]);
        b.Wire(sw.Terminals[1], r2.Terminals[0]);
        b.Wire(r1.Terminals[1], red.Anode);
        b.Wire(r2.Terminals[1], green.Anode);
        b.Wire(red.Cathode, battery.Negative);
        b.Wire(green.Cathode, battery.Negative);
        b.Wire(meter.Terminals[0], red.Anode);
        b.Wire(meter.Terminals[1], red.Cathode);
        return b.Circuit;
    }

    /// <summary>
    /// The first exercise of the HT46R47 breadboard kit, wired as the kit's diagram shows. Breadboard holes are named
    /// row + column (A–E top half, F–J bottom half, X and Y the long rails along the top and bottom edges).
    /// </summary>
    private static Circuit KitFirstCircuit()
    {
        var b = new Builder();
        b.Note(40, -140, "Kit exercise 1. The LED and the 100 kΩ resistor are in series, so only about 25 µA flows: the LED barely glows.\n" +
                         "Hold the button: it joins the LED's short leg straight to −, bypassing the resistor, and the LED lights fully.\n" +
                         "That is safe because the kit's LEDs have a 1 kΩ resistor built in: about 2.5 mA flows.", 12);
        b.Note(40, 380, "On the breadboard: red wire + → C23, blue D23–D14 → LED long leg (anode) A14. LED short leg A15 → 100 kΩ E15–Y15,\n" +
                        "and blue B15–B19 → button A19; the button's other side is in the X rail. X (blue to G23) and Y (blue J23–Y)\n" +
                        "are both joined to − (black wire → H23).", 11);

        var led = b.At(Upright(KitLed("Green")), 100, 40, "LED");
        var resistor = b.At(Upright(new Resistor { Resistance = 100e3 }), 110, 160, "100 kΩ");
        var button = b.At(new TactileButton(), 220, 120);
        var battery = b.At(new Battery { Voltage = 4.5 }, 380, 60, "4.5 V");

        b.Wire(battery.Positive, led.Anode);
        b.Wire(led.Cathode, resistor.Terminals[0]);
        b.Wire(led.Cathode, button.Terminals[0]);
        b.Wire(button.Terminals[1], battery.Negative);
        b.Wire(resistor.Terminals[1], battery.Negative);
        return b.Circuit;
    }

    /// <summary>
    /// Kit exercise 1 built with an ordinary LED, which has no resistor inside: a 220 Ω resistor in the button's path
    /// (in place of the kit's B15–B19 wire) limits the current when the button bypasses the 100 kΩ.
    /// </summary>
    private static Circuit KitFirstCircuitFixed()
    {
        var b = new Builder();
        b.Note(40, -140, "Kit exercise 1 with an ordinary LED. The kit's LEDs have a 1 kΩ resistor inside; an ordinary one has none,\n" +
                         "so a bare wire in the button's path would let far too much current through it. A 220 Ω resistor instead\n" +
                         "gives about (4.5 V − 2 V) / 220 Ω ≈ 11 mA: bright, and safely under an LED's 20 mA.", 12);
        b.Note(40, 380, "On the breadboard: build exercise 1, then replace the blue wire B15–B19 with a 220 Ω resistor\n" +
                        "(red, red, brown). Anything from 220 Ω to 1 kΩ is safe: a bigger value gives a dimmer press.", 11);

        var led = b.At(Upright(new LightEmittingDiode { Color = "Green" }), 100, 40, "LED");
        var glow = b.At(Upright(new Resistor { Resistance = 100e3 }), 110, 160, "100 kΩ");
        var limit = b.At(new Resistor { Resistance = 220 }, 180, 130, "220 Ω");
        var button = b.At(new TactileButton(), 300, 120);
        var battery = b.At(new Battery { Voltage = 4.5 }, 440, 60, "4.5 V");

        b.Wire(battery.Positive, led.Anode);
        b.Wire(led.Cathode, glow.Terminals[0]);
        b.Wire(led.Cathode, limit.Terminals[0]);
        b.Wire(limit.Terminals[1], button.Terminals[0]);
        b.Wire(button.Terminals[1], battery.Negative);
        b.Wire(glow.Terminals[1], battery.Negative);
        return b.Circuit;
    }

    private static Circuit TransistorSwitch()
    {
        var b = new Builder();
        b.Note(40, -100, "Hold the button: about 0.4 mA flows into the transistor's base (B),\n" +
                         "and that lets about 12 mA flow from collector (C) to emitter (E) through the LED.\n" +
                         "The +V and ground symbols save wires: all +V symbols are joined, and so are all grounds.");
        var battery = b.At(new Battery { Voltage = 4.5 }, 40, 100, "4.5 V");
        b.Wire(battery.Positive, b.At(new SupplyRail(), 50, 20).Terminals[0]);
        b.Wire(battery.Negative, b.At(new Ground(), 50, 220).Terminals[0]);

        var button = b.At(new TactileButton(), 160, 180);
        var rb = b.At(new Resistor { Resistance = 10e3 }, 260, 190, "10 kΩ");
        var q = b.At(new Transistor(pnp: false), 400, 160, "S8050");
        var rc = b.At(Upright(new Resistor { Resistance = 220 }), 430, -100, "220 Ω");
        var led = b.At(Upright(new LightEmittingDiode { Color = "Yellow" }), 420, 0);

        b.Wire(b.At(new SupplyRail(), 120, 120).Terminals[0], button.Terminals[0]);
        b.Wire(button.Terminals[1], rb.Terminals[0]);
        b.Wire(rb.Terminals[1], q.Base);
        b.Wire(b.At(new SupplyRail(), 420, -160).Terminals[0], rc.Terminals[0]);
        b.Wire(rc.Terminals[1], led.Anode);
        b.Wire(led.Cathode, q.Collector);
        b.Wire(q.Emitter, b.At(new Ground(), 420, 240).Terminals[0]);
        return b.Circuit;
    }

    private static Circuit CapacitorFade()
    {
        var b = new Builder();
        b.Note(40, -100, "Switch on: the 100 µF capacitor charges almost at once and the LED lights.\n" +
                         "Switch off: the capacitor slowly empties through 22 kΩ into the transistor's base, so the LED\n" +
                         "stays on for a second and then fades (time ≈ R × C). The 10 kΩ pull-down makes the fade end cleanly.");
        var battery = b.At(new Battery { Voltage = 4.5 }, 40, 100, "4.5 V");
        b.Wire(battery.Positive, b.At(new SupplyRail(), 50, 20).Terminals[0]);
        b.Wire(battery.Negative, b.At(new Ground(), 50, 220).Terminals[0]);

        var sw = b.At(new SlideSwitch(), 140, 100);
        var rCharge = b.At(new Resistor { Resistance = 100 }, 240, 110, "100 Ω");
        var cap = b.At(Upright(new Capacitor { Capacitance = 100e-6 }), 340, 120, "C1");
        var rBase = b.At(new Resistor { Resistance = 22e3 }, 420, 110, "22 kΩ");
        var q = b.At(new Transistor(pnp: false), 560, 80);
        var rc = b.At(Upright(new Resistor { Resistance = 220 }), 590, -180, "220 Ω");
        var led = b.At(Upright(new LightEmittingDiode { Color = "Red" }), 580, -80);
        var pullDown = b.At(Upright(new Resistor { Resistance = 10e3 }), 490, 140, "10 kΩ");
        var meter = b.At(new Voltmeter(), 220, 240, "Capacitor");

        b.Wire(b.At(new SupplyRail(), 100, 20).Terminals[0], sw.Terminals[0]);
        b.Wire(sw.Terminals[1], rCharge.Terminals[0]);
        b.Wire(rCharge.Terminals[1], cap.Terminals[0]);
        b.Wire(cap.Terminals[1], b.At(new Ground(), 340, 200).Terminals[0]);
        b.Wire(cap.Terminals[0], rBase.Terminals[0]);
        b.Wire(rBase.Terminals[1], q.Base);
        b.Wire(pullDown.Terminals[0], q.Base);
        b.Wire(pullDown.Terminals[1], b.At(new Ground(), 480, 240).Terminals[0]);
        b.Wire(b.At(new SupplyRail(), 580, -240).Terminals[0], rc.Terminals[0]);
        b.Wire(rc.Terminals[1], led.Anode);
        b.Wire(led.Cathode, q.Collector);
        b.Wire(q.Emitter, b.At(new Ground(), 580, 180).Terminals[0]);
        b.Wire(meter.Terminals[0], cap.Terminals[0]);
        b.Wire(meter.Terminals[1], cap.Terminals[1]);
        return b.Circuit;
    }

    private static Circuit Flasher()
    {
        var b = new Builder();
        b.Note(40, -120, "When one transistor switches on, its capacitor pulls the other transistor's base below 0 V and\n" +
                         "switches it off, until the capacitor recharges through 47 kΩ. Then they swap, about once a second.\n" +
                         "Try 22 µF capacitors for a slower flash, or 22 kΩ base resistors for a faster one.");
        var battery = b.At(new Battery { Voltage = 4.5 }, 680, 120, "4.5 V");
        b.Wire(battery.Positive, b.At(new SupplyRail(), 690, 20).Terminals[0]);
        b.Wire(battery.Negative, b.At(new Ground(), 690, 240).Terminals[0]);

        var q1 = b.At(new Transistor(pnp: false), 200, 300, "Q1");
        var q2 = b.At(new Transistor(pnp: false), 480, 300, "Q2");
        var c1 = b.At(new Capacitor { Capacitance = 10e-6 }, 340, 200, "C1");
        var c2 = b.At(new Capacitor { Capacitance = 10e-6 }, 340, 420, "C2");
        foreach (var (q, x, color) in new[] { (q1, 220, "Red"), (q2, 500, "Green") })
        {
            var rc = b.At(Upright(new Resistor { Resistance = 470 }), x + 10, 60, "470 Ω");
            var led = b.At(Upright(new LightEmittingDiode { Color = color }), x, 180);
            b.Wire(b.At(new SupplyRail(), x, 0).Terminals[0], rc.Terminals[0]);
            b.Wire(rc.Terminals[1], led.Anode);
            b.Wire(led.Cathode, q.Collector);
            b.Wire(q.Emitter, b.At(new Ground(), x, 400).Terminals[0]);
        }
        var rb1 = b.At(Upright(new Resistor { Resistance = 47e3 }), 330, 60, "47 kΩ");
        var rb2 = b.At(Upright(new Resistor { Resistance = 47e3 }), 410, 60, "47 kΩ");
        b.Wire(b.At(new SupplyRail(), 320, 0).Terminals[0], rb1.Terminals[0]);
        b.Wire(b.At(new SupplyRail(), 400, 0).Terminals[0], rb2.Terminals[0]);
        b.Wire(rb1.Terminals[1], q1.Base);
        b.Wire(rb2.Terminals[1], q2.Base);
        b.Wire(q1.Collector, c1.Terminals[0]);
        b.Wire(c1.Terminals[1], q2.Base);
        b.Wire(q2.Collector, c2.Terminals[0]);
        b.Wire(c2.Terminals[1], q1.Base);
        return b.Circuit;
    }

    private static Circuit LightChaser()
    {
        var b = new Builder();
        b.Note(40, -140, "Select the HT46R47 to see its program on the right; double-click it to edit and re-program it.\n" +
                         "The 10 kΩ and Select resistors make a voltage divider on PB0/AN0. The program measures it and\n" +
                         "picks a pattern: set Select to 1k, 4.7k, 15k or 47k. RES has the datasheet's 100 kΩ + 0.1 µF reset circuit.");

        var battery = b.At(new Battery { Voltage = 4.5 }, 40, 260, "3 × AA");
        b.Wire(battery.Positive, b.At(new SupplyRail(), 50, 160).Terminals[0]);
        b.Wire(battery.Negative, b.At(new Ground(), 50, 380).Terminals[0]);

        var chip = b.At(new Ht46r47(), 400, 200, "U1");
        var chipSupply = b.At(new SupplyRail(), 700, 280);
        b.Wire(chip.Vdd, chipSupply.Terminals[0]);
        b.Wire(chip.Vss, b.At(new Ground(), 320, 420).Terminals[0]);

        // Reset: RES is pulled up through 100 kΩ and held low for a moment at power-on by 0.1 µF.
        var rRes = b.At(new Resistor { Resistance = 100e3 }, 640, 370, "100 kΩ");
        var cRes = b.At(Upright(new Capacitor { Capacitance = 0.1e-6 }), 620, 420);
        b.Wire(chip.Res, rRes.Terminals[0]);
        b.Wire(rRes.Terminals[1], chipSupply.Terminals[0]);
        b.Wire(cRes.Terminals[0], rRes.Terminals[0]);
        b.Wire(cRes.Terminals[1], b.At(new Ground(), 620, 500).Terminals[0]);

        // Program select divider on PB0/AN0.
        var rTop = b.At(Upright(new Resistor { Resistance = 10e3 }), 230, 180, "10 kΩ");
        var rSelect = b.At(Upright(new Resistor { Resistance = 4.7e3 }), 230, 300, "Select");
        b.Wire(b.At(new SupplyRail(), 220, 120).Terminals[0], rTop.Terminals[0]);
        b.Wire(rTop.Terminals[1], chip.IoPin(ChipIo.PinIndex("PB0")));
        b.Wire(rSelect.Terminals[0], chip.IoPin(ChipIo.PinIndex("PB0")));
        b.Wire(rSelect.Terminals[1], b.At(new Ground(), 220, 400).Terminals[0]);

        // Eight LEDs in a row, PA0 on the left to PA7 on the right, each with its own resistor.
        string[] colors = ["Red", "Orange", "Yellow", "Green", "Green", "Yellow", "Orange", "Red"];
        for (int i = 0; i < 8; i++)
        {
            double x = 200 + 60 * i;
            var r = b.At(Upright(new Resistor { Resistance = 220 }), x + 10, 540);
            var led = b.At(Upright(new LightEmittingDiode { Color = colors[i] }), x, 660, $"PA{i}");
            b.Wire(chip.IoPin(i), r.Terminals[0]);
            b.Wire(r.Terminals[1], led.Anode);
            b.Wire(led.Cathode, b.At(new Ground(), x, 740).Terminals[0]);
        }
        return b.Circuit;
    }
}

// ---- Breadboard projects ----------------------------------------------------------------------------
//
// Real-size layouts: parts plug into holes named like the board's own printing ("A14": row A, column 14), so a
// project can be copied hole for hole onto a real breadboard.

public static partial class ExampleCircuits
{
    private sealed partial class Builder
    {
        public Breadboard Board(BreadboardSize size, double x, double y) => At(new Breadboard(size), x, y);

        /// <summary>
        /// Adds a part and moves it so that its leg number <paramref name="leg"/> sits in <paramref name="hole"/>.
        /// <paramref name="rotation"/> is in quarter turns clockwise; <paramref name="spacing"/> bends the leads.
        /// </summary>
        public T Plug<T>(T part, Breadboard board, string hole, int leg = 0, int rotation = 0, int spacing = 0, string label = "",
            int offset = 0)
            where T : ElectricalPart
        {
            if (spacing > 0) part.SetProperty("Spacing", spacing.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (offset != 0) part.SetProperty("Offset", offset.ToString(System.Globalization.CultureInfo.InvariantCulture));
            part.Rotation = rotation;
            part.Label = label;
            Circuit.Add(part);
            var target = (board.Hole(hole) ?? throw new ArgumentException($"No hole {hole}.", nameof(hole))).WorldPosition;
            part.X = part.Y = 0;
            var at = part.Legs[leg].Local;
            var legAt = part.LocalToWorld(at.X, at.Y);
            part.X = target.X - legAt.X;
            part.Y = target.Y - legAt.Y;
            return part;
        }

        /// <summary>
        /// A jumper wire between two holes (or a hole and an off-board terminal), bent at <paramref name="bends"/>
        /// (world points, in order from <paramref name="a"/>).
        /// </summary>
        public Wire Jumper(Pin a, Pin b, string color, params Point2[] bends)
        {
            var wire = Circuit.Connect(a, b);
            wire.Color = color;
            wire.Bends = bends;
            return wire;
        }
    }

    /// <summary>
    /// Kit exercise 1 exactly as the kit's diagram places it on its 270-hole board. Holes: rows A–E and F–J, with
    /// the long rails X (top) and Y (bottom).
    /// </summary>
    private static Circuit KitFirstCircuitOnBreadboard() => KitFirstCircuitOnBreadboard(fixedVersion: false);

    /// <summary>The same with an ordinary LED, and a 220 Ω resistor in place of the B15–B19 jumper to protect it.</summary>
    private static Circuit KitFirstCircuitOnBreadboardFixed() => KitFirstCircuitOnBreadboard(fixedVersion: true);

    private static Circuit KitFirstCircuitOnBreadboard(bool fixedVersion)
    {
        var b = new Builder(CircuitStyle.Breadboard);
        b.Note(0, 200, fixedVersion
            ? "An ordinary LED has no resistor inside, so the kit's bare\n" +
              "jumper would overload it. Here 220 Ω from B15 to B19\n" +
              "takes its place: about 11 mA. Hover a hole to see its strip."
            : "Kit exercise 1, hole for hole. LED long leg (anode) in A14.\n" +
              "Hover a hole to see which holes its strip joins. Holding\n" +
              "the button bypasses the 100 kΩ; the kit's LEDs have 1 kΩ\n" +
              "built in, so the press is safe (about 2.5 mA).", 11);

        var board = b.Board(BreadboardSize.Starter, 0, 0);
        Pin Hole(string name) => board.Hole(name)!;

        b.Plug(fixedVersion ? new LightEmittingDiode { Color = "Green" } : KitLed("Green"), board, "A14");
        b.Plug(new Resistor { Resistance = 100e3 }, board, "E15", rotation: 1, spacing: 9);
        b.Plug(new TactileButton(), board, "X19");
        if (fixedVersion) b.Plug(new Resistor { Resistance = 220 }, board, "B15", spacing: 4);
        else b.Jumper(Hole("B15"), Hole("B19"), "Blue");
        b.Jumper(Hole("D14"), Hole("D23"), "Blue");
        // As in the kit's diagram, this one is bent to run outside the board's edge, clear of the holes in column 23.
        double outside = board.X + board.Width + 15;
        b.Jumper(Hole("X23"), Hole("G23"), "Blue",
            new Point2(outside, Hole("D23").WorldPosition.Y), new Point2(outside, Hole("F23").WorldPosition.Y));
        b.Jumper(Hole("J23"), Hole("Y23"), "Blue");

        KitBattery(b, board);
        return b.Circuit;
    }

    // ---- The games kit's chip -------------------------------------------------------------------------
    //
    // From the second game on, the kit's HT46R47 sits across the channel with pin 1 in F8 (pins 1-9 in F8-F16,
    // pins 10-18 in E16-E8), with the same parts around it every time. The real chip comes with all its games in ROM
    // and the wiring picks one; here each example's chip runs a program that plays that game.

    private static LightEmittingDiode KitLed(string color) =>
        new() { Color = color, BuiltInResistance = LightEmittingDiode.KitResistance };

    /// <summary>
    /// The board, battery and chip that every kit game shares: both rails to −, + on column 23's top strip,
    /// VDD (pin 12) to + and VSS (pin 9) to −, the oscillator resistor, the reset circuit, three 100 nF capacitors,
    /// PB0 (pin 8) to −, and the game button from PB2 (pin 6) to the Y rail.
    /// </summary>
    /// <summary>
    /// The kit's 3 × AA holder lying beside the board, turned a quarter counter-clockwise so its leads face the board,
    /// with the lead order swapped so the red one comes out above the black one: + runs to C23 and − to H23 without
    /// the leads crossing.
    /// </summary>
    private static Battery KitBattery(Builder b, Breadboard board)
    {
        var battery = new Battery { Voltage = 4.5, Rotation = 3 };
        battery.SetProperty("Leads", "− +");
        b.At(battery, board.X + board.Width + 50, board.Y + 45);
        b.Jumper(battery.Positive, board.Hole("C23")!, "Red");
        b.Jumper(battery.Negative, board.Hole("H23")!, "Black");
        return battery;
    }

    private static (Breadboard Board, Ht46r47 Chip) KitGameBoard(Builder b, ExampleProgram program)
    {
        var board = b.Board(BreadboardSize.Starter, 0, 0);
        Pin Hole(string name) => board.Hole(name)!;

        var chip = b.Plug(new Ht46r47 { Program = program.Source }, board, "F8");

        // The clock: 47 kΩ stands between the X rail (−) and OSC1's strip (pin 13), as the chip's RC oscillator wants
        // its resistor from OSC1 to VSS, and a 100 nF disc lies across OSC1 and VDD (D13-D14).
        b.Plug(new Resistor { Resistance = 47e3 }, board, "X13", rotation: 1, spacing: 2);
        b.Plug(new Capacitor { Capacitance = 100e-9 }, board, "D13", spacing: 1);
        // Two 100 nF capacitors lean from the X rail onto the strips of VDD (14) and RES (15): X15-A14 decouples the
        // supply, X16-A15 holds RES low for a moment at power-on while 27 kΩ (C14-D15) pulls it up to VDD, so the
        // program starts cleanly.
        b.Plug(new Capacitor { Capacitance = 100e-9 }, board, "X15", rotation: 1, spacing: 2, offset: 1);
        b.Plug(new Capacitor { Capacitance = 100e-9 }, board, "X16", rotation: 1, spacing: 2, offset: 1);
        b.Plug(new Resistor { Resistance = 27e3 }, board, "C14", spacing: 1, offset: 1);

        b.Jumper(Hole("B14"), Hole("B23"), "Blue");   // VDD to +
        b.Jumper(Hole("C15"), Hole("C19"), "Blue");   // RES to column 19, where a reset button can go
        b.Jumper(Hole("J15"), Hole("Y15"), "Blue");   // PB0 to −
        b.Jumper(Hole("J16"), Hole("Y16"), "Blue");   // VSS to −

        b.Plug(new TactileButton(), board, "J17");
        b.Jumper(Hole("H13"), Hole("H17"), "Blue");   // PB2 to the button

        // Both rails to −, as in every game: X bent round the board's edge to G23, and J23 to Y.
        double outside = board.X + board.Width + 15;
        b.Jumper(Hole("X23"), Hole("G23"), "Blue",
            new Point2(outside, Hole("D23").WorldPosition.Y), new Point2(outside, Hole("F23").WorldPosition.Y));
        b.Jumper(Hole("J23"), Hole("Y23"), "Blue");

        KitBattery(b, board);
        return (board, chip);
    }

    /// <summary>
    /// Heads or tails: a green and a red LED in series across the battery, with PA0 (pin 4) driving the point between
    /// them. They flicker until the button stops them on one colour.
    /// </summary>
    private static Circuit KitHeadsOrTails()
    {
        var b = new Builder(CircuitStyle.Breadboard);
        var (board, _) = KitGameBoard(b, ExamplePrograms.HeadsOrTails);
        Pin Hole(string name) => board.Hole(name)!;
        b.Note(0, 200, "Heads or tails. Both LEDs flicker; hold the button and\n" +
                       "one colour stays on: red or green, pure luck. The LEDs\n" +
                       "are in series across the battery and PA0 (pin 4) switches\n" +
                       "the point between them to + or −. Select the chip to\n" +
                       "see the program that plays the game.", 11);

        // Green: + side in G4, − side in G3 (to the Y rail). Red: + in I5, − in I4. Column 4 joins them, and PA0.
        b.Plug(KitLed("Green"), board, "G4", rotation: 2);
        b.Plug(KitLed("Red"), board, "I5", rotation: 2);
        b.Jumper(Hole("J3"), Hole("Y3"), "Blue");
        b.Jumper(Hole("H4"), Hole("H11"), "Blue");
        // + to the red LED, along the top edge of the board and down across the channel.
        double over = Hole("F5").WorldPosition.X + 5;
        b.Jumper(Hole("A23"), Hole("F5"), "Blue",
            new Point2(Hole("A23").WorldPosition.X, 20), new Point2(over, 20), new Point2(over, 90));
        return b.Circuit;
    }

    /// <summary>
    /// Slot machine with four LEDs on PA3-PA0 (pins 1-4), each from its pin's strip to the Y rail. They spin until
    /// the button stops them; all four off wins.
    /// </summary>
    private static Circuit KitSlotMachine()
    {
        var b = new Builder(CircuitStyle.Breadboard);
        var (board, _) = KitGameBoard(b, ExamplePrograms.SlotMachine);
        b.Note(0, 200, "Slot machine. The four LEDs spin like reels, too fast to\n" +
                       "follow. Hold the button to stop them: all four off (0000)\n" +
                       "wins, one chance in 16. Each LED goes from a chip pin's\n" +
                       "strip (J8-J11: PA3, PA2, PA1, PA0) to the Y rail.", 11);

        string[] colors = ["Yellow", "Green", "Red", "Green"];
        for (int i = 0; i < 4; i++)
            b.Plug(KitLed(colors[i]), board, $"J{8 + i}", rotation: 1, spacing: 2);
        return b.Circuit;
    }

    // ---- Logic chips ---------------------------------------------------------------------------------
    //
    // Ben Eater-style builds on the bigger boards, which have a red (+) and a blue (−) rail along each edge: W (+) and
    // X (−) along the top, Y (−) and Z (+) along the bottom.

    /// <summary>
    /// A battery beside the board's right end, its holder turned so the leads face the board with + above −, wired to
    /// the top rails (+ to W, − to X) in the last rail column. The top and bottom rails are joined by two jumpers bent
    /// round the board's left end, so + and − run along both edges, as on a real board wired for chips.
    /// </summary>
    private static Battery PowerTheRails(Builder b, Breadboard board, double volts)
    {
        int first = Enumerable.Range(1, board.Columns).First(board.RailHasColumn);
        int last = Enumerable.Range(1, board.Columns).Last(board.RailHasColumn);
        Pin Hole(string name) => board.Hole(name)!;
        Point2 At(string hole, double x) => new(x, Hole(hole).WorldPosition.Y);

        var battery = new Battery { Voltage = volts, Rotation = 3 };
        battery.SetProperty("Leads", "\u2212 +");
        b.At(battery, board.X + board.Width + 40, board.Y - 20, $"{volts:0.#} V");
        b.Jumper(battery.Positive, Hole($"W{last}"), "Red");
        b.Jumper(battery.Negative, Hole($"X{last}"), "Black");

        double outer = board.X - 12, inner = board.X - 6;
        b.Jumper(Hole($"W{first}"), Hole($"Z{first}"), "Red", At($"W{first}", outer), At($"Z{first}", outer));
        b.Jumper(Hole($"X{first}"), Hole($"Y{first}"), "Black", At($"X{first}", inner), At($"Y{first}", inner));
        return battery;
    }

    /// <summary>
    /// Ben Eater's clock module, astable half: a 555 with pin 1 in F<paramref name="column"/>, 1 kΩ (RA) from + to
    /// DIS, 47 kΩ (RB) from DIS to THR, 10 µF from THR to − and TRIG joined to THR, so it runs at
    /// 1.44 / ((1k + 2 × 47k) × 10 µF) ≈ 1.5 Hz. RESET goes to +, 10 nF steadies CTRL, and an LED shows the clock.
    /// Columns <paramref name="column"/> to <paramref name="column"/> + 3 must have rail holes, and so must
    /// <paramref name="column"/> + 7 (the LED). Returns the timer; its output is the strip of column + 2, rows F-J.
    /// A smaller <paramref name="rb"/> and <paramref name="timing"/> capacitor make a faster clock.
    /// </summary>
    private static Timer555 ClockModule(Builder b, Breadboard board, int column, double rb = 47e3, double timing = 10e-6)
    {
        Pin Hole(string row, int columnOffset) => board.Hole($"{row}{column + columnOffset}")!;
        var timer = b.Plug(new Timer555(), board, $"F{column}");
        // Pins 1-4 (GND, TRIG, OUT, RESET) in row F, pins 8-5 (VCC, DIS, THR, CTRL) in row E, from the left.
        b.Jumper(Hole("A", 0), Hole("W", 0), "Red");      // VCC (pin 8) to +
        b.Jumper(Hole("J", 0), Hole("Y", 0), "Black");    // GND (pin 1) to −
        b.Jumper(Hole("J", 3), Hole("Z", 3), "Red");      // RESET (pin 4) to +
        b.Plug(new Resistor { Resistance = 1e3 }, board, $"W{column + 1}", rotation: 1, spacing: 4);          // RA: + to DIS
        b.Plug(new Resistor { Resistance = rb }, board, $"C{column + 1}", spacing: 1);                        // RB: DIS to THR
        b.Plug(new Capacitor { Capacitance = timing }, board, $"A{column + 2}", rotation: 3, spacing: 2);     // + on THR, − on X
        b.Plug(new Capacitor { Capacitance = 10e-9 }, board, $"A{column + 3}", rotation: 3, spacing: 2);      // CTRL to −
        b.Jumper(Hole("D", 2), Hole("G", 1), "Yellow");   // THR (pin 6) to TRIG (pin 2), across the channel
        // The clock LED: OUT (pin 3) through 220 Ω to an LED into the − rail.
        b.Plug(new Resistor { Resistance = 220 }, board, $"H{column + 2}", spacing: 5);
        b.Plug(new LightEmittingDiode { Color = "Blue" }, board, $"J{column + 7}", rotation: 1, spacing: 2);
        return timer;
    }

    /// <summary>
    /// Logic gates on a breadboard: a 74HC08 (four AND gates) with two buttons on gate 1's inputs and an LED on its
    /// output. Each input has a 10 kΩ pull-down so it reads low until its button joins it to +.
    /// </summary>
    private static Circuit ChipAndGate()
    {
        var b = new Builder();
        b.Circuit.Style = CircuitStyle.Breadboard;
        var board = b.Board(BreadboardSize.Half, 0, 0);
        Pin Hole(string name) => board.Hole(name)!;
        PowerTheRails(b, board, 5);
        b.Note(0, 220, "An AND gate on a chip. Hold button A, button B, then both:\n" +
                       "the LED lights only while A AND B are pressed. The 74HC08\n" +
                       "has four AND gates; this uses gate 1 (pins 1, 2 in, pin 3 out).\n" +
                       "Power goes to pin 14 (+) and pin 7 (−). Each input has a\n" +
                       "10 kΩ pull-down, so it reads low until its button is pressed.", 11);

        b.Plug(new Ic7408(), board, "F14");
        b.Jumper(Hole("A14"), Hole("W14"), "Red");     // VCC (pin 14) to +
        b.Jumper(Hole("J20"), Hole("Y20"), "Black");   // GND (pin 7) to −

        // Buttons across the channel: each joins column c to column c + 2 while pressed.
        foreach (var (column, input) in new[] { (3, "G14"), (8, "H15") })
        {
            b.Plug(new TactileButton(), board, $"E{column}", leg: 2, rotation: 1);
            b.Jumper(Hole($"A{column}"), Hole($"W{column}"), "Red");                               // one side to +
            b.Plug(new Resistor { Resistance = 10e3 }, board, $"J{column + 2}", rotation: 1, spacing: 2); // pull-down to Y
            b.Jumper(Hole($"I{column + 2}"), Hole(input), "Yellow");                               // the other side to the input
        }

        // Output 1Y (pin 3, F16) through 330 Ω to the LED, its cathode in the − rail.
        b.Plug(new Resistor { Resistance = 330 }, board, "H16", spacing: 6);
        b.Plug(new LightEmittingDiode { Color = "Red" }, board, "J22", rotation: 1, spacing: 2);
        return b.Circuit;
    }

    /// <summary>The astable 555 on its own, blinking an LED: the first half of Ben Eater's clock module.</summary>
    private static Circuit ChipTimerBlinker()
    {
        var b = new Builder();
        b.Circuit.Style = CircuitStyle.Breadboard;
        var board = b.Board(BreadboardSize.Half, 0, 0);
        PowerTheRails(b, board, 5);
        ClockModule(b, board, 14);
        b.Note(0, 220, "A 555 timer blinking an LED about 1.5 times a second: the first\n" +
                       "part of Ben Eater's clock module. The 10 µF capacitor charges\n" +
                       "through 1 kΩ + 47 kΩ to ⅔ of the supply, then the 555 empties it\n" +
                       "through 47 kΩ to ⅓, and so on. Try 4.7 µF (twice as fast) or a\n" +
                       "bigger resistor in place of 47 kΩ (slower).", 11);
        return b.Circuit;
    }

    private static Circuit TimerOnScope()
    {
        var b = new Builder(CircuitStyle.Breadboard);
        var board = b.Board(BreadboardSize.Half, 0, 0);
        PowerTheRails(b, board, 5);
        ClockModule(b, board, 14);
        b.Circuit.AddProbe(board.Hole("E16")!);    // THR, pin 6
        b.Circuit.AddProbe(board.Hole("F16")!);    // OUT, pin 3
        b.Note(0, 220, "The 555 blinks the LED, and the oscilloscope shows how. The numbered\n" +
                       "flags are its probes: 1 on the capacitor, 2 on the output.\n\n" +
                       "The capacitor fills through the resistors, fast at first and then more\n" +
                       "slowly. At ⅔ of the supply, 3.3 V, the 555 switches its output off and\n" +
                       "empties the capacitor. At ⅓, 1.7 V, it starts again.\n\n" +
                       "Point at the picture to read the voltages. Select the 10 µF capacitor\n" +
                       "and make it 4.7 µF: it fills twice as fast, so the light blinks twice as\n" +
                       "fast. Right-click any leg, hole or wire to probe that too.", 11);
        return b.Circuit;
    }

    /// <summary>
    /// A 555 clock driving a 74HC161 counter, its four outputs on LEDs: the bits count up in binary, the rightmost
    /// LED being bit 0 (QA).
    /// </summary>
    private static Circuit ChipBinaryCounter()
    {
        var b = new Builder();
        b.Circuit.Style = CircuitStyle.Breadboard;
        var board = b.Board(BreadboardSize.Full, 0, 0);
        Pin Hole(string name) => board.Hole(name)!;
        PowerTheRails(b, board, 5);
        ClockModule(b, board, 16);
        b.Note(0, 220, "A binary counter: the 555 clock (left) ticks a 74LS161 (right), and its\n" +
                       "outputs count 0 to 15 in binary on the four red LEDs, bit 0 on the right.\n" +
                       "CLR, LOAD, ENP and ENT are tied high so it just counts, and the load\n" +
                       "inputs A-D are tied low. A 74LS output can only push about 15 mA into an\n" +
                       "LED, so Ben Eater leaves out the resistors; a 74HC chip would need them.", 11);

        b.Plug(new Ic74161 { Family = LogicFamily.LS }, board, "F30");
        // Pins 1-8 in row F: CLR̅ F30, CLK F31, A-D F32-F35, ENP F36, GND F37.
        // Pins 16-9 in row E: VCC E30, RCO E31, QA E32, QB E33, QC E34, QD E35, ENT E36, LOAD̅ E37.
        b.Jumper(Hole("A30"), Hole("W30"), "Red");     // VCC to +
        b.Jumper(Hole("J37"), Hole("Y37"), "Black");   // GND to −
        b.Jumper(Hole("J30"), Hole("Z30"), "Red");     // CLR̅ high: not clearing
        b.Jumper(Hole("J36"), Hole("Z36"), "Red");     // ENP high
        b.Jumper(Hole("A36"), Hole("W36"), "Red");     // ENT high
        b.Jumper(Hole("A37"), Hole("W37"), "Red");     // LOAD̅ high: count, don't load
        b.Jumper(Hole("I32"), Hole("I33"), "Black");   // A joined to B...
        foreach (var column in new[] { 33, 34, 35 })
            b.Jumper(Hole($"J{column}"), Hole($"Y{column}"), "Black"); // ...and A-D low
        b.Jumper(Hole("G18"), Hole("G31"), "Yellow");  // the clock (555 pin 3) into CLK

        // QD's LED leans from its own strip into X34, clear of the ENT jumper; QC, QB and QA are carried right by
        // jumpers, so bit 0 ends up on the right.
        b.Plug(new LightEmittingDiode(), board, "A35", rotation: 3, spacing: 2, offset: -1);
        foreach (var (row, from, to) in new[] { ("B", 34, 39), ("C", 33, 42), ("D", 32, 45) })
        {
            b.Jumper(Hole($"{row}{from}"), Hole($"{row}{to}"), "Green");
            b.Plug(new LightEmittingDiode(), board, $"A{to}", rotation: 3, spacing: 2);
        }
        return b.Circuit;
    }

    // ---- Transistor gates beside their chips -------------------------------------------------------
    //
    // Ben Eater's first logic videos build gates from transistors. Each of these projects puts one such gate (left) and
    // the 74HC chip that does the same job (right) on one board, both driven by the same two slide switches (middle),
    // so their LEDs always agree.

    /// <summary>The five basic gates, as transistor circuits and as 7400-series chips.</summary>
    internal enum BasicGate { Not, And, Or, Nand, Nor }

    private static Circuit TransistorsVersusChip(BasicGate gate)
    {
        var b = new Builder();
        b.Circuit.Style = CircuitStyle.Breadboard;
        var board = b.Board(BreadboardSize.Full, 0, 0);
        Pin Hole(string name) => board.Hole(name)!;
        void Jumper(string from, string to, string color) => b.Jumper(Hole(from), Hole(to), color);
        PowerTheRails(b, board, 5);
        bool twoInputs = gate != BasicGate.Not;

        // ---- Inputs: slide switches that join + to the input strip, with a 10 kΩ pull-down to − for "off". A's strip is
        // column 28 (bottom half), B's column 34. A's jumpers are yellow, B's blue.
        b.Plug(new SlideSwitch(), board, "F27", label: "A");
        Jumper("J27", "Z27", "Red");
        b.Plug(new Resistor { Resistance = 10e3 }, board, "J28", rotation: 1, spacing: 2);
        if (twoInputs)
        {
            b.Plug(new SlideSwitch(), board, "F33", label: "B");
            Jumper("J33", "Z33", "Red");
            b.Plug(new Resistor { Resistance = 10e3 }, board, "J34", rotation: 1, spacing: 2);
        }

        // ---- The transistor gate, in the top half. Each base is fed through 10 kΩ standing across the channel.
        b.Plug(new Transistor(pnp: false), board, "C7", label: "Q1");   // E C5, B C6, C C7
        b.Plug(new Resistor { Resistance = 10e3 }, board, "E6", rotation: 1, spacing: 3);
        Jumper("G28", "G6", "Yellow");
        if (twoInputs)
        {
            b.Plug(new Transistor(pnp: false), board, "C13", label: "Q2");        // E C11, B C12, C C13
            b.Plug(new Resistor { Resistance = 10e3 }, board, "E12", rotation: 1, spacing: 3);
            Jumper("I34", "I12", "Blue");
        }
        var led = new LightEmittingDiode { Color = "Red" };
        switch (gate)
        {
            case BasicGate.And or BasicGate.Or:
                // The LED and 330 Ω hang from + to the transistors, which complete its path to −: in series (AND) both
                // must be on, side by side (OR) either will do. A base current never flows through the LED this way.
                b.Plug(led, board, "W9", rotation: 1, spacing: 3);
                b.Plug(new Resistor { Resistance = 330 }, board, "B7", spacing: 2);
                Jumper("A11", "X11", "Black");
                if (gate == BasicGate.And) Jumper("D5", "D13", "Orange");
                else
                {
                    Jumper("D7", "D13", "Orange");
                    Jumper("A5", "X5", "Black");
                }
                break;
            case BasicGate.Not or BasicGate.Nand or BasicGate.Nor:
                // The output is the collector, pulled up by 470 Ω: a transistor that turns on pulls it (and the LED)
                // down to −.
                b.Plug(led, board, "A7", rotation: 3, spacing: 2);
                if (gate == BasicGate.Nor)
                {
                    Jumper("A5", "X5", "Black");
                    Jumper("A11", "X11", "Black");
                    Jumper("D7", "D13", "Orange");
                    b.Plug(new Resistor { Resistance = 470 }, board, "B13", spacing: 3);
                    Jumper("A16", "W16", "Red");
                }
                else
                {
                    if (gate == BasicGate.Nand)
                    {
                        Jumper("D5", "D13", "Orange");
                        Jumper("A11", "X11", "Black");
                    }
                    else Jumper("A5", "X5", "Black");
                    b.Plug(new Resistor { Resistance = 470 }, board, "B7", spacing: 3);
                    Jumper("A10", "W10", "Red");
                }
                break;
        }

        // ---- The chip, gate 1 of four (of six for the 7404), with its output through 330 Ω to an LED.
        DipPart chip = gate switch
        {
            BasicGate.Not => new Ic7404(),
            BasicGate.And => new Ic7408(),
            BasicGate.Or => new Ic7432(),
            BasicGate.Nand => new Ic7400(),
            _ => new Ic7402(),
        };
        b.Plug(chip, board, "F40");
        Jumper("A40", "W40", "Red");     // VCC (pin 14)
        Jumper("J46", "Y46", "Black");   // GND (pin 7)
        var (inA, inB, output) = gate switch
        {
            BasicGate.Not => (40, 0, 41),
            BasicGate.Nor => (41, 42, 40), // the 7402 has its outputs first
            _ => (40, 41, 42),
        };
        Jumper("H28", $"H{inA}", "Yellow");
        if (twoInputs) Jumper("G34", $"G{inB}", "Blue");
        b.Plug(new Resistor { Resistance = 330 }, board, $"I{output}", spacing: 48 - output);
        b.Plug(new LightEmittingDiode { Color = "Red" }, board, "J48", rotation: 1, spacing: 2);

        b.Note(0, 220, GateNote(gate, chip), 11);
        return b.Circuit;
    }

    private static string GateNote(BasicGate gate, DipPart chip)
    {
        string name = gate.ToString().ToUpperInvariant();
        string how = gate switch
        {
            BasicGate.Not => "Q1 turns on when A is 1 and pulls the LED's end of the 470 Ω\n" +
                             "resistor down to −, so the LED goes out: the output is NOT A.",
            BasicGate.And => "The LED's current runs through Q1 and Q2 in series to −, so it\n" +
                             "lights only when both are on: A AND B.",
            BasicGate.Or => "The LED's current can run through Q1 or Q2 (side by side) to −,\n" +
                            "so either one lights it: A OR B.",
            BasicGate.Nand => "Q1 and Q2 in series pull the output down only when both are\n" +
                              "on, so the LED goes out only for A AND B: NOT (A AND B).",
            _ => "Q1 and Q2 side by side: either one pulls the output down, so\n" +
                 "the LED lights only when neither is on: NOT (A OR B).",
        };
        string inputs = gate == BasicGate.Not ? "Click switch A to flip the input" : "Click switches A and B to set the inputs";
        return $"{name} from transistors (left) and from a {chip.PartNumber} chip (right).\n" +
               $"{inputs} (on = 1); both LEDs follow the truth table.\n" + how;
    }

    private static Circuit TransistorsVersusChipNot() => TransistorsVersusChip(BasicGate.Not);
    private static Circuit TransistorsVersusChipAnd() => TransistorsVersusChip(BasicGate.And);
    private static Circuit TransistorsVersusChipOr() => TransistorsVersusChip(BasicGate.Or);
    private static Circuit TransistorsVersusChipNand() => TransistorsVersusChip(BasicGate.Nand);
    private static Circuit TransistorsVersusChipNor() => TransistorsVersusChip(BasicGate.Nor);
}
