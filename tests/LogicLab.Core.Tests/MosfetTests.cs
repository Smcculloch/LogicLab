using LogicLab.Core.Electronics;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;
using LogicLab.Core.Simulation;

namespace LogicLab.Core.Tests;

/// <summary>The transistor of the first course, and the two parts that were made for it.</summary>
public class MosfetTests
{
    /// <summary>5 V through a resistor and a transistor, with its gate held at some voltage above the battery's −.</summary>
    private static (Breadboard Bench, Mosfet Transistor) Switched(bool p, double gate, double ohms = 1000)
    {
        var b = new Breadboard();
        var (battery, resistor, m) = (b.Battery(), b.Resistor(ohms), b.Add(new Mosfet(p)));
        var input = b.Battery(Math.Max(gate, 1e-3));
        b.Wire(battery.Positive, p ? m.Source : resistor.Terminals[0]);
        b.Wire(m.Drain, resistor.Terminals[1]);
        b.Wire(p ? resistor.Terminals[0] : m.Source, battery.Negative);
        b.Wire(input.Negative, battery.Negative);
        b.Wire(input.Positive, m.Gate);
        b.Solve();
        Assert.False(b.Sim.Electrical.DidNotConverge);
        return (b, m);
    }

    [Theory]
    [InlineData(false, 0, false)]
    [InlineData(false, 1.5, false)]
    [InlineData(false, 5, true)]
    [InlineData(true, 5, false)]
    [InlineData(true, 3.5, false)]
    [InlineData(true, 0, true)]
    public void TheGateDecides(bool p, double gate, bool on)
    {
        var (_, m) = Switched(p, gate);
        Assert.Equal(on, m.IsOn);
        // On, almost all of the 5 V is across the resistor: a channel of 2 or 4 Ω in series with 1 kΩ.
        Assert.Equal(on ? 4.98e-3 : 0, Math.Abs(m.DrainCurrent), 2e-5);
        Assert.Null(m.Warning);
    }

    [Theory]
    [InlineData(false, 3, 0.08)] // half of 0.16 A/V² times one volt above the threshold, squared
    [InlineData(true, 2, 0.04)]
    public void JustAboveTheThresholdItLimitsTheCurrent(bool p, double gate, double amps)
    {
        var (_, m) = Switched(p, gate, 1);
        Assert.InRange(Math.Abs(m.DrainCurrent), amps, amps * 1.06); // a little more with more volts across it
    }

