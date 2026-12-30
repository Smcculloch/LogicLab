using LogicLab.Core.Electronics;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;

namespace LogicLab.Core.Tests;

/// <summary>The multimeter with a dial: what it shows, and what it does to the circuit it measures.</summary>
public class MultimeterTests
{
    private readonly Breadboard board = new();
    private readonly Multimeter meter;

    public MultimeterTests() => meter = board.Add(new Multimeter());

    private string Shown
    {
        get
        {
            var d = meter.Display;
            return $"{d.Digits} {d.Unit}{(d.IsAc ? " AC" : "")}{(d.IsDc ? " DC" : "")}";
        }
    }

    private void Turn(MeterDial dial, bool second = false)
    {
        meter.Dial = dial;
        if (second) Assert.True(meter.Interact(InteractionKind.Click, Multimeter.SelectButton.Center));
        board.Circuit.MarkDirty(meter);
        board.Solve();
    }

    /// <summary>The red lead on <paramref name="red"/>, the black one on <paramref name="black"/>, and nowhere else.</summary>
    private void Probe(Pin red, Pin black, Pin? socket = null)
    {
        foreach (var wire in meter.Terminals.SelectMany(t => t.Wires).ToList()) board.Circuit.Disconnect(wire);
        board.Wire(socket ?? meter.Red, red);
        board.Wire(meter.Common, black);
        board.Solve();
    }

    [Theory]
    [InlineData(1.5, "1.500 V DC")]
    [InlineData(3.9, "3.900 V DC")]
    [InlineData(5, "5.00 V DC")]
    [InlineData(24, "24.00 V DC")]
    [InlineData(0.5, "0.500 V DC")]
    public void VoltsChooseTheirRange(double volts, string shown)
    {
        var battery = board.Battery(volts);
        Turn(MeterDial.DcVolts);
        Probe(battery.Positive, battery.Negative);
        Assert.Equal(shown, Shown);
        Probe(battery.Negative, battery.Positive);
        Assert.Equal("-" + shown, Shown);
        Turn(MeterDial.AcVolts);
        board.Run(0.5);
        Assert.Null(meter.Warning);
        Turn(MeterDial.Off);
        Assert.Equal("", meter.Display.Digits);
    }

    [Fact]
    public void SmallVoltsAreMillivoltsAndLoadTheCircuitWithTenMegohms()
    {
        var battery = board.Battery(1.5);
        var (high, low) = (board.Resistor(1e6), board.Resistor(100e3));
        board.Wire(battery.Positive, high.Terminals[0]);
        board.Wire(high.Terminals[1], low.Terminals[0]);
        board.Wire(low.Terminals[1], battery.Negative);
        Turn(MeterDial.DcVolts);
        Probe(low.Terminals[0], low.Terminals[1]);
        // 136.4 mV without the meter; its 10 MΩ beside the 100 kΩ makes it a little less.
        Assert.Equal("135.1 mV DC", Shown);
    }

    [Theory]
    [InlineData(0.5, "0.5 Ω")]
    [InlineData(330, "330.0 Ω")]
    [InlineData(1000, "1.000 kΩ")]
    [InlineData(33e3, "33.00 kΩ")]
    [InlineData(47e3, "47.0 kΩ")] // 4700 is more than its 3999
    [InlineData(220e3, "220.0 kΩ")]
    [InlineData(1e6, "1.000 MΩ")]
    [InlineData(10e6, "10.00 MΩ")]
    [InlineData(50e6, "OL MΩ")]
    public void OhmsOfAResistorOnItsOwn(double ohms, string shown)
    {
        var resistor = board.Resistor(ohms);
        Turn(MeterDial.Ohms);
        Probe(resistor.Terminals[0], resistor.Terminals[1]);
        Assert.Equal(shown, Shown);
        Assert.Null(meter.Warning);
        Probe(resistor.Terminals[0], board.Resistor(1).Terminals[0]);
        Assert.Equal("OL MΩ", Shown); // joined to nothing
    }

