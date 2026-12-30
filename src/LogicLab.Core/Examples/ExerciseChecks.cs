using System.Globalization;
using LogicLab.Core.Components;
using LogicLab.Core.Electronics;
using LogicLab.Core.Model;

namespace LogicLab.Core.Examples;

// ---- The checks of the exercises ----------------------------------------------------------------
//
// One for each lesson, in the order of the courses. It works the circuit as the exercise says, stops at the first thing that is not as
// asked, and returns what there is to say when all is well. Exercises.cs has what they are made of.

public static partial class ExampleCircuits
{
    private const int Upper = 0, Lower = 1;

    private static string One(double number) => number.ToString("0.0", CultureInfo.InvariantCulture);

    // ---- How a transistor works ----

    /// <summary>The part of a kind that is furthest down the page, where the exercise is.</summary>
    private static T Lowest<T>(Attempt a) where T : Component => a.Circuit.Components.OfType<T>().OrderBy(c => c.Bounds.Center.Y).LastOrDefault() ?? a.Part<T>();

    private static string CheckSilicon(Attempt a)
    {
        var (light, cube) = (Lowest<LightEmittingDiode>(a), a.Part<MaterialSample>("My copper"));
        Attempt.Expect(a.IsLit(light), "The lowest light is still dark: there is no way all round yet, from +V through the cube and the light to the three lines.", light);
        Attempt.Expect(Math.Abs(cube.Current) > 1e-3, "The light is on, but the current does not go through your cube.", cube);
        return "Your light is on: the current goes all the way round, through your copper.";
    }

    private static string CheckDoping(Attempt a)
    {
        var (light, cube) = (Lowest<LightEmittingDiode>(a), a.Part<MaterialSample>("My cube"));
        Attempt.Expect(a.IsLit(light), cube.Material == MaterialSample.Silicon
            ? "The lowest light is still dark. Your cube is still pure silicon, and has almost nothing that can move."
            : "The lowest light is still dark. Try another material for your cube.", cube);
        return $"Your light is on. Your cube is {cube.Material}{(cube.Material == MaterialSample.NType ? ": the P-type does it too." : cube.Material == MaterialSample.PType ? ": the N-type does it too." : ".")}";
    }

    private static string CheckJunction(Attempt a)
    {
        var (light, diode) = (Lowest<LightEmittingDiode>(a), a.Part<Diode>("My diode"));
        Attempt.Expect(!(diode.Anode.IsJoined && diode.Cathode.IsJoined && !a.IsLit(light)),
            "The wires are in, but the light stays dark. Current goes through a junction one way only: in at the P side, out at the N side.", diode);
        Attempt.Expect(a.IsLit(light), "The lowest light is still dark.", diode);
        Attempt.Expect(diode.Current > 1e-3, "The light is on, but the current does not go through your junction.", diode);
        return "Your light is on: the current goes in at the P side and out at the N side.";
    }

    private static string CheckChannel(Attempt a)
    {
        a.ExpectRule(a.Light("Orange"), on => on[0], ["My switch"]);
        return "Your switch works your light, through the transistor.";
    }

    private static string CheckTwoKinds(Attempt a)
    {
        a.ExpectRule(a.Light("Orange"), on => !on[0], ["My switch"]);
        return "Your light is on when the switch is at 0. That is what a P-type transistor is for.";
    }

    private static string CheckNotFromTransistors(Attempt a)
    {
        var (one, zero) = (a.Part<LightEmittingDiode>("My out is 1"), a.Part<LightEmittingDiode>("My out is 0"));
        a.ExpectRule(one, on => !on[0], ["My in"]);
        a.ExpectRule(zero, on => on[0], ["My in"]);
        return "A NOT gate: 0 in gives 1 out, and 1 in gives 0 out. Exactly one transistor is on, whichever it is.";
    }

    private static string CheckNandNorFromTransistors(Attempt a)
    {
        a.ExpectRule(a.Light("Orange"), on => !(on[0] || on[1]), ["C", "D"]);
        return "A NOR gate: the light is on only when both switches are at 0.";
    }