    [Fact]
    public void NothingFlowsIntoTheGate()
    {
        var b = new Breadboard();
        var (battery, load, series, m) = (b.Battery(), b.Resistor(1000), b.Resistor(1e6), b.Add(new Mosfet(false)));
        b.Wire(battery.Positive, load.Terminals[0]);
        b.Wire(load.Terminals[1], m.Drain);
        b.Wire(m.Source, battery.Negative);
        b.Wire(battery.Positive, series.Terminals[0]);
        b.Wire(series.Terminals[1], m.Gate);
        b.Solve();
        Assert.Equal(battery.Positive.Voltage, m.Gate.Voltage, 1e-3); // even through a million ohms nothing is lost
        Assert.True(m.IsOn);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheWrongWayRoundItsBodyIsADiode(bool p)
    {
        var b = new Breadboard();
        var (battery, load, m) = (b.Battery(), b.Resistor(1000), b.Add(new Mosfet(p)));
        // Gate on source, so there is no channel.
        b.Wire(m.Gate, m.Source);
        b.Wire(battery.Positive, load.Terminals[0]);
        b.Wire(load.Terminals[1], p ? m.Drain : m.Source);
        b.Wire(p ? m.Source : m.Drain, battery.Negative);
        b.Solve();
        Assert.InRange(Math.Abs(m.Source.Voltage - m.Drain.Voltage), 0.5, 0.8);
        Assert.InRange(Math.Abs(m.DrainCurrent), 4.1e-3, 4.6e-3);
    }

    [Fact]
    public void WarnsAboutALooseGateAndTooMuchCurrent()
    {
        var b = new Breadboard();
        var (battery, load, m) = (b.Battery(), b.Resistor(1000), b.Add(new Mosfet(false)));
        b.Solve();
        Assert.Null(m.Warning); // not in a circuit yet
        b.Wire(battery.Positive, load.Terminals[0]);
        b.Wire(load.Terminals[1], m.Drain);
        b.Wire(m.Source, battery.Negative);
        b.Solve();
        Assert.Contains("gate is not connected", m.Warning);

        var (_, short_) = Switched(false, 5, 10);
        Assert.Contains("0.2 A", short_.Warning);
    }

    /// <summary>The same in the solver itself: a loose gate, and a transistor whose gain just now is a tenth of a nanoampere per volt.</summary>
    [Fact]
    public void ALooseGateIsNotRoundingNoise()
    {
        const double leak = 1e-12, gain = 1e-10, channel = 0.37;
        double worst = 0;
        for (int i = 1; i <= 20; i++)
        {
            var solver = new SparseSolver();
            solver.Reset(3); // gate, drain, source
            solver.Add(0, 0, leak);
            solver.Add(1, 0, gain);
            solver.Add(1, 1, channel + 1e-3 * i);
            solver.Add(1, 2, -channel);
            solver.Add(2, 0, -gain);
            solver.Add(2, 1, -channel);
            solver.Add(2, 2, channel + 20);
            var voltages = new double[3];
            Assert.True(solver.Solve([0, 0.005, 0], voltages));
            worst = Math.Max(worst, Math.Abs(voltages[0]));
        }
        Assert.True(worst < 1e-9, $"{worst} V on a gate with nothing to charge it");
    }

    /// <summary>
    /// A finished gate beside one whose inputs are still loose. Nothing holds those but the solver's own tiny leak, and
    /// rounding once kept their voltage moving for ever, so that every step was tried again and again.
    /// </summary>
    [Fact]
    public void LooseGatesDoNotKeepTheSolverBusy()
    {
        var b = new Breadboard();
        var battery = b.Battery();
        var input = b.Add(new TwoWaySwitch());
        b.Wire(battery.Positive, input.Up);
        b.Wire(battery.Negative, input.Down);
        for (int i = 0; i < 4; i++)
        {
            var (p, n, light) = (b.Add(new Mosfet(true)), b.Add(new Mosfet(false)), b.Resistor(1000));
            b.Wire(p.Source, battery.Positive);
            b.Wire(n.Source, battery.Negative);
            b.Wire(p.Drain, n.Drain);
            b.Wire(p.Drain, light.Terminals[0]);
            b.Wire(light.Terminals[1], battery.Negative);
            if (i % 2 == 0) b.Wire(input.Common, p.Gate);
            if (i < 2) b.Wire(p.Gate, n.Gate);
            foreach (bool up in new[] { true, false, true })
            {
                input.IsUp = up;
                b.Circuit.MarkDirty(input);
                b.Run(0.06);
                Assert.False(b.Sim.Electrical.DidNotConverge, $"{i + 1} gates, input {(up ? 1 : 0)}");
                Assert.All(b.Circuit.Components.OfType<Mosfet>().Where(m => !m.Gate.IsJoined), m => Assert.Equal(0, m.Gate.Voltage, 1e-6));
            }
        }
    }

    /// <summary>Two inverters in a ring hold whatever they are given: the hardest thing for the solver, with two answers and one on the edge.</summary>
    [Fact]
    public void TwoInvertersInARingRemember()
    {
        var b = new Breadboard();
        var battery = b.Battery();
        (Pin In, Pin Out) Inverter()
        {
            var (p, n) = (b.Add(new Mosfet(true)), b.Add(new Mosfet(false)));
            b.Wire(p.Source, battery.Positive);
            b.Wire(n.Source, battery.Negative);
            b.Wire(p.Gate, n.Gate);
            b.Wire(p.Drain, n.Drain);
            return (n.Gate, n.Drain);
        }
        var (one, two) = (Inverter(), Inverter());
        b.Wire(one.Out, two.In);
        // The second one answers through a resistor, so that a button can overrule it.
        var answer = b.Resistor(10e3);
        b.Wire(two.Out, answer.Terminals[0]);
        b.Wire(answer.Terminals[1], one.In);
        var (toSet, toClear) = (b.Add(new TactileButton()), b.Add(new TactileButton()));
        foreach (var (button, rail) in new[] { (toSet, battery.Positive), (toClear, battery.Negative) })
        {
            b.Wire(rail, button.Terminals[0]);
            b.Wire(button.Terminals[1], one.In);
        }
        void Press(TactileButton button)
        {
            foreach (bool down in new[] { true, false })
            {
                button.IsPressed = down;
                b.Circuit.MarkDirty(button);
                b.Run(0.03);
                Assert.False(b.Sim.Electrical.DidNotConverge);
            }
        }
        for (int i = 0; i < 3; i++)
        {
            Press(toSet);
            Assert.True(one.In.Voltage > 4.9 && one.Out.Voltage < 0.1);
            Press(toClear);
            Assert.True(one.In.Voltage < 0.1 && one.Out.Voltage > 4.9);
        }
    }

    [Theory]
    [InlineData(MaterialSample.Copper, 4.9e-3, 5.1e-3)]
    [InlineData(MaterialSample.Glass, 0, 1e-12)]
    [InlineData(MaterialSample.Silicon, 1e-5, 2e-5)]
    [InlineData(MaterialSample.NType, 4.9e-3, 5.1e-3)]
    [InlineData(MaterialSample.PType, 4.9e-3, 5.1e-3)]
    public void MaterialsConductOrDoNot(string material, double least, double most)
    {
        var b = new Breadboard();
        var (battery, load, cube) = (b.Battery(), b.Resistor(1000), b.Add(new MaterialSample { Material = material }));
        b.Wire(battery.Positive, cube.Terminals[0]);
        b.Wire(cube.Terminals[1], load.Terminals[0]);
        b.Wire(load.Terminals[1], battery.Negative);
        b.Run(0.3);
        Assert.InRange(cube.Current, least, most);
        Assert.Equal(least > 1e-3, cube.Charges.Drift > 5); // they can be seen to move
    }

    [Fact]
    public void TheTwoWaySwitchJoinsOneOrTheOther()
    {
        var b = new Breadboard();
        var (battery, s) = (b.Battery(), b.Add(new TwoWaySwitch()));
        b.Wire(battery.Positive, s.Up);
        b.Wire(battery.Negative, s.Down);
        b.Solve();
        Assert.Equal(0, s.Common.Voltage - battery.Negative.Voltage, 1e-3);
        Assert.False(s.Interact(InteractionKind.Press, default));
        Assert.True(s.Interact(InteractionKind.Click, default));
        b.Circuit.MarkDirty(s);
        b.Solve();
        Assert.Equal(5, s.Common.Voltage - battery.Negative.Voltage, 1e-3);
    }

    [Fact]
    public void TheyAreSavedAsTheyWere()
    {
        var circuit = new Circuit();
        circuit.Add(new Mosfet(true) { ShowsInside = true });
        circuit.Add(new Diode { ShowsInside = true });
        circuit.Add(new MaterialSample { Material = MaterialSample.PType });
        circuit.Add(new TwoWaySwitch { IsUp = true });
        var loaded = CircuitSerializer.Load(CircuitSerializer.FromJson(CircuitSerializer.ToJson(CircuitSerializer.ToDocument(circuit)))).Circuit;
        var m = loaded.Components.OfType<Mosfet>().Single();
        Assert.True(m.IsPChannel && m.ShowsInside && m.Width == 260);
        Assert.True(loaded.Components.OfType<Diode>().Single().ShowsInside);
        Assert.Equal(MaterialSample.PType, loaded.Components.OfType<MaterialSample>().Single().Material);
        Assert.True(loaded.Components.OfType<TwoWaySwitch>().Single().IsUp);
    }

    [Fact]
    public void OnABreadboardTheyHaveThreeLegsInARow()
    {
        var circuit = new Circuit { Style = CircuitStyle.Breadboard };
        var m = circuit.Add(new Mosfet(false) { ShowsInside = true });
        Assert.False(m.ShowsInside); // the picture is for schematics
        Assert.Equal([m.Source, m.Gate, m.Drain], m.Terminals.OrderBy(t => t.WorldPosition.X)); // a 2N7000, flat face to the front
        var s = circuit.Add(new TwoWaySwitch());
        Assert.Equal([s.Up, s.Common, s.Down], s.Terminals.OrderBy(t => t.WorldPosition.X));
        Assert.All(m.Terminals.Concat(s.Terminals), t => Assert.Equal(10, t.WorldPosition.Y));
    }
}
