using LogicLab.Core.Editing;
using LogicLab.Core.Electronics;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;
using LogicLab.Core.Simulation;

namespace LogicLab.Core.Tests;

/// <summary>A breadboard: parts joined by terminal wires, solved by the simulator.</summary>
internal sealed class Breadboard
{
    public Circuit Circuit { get; } = new();
    public Simulator Sim { get; }

    public Breadboard() => Sim = new Simulator(Circuit);

    public T Add<T>(T part) where T : Component => Circuit.Add(part);

    public Battery Battery(double volts = 5) => Add(new Battery { Voltage = volts });

    public Resistor Resistor(double ohms) => Add(new Resistor { Resistance = ohms });

    public void Wire(Pin a, Pin b) => Circuit.Connect(a, b);

    /// <summary>Solves with time standing still.</summary>
    public void Solve() => Sim.Propagate();

    /// <summary>Lets <paramref name="seconds"/> of time pass, in app-sized ticks.</summary>
    public void Run(double seconds)
    {
        const double tick = 0.015;
        for (double t = 0; t < seconds - 1e-9; t += tick) Sim.Run(Math.Min(tick, seconds - t));
    }
}

public class ElectronicsTests
{
    [Theory]
    [InlineData("220", 220)]
    [InlineData("4.7k", 4700)]
    [InlineData("4k7", 4700)]
    [InlineData("4.7 kΩ", 4700)]
    [InlineData("1M", 1e6)]
    [InlineData("100n", 100e-9)]
    [InlineData("10u", 10e-6)]
    [InlineData("10µF", 10e-6)]
    [InlineData("0.1uF", 0.1e-6)]
    [InlineData("2 ohm", 2)]
    public void UnitsParseEngineeringNotation(string text, double expected)
    {
        Assert.True(Units.TryParse(text, out var value));
        Assert.Equal(expected, value, expected * 1e-9);
    }

    [Theory]
    [InlineData(4700, "4.7k")]
    [InlineData(220, "220")]
    [InlineData(100e-9, "100n")]
    [InlineData(1e-5, "10u")]
    [InlineData(1e6, "1M")]
    public void UnitsCompactRoundTrips(double value, string expected)
    {
        Assert.Equal(expected, Units.Compact(value));
        Assert.True(Units.TryParse(expected, out var back));
        Assert.Equal(value, back, value * 1e-9);
    }

    [Fact]
    public void ResistorColourBands()
    {
        Assert.Equal(["Red", "Red", "Brown", "Gold"], Resistor.BandsFor(220));
        Assert.Equal(["Yellow", "Violet", "Red", "Gold"], Resistor.BandsFor(4700));
        Assert.Equal(["Brown", "Black", "Orange", "Gold"], Resistor.BandsFor(10e3));
    }

    [Fact]
    public void VoltageDividerSplitsTheSupply()
    {
        var b = new Breadboard();
        var battery = b.Battery(5);
        var (top, bottom) = (b.Resistor(1000), b.Resistor(1000));
        b.Wire(battery.Positive, top.Terminals[0]);
        b.Wire(top.Terminals[1], bottom.Terminals[0]);
        b.Wire(bottom.Terminals[1], battery.Negative);
        b.Solve();

        Assert.Equal(0, battery.Negative.Voltage, 9); // the battery's − is the reference when there is no ground
        Assert.Equal(2.5, top.Terminals[1].Voltage, 2);
        Assert.Equal(2.5e-3, top.Current, 4);
        Assert.Null(battery.Warning);
    }

    [Fact]
    public void GroundSymbolIsTheReference()
    {
        var b = new Breadboard();
        var battery = b.Battery(9);
        var ground = b.Add(new Ground());
        var r = b.Resistor(1000);
        b.Wire(battery.Positive, ground.Terminals[0]); // ground the + side: the − side sits at -9 V
        b.Wire(battery.Positive, r.Terminals[0]);
        b.Wire(r.Terminals[1], battery.Negative);
        b.Solve();
        Assert.Equal(0, battery.Positive.Voltage, 6);
        Assert.Equal(-9, battery.Negative.Voltage, 1);
    }

