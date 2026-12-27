using LogicLab.Core.Components;
using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;
using LogicLab.Core.Simulation;

namespace LogicLab.Core.Tests;

/// <summary>The oscilloscope: probes on pins, and the history each records.</summary>
public class ScopeTests
{
    private static Simulator Open(string example)
    {
        var sim = new Simulator(ExampleCircuits.All.Single(e => e.Name == example).Build());
        Assert.True(sim.Settle());
        return sim;
    }

    private static void Run(Simulator sim, double seconds)
    {
        for (double t = 0; t < seconds - 1e-9; t += 0.015) sim.Run(0.015);
    }

    // ---- Logic ------------------------------------------------------------------------------

    [Fact]
    public void EachBitOfACounterHasHalfTheFrequencyOfTheOneBefore()
    {
        var sim = Open("Counter on the Oscilloscope");
        Run(sim, 10);
        double expected = 4;
        foreach (var probe in sim.Circuit.Probes)
        {
            var m = sim.TraceOf(probe).Measure(0, sim.Time)!.Value;
            Assert.Equal(expected, m.Frequency!.Value, 1e-6);
            Assert.Equal(0.5, m.Duty!.Value, 1e-6);
            expected /= 2;
        }
        Assert.Equal(["Clock", "Counter Q0", "Counter Q1", "Counter Q2", "Counter Q3"], sim.Circuit.Probes.Select(p => Probe.Describe(sim.Circuit, p.Pin!)));
    }

    /// <summary>Whatever the length of the slices the app simulates in.</summary>
    [Theory]
    [InlineData(0.015)]
    [InlineData(0.0051)]
    [InlineData(0.1)]
    public void ClockEdgesComeExactlyOnTime(double slice)
    {
        var circuit = new Circuit();
        var (slow, fast) = (circuit.Add(new ClockSource { Frequency = 3 }), circuit.Add(new ClockSource { Frequency = 700 }));
        var probes = new[] { slow, fast }.Select(c => circuit.AddProbe(c.Outputs[0])!).ToList();
        var sim = new Simulator(circuit);
        sim.Settle();
        while (sim.Time < 2) sim.Run(slice);
        foreach (var (clock, probe) in new[] { slow, fast }.Zip(probes))
        {
            var trace = sim.TraceOf(probe);
            int edges = 0;
            for (int i = 1; i < trace.Count; i++)
                if (trace[i].Value != trace[i - 1].Value) Assert.Equal(++edges * 0.5 / clock.Frequency, trace[i].Time, 1e-6);
            Assert.InRange(edges, 2 * 2 * clock.Frequency - 1, (2 + slice) * 2 * clock.Frequency + 1);
        }
    }

    [Fact]
    public void LogicChangesAtOnceAndOnlyChangesAreStored()
    {
        var sim = Open("Counter on the Oscilloscope");
        Run(sim, 1);
        var trace = sim.TraceOf(sim.Circuit.Probes[0]);
        Assert.InRange(trace.Count, 14, 20); // eight edges, two points each
        for (int i = 0; i + 1 < trace.Count; i++)
            if (trace[i].Value != trace[i + 1].Value) Assert.Equal(trace[i].Time, trace[i + 1].Time);
        Assert.Equal(sim.Time, trace.End);
    }

    [Fact]
    public void SteppingTheClockDrawsWholePulses()
    {
        var sim = Open("Counter on the Oscilloscope");
        for (int i = 0; i < 6; i++) sim.StepClock();
        Assert.Equal(1.5, sim.Time, 1e-9);
        Assert.Equal(4, sim.TraceOf(sim.Circuit.Probes[0]).Measure(0, sim.Time)!.Value.Frequency!.Value, 1e-6);
    }

    [Fact]
    public void ASwitchFlippedWhileTimeStandsStillShowsAsAnEdge()
    {
        var circuit = new Circuit();
        var toggle = circuit.Add(new ToggleSwitch());
        var probe = circuit.AddProbe(toggle.Outputs[0])!;
        var sim = new Simulator(circuit);
        sim.Settle();
        sim.Run(0.1);
        for (int i = 0; i < 5; i++)
        {
            toggle.IsOn = !toggle.IsOn;
            circuit.MarkDirty(toggle);
            sim.Propagate();
        }
        sim.Run(0.1);
        var trace = sim.TraceOf(probe);
        Assert.Equal((0.0, 1.0), (trace.At(0.05)!.Value, trace.At(0.15)!.Value));
        Assert.Equal([(0.0, 0.0), (0.1, 0.0), (0.1, 1.0), (0.2, 1.0)], trace.Line(0, 1, 100));
    }

