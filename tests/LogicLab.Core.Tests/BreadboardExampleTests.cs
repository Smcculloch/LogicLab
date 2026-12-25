using LogicLab.Core.Electronics;
using LogicLab.Core.Electronics.Programming;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Simulation;

namespace LogicLab.Core.Tests;

public class BreadboardExampleTests
{
    private static (Circuit, Simulator) Load(string name)
    {
        var circuit = ExampleCircuits.All.Single(e => e.Name == name).Build();
        var sim = new Simulator(circuit);
        Assert.True(sim.Settle(), $"{name} did not settle");
        return (circuit, sim);
    }

    /// <summary>Runs the simulation the way the app's 15 ms timer does.</summary>
    private static void Run(Simulator sim, double seconds)
    {
        for (double t = 0; t < seconds - 1e-9; t += 0.015)
        {
            sim.Run(0.015);
            Assert.False(sim.Electrical.DidNotConverge, $"did not converge at t = {sim.Time:0.000} s");
        }
    }

    private static T Part<T>(Circuit c, string label) where T : Component =>
        c.Components.OfType<T>().Single(p => p.Label == label);

    [Fact]
    public void BreadboardExamplesHaveNoWarnings()
    {
        foreach (var example in ExampleCircuits.All.Where(e => e.Category == ExampleCircuits.Breadboard))
        {
            var (c, sim) = Load(example.Name);
            Run(sim, 0.5);
            Assert.All(c.Components.OfType<ElectricalPart>(), p => Assert.True(p.Warning is null, $"{example.Name}: {p.TypeId} {p.Warning}"));
        }
    }

    [Fact]
    public void BreadboardPartsSitOnTheGrid()
    {
        foreach (var example in ExampleCircuits.All.Where(e => e.Category == ExampleCircuits.Breadboard))
            foreach (var pin in example.Build().Components.SelectMany(c => c.Terminals))
            {
                var p = pin.WorldPosition;
                Assert.True(p.X % 10 == 0 && p.Y % 10 == 0, $"{example.Name}: {pin.Owner.TypeId}.{pin.Name} at {p}");
            }
    }

    [Fact]
    public void LedAndResistorShowsTheResistorsEffect()
    {
        var (c, sim) = Load("LED and Resistor");
        var leds = c.Components.OfType<LightEmittingDiode>().ToList();
        var red = leds.Single(l => l.Color == "Red");
        var green = leds.Single(l => l.Color == "Green");
        Assert.InRange(red.Current, 0.009, 0.013);
        Assert.InRange(green.Current, 0.0015, 0.003);
        Assert.InRange(Part<Voltmeter>(c, "LED voltage").Reading, 1.8, 2.1);

        var sw = c.Components.OfType<SlideSwitch>().Single();
        sw.Interact(InteractionKind.Click, default);
        c.MarkDirty(sw);
        sim.Propagate();
        Assert.False(red.IsLit);
        Assert.False(green.IsLit);
    }

    [Fact]
    public void KitFirstCircuitGlowsFaintlyAndTheButtonBypassesTheResistor()
    {
        var (c, sim) = Load("Kit Exercise 1: First Circuit");
        var led = c.Components.OfType<LightEmittingDiode>().Single();
        var resistor = c.Components.OfType<Resistor>().Single();
        var button = c.Components.OfType<TactileButton>().Single();

        // (4.5 V − about 2 V) / 100 kΩ ≈ 25 µA: a faint glow.
        Assert.InRange(led.Current, 20e-6, 30e-6);
        Assert.InRange(led.Brightness, 0.01, 0.1);
        Assert.Null(led.Warning);

        button.Interact(InteractionKind.Press, default);
        c.MarkDirty(button);
        Run(sim, 0.1);
        // The kit's LED has 1 kΩ inside, so the press is safe: (4.5 V − about 2 V) / 1 kΩ ≈ 2.5 mA.
        Assert.True(led.IsLit);
        Assert.InRange(led.Current, 0.002, 0.003);
        Assert.Null(led.Warning);
        Assert.True(Math.Abs(resistor.Current) < led.Current / 1000,
            $"the pressed button should short out the resistor: {resistor.Current} A vs LED {led.Current} A");

        button.Interact(InteractionKind.Release, default);
        c.MarkDirty(button);
        Run(sim, 0.1);
        Assert.InRange(led.Brightness, 0.01, 0.1);
        Assert.Null(led.Warning);
    }