    private static (Breadboard, LightEmittingDiode, Resistor, Battery) LedCircuit(double ohms, bool reversed = false, string color = "Red")
    {
        var b = new Breadboard();
        var battery = b.Battery(5);
        var r = b.Resistor(ohms);
        var led = b.Add(new LightEmittingDiode { Color = color });
        b.Wire(battery.Positive, r.Terminals[0]);
        b.Wire(r.Terminals[1], reversed ? led.Cathode : led.Anode);
        b.Wire(reversed ? led.Anode : led.Cathode, battery.Negative);
        b.Solve();
        return (b, led, r, battery);
    }

    [Fact]
    public void LedWithResistorFollowsOhmsLaw()
    {
        var (_, led, r, _) = LedCircuit(220);
        // (5 V - ~1.95 V) / 220 Ω ≈ 13.8 mA
        Assert.InRange(led.Current, 0.012, 0.0155);
        Assert.InRange(led.Anode.Voltage - led.Cathode.Voltage, 1.85, 2.05);
        Assert.Equal(led.Current, r.Current, 6);
        Assert.True(led.IsLit);
        Assert.Null(led.Warning);
    }

    [Fact]
    public void BlueLedNeedsMoreVoltage()
    {
        var (_, red, _, _) = LedCircuit(220);
        var (_, blue, _, _) = LedCircuit(220, color: "Blue");
        Assert.True(blue.Anode.Voltage - blue.Cathode.Voltage > red.Anode.Voltage - red.Cathode.Voltage + 0.8);
        Assert.True(blue.Current < red.Current);
    }

    [Fact]
    public void BackwardsLedStaysDark()
    {
        var (_, led, _, _) = LedCircuit(220, reversed: true);
        Assert.True(Math.Abs(led.Current) < 1e-6);
        Assert.False(led.IsLit);
    }

    [Fact]
    public void LedWithoutResistorIsWarned()
    {
        var (_, led, _, battery) = LedCircuit(0.01);
        Assert.NotNull(led.Warning);
        Assert.Contains("resistor", led.Warning);
        Assert.True(battery.Current > 0.1);
    }

    [Fact]
    public void ShortedBatteryIsWarned()
    {
        var b = new Breadboard();
        var battery = b.Battery(4.5);
        b.Wire(battery.Positive, battery.Negative);
        b.Solve();
        Assert.NotNull(battery.Warning);
        Assert.Contains("Short circuit", battery.Warning);
    }