    [Fact]
    public void ResetForgetsWhatWasSeen()
    {
        var sim = Open("Counter on the Oscilloscope");
        Run(sim, 1);
        sim.Reset();
        Assert.Equal(0, sim.Time);
        Assert.InRange(sim.TraceOf(sim.Circuit.Probes[0]).Count, 0, 2);
    }

    // ---- Voltages ---------------------------------------------------------------------------

    [Fact]
    public void The555ExampleShowsWhatItsNotesSay()
    {
        var sim = Open("Chip: 555 on the Oscilloscope");
        Assert.Equal(["555 THR", "555 OUT"], sim.Circuit.Probes.Select(p => Probe.Describe(sim.Circuit, p.Pin!)).Select(n => "555 " + n.Split(' ')[^1]));
        Run(sim, 5);
        var (capacitor, output) = (sim.TraceOf(sim.Circuit.Probes[0]), sim.TraceOf(sim.Circuit.Probes[1]));
        var c = capacitor.Measure(2, 5)!.Value;
        Assert.Equal(5.0 / 3, c.Min, 0.05);
        Assert.Equal(10.0 / 3, c.Max, 0.05);
        double period = 0.693 * (1e3 + 2 * 47e3) * 10e-6;
        Assert.Equal(1 / period, c.Frequency!.Value, 0.03);
        Assert.Equal(1 / period, output.Measure(2, 5)!.Value.Frequency!.Value, 0.03);

        // The capacitor's curve comes out in the right places, not just its ends: ln 2 · RC from ⅓ to ⅔, and half-way
        // there after RC · ln(⅔ ÷ ½).
        double rise = output.LastRise(0, 4)!.Value;
        Assert.Equal(2.5, capacitor.At(rise + 48e3 * 10e-6 * Math.Log(4.0 / 3))!.Value, 0.03);

        // And with 4.7 µF it goes about twice as fast.
        var part = sim.Circuit.Components.OfType<Capacitor>().Single(p => p.GetProperty("Capacitance") is "10u" or "10µ" or "10 µF" or "10uF");
        sim.Circuit.SetProperty(part, "Capacitance", "4.7u");
        Run(sim, 3);
        Assert.Equal(10 / 4.7 / period, output.Measure(sim.Time - 2, sim.Time)!.Value.Frequency!.Value, 0.07);
    }

    [Fact]
    public void AButtonOnABreadboardMakesAnEdgeAtTheRightTime()
    {
        var circuit = new Circuit();
        var battery = circuit.Add(new Battery());
        var button = circuit.Add(new SlideSwitch());
        var load = circuit.Add(new Resistor { Resistance = 1e3 });
        var ground = circuit.Add(new Ground());
        circuit.Connect(battery.Terminals[0], button.Terminals[0]);
        circuit.Connect(button.Terminals[1], load.Terminals[0]);
        circuit.Connect(load.Terminals[1], battery.Terminals[1]);
        circuit.Connect(ground.Terminals[0], battery.Terminals[1]);
        var probe = circuit.AddProbe(load.Terminals[0])!;
        var sim = new Simulator(circuit);
        sim.Settle();
        Run(sim, 0.3);
        double pressed = sim.Time;
        button.IsOn = !button.IsOn;
        circuit.MarkDirty(button);
        Run(sim, 0.3);
        var trace = sim.TraceOf(probe);
        double before = trace.At(pressed - 0.001)!.Value, after = trace.At(pressed + 0.001)!.Value;
        Assert.True(Math.Abs(after - before) > 1, $"{before} V, then {after} V");
        Assert.Equal(after, load.Terminals[0].Voltage, 0.01);
    }

    // ---- The trace itself -------------------------------------------------------------------

    [Fact]
    public void ALongTraceForgetsTheOldestAndKeepsItsSpikesWhenDrawnSmall()
    {
        var trace = new Trace();
        for (int i = 0; i < 200_000; i++) trace.Add(i * 1e-4, i == 150_000 ? 9 : i % 2, edge: false);
        Assert.Equal(Trace.Capacity, trace.Count);
        Assert.Equal(199_999e-4, trace.End, 1e-9);
        Assert.Null(trace.At(1));
        Assert.Equal(1, trace.At(19.9999)!.Value, 1e-6);
        var line = trace.Line(0, 20, 500);
        Assert.InRange(line.Count, 500, 2100);
        Assert.Equal(9, line.Max(p => p.Value));
        Assert.True(line.Zip(line.Skip(1)).All(p => p.First.Time <= p.Second.Time));
    }

