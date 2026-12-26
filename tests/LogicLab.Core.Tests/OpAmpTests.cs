using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;
using LogicLab.Core.Simulation;
using Board = LogicLab.Core.Electronics.Breadboard;

namespace LogicLab.Core.Tests;

/// <summary>The LM324 op-amp, and the neurons built from it.</summary>
public class OpAmpTests
{
    /// <summary>An LM324 on 5 V, with a second battery as an adjustable input voltage.</summary>
    private sealed class Bench
    {
        public Breadboard B { get; } = new();
        public Battery Power { get; }
        public Battery Input { get; }
        public Lm324 Chip { get; }

        public Bench(double supply = 5)
        {
            Power = B.Battery(supply);
            Input = B.Battery(1);
            Chip = B.Add(new Lm324());
            B.Wire(Input.Negative, Power.Negative);
            B.Wire(Chip.Supply, Power.Positive);
            B.Wire(Chip.Ground, Power.Negative);
        }

        public void Between(Pin a, Pin b, double ohms)
        {
            var r = B.Resistor(ohms);
            B.Wire(a, r.Terminals[0]);
            B.Wire(r.Terminals[1], b);
        }

        /// <summary>The voltage of output <paramref name="n"/> with <paramref name="volts"/> at the input.</summary>
        public double OutputAt(double volts, int n = 1)
        {
            Input.Voltage = volts;
            B.Circuit.MarkDirty(Input);
            B.Solve();
            Assert.False(B.Sim.Electrical.DidNotConverge, $"did not converge at {volts} V");
            return Chip.Output(n).Voltage - Chip.Ground.Voltage;
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void WithoutFeedbackItCompares(int n)
    {
        var bench = new Bench();
        bench.B.Wire(bench.Input.Positive, bench.Chip.Plus(n));
        bench.Between(bench.Power.Positive, bench.Chip.Minus(n), 10e3); // 2.5 V on the − input
        bench.Between(bench.Chip.Minus(n), bench.Power.Negative, 10e3);
        Assert.Equal(0, bench.OutputAt(2.4, n), 0.01);
        Assert.False(bench.Chip.IsHigh(n));
        Assert.Equal(3.5, bench.OutputAt(2.6, n), 0.02); // 1.5 V below the supply
        Assert.True(bench.Chip.IsHigh(n));
        Assert.Equal(0, bench.OutputAt(0.5, n), 0.01);
        Assert.Null(bench.Chip.Warning);
    }

    [Fact]
    public void AFollowerCopiesItsInputUpToItsLimit()
    {
        var bench = new Bench();
        bench.B.Wire(bench.Input.Positive, bench.Chip.Plus(1));
        bench.B.Wire(bench.Chip.Output(1), bench.Chip.Minus(1));
        bench.Between(bench.Chip.Output(1), bench.Power.Negative, 1e3);
        foreach (double v in new[] { 1, 0.2, 3, 2, 0.01 }) Assert.Equal(v, bench.OutputAt(v), 0.002);
        // 1.5 V below the supply, less what 40 Ω in the output drops on the way to 1 kΩ.
        Assert.Equal(3.5 * 1000 / 1040, bench.OutputAt(4.5), 0.02);
        Assert.Equal(1.5, bench.OutputAt(1.5), 0.002);
    }

    [Fact]
    public void FeedbackResistorsSetTheGain()
    {
        var bench = new Bench(9);
        bench.B.Wire(bench.Input.Positive, bench.Chip.Plus(2));
        bench.Between(bench.Chip.Output(2), bench.Chip.Minus(2), 20e3); // 1 + 20k / 10k = 3
        bench.Between(bench.Chip.Minus(2), bench.Power.Negative, 10e3);
        Assert.Equal(3, bench.OutputAt(1, 2), 0.005);
        Assert.Equal(6, bench.OutputAt(2, 2), 0.005);
        Assert.Equal(7.5, bench.OutputAt(3, 2), 0.05); // 9 V would be needed
    }

    /// <summary>Feedback to the + input gives two thresholds: 1.93 V going up and 0.93 V coming down.</summary>
    private static Bench SchmittTrigger()
    {
        var bench = new Bench();
        bench.Between(bench.Input.Positive, bench.Chip.Plus(1), 10e3);
        bench.Between(bench.Chip.Output(1), bench.Chip.Plus(1), 35e3);
        bench.Between(bench.Power.Positive, bench.Chip.Minus(1), 35e3); // 1.5 V
        bench.Between(bench.Chip.Minus(1), bench.Power.Negative, 15e3);
        return bench;
    }

    [Fact]
    public void ASchmittTriggerSnapsOverAtTwoThresholds()
    {
        var bench = SchmittTrigger();
        for (int cycle = 0; cycle < 3; cycle++)
        {
            foreach (double v in new[] { 0.5, 1.4, 1.88 }) Assert.Equal(0, bench.OutputAt(v), 0.01);
            foreach (double v in new[] { 1.98, 3, 1.4, 0.98 }) Assert.Equal(3.5, bench.OutputAt(v), 0.02);
            Assert.Equal(0, bench.OutputAt(0.88), 0.01);
        }
    }

    [Theory]
    [InlineData(0.5, 0)]
    [InlineData(2.5, 3.5)]
    public void ASchmittTriggerRemembersItsStateWhenSaved(double before, double expected)
    {
        var bench = SchmittTrigger();
        bench.OutputAt(before);
        bench.OutputAt(1.4); // between the thresholds
        var copy = CircuitSerializer.Load(CircuitSerializer.FromJson(CircuitSerializer.ToJson(CircuitSerializer.ToDocument(bench.B.Circuit)))).Circuit;
        var sim = new Simulator(copy);
        sim.Settle();
        Assert.Equal(expected, copy.Components.OfType<Lm324>().Single().Output(1).Voltage, 0.02);
    }

    /// <summary>Two amplifiers that each hold the other: they never balance halfway, not even when switched on.</summary>
    [Fact]
    public void ALatchOfTwoAmplifiersAlwaysTakesASide()
    {
        var bench = new Bench();
        var (chip, power) = (bench.Chip, bench.Power);
        foreach (var (me, other) in new[] { (1, 4), (4, 1) })
        {
            bench.Between(power.Positive, chip.Plus(me), 15e3); // 1.25 V
            bench.Between(chip.Plus(me), power.Negative, 5e3);
            bench.B.Wire(chip.Output(other), chip.Minus(me));
        }
        void AssertOneSide(int high)
        {
            bench.B.Solve();
            Assert.False(bench.B.Sim.Electrical.DidNotConverge);
            Assert.Equal(3.5, chip.Output(high).Voltage, 0.02);
            Assert.Equal(0, chip.Output(5 - high).Voltage, 0.02);
        }
        AssertOneSide(1);
        foreach (int side in new[] { 4, 1, 4 })
        {
            // Pulling its + input up to the supply sets that side; it stays when let go.
            var push = bench.B.Resistor(100);
            var pull = bench.B.Resistor(100);
            bench.B.Wire(push.Terminals[0], power.Positive);
            bench.B.Wire(push.Terminals[1], chip.Plus(side));
            bench.B.Wire(pull.Terminals[0], power.Negative);
            bench.B.Wire(pull.Terminals[1], chip.Plus(5 - side));
            AssertOneSide(side);
            foreach (var part in new[] { push, pull }) bench.B.Circuit.Remove(part);
            AssertOneSide(side);
        }
        power.Voltage = 0;
        bench.B.Circuit.MarkDirty(power);
        bench.B.Solve();
        power.Voltage = 5;
        bench.B.Circuit.MarkDirty(power);
        AssertOneSide(1); // it forgot, and starts afresh
    }

    /// <summary>The classic relaxation oscillator: the capacitor chases an output that flips each time it gets there.</summary>
    [Fact]
    public void AnOscillatorKeepsTime()
    {
        var bench = new Bench();
        var (chip, b) = (bench.Chip, bench.B);
        bench.Between(bench.Power.Positive, chip.Plus(1), 100e3);
        bench.Between(chip.Plus(1), bench.Power.Negative, 100e3);
        bench.Between(chip.Output(1), chip.Plus(1), 100e3);
        bench.Between(chip.Output(1), chip.Minus(1), 100e3);
        var capacitor = b.Add(new Capacitor { Capacitance = 1e-6 });
        b.Wire(chip.Minus(1), capacitor.Terminals[0]);
        b.Wire(capacitor.Terminals[1], bench.Power.Negative);
        b.Solve();
        int rises = 0;
        bool last = chip.IsHigh(1);
        double first = 0, latest = 0;
        for (int i = 0; i < 2000; i++)
        {
            b.Sim.Run(0.001);
            Assert.False(b.Sim.Electrical.DidNotConverge, $"did not converge at {b.Sim.Time:0.000} s");
            if (chip.IsHigh(1) && !last)
            {
                if (rises++ == 0) first = b.Sim.Time;
                latest = b.Sim.Time;
            }
            last = chip.IsHigh(1);
        }
        // + is at 5/3 V with the output low and 8.5/3 V with it high; RC = 0.1 s.
        double low = 5 / 3.0, high = 8.5 / 3;
        double period = 0.1 * (Math.Log((3.5 - low) / (3.5 - high)) + Math.Log(high / low));
        Assert.Equal(period, (latest - first) / (rises - 1), period * 0.03);
    }

    [Fact]
    public void TheOutputCurrentComesFromTheSupply()
    {
        var bench = new Bench();
        bench.B.Wire(bench.Input.Positive, bench.Chip.Plus(1));
        bench.B.Wire(bench.Chip.Minus(1), bench.Power.Negative);
        bench.OutputAt(1);
        double idle = bench.Power.Current;
        bench.Between(bench.Chip.Output(1), bench.Power.Negative, 1e3);
        bench.OutputAt(1);
        Assert.Equal(3.5 / 1040, bench.Chip.OutputCurrent(1), 5e-5);
        Assert.Equal(3.5 / 1040, bench.Power.Current - idle, 5e-5);
        Assert.Equal(0, bench.Input.Current, 1e-6); // nothing to speak of goes into an input
    }

    [Fact]
    public void ItWarnsAboutItsSupplyAndOverload()
    {
        var shorted = new Bench();
        shorted.B.Wire(shorted.Input.Positive, shorted.Chip.Plus(1));
        shorted.B.Wire(shorted.Chip.Minus(1), shorted.Power.Negative);
        shorted.Between(shorted.Chip.Output(1), shorted.Power.Negative, 10);
        shorted.OutputAt(1);
        Assert.Contains("Output 1 (pin 1)", shorted.Chip.Warning);

        var b = new Breadboard();
        var (battery, chip) = (b.Battery(5), b.Add(new Lm324()));
        b.Wire(chip.Supply, battery.Negative);
        b.Wire(chip.Ground, battery.Positive);
        b.Solve();
        Assert.Contains("backwards", chip.Warning);

        var weak = new Bench(2);
        weak.B.Solve();
        Assert.False(weak.Chip.IsHigh(1));
        Assert.Equal(0, weak.Chip.OutputCurrent(1));
    }

    // ---- The neurons ------------------------------------------------------------------------

    private static (Circuit, Simulator) Load(string name)
    {
        var circuit = ExampleCircuits.All.Single(e => e.Name == name).Build();
        var sim = new Simulator(circuit);
        Assert.True(sim.Settle());
        foreach (var part in circuit.Components.OfType<ElectricalPart>().Where(p => p.PlugsIn))
            foreach (var leg in part.Legs)
                Assert.True(Board.FindHole(circuit, part.LocalToWorld(leg.Local.X, leg.Local.Y)) is not null, $"{part.TypeId} leg {leg.Name} is not in a hole");
        return (circuit, sim);
    }

    private static T Part<T>(Simulator sim, string label) where T : Component =>
        sim.Circuit.Components.OfType<T>().Single(p => p.Label == label);

    private static bool Lit(Simulator sim, string color) =>
        sim.Circuit.Components.OfType<LightEmittingDiode>().Single(l => l.Color == color).IsLit;

    private static void Inputs(Simulator sim, bool a, bool b)
    {
        foreach (var (label, on) in new[] { ("A", a), ("B", b) })
        {
            var slide = Part<SlideSwitch>(sim, label);
            slide.IsOn = on;
            sim.Circuit.MarkDirty(slide);
        }
        sim.Propagate();
        Assert.False(sim.Electrical.DidNotConverge);
        Assert.All(sim.Circuit.Components.OfType<ElectricalPart>(), p => Assert.True(p.Warning is null, $"{p.TypeId} {p.Label}: {p.Warning}"));
    }

    private static void Turn(Simulator sim, string label, int percent)
    {
        var knob = Part<Potentiometer>(sim, label);
        knob.Position = percent;
        sim.Circuit.MarkDirty(knob);
    }

    private static readonly (bool A, bool B)[] Combinations = [(false, false), (true, false), (false, true), (true, true)];

    private static bool[] Table(Simulator sim) => [.. Combinations.Select(c =>
    {
        Inputs(sim, c.A, c.B);
        return Lit(sim, "Green");
    })];

    [Fact]
    public void OneNeuronTurnsFromOrIntoAnd()
    {
        var (_, sim) = Load("Neural Net: One Neuron");
        Assert.Equal([false, true, true, true], Table(sim));
        Turn(sim, "Threshold", 90);
        Assert.Equal([false, false, false, true], Table(sim));
        Turn(sim, "Weight A", 100);
        Turn(sim, "Weight B", 0);
        Turn(sim, "Threshold", 50);
        Assert.Equal([false, true, false, true], Table(sim)); // listens to A only
    }

    /// <summary>The note's rule, wA·A + wB·B &gt; T, holds over the knobs' whole range; and no setting makes XOR.</summary>
    [Fact]
    public void OneNeuronFollowsItsKnobsAndNeverMakesXor()
    {
        var (_, sim) = Load("Neural Net: One Neuron");
        for (int wa = 0; wa <= 100; wa += 20)
            for (int wb = 0; wb <= 100; wb += 20)
                for (int t = 10; t <= 90; t += 20) // never exactly on a sum
                {
                    Turn(sim, "Weight A", wa);
                    Turn(sim, "Weight B", wb);
                    Turn(sim, "Threshold", t);
                    var table = Table(sim);
                    Assert.Equal([.. Combinations.Select(c => (c.A ? wa : 0) + (c.B ? wb : 0) > t)], table);
                    Assert.NotEqual([false, true, true, false], table);
                }
    }

    [Fact]
    public void TheXorNetworkNeedsItsHiddenLayer()
    {
        var (c, sim) = Load("Neural Net: XOR Network");
        Assert.Equal([false, true, true, false], Table(sim));
        var chip = c.Components.OfType<Lm324>().Single();
        foreach (var (a, b) in Combinations)
        {
            Inputs(sim, a, b);
            Assert.Equal(a || b, chip.IsHigh(1));
            Assert.Equal(a && b, chip.IsHigh(2));
        }
        Turn(sim, "AND at", 100); // the AND neuron never fires, so nothing argues against
        Assert.Equal([false, true, true, true], Table(sim));
    }
}
