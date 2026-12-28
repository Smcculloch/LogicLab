using LogicLab.Core.Components;
using LogicLab.Core.Electronics;
using LogicLab.Core.Model;

namespace LogicLab.Core.Examples;

// ---- The transistor course ----------------------------------------------------------------------
//
// From atoms to gates: what a current is, what silicon does, how a transistor switches and how a few of them make each
// gate. The first lessons use the parts drawn as their insides (IInsideView), the later ones their symbols.

public static partial class ExampleCircuits
{
    private static Lesson[] TransistorLessons =>
    [
        new("Silicon", "Start here: what an electric current is, and why it goes through copper but not through glass.", LessonSilicon, CheckSilicon),
        new("A pinch of something else", "One strange atom among millions makes silicon conduct, in one of two ways.", LessonDoping, CheckDoping),
        new("Where N meets P", "Put the two kinds together, and current goes one way only.", LessonJunction, CheckJunction),
        new("The transistor", "A plate that pulls electrons together until they make a bridge: a switch with no moving parts.", LessonChannel, CheckChannel),
        new("Two opposite kinds", "One kind of transistor switches on with a high signal, the other with a low one.", LessonTwoKinds, CheckTwoKinds),
        new("NOT", "One of each kind makes the simplest gate there is, and why it takes both.", LessonNotFromTransistors, CheckNotFromTransistors),
        new("NAND and NOR", "Four transistors, in a row and side by side.", LessonNandNorFromTransistors, CheckNandNorFromTransistors),
        new("AND, OR and beyond", "Why AND is really a NAND and a NOT, and what comes next.", LessonAndFromTransistors, CheckAndFromTransistors),
    ];

    /// <summary>
    /// The pieces the lessons are put together from. Every wire to a supply ends in a symbol of its own, so that the only
    /// long wires are the ones that matter.
    /// </summary>
    private sealed class TransistorBench(Builder b)
    {
        /// <summary>The battery all the symbols belong to: 80 wide and 200 tall.</summary>
        public void Supply(double x, double y)
        {
            var battery = b.At(new Battery { Voltage = 5 }, x + 10, y + 60);
            b.Wire(b.At(new SupplyRail(), x + 20, y).Terminals[0], battery.Positive);
            b.Wire(battery.Negative, b.At(new Ground(), x + 20, y + 160).Terminals[0]);
        }

        /// <summary>A +V symbol whose end is at a point, wired to <paramref name="pin"/>.</summary>
        public void Plus(Pin pin, double x, double y) => b.Wire(b.At(new SupplyRail(), x - 20, y - 40).Terminals[0], pin);

        /// <summary>A ground symbol whose end is at a point, wired to <paramref name="pin"/>.</summary>
        public void Minus(Pin pin, double x, double y) => b.Wire(pin, b.At(new Ground(), x - 20, y).Terminals[0]);

        /// <summary>A light with its left end at a point, its right end wired to − unless the reader has to.</summary>
        public LightEmittingDiode Light(double x, double y, string label, string color = "Green", bool grounded = true)
        {
            var light = b.At(KitLed(color), x, y - 20, label);
            var minus = b.At(new Ground(), x + 70, y + 10);
            if (grounded) b.Wire(light.Cathode, minus.Terminals[0]);
            return light;
        }

        /// <summary>A light between + and a pin that pulls it down: its lower end, on the left, is at the point.</summary>
        public LightEmittingDiode HangingLight(double x, double y, string label, string color = "Green")
        {
            var light = KitLed(color);
            light.Rotation = 2;
            b.At(light, x, y - 20, label);
            Plus(light.Anode, x + 90, y - 10);
            return light;
        }

        /// <summary>A switch that is always high or low: 110 wide, from 40 above its top to 60 below its middle. Its output is at (x + 110, y + 30).</summary>
        public TwoWaySwitch Input(double x, double y, string label, bool up = false)
        {
            var input = b.At(new TwoWaySwitch { IsUp = up }, x + 50, y, label);
            Plus(input.Up, x + 20, y);
            Minus(input.Down, x + 20, y + 60);
            return input;
        }

