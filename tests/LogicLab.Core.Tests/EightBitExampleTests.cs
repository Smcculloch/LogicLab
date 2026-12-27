using LogicLab.Core.Electronics;
using LogicLab.Core.Electronics.Computer;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Simulation;
using Board = LogicLab.Core.Electronics.Breadboard;

namespace LogicLab.Core.Tests;

/// <summary>The modules of Ben Eater's 8-bit computer, worked by their switches and buttons and read off their LEDs.</summary>
public class EightBitExampleTests
{
    private sealed class Module
    {
        public Circuit Circuit { get; }
        public Simulator Sim { get; }

        public Module(string name)
        {
            Circuit = ExampleCircuits.All.Single(e => e.Name == name).Build();
            Sim = new Simulator(Circuit);
            Assert.True(Sim.Settle());
            foreach (var part in Circuit.Components.OfType<ElectricalPart>().Where(p => p.PlugsIn))
                foreach (var leg in part.Legs)
                    Assert.True(Board.FindHole(Circuit, part.LocalToWorld(leg.Local.X, leg.Local.Y)) is not null, $"{part.TypeId} {part.Label} leg {leg.Name} is not in a hole");
            Run(0.03);
            AssertNoWarnings();
        }

        public void Run(double seconds)
        {
            for (double t = 0; t < seconds - 1e-9; t += 0.015) Sim.Run(0.015);
        }

        public void AssertNoWarnings() =>
            Assert.All(Circuit.Components.OfType<ElectricalPart>(), p => Assert.True(p.Warning is null && p.PlugWarning is null, $"{p.TypeId} {p.Label}: {p.Warning} {p.PlugWarning}"));

        public void Set(string label, bool on)
        {
            var slide = Circuit.Components.OfType<SlideSwitch>().Single(s => s.Label == label);
            slide.IsOn = on;
            Circuit.MarkDirty(slide);
        }

        public void SetNumber(string prefix, int bits, int value)
        {
            for (int i = 0; i < bits; i++) Set($"{prefix}{i}", (value >> i & 1) != 0);
        }

        public void Press(string label, bool pressed)
        {
            var button = Circuit.Components.OfType<TactileButton>().Single(b => b.Label == label);
            button.Interact(pressed ? InteractionKind.Press : InteractionKind.Release, default);
            Circuit.MarkDirty(button);
            Run(0.015);
        }

        /// <summary>A click with exactly these controls on: one step of the computer.</summary>
        public void Step(params string[] on)
        {
            foreach (var label in new[] { "Sw out", "A in", "A out", "B in", "B out", "Sum out" })
                if (Circuit.Components.OfType<SlideSwitch>().Any(s => s.Label == label)) Set(label, on.Contains(label));
            Run(0.015);
            Press("CLK", true);
            Press("CLK", false);
            AssertNoWarnings();
        }

        public LightEmittingDiode Led(string color) => Circuit.Components.OfType<LightEmittingDiode>().Single(l => l.Color == color);

        /// <summary>
        /// The number a row of LEDs shows, reading the leftmost as the highest bit. LEDs fade over about 15 ms, so this waits
        /// a moment first.
        /// </summary>
        public int Read(string color)
        {
            Run(0.06);
            return Circuit.Components.OfType<LightEmittingDiode>().Where(l => l.Color == color)
                .OrderBy(l => l.Bounds.Center.X).Aggregate(0, (n, l) => n * 2 + (l.IsLit ? 1 : 0));
        }
    }

    [Fact]
    public void TheJkFlipFlopSetsResetsAndCounts()
    {
        var m = new Module("Ben Eater: JK Flip-Flop");
        var q = m.Led("Green");
        void Clock() { m.Press("CLK", true); m.Press("CLK", false); }

        Clock();
        Assert.False(q.IsLit);              // J and K off: it holds
        m.Set("J", true);
        m.Press("CLK", true);
        Assert.False(q.IsLit);              // nothing on the way up...
        m.Press("CLK", false);
        Assert.True(q.IsLit);               // ...it sets when the clock falls
        Assert.False(m.Led("Red").IsLit);
        m.Set("J", false);
        Clock();
        Assert.True(q.IsLit);
        m.Set("K", true);
        Clock();
        Assert.False(q.IsLit);
        Assert.True(m.Led("Red").IsLit);

        m.Set("J", true);
        var yellow = m.Led("Yellow");
        int start = (yellow.IsLit ? 2 : 0) + (q.IsLit ? 1 : 0);
        for (int i = 1; i <= 8; i++)
        {
            Clock();
            Assert.Equal((start + i) % 4, (yellow.IsLit ? 2 : 0) + (q.IsLit ? 1 : 0));
        }
        m.AssertNoWarnings();
    }