    [Fact]
    public void FixedKitFirstCircuitLimitsTheCurrentWhenPressed()
    {
        var (c, sim) = Load("Kit Exercise 1: Fixed");
        var led = c.Components.OfType<LightEmittingDiode>().Single();
        var button = c.Components.OfType<TactileButton>().Single();
        Assert.InRange(led.Current, 20e-6, 30e-6);
        Assert.False(led.IsLit);

        button.Interact(InteractionKind.Press, default);
        c.MarkDirty(button);
        Run(sim, 0.1);
        Assert.True(led.IsLit);
        Assert.InRange(led.Current, 0.008, 0.013);
        Assert.All(c.Components.OfType<ElectricalPart>(), p => Assert.True(p.Warning is null, $"{p.TypeId}: {p.Warning}"));
    }

    [Fact]
    public void TransistorSwitchLightsWhileTheButtonIsHeld()
    {
        var (c, sim) = Load("Transistor Switch");
        var led = c.Components.OfType<LightEmittingDiode>().Single();
        var button = c.Components.OfType<TactileButton>().Single();
        Assert.False(led.IsLit);

        button.Interact(InteractionKind.Press, default);
        c.MarkDirty(button);
        Run(sim, 0.1);
        Assert.True(led.IsLit);

        button.Interact(InteractionKind.Release, default);
        c.MarkDirty(button);
        Run(sim, 0.1);
        Assert.False(led.IsLit);
    }

    [Fact]
    public void CapacitorFadeKeepsTheLedOnAfterTheSwitchOpens()
    {
        var (c, sim) = Load("Capacitor Fade-Out");
        var led = c.Components.OfType<LightEmittingDiode>().Single();
        var sw = c.Components.OfType<SlideSwitch>().Single();
        var cap = Part<Capacitor>(c, "C1");

        sw.Interact(InteractionKind.Click, default);
        c.MarkDirty(sw);
        Run(sim, 0.3);
        Assert.True(led.IsLit);
        Assert.InRange(cap.Voltage, 4.3, 4.5);

        sw.Interact(InteractionKind.Click, default);
        c.MarkDirty(sw);
        Run(sim, 0.5);
        Assert.True(led.IsLit, "still lit half a second after switching off");
        Run(sim, 4);
        Assert.False(led.IsLit);
        Assert.True(cap.Voltage < 2.2);
    }

    [Fact]
    public void FlasherTakesTurns()
    {
        var (c, sim) = Load("Two-Transistor Flasher");
        var leds = c.Components.OfType<LightEmittingDiode>().ToList();
        Run(sim, 0.5);
        int changes = 0;
        bool last = leds[0].IsLit;
        for (int i = 0; i < 200; i++) // 3 seconds
        {
            Run(sim, 0.015);
            Assert.False(leds[0].Current > 0.005 && leds[1].Current > 0.005, "both LEDs on at once");
            if (leds[0].IsLit != last)
            {
                changes++;
                last = leds[0].IsLit;
            }
        }
        Assert.InRange(changes, 4, 16);
    }

    /// <summary>
    /// The switch-over must converge however the last bits of the arithmetic fall. Linux's maths library rounds
    /// differently from Windows', so the plain example once failed there only; nudging the resistors by a few parts in
    /// 10¹³ reproduces that on any machine (each of these failed before Gmin stepping).
    /// </summary>
    [Theory]
    [InlineData(8)]
    [InlineData(13)]
    [InlineData(14)]
    [InlineData(18)]
    [InlineData(21)]
    [InlineData(30)]
    public void FlasherConvergesWhateverTheRounding(int nudge)
    {
        var circuit = ExampleCircuits.All.Single(e => e.Name == "Two-Transistor Flasher").Build();
        foreach (var resistor in circuit.Components.OfType<Resistor>()) resistor.Resistance *= 1 + nudge * 1e-13;
        var sim = new Simulator(circuit);
        Assert.True(sim.Settle());
        Run(sim, 3.5);
    }