    [Fact]
    public void ButtonClosesTheCircuit()
    {
        var b = new Breadboard();
        var battery = b.Battery(5);
        var button = b.Add(new TactileButton());
        var r = b.Resistor(1000);
        b.Wire(battery.Positive, button.Terminals[0]);
        b.Wire(button.Terminals[1], r.Terminals[0]);
        b.Wire(r.Terminals[1], battery.Negative);
        b.Solve();
        Assert.True(Math.Abs(r.Current) < 1e-6);

        button.Interact(InteractionKind.Press, default);
        b.Circuit.MarkDirty(button);
        b.Solve();
        Assert.Equal(5e-3, r.Current, 4);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TransistorSwitchesAnLed(bool pnp)
    {
        // NPN: base resistor from + switches an LED between + and the collector (low-side switch).
        // PNP: base resistor to − switches an LED between the collector and − (high-side switch).
        var b = new Breadboard();
        var battery = b.Battery(5);
        var q = b.Add(new Transistor(pnp));
        var led = b.Add(new LightEmittingDiode());
        var rc = b.Resistor(220);
        var rb = b.Resistor(10e3);
        var sw = b.Add(new SlideSwitch());
        if (!pnp)
        {
            b.Wire(battery.Positive, rc.Terminals[0]);
            b.Wire(rc.Terminals[1], led.Anode);
            b.Wire(led.Cathode, q.Collector);
            b.Wire(q.Emitter, battery.Negative);
            b.Wire(battery.Positive, sw.Terminals[0]);
        }
        else
        {
            b.Wire(battery.Positive, q.Emitter);
            b.Wire(q.Collector, rc.Terminals[0]);
            b.Wire(rc.Terminals[1], led.Anode);
            b.Wire(led.Cathode, battery.Negative);
            b.Wire(battery.Negative, sw.Terminals[0]);
        }
        b.Wire(sw.Terminals[1], rb.Terminals[0]);
        b.Wire(rb.Terminals[1], q.Base);
        b.Solve();
        Assert.False(led.IsLit);
        Assert.Equal("Off", q.Region);

        sw.Interact(InteractionKind.Click, default);
        b.Circuit.MarkDirty(sw);
        b.Solve();
        Assert.False(b.Sim.Electrical.DidNotConverge);
        Assert.True(led.IsLit);
        Assert.StartsWith("Saturated", q.Region);
        Assert.InRange(Math.Abs(q.CollectorCurrent), 0.011, 0.016);
        Assert.InRange(Math.Abs(q.BaseCurrent), 0.0003, 0.0005); // (5 - 0.7) / 10k
    }

    [Fact]
    public void CapacitorChargesWithTheRcTimeConstant()
    {
        var b = new Breadboard();
        var battery = b.Battery(5);
        var r = b.Resistor(10e3);
        var c = b.Add(new Capacitor { Capacitance = 100e-6 }); // RC = 1 s
        b.Wire(battery.Positive, r.Terminals[0]);
        b.Wire(r.Terminals[1], c.Terminals[0]);
        b.Wire(c.Terminals[1], battery.Negative);
        b.Solve();
        Assert.Equal(0, c.Voltage, 3); // time standing still: no charge yet

        b.Run(1.0);
        Assert.InRange(c.Voltage, 5 * 0.60, 5 * 0.66); // 1 - 1/e = 63 %
        b.Run(4.0);
        Assert.InRange(c.Voltage, 4.9, 5.0);

        b.Sim.Reset();
        Assert.Equal(0, c.Voltage, 3);
    }

    [Fact]
    public void PotentiometerDividesByPosition()
    {
        var b = new Breadboard();
        var battery = b.Battery(4);
        var pot = b.Add(new Potentiometer { Position = 25 });
        b.Wire(battery.Positive, pot.Terminals[1]); // B at +
        b.Wire(pot.Terminals[0], battery.Negative); // A at −
        b.Solve();
        Assert.Equal(1.0, pot.Terminals[2].Voltage, 2);

        Assert.True(pot.Interact(InteractionKind.Click, new Point2(70, 20)));
        b.Circuit.MarkDirty(pot);
        b.Solve();
        Assert.Equal(1.4, pot.Terminals[2].Voltage, 2);
    }

    [Fact]
    public void TransistorFlasherOscillates()
    {
        // Classic two-transistor astable multivibrator: the LEDs take turns.
        var b = new Breadboard();
        var battery = b.Battery(5);
        var (q1, q2) = (b.Add(new Transistor(false)), b.Add(new Transistor(false)));
        var (l1, l2) = (b.Add(new LightEmittingDiode()), b.Add(new LightEmittingDiode()));
        var (rc1, rc2) = (b.Resistor(470), b.Resistor(470));
        var (rb1, rb2) = (b.Resistor(47e3), b.Resistor(47e3));
        var (c1, c2) = (b.Add(new Capacitor { Capacitance = 10e-6 }), b.Add(new Capacitor { Capacitance = 10e-6 }));
        var plus = battery.Positive;
        var minus = battery.Negative;
        foreach (var (q, l, rc) in new[] { (q1, l1, rc1), (q2, l2, rc2) })
        {
            b.Wire(plus, rc.Terminals[0]);
            b.Wire(rc.Terminals[1], l.Anode);
            b.Wire(l.Cathode, q.Collector);
            b.Wire(q.Emitter, minus);
        }
        b.Wire(plus, rb1.Terminals[0]);
        b.Wire(rb1.Terminals[1], q1.Base);
        b.Wire(plus, rb2.Terminals[0]);
        b.Wire(rb2.Terminals[1], q2.Base);
        b.Wire(q1.Collector, c1.Terminals[0]);
        b.Wire(c1.Terminals[1], q2.Base);
        b.Wire(q2.Collector, c2.Terminals[0]);
        b.Wire(c2.Terminals[1], q1.Base);
        b.Solve();

        // Count how often LED 1 changes state over 5 seconds (period ≈ 1.4 × 47k × 10µ ≈ 0.65 s).
        int changes = 0;
        bool last = q1.IsConducting;
        for (int i = 0; i < 5 / 0.015; i++)
        {
            b.Sim.Run(0.015);
            Assert.False(b.Sim.Electrical.DidNotConverge);
            if (q1.IsConducting != last)
            {
                changes++;
                last = q1.IsConducting;
            }
        }
        Assert.InRange(changes, 8, 24);
    }

    [Fact]
    public void TerminalsOnlyWireToTerminals()
    {
        var circuit = new Circuit();
        var r = circuit.Add(new Resistor());
        var led = circuit.Add(new Components.Led());
        var sw = circuit.Add(new Components.ToggleSwitch());
        Assert.False(Circuit.CanConnect(r.Terminals[0], led.Inputs[0]));
        Assert.False(Circuit.CanConnect(sw.Outputs[0], r.Terminals[1]));
        Assert.False(Circuit.CanConnect(r.Terminals[0], r.Terminals[0]));
        Assert.True(Circuit.CanConnect(r.Terminals[0], r.Terminals[1]));
        Assert.Throws<InvalidOperationException>(() => circuit.Connect(r.Terminals[0], led.Inputs[0]));
    }

    [Fact]
    public void TerminalsTakeManyWiresWithoutDuplicates()
    {
        var circuit = new Circuit();
        var battery = circuit.Add(new Battery());
        var (r1, r2) = (circuit.Add(new Resistor()), circuit.Add(new Resistor()));
        circuit.Connect(battery.Positive, r1.Terminals[0]);
        circuit.Connect(battery.Positive, r2.Terminals[0]);
        circuit.Connect(r2.Terminals[0], battery.Positive); // same pair again, other way round
        Assert.Equal(2, circuit.Wires.Count);
        Assert.Equal(2, battery.Positive.Wires.Count);
    }

    [Fact]
    public void BreadboardRoundTripsThroughTheFileFormat()
    {
        var (b, led, r, battery) = LedCircuit(4700);
        r.Label = "R1";
        var cap = b.Add(new Capacitor { Capacitance = 22e-6 });
        b.Wire(cap.Terminals[0], battery.Positive);
        b.Wire(cap.Terminals[1], battery.Negative);
        b.Run(0.5);

        var json = CircuitSerializer.ToJson(CircuitSerializer.ToDocument(b.Circuit));
        Assert.Contains("\"links\"", json);
        Assert.Contains("\"4.7k\"", json);

        var loaded = CircuitSerializer.Load(CircuitSerializer.FromJson(json)).Circuit;
        Assert.Equal(b.Circuit.Wires.Count, loaded.Wires.Count);
        Assert.All(loaded.Wires, w => Assert.True(w.IsElectrical));
        Assert.Equal(4700, loaded.Components.OfType<Resistor>().Single().Resistance);
        Assert.InRange(loaded.Components.OfType<Capacitor>().Single().Voltage, 4.9, 5.0);

        var sim = new Simulator(loaded);
        Assert.True(sim.Settle());
        Assert.True(loaded.Components.OfType<LightEmittingDiode>().Single().IsLit);
    }

    [Fact]
    public void LogicCircuitFilesHaveNoLinks()
    {
        var circuit = new Circuit();
        var sw = circuit.Add(new Components.ToggleSwitch());
        var led = circuit.Add(new Components.Led());
        circuit.Connect(sw.Outputs[0], led.Inputs[0]);
        Assert.DoesNotContain("links", CircuitSerializer.ToJson(CircuitSerializer.ToDocument(circuit)));
    }

    [Fact]
    public void ChangingAPropertyKeepsTerminalWires()
    {
        var (b, _, r, _) = LedCircuit(220);
        int wires = b.Circuit.Wires.Count;
        b.Circuit.SetProperty(r, "Resistance", "1k");
        Assert.Equal(1000, r.Resistance);
        Assert.Equal(wires, b.Circuit.Wires.Count);
    }

    [Fact]
    public void UndoRestoresTerminalWires()
    {
        var circuit = new Circuit();
        var battery = circuit.Add(new Battery());
        var r = circuit.Add(new Resistor());
        var history = new UndoHistory();
        string Snapshot() => CircuitSerializer.ToJson(CircuitSerializer.ToDocument(circuit));
        history.Push(Snapshot());
        circuit.Connect(battery.Positive, r.Terminals[0]);
        var restored = CircuitSerializer.Load(CircuitSerializer.FromJson(history.Undo(Snapshot())!)).Circuit;
        Assert.Empty(restored.Wires);
        var redone = CircuitSerializer.Load(CircuitSerializer.FromJson(history.Redo(Snapshot())!)).Circuit;
        Assert.Single(redone.Wires);
    }
}