    private static string CheckAndFromTransistors(Attempt a)
    {
        a.ExpectRule(a.Light("Orange"), on => on[0] && on[1], ["A", "B"]);
        return "An AND gate, made of a NAND and a NOT: six transistors.";
    }

    // ---- Logic gates ----

    private static string CheckOnAndOff(Attempt a)
    {
        a.ExpectRule(a.Part<Led>("My light"), on => on[0], ["My switch"]);
        return "Your switch works your light.";
    }

    private static string CheckAndOrNot(Attempt a)
    {
        a.ExpectRule(a.Part<Led>("A but not B"), on => on[0] && !on[1], ["My A", "My B"]);
        return "The light is on for A but not B, and for nothing else. All four ways to set the switches are right.";
    }

    private static string CheckNandNorXor(Attempt a)
    {
        var nand = a.Part<Gate>("My NAND");
        a.ExpectRule(a.Part<Led>("NOT"), on => !on[0], ["My switch"]);
        Attempt.Expect(nand.Outputs[0].IsConnected, "The light does the right thing, but not with the NAND gate.", nand);
        return "Your NAND gate is a NOT.";
    }

    private static string CheckWordsToGates(Attempt a)
    {
        a.ExpectRule(a.Part<Led>("Fan"), on => on[0] && on[1] || on[2], ["Automatic", "Hot", "Manual"]);
        return "The fan does what the sentence says, for all eight ways to set the switches.";
    }

    private static readonly int[] FiveWorths = [16, 8, 4, 2, 1], FourWorths = [8, 4, 2, 1], ThreeWorths = [4, 2, 1];

    private static string CheckBinary(Attempt a)
    {
        var display = a.Part<NumberDisplay>("Number");
        for (int n = 0; n < 32; n++)
        {
            a.SetNumber("", n, FiveWorths);
            Attempt.Expect(a.Shows("Number") == n, $"With the switches at {n}, the display shows {a.Shows("Number")}.", display);
        }
        return "Five switches count to 31. Each switch more doubles it.";
    }

    private static string CheckAdding(Attempt a)
    {
        var display = a.Part<NumberDisplay>("Total");
        for (int v = 0; v < 64; v++)
        {
            var (x, y) = (v & 7, v >> 3);
            a.SetNumber("A", x, ThreeWorths);
            a.SetNumber("B", y, ThreeWorths);
            Attempt.Expect(a.Shows("Total") == x + y, $"{x} + {y} shows {a.Shows("Total")}.", display);
        }
        return "All 64 sums are right, up to 7 + 7 = 14.";
    }

    private static string CheckChoosing(Attempt a)
    {
        a.ExpectRule(a.Part<Led>("Any gate"), on => on[0] != on[1], ["A", "B"]);
        return "The mux is an XOR gate now, and there is not one wire more than before.";
    }

    private static string CheckInsideChoosers(Attempt a)
    {
        for (int n = 0; n < 8; n++)
        {
            for (int bit = 0; bit < 3; bit++) a.Set($"A{bit}", (n >> bit & 1) != 0);
            for (int i = 0; i < 8; i++)
            {
                var light = a.Part<Led>($"{i}");
                Attempt.Expect(light.IsLit == (i == n), $"With the switches at {n}, light {i} should be {(i == n ? "on, but it is off" : "off, but it is on")}.", light);
            }
        }
        return "Two small decoders make a big one: one light for each number from 0 to 7.";
    }

    private static string CheckRemembering(Attempt a)
    {
        var lamp = a.Part<Led>("Lamp");
        a.Press("Off");
        Attempt.Expect(!lamp.IsLit, "After Off the lamp should be off, but it is on.", lamp);
        a.Press("On");
        Attempt.Expect(lamp.IsLit, "Press On and let go: the lamp should stay on, but it goes off.", lamp);
        a.Press("Off");
        Attempt.Expect(!lamp.IsLit, "Off does not work yet: the lamp stays on.", lamp);
        a.Press("On");
        Attempt.Expect(lamp.IsLit, "On works only once: after Off, the lamp should come on again.", lamp);
        return "On switches it on, Off switches it off, and in between it remembers.";
    }