        public MaterialSample Cube(string material, double x, double y, bool wired = true, string label = "")
        {
            var cube = b.At(new MaterialSample { Material = material }, x + 60, y, label.Length > 0 ? label : material);
            Plus(cube.Terminals[0], x + 20, y + 40);
            var light = Light(x + 300, y + 60, "Light", grounded: wired);
            if (wired) b.Wire(cube.Terminals[1], light.Anode);
            return cube;
        }

        public Mosfet Transistor(bool p, double x, double y, string label = "", bool inside = false) => b.At(new Mosfet(p) { ShowsInside = inside }, x, y, label);
        public void Wire(Pin a, Pin c) => b.Wire(a, c);
    }

    private static (Builder, Page, TransistorBench) TransistorPage(int number, string goal)
    {
        var b = new Builder();
        var p = new Page(b, TransistorLessons, number);
        p.Heading(goal);
        return (b, p, new TransistorBench(b));
    }

    private static Circuit LessonSilicon()
    {
        var (b, p, t) = TransistorPage(1, "Computers are made of silicon, the stuff of sand. To see why, look at what goes on inside a thing when a current flows.");
        const double x = Page.CircuitX;

        double y = p.Step("1. Everything is made of atoms, and around the atoms are electrons, which are far smaller. This is a cube of copper, drawn as if you could see them. " +
                          "The blue dots are electrons that belong to no atom in particular. The battery pulls at them, and they all drift along.\n\n" +
                          "That is all an electric current is: electrons on the move. Here they light a light.", 200);
        t.Cube(MaterialSample.Copper, x, y);
        t.Supply(x + 470, y);

        y = p.Step("2. Glass. Here every electron is busy: neighbouring atoms share a pair, and that holds them together. None of them is free to go. So nothing moves, and the light stays dark.", 130);
        t.Cube(MaterialSample.Glass, x, y);

        y = p.Step("3. Pure silicon is in between. It holds on to its electrons, but the warmth of the room shakes one loose now and then. Click the cube: a tiny current does flow, far too small for the light. " +
                   "A thing like this is called a semiconductor. It looks useless. That changes in the next lesson.", 150);
        t.Cube(MaterialSample.Silicon, x, y);

        y = p.Step("YOUR TURN. A current needs a way all round, out of the battery and back in. Here two wires are missing. Drag from one dot to another to make a wire: " +
                   "from the cube to the light, and from the light to the three lines.\n\n" +
                   "Those lines are the battery's −, and the bar called +V is its +. All bars are joined, and so are all the lines, which saves a lot of wire.", 170);
        t.Cube(MaterialSample.Copper, x, y, wired: false, label: "My copper");

        p.Text(p.X, p.Y, 100, "Which way do they go? The electrons drift from − to +. But people had already agreed that a current goes from + to −, long before anyone knew about electrons, and so it stayed. " +
                              "The pictures are simplified: they follow the circuit, but the real thing has far more atoms, far smaller, and electrons that never sit still. " +
                              "In a hurry to build something? The next course, Logic Gates, does not need this one. You can come back.");
        p.Y += 110;
        p.Answer("the cube's right dot to the light's left dot, and the light's right dot to the top of the three lines.");
        return b.Circuit;
    }