    private static int LitPattern(Circuit c) =>
        Enumerable.Range(0, 8).Sum(i => Part<LightEmittingDiode>(c, $"PA{i}").IsLit ? 1 << i : 0);

    [Fact]
    public void LightChaserRunsItsProgram()
    {
        var (c, sim) = Load("HT46R47 Light Chaser");
        var chip = c.Components.OfType<Ht46r47>().Single();
        Assert.True(chip.Compiled.IsValid);
        Assert.Equal(ChipStatus.NoPower, chip.Status); // time has not started yet

        Run(sim, 0.3);
        Assert.True(chip.IsExecuting, chip.StatusText);
        Assert.InRange(chip.SupplyVoltage, 4.3, 4.5);

        // Select = 4.7k with 10k to VDD gives about 0.32 VDD on AN0: pattern 1 (back and forth), one LED at a time.
        var seen = new HashSet<int>();
        for (int i = 0; i < 140; i++)
        {
            Run(sim, 0.015);
            int pattern = LitPattern(c);
            if (pattern != 0) seen.Add(pattern);
        }
        Assert.Equal(1, chip.Cpu.Variable("mode"));
        Assert.All(seen, p => Assert.True(System.Numerics.BitOperations.PopCount((uint)p) <= 2, $"pattern {p:b8}"));
        Assert.True(seen.Count >= 6, $"only saw {seen.Count} patterns");
    }

    [Theory]
    [InlineData("1k", 0)]
    [InlineData("4.7k", 1)]
    [InlineData("15k", 2)]
    [InlineData("47k", 3)]
    public void SelectResistorPicksThePattern(string select, int mode)
    {
        var (c, sim) = Load("HT46R47 Light Chaser");
        c.SetProperty(Part<Resistor>(c, "Select"), "Resistance", select);
        Run(sim, 0.3);
        Assert.Equal(mode, c.Components.OfType<Ht46r47>().Single().Cpu.Variable("mode"));
    }

    [Fact]
    public void ResetCircuitHoldsTheChipBrieflyAtPowerOn()
    {
        var (c, sim) = Load("HT46R47 Light Chaser");
        var chip = c.Components.OfType<Ht46r47>().Single();
        sim.Run(0.001); // 100 kΩ × 0.1 µF = 10 ms: RES is still low
        Assert.Equal(ChipStatus.Reset, chip.Status);
        Run(sim, 0.1);
        Assert.True(chip.IsExecuting);
    }

    [Fact]
    public void ReprogrammingTheChipRunsTheNewProgram()
    {
        var (c, sim) = Load("HT46R47 Light Chaser");
        var chip = c.Components.OfType<Ht46r47>().Single();
        Run(sim, 0.2);
        c.SetProperty(chip, "Program", "PA = 0b10100101\nhalt");
        Run(sim, 0.1);
        Assert.Equal(ChipStatus.Halted, chip.Status);
        Assert.Equal(0b10100101, LitPattern(c));
    }

    [Fact]
    public void ChipProgramSurvivesSaveAndLoad()
    {
        var (c, _) = Load("HT46R47 Light Chaser");
        var chip = c.Components.OfType<Ht46r47>().Single();
        c.SetProperty(chip, "Program", "' custom\ndo\n  toggle PA0\n  wait 100\nloop");
        var json = Serialization.CircuitSerializer.ToJson(Serialization.CircuitSerializer.ToDocument(c));
        var loaded = Serialization.CircuitSerializer.Load(Serialization.CircuitSerializer.FromJson(json)).Circuit;
        var copy = loaded.Components.OfType<Ht46r47>().Single();
        Assert.Equal(chip.Program, copy.Program);
        Assert.Equal(c.Wires.Count, loaded.Wires.Count);
    }