    private static string CheckFlipFlops(Attempt a)
    {
        var quarter = a.Part<Led>("Quarter");
        var seen = new List<bool>();
        for (int tick = 0; tick < 12; tick++)
        {
            seen.Add(quarter.IsLit);
            a.Sim.StepClock();
        }
        int changes = Enumerable.Range(1, seen.Count - 1).Count(i => seen[i] != seen[i - 1]);
        Attempt.Expect(changes > 0, "Quarter never changes.", quarter);
        // On for two ticks and off for two.
        Attempt.Expect(Enumerable.Range(2, seen.Count - 2).All(i => seen[i] != seen[i - 2]),
            $"Quarter should change at every second tick, a quarter of the clock's speed. In 12 ticks it changed {changes} times.", quarter);
        return "Each flip-flop halves the speed, so two of them make a quarter.";
    }

    private static string CheckCounters(Attempt a)
    {
        var seen = new List<int>();
        for (int tick = 0; tick < 23; tick++)
        {
            seen.Add(a.Shows("Count"));
            a.Sim.StepClock();
        }
        if (seen.All(n => n == 0)) throw new NotYetException("Count stays at 0. Is Enable on, and is the counter being cleared all the time?", a.Part<Counter4>());
        for (int i = 1; i < seen.Count; i++)
            Attempt.Expect(seen[i] == (seen[i - 1] + 1) % 10,
                seen[i - 1] == 9 ? $"After 9 it should start again at 0, but it goes on to {seen[i]}." : $"After {seen[i - 1]} comes {seen[i]}. It should count from 0 to 9.", a.Part<Counter4>());
        return "It counts from 0 to 9 and starts again.";
    }

    private static string CheckInsideMemory(Attempt a)
    {
        var (one, two) = (a.Part<Led>("Worth 1"), a.Part<Led>("Worth 2"));
        int before = -1;
        for (int tick = 0; tick < 9; tick++)
        {
            int now = (one.IsLit ? 1 : 0) + (two.IsLit ? 2 : 0);
            Attempt.Expect(before < 0 || now == (before + 1) % 4, $"It should count 0, 1, 2, 3 and start again, but after {before} comes {now}.", two);
            before = now;
            a.Sim.StepClock();
        }
        return "It counts 0, 1, 2, 3: a counter made of flip-flops and gates.";
    }

    private static string CheckAddingMachine(Attempt a)
    {
        var display = a.Part<NumberDisplay>("Total");
        a.Press("Clear");
        int total = 0;
        foreach (int n in new[] { 3, 5, 4, 1, 2 })
        {
            a.Dial(n);
            a.Press("Add");
            Attempt.Expect(a.Shows("Total") == total + n, $"Adding {n} to {total} should make {total + n}, but the total is {a.Shows("Total")}.", display);
            total += n;
        }
        return "It adds up: 3 + 5 + 4 + 1 + 2 = 15.";
    }

    private static string CheckOwnChips(Attempt a)
    {
        string[] inputs = ["P", "Q", "Carry in"];
        a.ExpectRule(a.Part<Led>("Sum"), on => on.Count(x => x) % 2 == 1, inputs);
        a.ExpectRule(a.Part<Led>("Carry out"), on => on.Count(x => x) >= 2, inputs);
        return "A full adder, from two chips of your own and an OR gate. All eight sums are right.";
    }

    // ---- Breadboard ----

    private static string CheckBreadboard(Attempt a)
    {
        Attempt.Expect(a.IsLit(a.Light("Yellow")), "FIX 1: the yellow light is still dark.", a.Light("Yellow"));
        Attempt.Expect(a.IsLit(a.Light("Blue")), "FIX 2: the yellow light works, but the blue one is still dark.", a.Light("Blue"));
        return "Both lights are on.";
    }

    private static string CheckLed(Attempt a)
    {
        var light = a.Light("Green");
        Attempt.Expect(a.IsLit(light), "The green light is still dark.", light);
        return "The green light is on: its + side is towards the red rail now.";
    }

    private static string CheckOhm(Attempt a)
    {
        a.Run(0.1);
        Attempt.Expect(a.Meter is > 3.15 and < 3.5, $"The meter shows {Units.Format(a.Meter, "V")}. It should be about 3.3 V.", a.Part<Resistor>("R2"));
        return $"The meter shows {Units.Format(a.Meter, "V")}.";
    }