    private static Circuit LessonDoping()
    {
        var (b, p, t) = TransistorPage(2, "The silicon for a chip is made purer than almost anything else on Earth. And then it is made impure again, on purpose, by a tiny amount.");
        const double x = Page.CircuitX;

        double y = p.Step("1. The atoms marked P are phosphorus. A silicon atom has four electrons to share with its neighbours, but phosphorus has five. Nobody needs the fifth, so it wanders off, free to carry a current.\n\n" +
                          "One such atom among five million is enough for this light. Silicon like this is called N-type: N for negative, as electrons are.", 200);
        t.Cube(MaterialSample.NType, x, y);
        t.Supply(x + 470, y);

        y = p.Step("2. The atoms marked B are boron, which has only three. So one place stays empty: a hole. An electron from next door hops into it, and leaves a hole where it came from. " +
                   "And so the hole wanders, like the gap in a sliding puzzle. The orange rings are holes.\n\n" +
                   "This is P-type: P for positive, since a missing electron acts like a positive charge.", 170);
        t.Cube(MaterialSample.PType, x, y);

        y = p.Step("3. Compare the two. The electrons in the first cube go to the left, towards +. The holes in the second go to the right, towards −. Both light the light.\n\n" +
                   "YOUR TURN. This cube is pure silicon. Make its light shine, without copper: click the cube, and choose another Material on the right of the window. There are two answers.", 170);
        t.Cube(MaterialSample.Silicon, x, y, label: "My cube");

        p.Answer("N-type silicon, or P-type silicon.");
        return b.Circuit;
    }

    private static Circuit LessonJunction()
    {
        var (b, p, t) = TransistorPage(3, "Neither kind of silicon is special on its own: both just conduct. The magic is at the border between them.");
        const double x = Page.CircuitX;
        Diode Junction(double left, double top, string label) => b.At(new Diode { ShowsInside = true }, left, top, label);

        double y = p.Step("1. P on the left, N on the right, in one piece. The battery pushes holes from the left and electrons from the right. They meet in the middle, " +
                          "where an electron drops into a hole and both are gone. New ones keep coming, so a current flows and the light is on.", 200);
        var forward = Junction(x + 60, y, "Forwards");
        t.Plus(forward.Anode, x + 20, y + 40);
        t.Wire(forward.Cathode, t.Light(x + 340, y + 60, "Light").Anode);
        t.Supply(x + 500, y);

        y = p.Step("2. The same piece turned round: now + is on the N side. It pulls the electrons away from the border, and − pulls the holes away. " +
                   "In between is an empty zone, with nobody left to carry a current. The light stays dark.\n\nSo it is a one-way street. This part is called a diode.", 150);
        var backward = Junction(x + 60, y, "Backwards");
        backward.Rotation = 2;
        t.Plus(backward.Cathode, x + 20, y + 40);
        t.Wire(backward.Anode, t.Light(x + 340, y + 60, "Dark").Anode);

        y = p.Step("YOUR TURN. This one is turned round too, and has no wires yet. Leave it as it is, look at the letters, and join it so that the light shines.", 150);
        var mine = Junction(x + 60, y, "My diode");
        mine.Rotation = 2;
        b.At(new SupplyRail(), x, y);
        t.Light(x + 340, y + 60, "My light", "Orange");

        p.Text(p.X, p.Y, 100, "When an electron drops into a hole, it lets go of some energy. In silicon that becomes warmth. In other crystals it becomes light, " +
                              "and that is what the lights in this course are: light-emitting diodes, or LEDs. They too work only one way round.");
        p.Y += 80;
        p.Answer("+V to the dot on the P side, which is on the right, and the dot on the N side to the light's left dot.");
        return b.Circuit;
    }

    /// <summary>A light worked by an N-channel transistor drawn as its inside, 560 wide and 260 tall. Its gate is left to the caller.</summary>
    private static Mosfet InsideWithLight(TransistorBench t, double x, double y, string label)
    {
        var m = t.Transistor(false, x + 130, y + 80, label, inside: true);
        t.Minus(m.Source, x + 100, y + 150);
        t.Wire(t.HangingLight(x + 420, y + 120, "Light").Cathode, m.Drain);
        return m;
    }

