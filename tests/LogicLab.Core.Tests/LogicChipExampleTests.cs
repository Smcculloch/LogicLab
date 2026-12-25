using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Simulation;
using Board = LogicLab.Core.Electronics.Breadboard;

namespace LogicLab.Core.Tests;

/// <summary>The logic chip breadboard projects: laid out hole for hole, and doing what their notes say.</summary>
public class LogicChipExampleTests
{
    private static (Circuit, Simulator) Load(string name)
    {
        var circuit = ExampleCircuits.All.Single(e => e.Name == name).Build();
        var sim = new Simulator(circuit);
        Assert.True(sim.Settle());
        return (circuit, sim);
    }

    private static void Run(Simulator sim, double seconds)
    {
        for (double t = 0; t < seconds - 1e-9; t += 0.015) sim.Run(0.015);
    }

    private static string HoleOf(Circuit c, Pin pin) => Board.FindHole(c, pin.WorldPosition)?.Name ?? "off the board";

    private static void AssertNoWarnings(Circuit c) =>
        Assert.All(c.Components.OfType<ElectricalPart>(), p => Assert.True(p.Warning is null, $"{p.TypeId} {p.Label}: {p.Warning}"));

    private static void AssertFullyPlugged(Circuit c)
    {
        foreach (var part in c.Components.OfType<ElectricalPart>().Where(p => p.PlugsIn))
            foreach (var leg in part.Legs)
                Assert.True(Board.FindHole(c, part.LocalToWorld(leg.Local.X, leg.Local.Y)) is not null, $"{part.TypeId} leg {leg.Name} is not in a hole");
    }

    private static void Press(Simulator sim, TactileButton button, bool pressed)
    {
        button.Interact(pressed ? InteractionKind.Press : InteractionKind.Release, default);
        sim.Circuit.MarkDirty(button);
        sim.Propagate();
    }

    [Fact]
    public void AndGateLightsOnlyWhileBothButtonsAreHeld()
    {
        var (c, sim) = Load("Chip: AND Gate");
        var chip = c.Components.OfType<Ic7408>().Single();
        var led = c.Components.OfType<LightEmittingDiode>().Single();
        var buttons = c.Components.OfType<TactileButton>().OrderBy(b => b.X).ToList();
        AssertFullyPlugged(c);
        Assert.Equal("F14", HoleOf(c, chip.PinNumber(1)));
        Assert.Equal("E14", HoleOf(c, chip.Supply));
        Assert.Equal(["E3", "E5"], buttons[0].Terminals.Select(t => HoleOf(c, t)).Reverse());
        Assert.True(chip.IsPowered);
        AssertNoWarnings(c);
        Assert.False(led.IsLit);

        Press(sim, buttons[0], true);
        Run(sim, 0.1);
        Assert.False(led.IsLit);
        Press(sim, buttons[1], true);
        Run(sim, 0.1);
        Assert.True(led.IsLit);
        AssertNoWarnings(c);
        Press(sim, buttons[0], false);
        Run(sim, 0.1);
        Assert.False(led.IsLit);
    }

    [Fact]
    public void TimerBlinkerBlinksAboutOneAndAHalfTimesASecond()
    {
        var (c, sim) = Load("Ben Eater: 555 Astable");
        var timer = c.Components.OfType<Timer555>().Single();
        var led = c.Components.OfType<LightEmittingDiode>().Single();
        AssertFullyPlugged(c);
        Assert.Equal("F14", HoleOf(c, timer.Ground));
        Assert.Equal("E14", HoleOf(c, timer.Supply));

        int rises = 0;
        bool was = timer.IsOutputHigh;
        bool lit = false, dark = false;
        Run(sim, 1); // the first charge, from empty, takes longer
        for (int i = 0; i < 400; i++) // 6 s
        {
            sim.Run(0.015);
            if (timer.IsOutputHigh && !was) rises++;
            was = timer.IsOutputHigh;
            lit |= led.IsLit;
            dark |= !led.IsLit;
        }
        Assert.InRange(rises, 7, 11); // 1.5 Hz for 6 s
        Assert.True(lit && dark);
        AssertNoWarnings(c);
    }