    private static string CheckMultimeter(Attempt a)
    {
        var (meter, light) = (a.Part<Multimeter>(), a.Part<LightEmittingDiode>());
        a.Run(0.3);
        Attempt.Expect(!meter.IsFuseBlown, "The meter's fuse has blown. Click the meter and choose Replace fuse. Then put it in the gap of the red light's loop.", meter);
        Attempt.Expect(meter.Dial is MeterDial.MilliAmps or MeterDial.Amps, "Current is measured with the dial on mA. Click mA on the meter.", meter);
        Attempt.Expect(!meter.IsSecond, "The meter shows AC, for currents that swing. Click its yellow SELECT button to go back to DC.", meter);
        Attempt.Expect(a.IsLit(light), "The red light is still dark: its loop is open between column 21 and column 23. Put one probe on each side of that gap.", light);
        double through = Math.Abs(meter.Dial == MeterDial.Amps ? meter.LargeCurrent : meter.Current);
        Attempt.Expect(Math.Abs(through - light.Current) < 0.02 * light.Current,
            "The light is on, but its current does not go through the meter. The meter has to be the only way across the gap.", meter);
        var shown = meter.Display;
        return $"The meter shows {shown.Digits} {shown.Unit}, and that is what goes through the light."
            + (shown.Digits.StartsWith('-') ? " The minus sign says that the current comes in at the black lead: swap the two, and it is gone." : "");
    }

    private static string CheckButtons(Attempt a)
    {
        a.ExpectRule(a.Light("Red"), on => on[0] || on[1], ["A", "B"]);
        return "Either button works the light: A OR B.";
    }

    private static string CheckDimmer(Attempt a)
    {
        var (light, knob) = (a.Part<LightEmittingDiode>(), a.Part<Potentiometer>());
        double chosen = knob.Position;
        Attempt.Expect(light.Color != "Red", "The light is still red. When you know where red goes out, click the light, change its colour to Blue, and find the same point again.", light);
        double first = 0;
        for (; first <= 100; first += 10)
        {
            a.Circuit.SetProperty(knob, "Position", Units.Format(first, "").Trim());
            if (a.IsLit(light)) break;
        }
        Attempt.Expect(Math.Abs(chosen - first) <= 10,
            $"The knob is at {chosen:0}%, and there the {light.Color.ToLowerInvariant()} light is {(chosen > first ? "well on" : "well off")}. Look for the point where it only just goes out.", knob);
        return $"{light.Color} only starts to glow at around {first:0}%. Red does at around 40%, so it needs less voltage.";
    }

    private static string CheckCapacitor(Attempt a)
    {
        const double longest = 20;
        static double Fade(Attempt circuit)
        {
            var light = circuit.Light("Green");
            circuit.Set("Fill", true);
            circuit.Run(1);
            Attempt.Expect(light.IsLit, "The green light does not come on while Fill is pressed.", light);
            circuit.Set("Fill", false);
            double t = 0;
            for (; light.IsLit && t < longest; t += 0.05) circuit.Run(0.05);
            return t;
        }
        var bucket = a.Part<Capacitor>("C1");
        double before = Fade(a.Untouched()), now = Fade(a);
        Attempt.Expect(now / before is > 1.7 and < 2.4, $"The light fades in {(now >= longest ? "more than " : "")}{One(now)} seconds. It was {One(before)}, so look for about {One(2 * before)}.", bucket);
        return $"The light fades in {One(now)} seconds, and it was {One(before)}: twice the bucket, twice the time.";
    }

    private static string CheckTransistor(Attempt a)
    {
        a.ExpectRule(a.Light("Green"), on => on[0], ["Button"]);
        return "The button works the green light, by way of the transistor.";
    }

    private static string CheckTransistorGates(Attempt a)
    {
        a.ExpectRule(a.Light("Yellow"), on => on[0] || on[1], ["OR A", "OR B"]);
        return "The yellow light is OR A or OR B: two transistors side by side.";
    }

    private static string CheckChip(Attempt a)
    {
        a.ExpectRule(a.Light("Red"), on => on[0] && on[1] && on[2], ["A", "B", "C"]);
        a.ExpectRule(a.Light("Green"), on => on[0] && on[1], ["A", "B"]);
        return "The red light needs all three buttons: A and B and C.";
    }