    private static Circuit LessonChannel()
    {
        var (b, p, t) = TransistorPage(4, "Here it is, the most common thing people have ever made. It is a switch, and what flips it is not a finger but another signal.");
        const double x = Page.CircuitX;

        double y = p.Step("1. Two islands of N in a block of P. Between them are two borders like the ones in lesson 3, and one of them always blocks: no current.\n\n" +
                          "Above lies a metal plate, the gate, on a very thin sheet of glass. Flip the switch to 1. The plate becomes positive. It pushes the holes away and pulls electrons up, " +
                          "until there are so many under the glass that they make a bridge from island to island. The light comes on.\n\n" +
                          "Nothing flows through the glass. A voltage on the plate is enough.", 290);
        var first = InsideWithLight(t, x, y, "Transistor");
        t.Wire(t.Input(x, y + 20, "Switch").Common, first.Gate);
        t.Supply(x + 600, y + 30);

        y = p.Step("2. How much is enough? Here a knob sets the plate's voltage. Click its right half to turn it up, a little at a time. " +
                   "The bridge is there at about 2 volts, and the light comes on. That is the threshold.\n\n" +
                   "So a signal need not be perfect. Anything well below 2 V is a 0, and anything well above it is a 1.\n\n" +
                   "In a chip the electrons take less than a billionth of a second to gather. Here they are slowed down, so that you can watch.", 290);
        var second = InsideWithLight(t, x, y, "The same, with a knob");
        var knob = b.At(new Potentiometer { Position = 0 }, x + 60, y - 10, "Knob");
        t.Minus(knob.Terminals[0], x + 30, y + 30);
        t.Plus(knob.Terminals[1], x + 170, y);
        t.Wire(knob.Terminals[2], second.Gate);
        var meter = b.At(new Voltmeter(), x + 300, y - 20, "Gate");
        t.Wire(meter.Terminals[0], second.Gate);
        t.Minus(meter.Terminals[1], x + 420, y + 40);

        y = p.Step("YOUR TURN. Drawn small, a transistor looks like this: the gate on the left is a plate that does not touch the bar beside it. The bar is broken while there is no bridge.\n\n" +
                   "Two wires are missing: from the switch to the gate, and from the lowest leg, the source, to the three lines below it.", 220);
        var mine = t.Transistor(false, x + 200, y + 70, "My transistor");
        t.Input(x, y + 70, "My switch");
        b.At(new Ground(), x + 220, y + 160);
        var light = b.At(Upright(KitLed("Orange")), x + 220, y, "");
        light.Label = "My light";
        t.Plus(light.Anode, x + 200, y + 10);
        t.Wire(light.Cathode, mine.Drain);

        p.Answer("the switch's right dot to the transistor's left dot, and the transistor's bottom dot to the three lines below it.");
        return b.Circuit;
    }

