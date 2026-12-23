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
                         "With only the battery's own resistance to limit it, far more than an LED's 20 mA flows; the simulator warns, so keep presses short.", 12);
        b.Note(40, 380, "On the breadboard: red wire + → C23, blue D23–D14 → LED long leg (anode) A14. LED short leg A15 → 100 kΩ E15–Y15,\n" +
                        "and blue B15–B19 → button A19; the button's other side is in the X rail. X (blue to G23) and Y (blue J23–Y)\n" +
                        "are both joined to − (black wire → H23).", 11);

        var led = b.At(Upright(new LightEmittingDiode { Color = "Green" }), 100, 40, "LED");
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
    /// Kit exercise 1 with the LED protected: a 220 Ω resistor in the button's path (in place of the kit's B15–B19
    /// wire) limits the current when the button bypasses the 100 kΩ.
    /// </summary>
    private static Circuit KitFirstCircuitFixed()
    {
        var b = new Builder();
        b.Note(40, -140, "Kit exercise 1, fixed. At rest the LED still glows faintly through 100 kΩ (about 25 µA).\n" +
                         "Hold the button: current now takes the path through 220 Ω instead of a bare wire,\n" +
                         "so about (4.5 V − 2 V) / 220 Ω ≈ 11 mA flows: bright, and safely under an LED's 20 mA.", 12);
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
        public T Plug<T>(T part, Breadboard board, string hole, int leg = 0, int rotation = 0, int spacing = 0, string label = "")
            where T : ElectricalPart
        {
            if (spacing > 0) part.SetProperty("Spacing", spacing.ToString(System.Globalization.CultureInfo.InvariantCulture));
            part.Rotation = rotation;
            part.Label = label;
            Circuit.Add(part);
            var target = (board.Hole(hole) ?? throw new ArgumentException($"No hole {hole}.", nameof(hole))).WorldPosition;
            part.X = part.Y = 0;
            var at = part.Legs[leg].Local;
            var offset = part.LocalToWorld(at.X, at.Y);
            part.X = target.X - offset.X;
            part.Y = target.Y - offset.Y;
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

    /// <summary>The same, with a 220 Ω resistor in place of the B15–B19 jumper so a press cannot overload the LED.</summary>
    private static Circuit KitFirstCircuitOnBreadboardFixed() => KitFirstCircuitOnBreadboard(fixedVersion: true);

    private static Circuit KitFirstCircuitOnBreadboard(bool fixedVersion)
    {
        var b = new Builder(CircuitStyle.Breadboard);
        b.Note(0, 200, fixedVersion
            ? "Fixed: a 220 Ω resistor from B15 to B19 replaces the kit's\n" +
              "blue jumper. Hold the button: about 11 mA flows now,\n" +
              "not several amps. Hover a hole to see its strip."
            : "Kit exercise 1, hole for hole. LED long leg (anode) in A14.\n" +
              "Hover a hole to see which holes its strip joins. Holding\n" +
              "the button bypasses the 100 kΩ, so the LED gets far too\n" +
              "much current. Kit Exercise 1 (Fixed) adds a resistor.", 11);

        var board = b.Board(BreadboardSize.Starter, 0, 0);
        Pin Hole(string name) => board.Hole(name)!;

        b.Plug(new LightEmittingDiode { Color = "Green" }, board, "A14");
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

        var battery = b.At(new Battery { Voltage = 4.5 }, 310, 20);
        b.Jumper(battery.Positive, Hole("C23"), "Red");
        b.Jumper(battery.Negative, Hole("H23"), "Black");
        return b.Circuit;
    }
}