    private static string CheckTimer(Attempt a)
    {
        double Blinks(Attempt circuit)
        {
            const double seconds = 6;
            var light = circuit.Light("Blue");
            circuit.Run(1.5); // the first charge starts from empty, and takes longer
            int count = 0;
            bool before = light.IsLit;
            for (double t = 0; t < seconds; t += 0.015)
            {
                circuit.Run(0.015);
                if (light.IsLit && !before) count++;
                before = light.IsLit;
            }
            return count / seconds;
        }
        double now = Blinks(a), first = Blinks(a.Untouched());
        var part = a.Part<Timer555>();
        Attempt.Expect(now > 0, "The blue light does not blink any more.", part);
        Attempt.Expect(now / first is > 1.6 and < 2.6, $"It blinks {One(now)} times a second, and it was {One(first)}. Look for about {One(2 * first)}.", part);
        return $"It blinks {One(now)} times a second, and it was {One(first)}.";
    }

    private static string CheckCounter(Attempt a)
    {
        // As far as 10 every light has been on without another; or it starts again after 9, as in "Take it further".
        const int count = 11;
        Attempt.ExpectCounting(a.Watch(count, 14, () => a.Row("Red")), count, 15, "The red lights", a.Part<Ic74161>(), mayEndEarlier: true);
        return "It counts, and every light is on the right output.";
    }

    // ---- Building blocks on a breadboard ----

    private static string CheckGateChips(Attempt a)
    {
        a.ExpectRule(a.Light(Lower, "A NOR B"), on => !(on[0] || on[1]), ["A", "B"], Upper);
        return "NOR is right for all four ways to set the switches, pins the other way round and all.";
    }

    private static string CheckBlockAdder(Attempt a)
    {
        var chip = a.Part<ElectricalPart>(board: Lower, where: p => p is DipPart, what: "the adder chip");
        for (int v = 0; v < 64; v++)
        {
            var (x, y) = (v & 7, v >> 3);
            a.SetNumber("A", x, ThreeWorths, Lower);
            a.SetNumber("B", y, ThreeWorths, Lower);
            Attempt.Expect(a.Number(Lower) == x + y, $"{x} + {y} shows {a.Number(Lower)}.", chip);
        }
        return "All 64 sums are right, up to 7 + 7 = 14.";
    }

    private static string CheckBlockMux(Attempt a)
    {
        var chip = a.Part<ElectricalPart>(board: Lower, where: p => p is DipPart, what: "the multiplexer chip");
        foreach (var (x, y) in new[] { (5, 3), (2, 4), (7, 0), (0, 7), (1, 6) })
            foreach (bool second in new[] { false, true })
            {
                a.SetNumber("A", x, ThreeWorths, Lower);
                a.SetNumber("B", y, ThreeWorths, Lower);
                a.Set("Select", second, Upper);
                Attempt.Expect(a.Number(Lower) == (second ? y : x),
                    $"With A at {x}, B at {y} and Select {(second ? "on" : "off")}, the lights should show {(second ? "B" : "A")}, but they show {a.Number(Lower)}.", chip);
            }
        return "Select chooses which of the two numbers you see, all three bits of it.";
    }

    private static string CheckBlockDecoder(Attempt a)
    {
        for (int n = 0; n < 8; n++)
        {
            for (int bit = 0; bit < 3; bit++) a.Set($"A{bit}", (n >> bit & 1) != 0, Upper);
            for (int i = 0; i < 8; i++)
            {
                var light = a.Light(Lower, $"{i}");
                Attempt.Expect(light.IsLit == (i == n), $"With the switches at {n}, light {i} on the lower board should be {(i == n ? "on, but it is off" : "off, but it is on")}.", light);
            }
        }
        return "Each number from 0 to 7 has its own light.";
    }