    private static Circuit LessonTwoKinds()
    {
        var (b, p, t) = TransistorPage(5, "There are two kinds of silicon, so there are two kinds of transistor. They do exactly the opposite of each other, and that turns out to be very handy.");
        const double x = Page.CircuitX;

        double y = p.Step("1. Everything is swapped: islands of P in a block of N, and + on the source. With the switch at 1 the plate is as high as the silicon below it, so it pulls at nothing.\n\n" +
                          "Flip it to 0. Now the plate is much lower than the silicon. It pushes electrons away and pulls up holes, and they make the bridge.\n\n" +
                          "So this kind is on when its gate is low.", 320);
        var inside = t.Transistor(true, x + 130, y + 110, "P-channel transistor", inside: true);
        t.Plus(inside.Source, x + 100, y + 140);
        t.Wire(t.Input(x, y + 20, "Switch", up: true).Common, inside.Gate);
        t.Wire(inside.Drain, t.Light(x + 420, y + 150, "Light").Anode);
        t.Supply(x + 600, y + 30);

        y = p.Step("2. The two kinds side by side, on one switch. The one with P islands has a little circle at its gate, which means \"the other way round\": a low switches it on.\n\n" +
                   "They are called N-channel and P-channel, after the bridge. An N-channel one is good at joining things to −, and a P-channel one at joining things to +. So that is where you will find them.", 240);
        var both = t.Input(x, y + 100, "Both");
        var n = t.Transistor(false, x + 200, y + 100, "N-channel");
        var light = b.At(Upright(KitLed("Green")), x + 220, y + 20, "On at 1");
        t.Plus(light.Anode, x + 200, y + 20);
        t.Wire(light.Cathode, n.Drain);
        t.Minus(n.Source, x + 240, y + 180);
        var pp = t.Transistor(true, x + 400, y + 60, "P-channel");
        t.Plus(pp.Source, x + 440, y + 40);
        t.Wire(pp.Drain, t.Light(x + 480, y + 170, "On at 0").Anode);
        t.Wire(both.Common, n.Gate);
        t.Wire(both.Common, pp.Gate);

        y = p.Step("YOUR TURN. Make a light that is on while the switch is at 0. Three wires:\n" +
                   "• the switch to the gate, on the left\n• +V to the source, which is the upper leg on this kind\n• the drain, the lower leg, to the light", 200);
        t.Input(x, y + 60, "My switch");
        t.Transistor(true, x + 200, y + 60, "My transistor");
        b.At(new SupplyRail(), x + 220, y);
        t.Light(x + 340, y + 140, "My light", "Orange");

        p.Answer("the switch's right dot to the transistor's left dot, +V to its top dot, and its bottom dot to the light's left dot.");
        return b.Circuit;
    }

    /// <summary>
    /// A NOT gate from one transistor of each kind, with its top left at a point: 60 wide, 200 tall with its symbols. The
    /// output is where the two meet.
    /// </summary>
    private static (Mosfet P, Mosfet N) Inverter(TransistorBench t, double x, double y, string label)
    {
        var p = t.Transistor(true, x, y + 50, label.Length > 0 ? $"{label} P" : "");
        var n = t.Transistor(false, x, y + 130, label.Length > 0 ? $"{label} N" : "");
        t.Plus(p.Source, x + 40, y + 40);
        t.Wire(p.Drain, n.Drain);
        t.Minus(n.Source, x + 40, y + 200);
        return (p, n);
    }

    private static Circuit LessonNotFromTransistors()
    {
        var (b, p, t) = TransistorPage(6, "Now make something of them. A NOT gate gives the opposite of what goes in: 1 becomes 0, and 0 becomes 1. It takes one transistor of each kind.");
        const double x = Page.CircuitX;

        double y = p.Step("1. Both plates are joined to the switch. The upper transistor can join the output to +, the lower one to −.\n\n" +
                          "Two lights show the output: green when it is 1, red when it is 0. Flip the switch. At 0 only the upper one has its bridge, and pulls the output up. At 1 only the lower one has, and pulls it down.\n\n" +
                          "2. Is the lower one needed at all? At 1 the upper one is off, so nothing feeds the output. Is that not a 0 already?\n\n" +
                          "Try it. Leave the switch at 1, click the lower transistor and press Delete. Both lights glow dimly: the output is neither 1 nor 0. Press Ctrl+Z to put it back.", 510);
        // The lower one stands to the left, so that the wire to its gate does not run behind the upper one.
        var upper = t.Transistor(true, x + 330, y + 80, "Joins to +", inside: true);
        var lower = t.Transistor(false, x + 130, y + 290, "Joins to −", inside: true);
        var input = t.Input(x, y + 10, "In");
        var output = t.Light(x + 660, y + 270, "Out is 1");
        var zero = t.HangingLight(x + 660, y + 190, "Out is 0", "Red");
        t.Plus(upper.Source, x + 300, y + 110);
        t.Minus(lower.Source, x + 100, y + 360);
        t.Wire(input.Common, upper.Gate);
        t.Wire(input.Common, lower.Gate);
        t.Wire(upper.Drain, zero.Cathode);
        t.Wire(zero.Cathode, output.Anode);
        t.Wire(lower.Drain, output.Anode);
        t.Supply(x + 810, y + 30);

        p.Text(p.X, p.Y, 100, "3. This is the most important idea of the course: connected to nothing is not a 0. The upper transistor can only pull up or let go. It takes the lower one to pull down.\n\n" +
                              "With one light you would never notice, for a light goes dark either way. But an output mostly leads to the gates of other transistors. Those are plates that touch nothing, " +
                              "so the charge on them has no way out: they would stay at 1 long after the output let go.\n\n" +
                              "So one of the two is always on, and never both. The output is always joined to + or to −, and there is never an open road from + straight to −.");
        p.Y += 200;

        y = p.Step("YOUR TURN. The same gate with symbols. Its lights glow dimly, as nothing drives them yet. Three wires are missing:\n" +
                   "• the switch to the upper gate\n• the switch to the lower gate\n• the point where the two transistors meet, to the left dot of either light\n\n" +
                   "One dot can have several wires. Leave the second one until last, and flip the switch without it to see what goes wrong.", 260);
        t.Input(x, y + 100, "My in");
        Inverter(t, x + 220, y, "My");
        t.Wire(t.HangingLight(x + 400, y + 100, "My out is 0", "Red").Cathode, t.Light(x + 400, y + 180, "My out is 1").Anode);

        p.Answer("the switch's right dot to the left dot of each transistor, and the dot between the transistors to the left dot of a light.");
        return b.Circuit;
    }