    [Fact]
    public void ChipWarnsAboutAMissingResistor()
    {
        var b = new Breadboard();
        var battery = b.Battery(5);
        var chip = b.Add(new Ht46r47 { Program = "high PA0\nhalt" });
        var led = b.Add(new LightEmittingDiode());
        b.Wire(battery.Positive, chip.Vdd);
        b.Wire(battery.Negative, chip.Vss);
        b.Wire(chip.IoPin(0), led.Anode);
        b.Wire(led.Cathode, battery.Negative);
        b.Run(0.05);
        Assert.Equal(ChipStatus.Halted, chip.Status);
        Assert.NotNull(chip.Warning);
        Assert.Contains("PA0", chip.Warning);
    }

    [Fact]
    public void ChipReadsAButtonThroughItsPullUp()
    {
        var b = new Breadboard();
        var battery = b.Battery(5);
        var chip = b.Add(new Ht46r47 { Program = ExamplePrograms.All.Single(p => p.Name == "Button counter").Source });
        var button = b.Add(new TactileButton());
        b.Wire(battery.Positive, chip.Vdd);
        b.Wire(battery.Negative, chip.Vss);
        b.Wire(chip.IoPin(ChipIo.PinIndex("PB1")), button.Terminals[0]);
        b.Wire(button.Terminals[1], battery.Negative);
        b.Run(0.05);
        Assert.InRange(chip.IoPin(ChipIo.PinIndex("PB1")).Voltage, 4.9, 5.0); // pulled up

        for (int press = 1; press <= 3; press++)
        {
            button.IsPressed = true;
            b.Circuit.MarkDirty(button);
            b.Run(0.1);
            button.IsPressed = false;
            b.Circuit.MarkDirty(button);
            b.Run(0.1);
            Assert.Equal(press, chip.Cpu.Variable("count"));
        }
        Assert.True(chip.IoPin(0).Voltage > 4.5 && chip.IoPin(1).Voltage > 4.5); // 3 = 0b011 on PA0, PA1
        Assert.True(chip.IoPin(2).Voltage < 0.5);
    }

    [Fact]
    public void InputsReflectAPullUpSetJustBefore()
    {
        // The pull-up must act before the very next read, as on the real chip, even within one simulation step.
        var b = new Breadboard();
        var battery = b.Battery(5);
        var chip = b.Add(new Ht46r47 { Program = "pullup PB1\nfirst = PB1\nhigh PA0\nlow PA0\nsecond = PB1\nhalt" });
        b.Wire(battery.Positive, chip.Vdd);
        b.Wire(battery.Negative, chip.Vss);
        b.Run(0.05);
        Assert.Equal(1, chip.Cpu.Variable("first"));
        Assert.Equal(1, chip.Cpu.Variable("second"));
        Assert.Equal(ChipStatus.Halted, chip.Status);
    }

    [Fact]
    public void PwmDimsAnLed()
    {
        var b = new Breadboard();
        var battery = b.Battery(5);
        var chip = b.Add(new Ht46r47 { Program = "pwm 64\nhalt" });
        var r = b.Resistor(220);
        var led = b.Add(new LightEmittingDiode());
        b.Wire(battery.Positive, chip.Vdd);
        b.Wire(battery.Negative, chip.Vss);
        b.Wire(chip.IoPin(ChipIo.Pd0), r.Terminals[0]);
        b.Wire(r.Terminals[1], led.Anode);
        b.Wire(led.Cathode, battery.Negative);
        b.Run(0.2);
        Assert.InRange(led.Brightness, 0.12, 0.4); // about a quarter of full brightness
    }

    [Fact]
    public void ChipNeedsEnoughSupplyVoltage()
    {
        var b = new Breadboard();
        var battery = b.Battery(1.5);
        var chip = b.Add(new Ht46r47());
        b.Wire(battery.Positive, chip.Vdd);
        b.Wire(battery.Negative, chip.Vss);
        b.Run(0.05);
        Assert.Equal(ChipStatus.NoPower, chip.Status);
        Assert.Contains("too low", chip.StatusText);

        b.Circuit.SetProperty(battery, "Voltage", "9");
        b.Run(0.05);
        Assert.NotNull(chip.Warning);
        Assert.Contains("5.5 V", chip.Warning);
    }
}
