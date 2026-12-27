using System.Diagnostics;
using LogicLab.Core.Electronics;
using LogicLab.Core.Electronics.Computer;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;
using LogicLab.Core.Simulation;
using Board = LogicLab.Core.Electronics.Breadboard;

namespace LogicLab.Core.Tests;

/// <summary>The 6502 computer's chips on the breadboard, and the whole computer running its programs.</summary>
public class ComputerTests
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

    private static void AssertNoWarnings(Circuit c) =>
        Assert.All(c.Components.OfType<ElectricalPart>(), p => Assert.True(p.Warning is null, $"{p.TypeId} {p.Label}: {p.Warning}"));

    [Fact]
    public void TheComputerSaysHello()
    {
        var (circuit, sim) = Load("6502 Computer: Hello, World");
        foreach (var part in circuit.Components.OfType<ElectricalPart>().Where(p => p.PlugsIn))
            foreach (var leg in part.Legs)
                Assert.True(Board.FindHole(circuit, part.LocalToWorld(leg.Local.X, leg.Local.Y)) is not null, $"{part.TypeId} leg {leg.Name} is not in a hole");

        var lcd = circuit.Components.OfType<Lcd1602>().Single();
        var cpu = circuit.Components.OfType<W65C02Chip>().Single();
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < 2000 && lcd.Line(0).TrimEnd() != "Hello, world!"; i++) Run(sim, 0.015);
        Assert.Equal("Hello, world!", lcd.Line(0).TrimEnd());
        Assert.Equal("", lcd.Line(1).TrimEnd());
        Assert.True(lcd.Controller.TwoLines && lcd.Controller.DisplayOn && lcd.Controller.CursorOn);
        Assert.True(lcd.Contrast > 0.9 && lcd.Backlight > 0.5, $"contrast {lcd.Contrast}, backlight {lcd.Backlight}");
        AssertNoWarnings(circuit);
        Assert.True(cpu.Cpu.Cycles > 1000, $"{cpu.Cpu.Cycles} cycles");
        // Report the speed, for whoever looks at the test output.
        Console.WriteLine($"Hello after {cpu.Cpu.Cycles} cycles, {clock.Elapsed.TotalSeconds:0.0} s of CPU");

        // Then it loops forever at the end of the program.
        Run(sim, 0.3);
        Assert.Equal("Hello, world!", lcd.Line(0).TrimEnd());
        var rom = circuit.Components.OfType<Eeprom28C256>().Single();
        int loop = rom.Assembled.Symbols["loop"];
        // The panel shows the whole instruction whichever of its cycles is on the bus, never a half-fetched operand.
        for (int i = 0; i < 30; i++)
        {
            sim.Run(0.0003);
            Assert.Equal(((ushort)loop, $"JMP ${loop:X4}"), cpu.CurrentInstruction);
        }
    }

    [Fact]
    public void ResetStartsTheProgramAgain()
    {
        var (circuit, sim) = Load("6502 Computer: Hello, World");
        var lcd = circuit.Components.OfType<Lcd1602>().Single();
        for (int i = 0; i < 2000 && lcd.Line(0).TrimEnd() != "Hello, world!"; i++) Run(sim, 0.015);

        // Change the message, burn it, and press reset: the new message appears.
        var rom = circuit.Components.OfType<Eeprom28C256>().Single();
        circuit.SetProperty(rom, "Program", rom.Program.Replace("Hello, world!", "Hi, LogicLab"));
        var reset = circuit.Components.OfType<TactileButton>().Single(b => b.Label == "Reset");
        reset.Interact(InteractionKind.Press, default);
        circuit.MarkDirty(reset);
        Run(sim, 0.05);
        Assert.True(circuit.Components.OfType<W65C02Chip>().Single().Cpu.ResetLine);
        reset.Interact(InteractionKind.Release, default);
        circuit.MarkDirty(reset);
        for (int i = 0; i < 2000 && lcd.Line(0).TrimEnd() != "Hi, LogicLab"; i++) Run(sim, 0.015);
        Assert.Equal("Hi, LogicLab", lcd.Line(0).TrimEnd());
    }

    [Fact]
    public void ARunningComputerSurvivesSaveAndLoad()
    {
        // Save half way through printing, load, and carry on: the same message comes out, nothing lost or repeated.
        var (circuit, sim) = Load("6502 Computer: Hello, World");
        var lcd = circuit.Components.OfType<Lcd1602>().Single();
        for (int i = 0; i < 2000 && !lcd.Line(0).StartsWith("Hello", StringComparison.Ordinal); i++) Run(sim, 0.015);
        Assert.StartsWith("Hello", lcd.Line(0));

        var copy = CircuitSerializer.Load(CircuitSerializer.FromJson(CircuitSerializer.ToJson(CircuitSerializer.ToDocument(circuit)))).Circuit;
        var copySim = new Simulator(copy);
        copySim.Propagate();
        var copyLcd = copy.Components.OfType<Lcd1602>().Single();
        Assert.Equal(lcd.Line(0), copyLcd.Line(0));
        for (int i = 0; i < 2000 && copyLcd.Line(0).TrimEnd() != "Hello, world!"; i++) Run(copySim, 0.015);
        Assert.Equal("Hello, world!", copyLcd.Line(0).TrimEnd());
        AssertNoWarnings(copy);
    }

    /// <summary>The wiring of the neuron's own board, and its first steps. NeuronProgramTests checks the program itself.</summary>
    [Fact]
    public void TheNeuronReadsItsSwitchesAndLightsItsLed()
    {
        var (circuit, sim) = Load("Neural Net: A Neuron That Learns");
        var lcd = circuit.Components.OfType<Lcd1602>().Single();
        var led = circuit.Components.OfType<LightEmittingDiode>().Single(l => l.Color == "Green");
        var via = circuit.Components.OfType<W65C22Chip>().Single();
        var switches = new[] { "neither", "only B", "only A", "both" }.Select(l => circuit.Components.OfType<SlideSwitch>().Single(s => s.Label == l)).ToList();
        Assert.Equal([false, true, true, true], switches.Select(s => s.IsOn));

        void Set(int i, bool on)
        {
            if (switches[i].IsOn != on) switches[i].Interact(InteractionKind.Click, default);
            circuit.MarkDirty(switches[i]);
            sim.Propagate();
            Assert.Equal(on ? 5.0 : 0.0, via.PinNumber(2 + i).Voltage, 0.1);
        }
        void RunUntil(Func<bool> done)
        {
            for (int i = 0; i < 400 && !done(); i++) Run(sim, 0.015);
            Assert.True(done(), $"[{lcd.Line(0)}] [{lcd.Line(1)}] {led.IsLit}");
        }

        // It answers no at first, so if that is always right, it is done in one round.
        for (int i = 0; i < 4; i++) Set(i, false);
        RunUntil(() => lcd.Line(1) == "neither 0  right");
        Assert.Equal("A+0 B+0 T+0  #01", lcd.Line(0));
        Assert.False(led.IsLit);
        RunUntil(() => led.IsLit);
        AssertNoWarnings(circuit);

        Set(0, true);
        RunUntil(() => lcd.Line(1) == "neither 0  wrong");
        RunUntil(() => !led.IsLit);
        RunUntil(() => lcd.Line(0) == "A+0 B+0 T-1  #01");
        AssertNoWarnings(circuit);
    }

    [Fact]
    public void TheEepromHoldsItsAssembledProgram()
    {
        var rom = new Eeprom28C256 { Program = ExampleRoms.HelloWorld.Source };
        Assert.True(rom.Assembled.IsValid);
        int reset = rom.Contents[0x7FFC] | rom.Contents[0x7FFD] << 8;
        Assert.Equal(0x8000, reset);
        Assert.Equal(0xA2, rom.Contents[0]);   // ldx #$ff
        Assert.Equal(0xFF, rom.Contents[0x7000]); // nothing there: erased

        rom.Program = "  lda #";
        Assert.False(rom.Assembled.IsValid);
        Assert.Equal(0xFF, rom.Contents[0]);
    }

    [Fact]
    public void MemoryContentsSurviveSaving()
    {
        var circuit = new Circuit { Style = CircuitStyle.Breadboard };
        var ram = circuit.Add(new Sram62256());
        var state = new Dictionary<string, string>();
        ram.SaveState(state);
        Assert.True(state["data"].Length < 200, "an empty RAM should pack small");
    }

    [Theory]
    [InlineData("LED light chase")]
    [InlineData("Hello, world")]
    [InlineData("A neuron that learns")]
    public void ExampleRomsAssemble(string name)
    {
        var program = AssembledProgram.Assemble(ExampleRoms.All.Single(e => e.Name == name).Source);
        Assert.True(program.IsValid, string.Join("\n", program.Errors));
    }
}