    private static string CheckBlockLatch(Attempt a)
    {
        var copy = a.Light(Lower, "Copy of D");
        foreach (bool d in new[] { true, false, true })
        {
            a.Set("EN", true, Lower);
            a.Set("D", d, Lower);
            Attempt.Expect(a.IsLit(copy) == d, $"While EN is on, Copy of D should be the same as D. D is {(d ? "on" : "off")}, but the light is {(d ? "off" : "on")}.", copy);
            a.Set("EN", false, Lower);
            a.Set("D", !d, Lower);
            Attempt.Expect(a.IsLit(copy) == d, "With EN off, Copy of D should stay as it is, but it changes with D.", copy);
        }
        return "With EN on it follows D, and with EN off it remembers.";
    }

    private static string CheckBlockFlipFlop(Attempt a)
    {
        var (half, quarter) = (a.Light(Lower, "Half"), a.Light(Lower, "Quarter"));
        var seen = a.Watch(8, 14, () => (quarter.IsLit ? 2 : 0) + (half.IsLit ? 1 : 0));
        Attempt.Expect(seen.Count > 5, "Half does not blink as it did.", half);
        Attempt.Expect(seen.Any(n => n > 1), "Quarter never comes on.", quarter);
        // Half changes each time, and Quarter every other time: whether it counts up or down does not matter.
        for (int i = 2; i < seen.Count; i++)
            Attempt.Expect(seen[i] / 2 != seen[i - 2] / 2, "Quarter blinks, but not at half the speed of Half.", quarter);
        return "Quarter blinks at half the speed of Half, which blinks at half the speed of the clock.";
    }

    private static string CheckBlockRegister(Attempt a)
    {
        var chip = a.Part<ElectricalPart>(board: Lower, where: p => p is DipPart, what: "the register chip");
        void Store(int n)
        {
            a.SetNumber("", n, FourWorths, Upper);
            a.Press("Store", Upper);
        }
        a.Set("Load", true, Lower);
        Store(9);
        Attempt.Expect(a.Number(Lower) == 9, $"With Load on, Store should put 9 in the lower register, but it shows {a.Number(Lower)}.", chip);
        a.Set("Load", false, Lower);
        Store(6);
        Attempt.Expect(a.Number(Lower) == 9, "With Load off, Store should leave the lower register alone, but it takes the new number.", chip);
        Attempt.Expect(a.Number(Upper) == 6, "The upper register should take a number at every Store, but it does not.", a.Light(Upper, "1"));
        a.Set("Load", true, Lower);
        Attempt.Expect(a.Number(Lower) == 9, "The lower register should wait for Store, even with Load on.", chip);
        a.Press("Store", Upper);
        Attempt.Expect(a.Number(Lower) == 6, "The lower register takes a number only once: with Load on, Store should give it the next one.", chip);
        return "The lower register takes a number only when Load is on.";
    }

    private static string CheckBlockCounter(Attempt a)
    {
        const int count = 12;
        a.Run(0.5);
        a.Press("Reset", Upper);
        Attempt.ExpectCounting(a.Watch(count, 14, () => a.Number(Lower)), count, 9, "The lower lights", a.Part<Ic74161>(board: Lower));
        return "It counts from 0 to 9 and starts again.";
    }

    private static string CheckBlockAddingMachine(Attempt a)
    {
        var chip = a.Part<ElectricalPart>(board: Lower, where: p => p is DipPart, what: "the register chip");
        a.Press("Clear", Lower);
        Attempt.Expect(a.Number(Lower) == 0, $"After Clear the total should be 0, but it is {a.Number(Lower)}.", chip);
        int total = 0;
        foreach (int n in new[] { 3, 3, 1, 5, 2, 1 })
        {
            a.SetNumber("", n, FourWorths, Upper);
            a.Press("Add", Lower);
            Attempt.Expect(a.Number(Lower) == total + n, $"Adding {n} to {total} should make {total + n}, but the total is {a.Number(Lower)}.", chip);
            total += n;
        }
        return "It adds up: 3 + 3 + 1 + 5 + 2 + 1 = 15.";
    }

    // ---- Build a 6502 computer ----

    /// <summary>What the checks of the computer have in common. The clock goes faster than in the lesson, or it would be a long wait.</summary>
    private sealed class ComputerAttempt
    {
        private readonly Attempt a;