    [Fact]
    public void BinaryCounterCountsOnItsLeds()
    {
        var (c, sim) = Load("Chip: Binary Counter");
        var counter = c.Components.OfType<Ic74161>().Single();
        AssertFullyPlugged(c);
        Assert.Equal("74LS161", counter.PartNumber);
        Assert.Equal("F30", HoleOf(c, counter.PinNumber(1)));
        // The bit LEDs, left to right: QD, QC, QB, QA (bit 0 on the right), cathodes in the top − rail.
        var bits = c.Components.OfType<LightEmittingDiode>().Where(l => l.Color == "Red").OrderBy(l => l.X).ToList();
        Assert.Equal(["A35", "A39", "A42", "A45"], bits.Select(l => HoleOf(c, l.Anode)));
        Assert.Equal(["X34", "X39", "X42", "X45"], bits.Select(l => HoleOf(c, l.Cathode)));
        AssertNoWarnings(c);

        var seen = new HashSet<int>();
        int last = -1, steady = 0;
        for (int i = 0; i < 300; i++) // 4.5 s: about 7 counts
        {
            sim.Run(0.015);
            steady = counter.Count == last ? steady + 1 : 0;
            last = counter.Count;
            if (steady < 10) continue; // LEDs fade in and out; once the count has held for 150 ms they show it
            int shown = 0;
            for (int bit = 0; bit < 4; bit++)
                if (bits[3 - bit].IsLit) shown |= 1 << bit;
            Assert.Equal(counter.Count, shown);
            seen.Add(shown);
        }
        Assert.True(seen.Count >= 5, $"saw {seen.Count} different counts");
        AssertNoWarnings(c);
    }

    [Theory]
    [InlineData("NOT", "IC7404", new[] { true, false })]
    [InlineData("AND", "IC7408", new[] { false, false, false, true })]
    [InlineData("OR", "IC7432", new[] { false, true, true, true })]
    [InlineData("NAND", "IC7400", new[] { true, true, true, false })]
    [InlineData("NOR", "IC7402", new[] { true, false, false, false })]
    public void TransistorGatesAgreeWithTheirChips(string gate, string chipType, bool[] truth)
    {
        var (c, sim) = Load($"Transistors vs Chip: {gate}");
        AssertFullyPlugged(c);
        var chip = c.Components.OfType<DipPart>().Single();
        Assert.Equal(chipType, chip.TypeId);
        var switches = c.Components.OfType<SlideSwitch>().OrderBy(s => s.X).ToList();
        Assert.Equal(truth.Length == 2 ? 1 : 2, switches.Count);
        Assert.Equal(new[] { "A", "B" }.Take(switches.Count), switches.Select(s => s.Label));
        // The transistor gate's LED is on the left, the chip's on the right.
        var leds = c.Components.OfType<LightEmittingDiode>().OrderBy(l => l.X).ToList();
        Assert.Equal(2, leds.Count);

        for (int row = 0; row < truth.Length; row++)
        {
            // Row bits: A is the high bit, as truth tables are written (A B: 00, 01, 10, 11).
            for (int i = 0; i < switches.Count; i++)
            {
                switches[i].IsOn = (row >> (switches.Count - 1 - i) & 1) == 1;
                c.MarkDirty(switches[i]);
            }
            sim.Propagate();
            Run(sim, 0.15);
            string inputs = string.Join(" ", switches.Select(s => s.IsOn ? 1 : 0));
            Assert.True(truth[row] == leds[0].IsLit, $"{gate} {inputs}: transistor LED {(leds[0].IsLit ? "on" : "off")}");
            Assert.True(truth[row] == leds[1].IsLit, $"{gate} {inputs}: chip LED {(leds[1].IsLit ? "on" : "off")}");
            Assert.All(leds, l => Assert.True(l.Brightness is < 0.02 or > 0.25, $"{gate} {inputs}: LED at {l.Brightness:P0}"));
            AssertNoWarnings(c);
        }
    }
}