    [Fact]
    public void TheAdderAddsEveryPairOfNumbers()
    {
        var m = new Module("Ben Eater: 4-Bit Adder");
        for (int a = 0; a < 16; a++)
            for (int b = 0; b < 16; b++)
            {
                m.SetNumber("A", 4, a);
                m.SetNumber("B", 4, b);
                Assert.Equal((a, b, a + b), (a, b, m.Read("Red")));
            }
        m.AssertNoWarnings();
    }

    [Fact]
    public void TheRegistersPassANumberOverTheBus()
    {
        var m = new Module("Ben Eater: Registers on a Bus");
        m.SetNumber("D", 8, 0xA5);
        m.Step();
        Assert.Equal((0, 0, 0), (m.Read("Yellow"), m.Read("Red"), m.Read("Green"))); // nobody drives the bus
        m.Step("Sw out", "A in");
        Assert.Equal((0xA5, 0xA5, 0), (m.Read("Yellow"), m.Read("Red"), m.Read("Green")));
        m.SetNumber("D", 8, 0x3C);
        m.Step();
        Assert.Equal((0, 0xA5, 0), (m.Read("Yellow"), m.Read("Red"), m.Read("Green"))); // A keeps it
        m.Step("A out", "B in");
        Assert.Equal((0xA5, 0xA5, 0xA5), (m.Read("Yellow"), m.Read("Red"), m.Read("Green")));

        // Two at once, with different numbers: the chips fight over the lines that differ, and say so.
        m.Set("Sw out", true);
        m.Run(0.03);
        Assert.Contains(m.Circuit.Components.OfType<Ic74245>(), c => c.Warning is not null);
        m.Set("Sw out", false);
        m.Press("Clear", true);
        m.Press("Clear", false);
        Assert.Equal((0, 0), (m.Read("Red"), m.Read("Green")));
        m.AssertNoWarnings();
    }

    [Fact]
    public void TheAluAddsSubtractsAndAccumulates()
    {
        var m = new Module("Ben Eater: ALU");
        void Load(string register, int value)
        {
            m.SetNumber("D", 8, value);
            m.Step("Sw out", register);
        }

        foreach (var (a, b) in new[] { (0, 0), (42, 14), (14, 42), (255, 1), (0x0F, 0x01), (200, 100), (0x80, 0x80) })
        {
            Load("A in", a);
            Load("B in", b);
            foreach (bool subtract in new[] { false, true })
            {
                m.Set("Subtract", subtract);
                m.Run(0.015);
                Assert.Equal((subtract ? a - b : a + b) & 0xFF, m.Read("Blue"));
            }
        }

        m.Set("Subtract", false);
        Load("A in", 0);
        Load("B in", 7);
        for (int i = 1; i <= 6; i++)
        {
            m.Step("Sum out", "A in");
            Assert.Equal(7 * i, m.Read("Red"));
        }
    }

    [Fact]
    public void TheProgramCounterCountsJumpsAndResets()
    {
        var m = new Module("Ben Eater: Program Counter");
        var counter = m.Circuit.Components.OfType<Ic74161>().Single();
        void WaitForChange()
        {
            int before = counter.Count;
            for (int i = 0; i < 100 && counter.Count == before; i++) m.Run(0.015);
            Assert.NotEqual(before, counter.Count);
        }

        m.Run(1.5);
        Assert.Equal(0, counter.Count);     // Count is off
        m.Set("Count", true);
        for (int i = 1; i <= 3; i++)
        {
            WaitForChange();
            Assert.Equal(i, m.Read("Red"));
        }
        Assert.Equal(0, m.Read("Yellow"));
        m.Set("Out", true);
        m.Run(0.015);
        Assert.Equal(3, m.Read("Yellow"));
        m.AssertNoWarnings();

        m.Set("Out", false);
        m.SetNumber("D", 4, 12);
        m.Set("Jump", true);
        WaitForChange();
        Assert.Equal(12, m.Read("Red"));
        m.AssertNoWarnings();
        m.Set("Jump", false);
        WaitForChange();
        Assert.Equal(13, m.Read("Red"));

        m.Press("Reset", true);
        Assert.Equal(0, m.Read("Red"));
        m.Press("Reset", false);
        m.AssertNoWarnings();
    }