        public ComputerAttempt(Attempt attempt, double? timing = 100e-9)
        {
            a = attempt;
            Cpu = a.Part<W65C02Chip>();
            if (timing is not { } faster) return;
            foreach (var c in a.Circuit.Components.OfType<Capacitor>().Where(c => c.Capacitance >= 0.9e-6).ToList())
                a.Circuit.SetProperty(c, "Capacitance", Units.Format(faster, "F"));
        }

        public W65C02Chip Cpu { get; }
        public Eeprom28C256 Rom => a.Part<Eeprom28C256>();
        public string Line(int line) => a.Part<Lcd1602>().Line(line).TrimEnd();

        /// <summary>Runs until something has happened, or for so many seconds, and says whether it did.</summary>
        public bool Until(Func<bool> done, double seconds)
        {
            for (double t = 0; t < seconds; t += 0.003)
            {
                if (done()) return true;
                a.Sim.Run(0.003);
            }
            return done();
        }

        /// <summary>Holds Reset down until the processor has noticed.</summary>
        public void Reset()
        {
            long end = Cpu.Cpu.Cycles + 3;
            a.Set("Reset", true);
            Attempt.Expect(Until(() => Cpu.Cpu.Cycles >= end, 5), "The processor gets no ticks from the clock.", Cpu);
            a.Set("Reset", false);
        }

        /// <summary>The program must have been changed, and mean something.</summary>
        public void ExpectProgram()
        {
            static string Plain(string program) => program.ReplaceLineEndings("\n").Trim();
            var rom = Rom;
            Attempt.Expect(Plain(rom.Program) != Plain(a.Untouched().Part<Eeprom28C256>().Program),
                "The program in the ROM is still the one that the lesson began with. Double-click the ROM, change it, and click Program chip.", rom);
            Attempt.Expect(rom.Assembled.IsValid, $"The program has a mistake. {rom.Assembled.Errors.FirstOrDefault()}", rom);
        }
    }

    private static string CheckNothing(Attempt a)
    {
        var light = a.Light(1, "A1");
        var cpu = a.Part<W65C02Chip>();
        Attempt.Expect(Attempt.AreJoined(cpu.PinNumber(10), light.Anode), "Light A1 is not joined to pin 10 of the processor.", light);
        Attempt.Expect(light.Cathode.IsJoined, "Light A1 is not joined to − any more.", light);
        return "Light A1 has its wire. Now the lights count one by one.";
    }

    private static string CheckStep(Attempt a)
    {
        static string Digits(int n) => $"{n >> 4:b4} {n & 15:b4}, which is {n:X2}";
        int value = Enumerable.Range(0, 8).Sum(bit => a.Part<SlideSwitch>($"D{bit}").IsOn ? 1 << bit : 0);
        Attempt.Expect(value == 0x4C, $"The switches are at {Digits(value)}. They should be at {Digits(0x4C)}.", a.Part<SlideSwitch>("D7"));
        return "The switches say 4C: a jump to 4C4C, for ever. Step through it, and see whether it reads the addresses you wrote down.";
    }

    private static string CheckRom(Attempt a)
    {
        var c = new ComputerAttempt(a);
        c.Reset();
        c.Until(() => false, 0.25);
        var bus = c.Cpu.History.ToList();
        int start = bus.FindLastIndex(b => b.Address == 0xFFFC);
        Attempt.Expect(start >= 0 && start + 2 < bus.Count, "The processor never asked where the program is.", c.Cpu);
        Attempt.Expect(bus[start].Data == c.Rom.Assembled.Memory[0xFFFC] && bus[start + 1].Data == c.Rom.Assembled.Memory[0xFFFD],
            $"The processor asked at FFFC and FFFD where the program is, and got {bus[start].Data:X2} and {bus[start + 1].Data:X2}. The ROM does not answer.", c.Rom);
        Attempt.Expect(c.Cpu.Cpu.A == 0x42, "The ROM answers, but 42 does not get into A.", c.Rom);
        return "The ROM answers, the processor runs the program, and A is 42.";
    }

