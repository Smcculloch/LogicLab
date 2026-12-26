using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;
using LogicLab.Core.Simulation;

namespace LogicLab.Core.Tests;

/// <summary>LEDs given too much current overheat and burn out.</summary>
public class BurnOutTests
{
    /// <summary>A red LED and a resistor across 5 V.</summary>
    private static (Breadboard Board, LightEmittingDiode Led, Resistor Resistor) Circuit(double ohms)
    {
        var b = new Breadboard();
        var battery = b.Battery();
        var resistor = b.Resistor(ohms);
        var led = b.Add(new LightEmittingDiode());
        b.Wire(battery.Positive, resistor.Terminals[0]);
        b.Wire(resistor.Terminals[1], led.Anode);
        b.Wire(led.Cathode, battery.Negative);
        b.Solve();
        return (b, led, resistor);
    }

    private static double SecondsToBurn(double ohms)
    {
        var (b, led, _) = Circuit(ohms);
        double t = 0;
        for (; !led.IsBurnt && t < 30; t += 0.015) b.Run(0.015);
        return t;
    }

    [Fact]
    public void TheFurtherOverTheLimitTheSoonerItBurnsOut()
    {
        Assert.InRange(SecondsToBurn(100), 29, 31);     // 30 mA or a little under: it survives
        Assert.InRange(SecondsToBurn(75), 3, 10);       // about 40 mA
        Assert.InRange(SecondsToBurn(47), 1, 2.5);      // about 63 mA
        Assert.InRange(SecondsToBurn(1), 0, 0.2);       // as good as no resistor
    }

    [Fact]
    public void ABurntLedIsAnOpenCircuitUntilItIsReplaced()
    {
        var (b, led, resistor) = Circuit(20);
        b.Run(2);
        Assert.True(led.IsBurnt);
        Assert.False(led.IsLit);
        Assert.Equal(0, led.Current);
        Assert.Equal(0, resistor.Current, 1e-6);
        Assert.StartsWith("Burnt out", led.Warning);
        Assert.InRange(led.SecondsSinceBurnt, 1, 2);

        resistor.Resistance = 330;
        b.Circuit.MarkDirty(resistor);
        b.Sim.Reset();                                  // switching off and on does not mend it
        b.Run(0.2);
        Assert.True(led.IsBurnt);
        Assert.False(led.IsLit);

        led.Replace();
        b.Circuit.MarkDirty(led);
        b.Run(0.2);
        Assert.True(led.IsLit);
        Assert.Null(led.Warning);
        Assert.Equal(0, led.Heat);
    }

    [Fact]
    public void ItCoolsDownWhenTheCurrentDropsInTime()
    {
        var (b, led, resistor) = Circuit(47);
        b.Run(0.8);
        Assert.InRange(led.Heat, 0.3, 0.9);
        resistor.Resistance = 330;
        b.Circuit.MarkDirty(resistor);
        b.Run(4);
        Assert.True(led.Heat < 0.01);
        Assert.False(led.IsBurnt);
    }

    [Fact]
    public void ABriefSpikeDoesNoHarm()
    {
        // A charged 100 µF capacitor emptied straight through the LED: far over the limit, for a moment.
        var b = new Breadboard();
        var battery = b.Battery();
        var charge = b.Resistor(1000);
        var capacitor = b.Add(new Capacitor { Capacitance = 100e-6 });
        var button = b.Add(new TactileButton());
        var led = b.Add(new LightEmittingDiode());
        b.Wire(battery.Positive, charge.Terminals[0]);
        b.Wire(charge.Terminals[1], capacitor.Terminals[0]);
        b.Wire(capacitor.Terminals[1], battery.Negative);
        b.Wire(capacitor.Terminals[0], button.Terminals[0]);
        b.Wire(button.Terminals[1], led.Anode);
        b.Wire(led.Cathode, battery.Negative);
        b.Run(1);
        button.IsPressed = true;
        b.Circuit.MarkDirty(button);
        b.Solve();
        Assert.True(led.Current > 3 * LightEmittingDiode.MaxCurrent, $"only {led.Current} A");
        b.Run(1);
        Assert.False(led.IsBurnt);
        Assert.False(b.Sim.Electrical.DidNotConverge);
    }

    [Fact]
    public void WithBurningOutTurnedOffItOnlyWarns()
    {
        var (b, led, _) = Circuit(20);
        b.Sim.Electrical.PartsBurnOut = false;
        b.Run(5);
        Assert.False(led.IsBurnt);
        Assert.True(led.IsLit);
        Assert.Contains("Too much current", led.Warning);
    }

    [Fact]
    public void ABurntLedIsStillBurntAfterSavingAndLoading()
    {
        var (b, led, _) = Circuit(20);
        Assert.DoesNotContain("burnt", CircuitSerializer.ToJson(CircuitSerializer.ToDocument(b.Circuit)));
        b.Run(2);
        Assert.True(led.IsBurnt);
        var loaded = CircuitSerializer.Load(CircuitSerializer.FromJson(CircuitSerializer.ToJson(CircuitSerializer.ToDocument(b.Circuit)))).Circuit;
        var copy = loaded.Components.OfType<LightEmittingDiode>().Single();
        Assert.True(copy.IsBurnt);
        Assert.Equal(double.PositiveInfinity, copy.SecondsSinceBurnt);  // no second puff of smoke
        var sim = new Simulator(loaded);
        sim.Settle();
        sim.Run(0.2);
        Assert.False(copy.IsLit);
    }

    public static TheoryData<string> ElectricalExamples =>
        [.. ExampleCircuits.All.Where(e => e.Build().Components.OfType<LightEmittingDiode>().Any()).Select(e => e.Name)];

    [Theory]
    [MemberData(nameof(ElectricalExamples))]
    public void NoExampleBurnsItsLedsWhateverIsPressed(string name)
    {
        foreach (bool on in new[] { false, true })
        {
            var circuit = ExampleCircuits.All.Single(e => e.Name == name).Build();
            foreach (var part in circuit.Components)
            {
                if (part is TactileButton button) button.IsPressed = on;
                else if (part is SlideSwitch slide) slide.IsOn = on;
                else if (part is Potentiometer knob && on) knob.Position = 100;
            }
            var sim = new Simulator(circuit);
            sim.Settle();
            for (int i = 0; i < 40; i++) sim.Run(0.015);
            // Hot at all after 0.6 s means it would burn out in the end.
            Assert.All(circuit.Components.OfType<LightEmittingDiode>(), l => Assert.True(!l.IsBurnt && l.Heat < 0.02, $"{l.Label} {l.Color}: heat {l.Heat}, {l.Current} A"));
        }
    }
}