    // ---- Multiply and add -------------------------------------------------------------------

    private static void MultiplyAndAdd(Module module, int input, int weight)
    {
        module.SetNumber("Input ", 2, input);
        module.SetNumber("Weight ", 2, weight);
        module.Run(0.015);
        module.Press("Add", true);
        module.Press("Add", false);
    }

    [Fact]
    public void MultipliesAndAddsAsItsNotesSay()
    {
        var module = new Module("Neural Net: Multiply and Add");
        module.Press("Clear", true);
        module.Press("Clear", false);
        foreach (var (input, weight, product, total) in new[] { (3, 2, 6, 6), (1, 3, 3, 9), (2, 1, 2, 11) })
        {
            MultiplyAndAdd(module, input, weight);
            Assert.Equal((product, total), (module.Read("Yellow"), module.Read("Green")));
        }
        module.AssertNoWarnings();
        module.Press("Clear", true);
        Assert.Equal(0, module.Read("Green"));
        module.Press("Clear", false);
        Assert.Equal(0, module.Read("Green"));
    }

    [Fact]
    public void MultipliesEveryPairAndKeepsAnEightBitTotal()
    {
        var module = new Module("Neural Net: Multiply and Add");
        int total = 0;
        for (int i = 0; i < 48; i++) // every pair, three times round
        {
            int input = i & 3, weight = i >> 2 & 3;
            MultiplyAndAdd(module, input, weight);
            total += input * weight;
            var chip = module.Circuit.Components.OfType<Ic74273>().Single();
            Assert.Equal(total & 255, chip.Value);
            if (i < 16) Assert.Equal((input * weight, total), (module.Read("Yellow"), module.Read("Green")));
        }
        for (int i = 0; i < 18; i++) MultiplyAndAdd(module, 3, 3); // past 255 it starts again from 0
        Assert.Equal(total + 18 * 9 & 255, module.Read("Green"));
        module.AssertNoWarnings();
    }

    /// <summary>What the notes say of the 6502, for the usual way to multiply on it: shift, and add if the bit was 1.</summary>
    [Fact]
    public void A6502NeedsMoreThanAHundredTicks()
    {
        var program = AssembledProgram.Assemble("""
              .org $8000
              ldx #8
              lda #0
              lsr $01       ; the lowest bit of the weight
            loop:
              bcc skip
              clc
              adc $00
            skip:
              ror           ; the answer moves right, its low byte into $01
              ror $01
              dex
              bne loop
              tay
              clc           ; add it to the total
              lda $01
              adc $02
              sta $02
              tya
              adc $03
              sta $03
            done:
              jmp done
            """);
        Assert.True(program.IsValid, string.Join('\n', program.Errors));
        foreach (var (input, weight) in new[] { (0, 0), (200, 1), (170, 85), (255, 255) })
        {
            var memory = program.Memory.ToArray();
            (memory[0], memory[1], memory[2], memory[3]) = ((byte)input, (byte)weight, 100, 1);
            var cpu = new W65C02();
            while (!cpu.Bus.Sync) cpu.Clock(0);
            cpu.Jump(0x8000);
            long start = cpu.Cycles;
            while (cpu.Bus.Address != program.Symbols["done"])
            {
                if (!cpu.Bus.IsRead) memory[cpu.Bus.Address] = cpu.Bus.Data;
                cpu.Clock(cpu.Bus.IsRead ? memory[cpu.Bus.Address] : (byte)0);
            }
            Assert.Equal(input * weight + 356 & 0xFFFF, memory[2] | memory[3] << 8);
            Assert.InRange(cpu.Cycles - start, 101, 250);
        }
    }
}