    [Fact]
    public void OhmsWithThePowerOnMeanNothing()
    {
        var battery = board.Battery();
        var (a, b) = (board.Resistor(1000), board.Resistor(1000));
        board.Wire(battery.Positive, a.Terminals[0]);
        board.Wire(a.Terminals[1], b.Terminals[0]);
        board.Wire(b.Terminals[1], battery.Negative);
        Turn(MeterDial.Ohms);
        Probe(b.Terminals[0], b.Terminals[1]);
        Assert.Contains("Switch the circuit off first", meter.Warning);
        board.Circuit.Disconnect(battery.Positive.Wires.Single());
        board.Solve();
        Assert.Null(meter.Warning);
        Assert.Equal("1.000 kΩ", Shown);
    }

    [Fact]
    public void ADiodeConductsOneWayAndTheBeeperBeeps()
    {
        var diode = board.Add(new Diode());
        Turn(MeterDial.Diode);
        Probe(diode.Anode, diode.Cathode);
        Assert.InRange(double.Parse(meter.Display.Digits, System.Globalization.CultureInfo.InvariantCulture), 0.5, 0.8);
        Probe(diode.Cathode, diode.Anode);
        Assert.Equal("OL", meter.Display.Digits);

        var (wire, resistor) = (board.Resistor(1), board.Resistor(150));
        Turn(MeterDial.Diode, second: true);
        Probe(wire.Terminals[0], wire.Terminals[1]);
        Assert.True(meter.IsBeeping);
        Probe(resistor.Terminals[0], resistor.Terminals[1]);
        Assert.False(meter.IsBeeping);
        Assert.Equal("150.0 Ω", Shown);
        Turn(MeterDial.Ohms);
        Turn(MeterDial.Diode);
        Assert.False(meter.IsSecond); // back to the diode test, as on the real one
    }

    [Theory]
    [InlineData(1000, MeterDial.MilliAmps, "4.99 mA DC")]
    [InlineData(100, MeterDial.MilliAmps, "49.4 mA DC")]
    [InlineData(10e3, MeterDial.MicroAmps, "495 µA DC")]
    [InlineData(100e3, MeterDial.MicroAmps, "49.9 µA DC")]
    public void CurrentGoesThroughTheMeter(double ohms, MeterDial dial, string shown)
    {
        var battery = board.Battery();
        var resistor = board.Resistor(ohms);
        board.Wire(battery.Negative, resistor.Terminals[1]);
        Turn(dial);
        Probe(battery.Positive, resistor.Terminals[0]);
        Assert.Equal(shown, Shown);
        Assert.Null(meter.Warning);
        // Volts do not close the loop: next to nothing flows.
        Turn(MeterDial.DcVolts);
        Assert.InRange(Math.Abs(resistor.Current), 0, 1e-6);
    }

    [Fact]
    public void AcrossTheBatteryTheFuseBlows()
    {
        var battery = board.Battery();
        Turn(MeterDial.MilliAmps);
        Probe(battery.Positive, battery.Negative);
        Assert.Contains("about to blow", meter.Warning);
        board.Sim.Electrical.PartsBurnOut = false;
        board.Run(0.3);
        Assert.False(meter.IsFuseBlown);
        board.Sim.Electrical.PartsBurnOut = true;
        board.Run(0.3);
        Assert.True(meter.IsFuseBlown);
        Assert.Contains("fuse has blown", meter.Warning);
        Assert.Equal("0.00 mA DC", Shown);
        Assert.InRange(battery.Current, -1e-6, 1e-6);

        // Volts still work, which is what makes it hard to find.
        Turn(MeterDial.DcVolts);
        Assert.Equal("5.00 V DC", Shown);
        Assert.Null(meter.Warning);

        // It is saved, and Reset does not mend it.
        var copy = CircuitSerializer.Load(CircuitSerializer.FromJson(CircuitSerializer.ToJson(CircuitSerializer.ToDocument(board.Circuit)))).Circuit.Components.OfType<Multimeter>().Single();
        Assert.True(copy.IsFuseBlown);
        Assert.Equal(MeterDial.DcVolts, copy.Dial);
        board.Sim.Reset();
        Assert.True(meter.IsFuseBlown);
        meter.ReplaceFuse();
        Assert.False(meter.IsFuseBlown);
    }