    /// <summary>A NAND gate, 230 wide and 290 tall with its symbols: two P side by side above, two N in a row below.</summary>
    private static (Mosfet PA, Mosfet PB, Mosfet NA, Mosfet NB) NandGate(TransistorBench t, double x, double y)
    {
        var (pa, pb) = (t.Transistor(true, x, y + 50, "PA"), t.Transistor(true, x + 130, y + 50, "PB"));
        var (na, nb) = (t.Transistor(false, x, y + 150, "NA"), t.Transistor(false, x, y + 230, "NB"));
        t.Plus(pa.Source, x + 40, y + 40);
        t.Plus(pb.Source, x + 170, y + 40);
        t.Wire(pa.Drain, na.Drain);
        t.Wire(pb.Drain, na.Drain);
        t.Wire(na.Source, nb.Drain);
        t.Minus(nb.Source, x + 40, y + 300);
        return (pa, pb, na, nb);
    }

    private static Circuit LessonNandNorFromTransistors()
    {
        var (b, p, t) = TransistorPage(7, "With two inputs it takes four transistors. All that matters is how they stand: in a row, or side by side.");
        const double x = Page.CircuitX;

        double y = p.Step("1. NAND. The two lower ones, NA and NB, are in a row. A current must get through both, so the output is joined to − only when A and B are both 1.\n\n" +
                          "The two upper ones, PA and PB, stand side by side. One of them is enough, so the output is joined to + when A or B is 0.\n\n" +
                          "Try all four ways. The light is off only for 1 and 1. That is AND turned round, so it is called NAND, for NOT AND.\n\n" +
                          "2. As in the NOT, the output is always joined to one side and never to both. Look what that saves. Put A and B at 1, so the light is off, and click the battery: " +
                          "its current is next to nothing, some trillionths of an ampere (pA). A chip like this uses power only when something changes. " +
                          "That is why a billion of these can sit in your pocket and not get hot.", 400);
        var (a, bb) = (t.Input(x, y + 60, "A"), t.Input(x, y + 230, "B"));
        var nand = NandGate(t, x + 220, y);
        t.Wire(a.Common, nand.PA.Gate);
        t.Wire(a.Common, nand.NA.Gate);
        t.Wire(bb.Common, nand.PB.Gate);
        t.Wire(bb.Common, nand.NB.Gate);
        t.Wire(nand.PB.Drain, t.Light(x + 470, y + 140, "A NAND B").Anode);
        t.Supply(x + 640, y + 60);

        y = p.Step("YOUR TURN. NOR, for NOT OR: on only when both are 0. It is the same thing upside down. The two lower ones stand side by side, so either can pull the output down. The two upper ones are in a row, so both must be on to pull it up.\n\n" +
                   "The upper row is not joined yet. Three wires:\n" +
                   "• +V to the top of the first one, called P1\n• the bottom of P1 to the top of P2\n• the bottom of P2 to the top of N1, where the output is", 370);
        var (c, d) = (t.Input(x, y + 60, "C"), t.Input(x, y + 230, "D"));
        var (p1, p2) = (t.Transistor(true, x + 220, y + 50, "P1"), t.Transistor(true, x + 220, y + 130, "P2"));
        var (n1, n2) = (t.Transistor(false, x + 220, y + 230, "N1"), t.Transistor(false, x + 350, y + 260, "N2"));
        b.At(new SupplyRail(), x + 240, y);
        t.Wire(c.Common, p1.Gate);
        t.Wire(c.Common, n1.Gate);
        t.Wire(d.Common, p2.Gate);
        t.Wire(d.Common, n2.Gate);
        t.Wire(n1.Drain, n2.Drain);
        t.Minus(n1.Source, x + 260, y + 310);
        t.Minus(n2.Source, x + 390, y + 340);
        t.Wire(n2.Drain, t.Light(x + 470, y + 200, "C NOR D", "Orange").Anode);

        p.Answer("+V to the top dot of P1, the bottom dot of P1 to the top dot of P2, and the bottom dot of P2 to the top dot of N1.");
        return b.Circuit;
    }