    [Fact]
    public void ARippleAroundTheMiddleIsNotAFrequency()
    {
        var trace = new Trace();
        for (int i = 0; i <= 1000; i++) // 1 Hz between 0 and 5 V, with a 50 Hz ripple of 0.5 V on it
            trace.Add(i * 0.004, 2.5 + 2.25 * Math.Sin(i * 0.004 * 2 * Math.PI) + 0.25 * Math.Sin(i * 0.004 * 100 * Math.PI), edge: false);
        Assert.Equal(1, trace.Measure(0, 4)!.Value.Frequency!.Value, 0.03);
        Assert.InRange(trace.LastRise(0, 3.9)!.Value, 2.95, 3.05);
    }

    [Fact]
    public void AFlatSignalHasNoFrequencyAndHardlyAnyPoints()
    {
        var trace = new Trace();
        for (int i = 0; i < 1000; i++) trace.Add(i * 0.01, 3.3, edge: false);
        Assert.Equal(1, trace.Count);
        Assert.Equal(new TraceMeasurement(3.3, 3.3, null, null), trace.Measure(0, 10));
        Assert.Null(trace.LastRise(0, 10));
        Assert.Equal([(2.0, 3.3), (4.0, 3.3)], trace.Line(2, 4, 100));
    }

    // ---- Probes in the circuit --------------------------------------------------------------

    [Fact]
    public void ProbesTakeTheFirstFreeChannelUpToEight()
    {
        var circuit = new Circuit();
        var pins = Enumerable.Range(0, 9).Select(_ => circuit.Add(new ToggleSwitch()).Outputs[0]).ToList();
        var probes = pins.Take(8).Select(p => circuit.AddProbe(p)!).ToList();
        Assert.Equal(Enumerable.Range(0, 8), probes.Select(p => p.Channel));
        Assert.Null(circuit.AddProbe(pins[8]));
        Assert.Same(probes[3], circuit.AddProbe(pins[3]));
        circuit.RemoveProbe(probes[2]);
        Assert.Equal(2, circuit.AddProbe(pins[8])!.Channel);
        Assert.Equal(Enumerable.Range(0, 8), circuit.Probes.Select(p => p.Channel));
        circuit.Remove(pins[0].Owner);
        Assert.Equal(7, circuit.Probes.Count);
    }

    [Fact]
    public void ProbesAreSavedButNotCopied()
    {
        var circuit = ExampleCircuits.All.Single(e => e.Name == "Counter on the Oscilloscope").Build();
        circuit.RemoveProbe(circuit.Probes[1]);
        var gate = circuit.Add(new Gate(GateKind.And));
        circuit.AddProbe(gate.Inputs[1]);
        string Describe(Circuit c) => string.Join(", ", c.Probes.Select(p => $"{p.Channel} {Probe.Describe(c, p.Pin!)} {p.Kind}"));

        var loaded = CircuitSerializer.Load(CircuitSerializer.FromJson(CircuitSerializer.ToJson(CircuitSerializer.ToDocument(circuit)))).Circuit;
        Assert.Equal(Describe(circuit), Describe(loaded));
        Assert.Equal(5, loaded.Probes.Count);

        var copy = CircuitSerializer.ToDocument(circuit, circuit.Components);
        Assert.Null(copy.Probes);
        CircuitSerializer.Load(CircuitSerializer.ToDocument(circuit), loaded, freshIds: true);
        Assert.Equal(5, loaded.Probes.Count);
    }

    [Fact]
    public void ProbesStayWhenAPartGetsOtherPins()
    {
        var circuit = new Circuit();
        var gate = circuit.Add(new Gate(GateKind.And));
        circuit.SetProperty(gate, "Inputs", "4");
        var last = circuit.AddProbe(gate.Inputs[3])!;
        var output = circuit.AddProbe(gate.Outputs[0])!;
        circuit.SetProperty(gate, "Inputs", "3");
        Assert.Equal([output], circuit.Probes);
        Assert.Same(gate.Outputs[0], output.Pin);
        Assert.Null(last.Pin);
    }

    [Fact]
    public void AHoleIsNamedAfterTheLegInItsStrip()
    {
        var circuit = ExampleCircuits.All.Single(e => e.Name == "Chip: 555 on the Oscilloscope").Build();
        var board = circuit.Components.OfType<LogicLab.Core.Electronics.Breadboard>().Single();
        string Name(string hole) => Probe.Describe(circuit, board.Hole(hole)!);
        Assert.Equal("Hole A1", Name("A1"));
        Assert.Equal("+ rail", Name("W3"));
        Assert.Equal("− rail", Name("Y3"));
        Assert.EndsWith("GND", Name("J14"));
    }
}