    [Fact]
    public void WhatAMeterIsMadeForDoesNotBlowIt()
    {
        var battery = board.Battery();
        var resistor = board.Resistor(12); // nearly 0.4 A
        board.Wire(battery.Negative, resistor.Terminals[1]);
        Turn(MeterDial.MilliAmps);
        Probe(battery.Positive, resistor.Terminals[0]);
        board.Run(3);
        Assert.False(meter.IsFuseBlown);
        Assert.Equal("378.8 mA DC", Shown);
    }

    [Fact]
    public void TheTenAmpSocketIsForLargeCurrentsOnly()
    {
        var battery = board.Battery();
        var resistor = board.Resistor(10);
        board.Wire(battery.Negative, resistor.Terminals[1]);
        Turn(MeterDial.Amps);
        Probe(battery.Positive, resistor.Terminals[0]);
        Assert.Contains("goes in the 10A socket", meter.Warning);
        Probe(battery.Positive, resistor.Terminals[0], meter.TenAmps);
        Assert.Equal("0.490 A DC", Shown);
        Assert.Null(meter.Warning);

        // Left in there, it joins what volts are measured across.
        Turn(MeterDial.DcVolts);
        Assert.Contains("whatever the dial says", meter.Warning);
        Probe(battery.Positive, battery.Negative, meter.TenAmps);
        Assert.Contains("Short circuit", battery.Warning);
    }

    [Fact]
    public void AcCountsOnlyWhatSwings()
    {
        // A chip's output that goes up and down 50 times a second, between 0 and nearly 5 V.
        var battery = board.Battery();
        var button = board.Add(new TwoWaySwitch());
        board.Wire(battery.Positive, button.Up);
        board.Wire(battery.Negative, button.Down);
        Turn(MeterDial.AcVolts);
        Probe(button.Common, battery.Negative);
        for (int i = 0; i < 150; i++)
        {
            button.IsUp = !button.IsUp;
            board.Circuit.MarkDirty(button);
            board.Run(0.01);
        }
        // Half of 5 V to either side of the middle, times 1.11, since the meter takes it for a sine.
        Assert.InRange(double.Parse(meter.Display.Digits, System.Globalization.CultureInfo.InvariantCulture), 2.6, 2.95);
        Assert.True(meter.Display.IsAc);
        button.IsUp = true;
        board.Circuit.MarkDirty(button);
        board.Run(3);
        Assert.Equal("0.000 V AC", Shown);
    }

    [Fact]
    public void ClicksTurnTheDial()
    {
        foreach (var dial in Enum.GetValues<MeterDial>().Reverse())
        {
            double angle = Multimeter.AngleOf(dial) * Math.PI / 180;
            var label = Multimeter.DialCenter + new Point2(Math.Sin(angle), -Math.Cos(angle)) * (Multimeter.DialRadius + 14);
            meter.Interact(InteractionKind.Click, label);
            Assert.Equal(dial, meter.Dial);
            string name = meter.GetProperty("Dial");
            meter.SetProperty("Dial", dial == MeterDial.Off ? "V⎓" : "OFF");
            Assert.NotEqual(dial, meter.Dial);
            meter.SetProperty("Dial", name);
            Assert.Equal(dial, meter.Dial);
            Assert.NotEmpty(meter.Guide);
        }
        Assert.False(meter.Interact(InteractionKind.Click, new Point2(100, 330)));
        Assert.False(meter.Interact(InteractionKind.Click, new Point2(100, 60)));

        // The yellow button is remembered with the file.
        Turn(MeterDial.MilliAmps, second: true);
        Assert.True(meter.Display.IsAc);
        var copy = CircuitSerializer.Load(CircuitSerializer.FromJson(CircuitSerializer.ToJson(CircuitSerializer.ToDocument(board.Circuit)))).Circuit.Components.OfType<Multimeter>().Single();
        Assert.True(copy.IsSecond);
    }
}