    private static Circuit LessonAndFromTransistors()
    {
        var (b, p, t) = TransistorPage(8, "You may have wondered why the first gates were the ones with a NOT in them. In a chip those are the simple ones, and AND and OR are made from them.");
        const double x = Page.CircuitX;

        double y = p.Step("1. A high signal switches on an N-channel transistor, which pulls its output low. So whatever you build this way turns its answer round. For a real AND, turn it round once more: a NAND with a NOT behind it. Six transistors.\n\n" +
                          "YOUR TURN. The NAND from lesson 7 is on the left, and the NOT from lesson 6 on the right, with its light. Two wires join them: from the NAND's output, the dot at the top of NA, " +
                          "to both gates of the NOT. Until then those gates hang loose, which is what the warning signs say.\n\n" +
                          "OR is made the same way: a NOR, and a NOT behind it.", 370);
        var (a, bb) = (t.Input(x, y + 60, "A"), t.Input(x, y + 230, "B"));
        var nand = NandGate(t, x + 200, y);
        t.Wire(a.Common, nand.PA.Gate);
        t.Wire(a.Common, nand.NA.Gate);
        t.Wire(bb.Common, nand.PB.Gate);
        t.Wire(bb.Common, nand.NB.Gate);
        var not = Inverter(t, x + 460, y + 60, "NOT");
        t.Wire(not.P.Drain, t.Light(x + 580, y + 180, "A AND B", "Orange").Anode);
        t.Supply(x + 720, y + 60);

        y = p.Step("2. Nobody draws six transistors each time. From here on an AND is one shape, with its inputs on the left and its output on the right. Wires are green when they are 1. " +
                   "But whenever you see this shape, you know what is in it.", 110);
        GateWithLight(b, GateKind.And, x, y, "A AND B, drawn as a gate");

        p.Text(p.X, p.Y, 100, "How far does this go? The 6502, the processor of many early home computers, had about 3,500 transistors. The chip in a phone has more than ten billion. " +
                              "Every one of them is the switch from lesson 4. The next course starts with these gates, and ends with a machine that adds.");
        p.Y += 80;
        p.Answer("the top dot of NA to the left dot of NOT P, and the same dot to the left dot of NOT N.");
        return b.Circuit;
    }
}