    private static string CheckProgram(Attempt a)
    {
        var c = new ComputerAttempt(a);
        c.ExpectProgram();
        c.Reset();
        var seen = new List<int>();
        bool counts = c.Until(() =>
        {
            int now = c.Cpu.Cpu.A;
            if (seen.Count == 0 || seen[^1] != now) seen.Add(now);
            return Enumerable.Range(0, Math.Max(0, seen.Count - 4)).Any(i => seen[i..(i + 5)].SequenceEqual([0, 1, 2, 3, 4]));
        }, 2);
        // What was in A before the program began is no fault of the reader's.
        var from = seen.SkipWhile(n => n != 0).Take(5).ToList();
        Attempt.Expect(counts, from.Count == 0 ? "A should begin with 0, but it is never 0." : $"A should go 0, 1, 2, 3, 4, but it goes {string.Join(", ", from)}{(from.Count < 5 ? " and no further" : "")}.", c.Rom);
        return "A counts: 0, 1, 2, 3, 4 and on.";
    }

    private static string CheckPort(Attempt a)
    {
        var c = new ComputerAttempt(a, timing: null);
        c.ExpectProgram();
        c.Reset();
        c.Until(() => a.Row("Red") == 0x55, 4);
        var seen = a.Watch(4, 4, () => a.Row("Red"));
        string shown = seen.Count == 0 ? "nothing that stays" : string.Join(", ", seen.Select(n => $"{n:b8}"));
        Attempt.Expect(seen.Count == 4 && Enumerable.Range(0, 4).All(i => seen[i] == (seen[0] == 0x55 == (i % 2 == 0) ? 0x55 : 0xAA)),
            $"The lights should go from 01010101 to 10101010 and back, without end. They show {shown}.", c.Rom);
        return "The lights take turns: 01010101, then 10101010.";
    }

    private static string CheckLoop(Attempt a)
    {
        var c = new ComputerAttempt(a);
        c.ExpectProgram();
        c.Reset();
        c.Until(() => a.Row("Red") == 1, 3);
        const int count = 6;
        var seen = a.Watch(count, 6, () => a.Row("Red"));
        Attempt.ExpectCounting(seen, count, 255, "The lights", c.Rom);
        return "The lights count in binary.";
    }

    private static string CheckLetter(Attempt a)
    {
        var c = new ComputerAttempt(a);
        c.ExpectProgram();
        c.Reset();
        c.Until(() => c.Line(0) == "Hi", 4);
        Attempt.Expect(c.Line(0) == "Hi", c.Line(0).Length == 0 ? "The display is empty." : $"The display says \"{c.Line(0)}\", and it should say \"Hi\".", c.Rom);
        return "It says Hi.";
    }

    private static string CheckStack(Attempt a)
    {
        var c = new ComputerAttempt(a);
        c.Reset();
        var ram = a.Part<Sram62256>();
        Attempt.Expect(c.Until(() => c.Line(0).Length > 1, 1), "The display stays empty: the processor still loses its way.", ram);
        return $"The display says \"{c.Line(0)}\". The RAM remembers the way back.";
    }

    private static string CheckHello(Attempt a)
    {
        var c = new ComputerAttempt(a);
        c.ExpectProgram();
        c.Reset();
        c.Until(() => c.Line(0).Length > 0 && c.Line(1).Length > 0, 3);
        Attempt.Expect(c.Line(0).Length > 0, "The display is empty.", c.Rom);
        Attempt.Expect(c.Line(1).Length > 0, $"The first line says \"{c.Line(0)}\", but the second one is empty.", c.Rom);
        c.Until(() => false, 0.2);
        return $"The display says \"{c.Line(0)}\" and \"{c.Line(1)}\".";
    }

    private static string CheckInterrupt(Attempt a)
    {
        var c = new ComputerAttempt(a);
        c.Reset();
        Attempt.Expect(c.Until(() => c.Line(0).Length > 0, 3), "The display is empty: the program does not run.", c.Rom);
        c.Until(() => false, 0.1);
        for (int press = 0; press < 2; press++)
        {
            string before = c.Line(0);
            a.Set("Press me", true);
            a.Run(0.06);
            a.Set("Press me", false);
            Attempt.Expect(c.Until(() => c.Line(0) != before, 0.4), $"After a press the display still says {before}: the processor has not been called.", c.Cpu);
        }
        return "Each press is counted, and the program never has to ask.";
    }
}
