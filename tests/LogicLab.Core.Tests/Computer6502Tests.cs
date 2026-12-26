using LogicLab.Core.Components;
using LogicLab.Core.Electronics.Computer;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;
using LogicLab.Core.Simulation;

namespace LogicLab.Core.Tests;

/// <summary>The small computers around the 6502 made of gates: their programs, and what their notes say.</summary>
public class Computer6502Tests
{
    private sealed class Machine
    {
        public Machine(string example, string? line = null, string? change = null)
        {
            Circuit = ExampleCircuits.All.Single(e => e.Name == $"6502 from Gates: {example}").Build();
            if (line is not null)
            {
                string program = Rom.Contents;
                int at = program.IndexOf(line, StringComparison.Ordinal);
                Assert.True(at >= 0);
                Circuit.SetProperty(Rom, "Contents", program[..at] + change + program[(at + line.Length)..]);
            }
            Sim = new Simulator(Circuit);
            Assert.True(Sim.Settle());
        }

        public Machine(Circuit circuit)
        {
            Circuit = circuit;
            Sim = new Simulator(circuit);
            Assert.True(Sim.Settle());
        }

        public Circuit Circuit { get; }
        public Simulator Sim { get; }
        private Rom256x8 Rom => Circuit.Components.OfType<Rom256x8>().Single();
        public Component Part(string label) => Circuit.Components.Single(c => c.Label == label);
        public T Part<T>(string label) where T : Component => Circuit.Components.OfType<T>().Single(c => c.Label == label);
        private int Holds(string label) => Circuit.Components.FirstOrDefault(c => c.Label == label) is { } part ? Bench.Read(part.Outputs) : 0;

        /// <summary>The digits on the display.</summary>
        public int Shown => Holds("Address 0201") << 8 | Holds("Address 0200");

        public void Clock(int cycles = 1)
        {
            for (int i = 0; i < cycles; i++) Sim.StepClock();
            Assert.False(Sim.IsUnstable);
        }

        /// <summary>The numbers shown, each time the last address of the display is written.</summary>
        public List<int> Outputs(int count, int most)
        {
            var write = (Circuit.Components.FirstOrDefault(c => c.Label == "Address 0201") ?? Part("Address 0200")).Inputs.Single(p => p.Name == "LD");
            var seen = new List<int>();
            for (int i = 0; i < most && seen.Count < count; i++)
            {
                bool writing = write.Value;
                Clock();
                if (writing) seen.Add(Shown);
            }
            return seen;
        }

        public void Press(string label, int cycles)
        {
            var button = Part<PushButton>(label);
            foreach (var kind in new[] { InteractionKind.Press, InteractionKind.Release })
            {
                button.Interact(kind, default);
                Circuit.MarkDirty(button);
                Sim.Propagate();
                if (kind == InteractionKind.Press) Clock(cycles);
            }
        }
    }

    [Fact]
    public void CountsFibonacciNumbersInTens() =>
        Assert.Equal([0x0, 0x1, 0x1, 0x2, 0x3, 0x5, 0x8, 0x13, 0x21, 0x34, 0x55, 0x89, 0x144, 0x233, 0x377, 0x610, 0x987, 0x1597, 0x2584, 0x4181, 0x6765, 0x0, 0x1],
            new Machine("Fibonacci").Outputs(23, 2500));

    [Fact]
    public void FindsPrimes() => Assert.Equal([0x2, 0x3, 0x5, 0x7], new Machine("Prime Numbers").Outputs(4, 2500));

    /// <summary>All the primes take long with gates, so here the model runs the same bytes.</summary>
    [Fact]
    public void FindsAllPrimesTo251AndStartsAgain()
    {
        var rom = new Machine("Prime Numbers").Circuit.Components.OfType<Rom256x8>().Single().Memory;
        var ram = new byte[0x202];
        var model = new W65C02();
        var seen = new List<int>();
        for (int i = 0; i < 2_000_000 && seen.Count < 56; i++)
        {
            var bus = model.Bus;
            if (!bus.IsRead) ram[bus.Address] = bus.Data;
            if (bus is { IsRead: false, Address: 0x201 }) seen.Add(int.Parse($"{ram[0x201]:X2}{ram[0x200]:X2}"));
            model.Clock(!bus.IsRead ? (byte)0 : bus.Address >= 0xFF00 ? rom[bus.Address & 255] : ram[bus.Address]);
        }
        Assert.Equal([.. Enumerable.Range(2, 250).Where(n => Enumerable.Range(2, n - 2).All(d => n % d != 0)), 2, 3], seen);
    }

    [Fact]
    public void ThrowsDice()
    {
        var machine = new Machine("Dice");
        machine.Clock(40);
        Assert.Equal(0, machine.Shown);
        var seen = new HashSet<int>();
        for (int i = 0; i < 25; i++)
        {
            machine.Press("Throw", 25 + 3 * i % 8); // held down, it counts once
            Assert.InRange(machine.Shown, 1, 6);
            int shown = machine.Shown;
            machine.Clock(12);
            Assert.Equal(shown, machine.Shown);
            seen.Add(shown);
        }
        Assert.Equal(6, seen.Count);
    }

    [Fact]
    public void ResetAndNmiStartAgain()
    {
        var machine = new Machine("Fibonacci");
        machine.Outputs(9, 1000);
        machine.Clock(17);
        machine.Press("Reset", 2);
        Assert.Equal(0, machine.Shown);
        Assert.Equal([0, 1, 1, 2, 3], machine.Outputs(5, 500));

        machine.Press("NMI", 1);
        Assert.Equal([0, 1, 1, 2, 3], machine.Outputs(6, 600).SkipWhile(v => v != 0).Take(5));

        machine.Sim.Reset(); // Simulation > Reset
        Assert.Equal([0, 1, 1, 2, 3], machine.Outputs(5, 500));

        // An IRQ is not allowed.
        machine.Part<ToggleSwitch>("IRQ").IsOn = true;
        machine.Circuit.MarkDirty(machine.Part("IRQ"));
        machine.Sim.Propagate();
        Assert.Equal([5, 8, 0x13], machine.Outputs(3, 300));
    }

    [Theory]
    [InlineData("Fibonacci")]
    [InlineData("Prime Numbers")]
    public void CarriesOnAfterSavingInTheMiddle(string example)
    {
        var machine = new Machine(example);
        machine.Clock(203);
        for (int time = 0; time < 5; time++)
        {
            machine.Clock();
            string saved = Json(machine);
            var again = new Machine(CircuitSerializer.Load(CircuitSerializer.FromJson(saved)).Circuit);
            Assert.Equal(saved, Json(again));
            for (int i = 0; i < 2; i++)
            {
                machine.Clock(7);
                again.Clock(7);
                Assert.Equal(Json(machine), Json(again));
            }
        }

        static string Json(Machine m) => CircuitSerializer.ToJson(CircuitSerializer.ToDocument(m.Circuit));
    }

    // ---- What the notes say -----------------------------------------------------------------

    [Fact]
    public void ItHasAsManyGatesAsItSays()
    {
        var (inside, _, chips) = ExampleCircuits.Processor6502();
        int Gates(Circuit c) => c.Components.OfType<Gate>().Count() + c.Components.OfType<CustomChip>().Sum(x => Gates(x.Definition.ToCircuit(chips)));
        int gates = Gates(inside);
        Assert.Contains(new Machine("Fibonacci").Circuit.Components.OfType<Note>(), n => n.Text.Contains($"built from {gates} gates"));
        foreach (string example in new[] { "Prime Numbers", "Dice" })
            Assert.Contains(new Machine(example).Circuit.Components.OfType<Note>(), n => n.Text.Contains($"chip of {gates} gates"));
    }

    [Fact]
    public void InstructionsTakeAsManyStepsAsItSays()
    {
        Assert.Equal(8, Enumerable.Range(0, 256).Max(op => 1 + Microcode6502.Cycles(op).Count));
        Assert.All(Enumerable.Range(0, 256).Where(op => Microcode6502.Cycles(op).Count == 0), op => Assert.Equal(3, op & 7)); // these do nothing
    }

    [Fact]
    public void LoadsANumberInTheStepsItSays()
    {
        var machine = new Machine("Fibonacci", "A9 01", "A9 03");
        int Display(string label) => machine.Part<NumberDisplay>(label).RawValue;
        machine.Outputs(3, 500); // the third is 3
        for (int i = 0; !(Display("Step") == 1 && Display("Instruction") == 0xA5); i++)
        {
            Assert.True(i < 100);
            if (Display("Step") == 0) Assert.Equal((Display("Program"), Display("counter")), (Display("Address"), Display("bus")));
            machine.Clock();
        }
        Assert.Equal(0x00, Display("Data in"));
        Assert.Equal(0xFF, Display("Address"));
        machine.Clock();
        Assert.Equal((2, 0, 0, 3, 3), (Display("Step"), Display("Address"), Display("bus"), Display("Data in"), Display("Result")));
        machine.Clock();
        Assert.Equal((0, 3), (Display("Step"), Bench.Read(machine.Part<CustomChip>("A").Outputs)));
    }

    [Theory]
    [InlineData("Fibonacci", "A9 01", "A9 03", new[] { 0, 3, 3, 6, 9, 0x15, 0x24 })]
    [InlineData("Prime Numbers", "A9 02", "A9 07", new[] { 7, 0x11 })]
    public void ChangingTheProgramDoesWhatTheNotesSay(string example, string line, string change, int[] shown) =>
        Assert.Equal(shown, new Machine(example, line, change).Outputs(shown.Length, 2500));

    [Fact]
    public void DiceCanHaveNineSides()
    {
        var machine = new Machine("Dice", "A2 06", "A2 09");
        machine.Clock(20);
        var seen = new HashSet<int>();
        for (int i = 0; i < 60 && seen.Count < 9; i++)
        {
            machine.Press("Throw", 25 + 3 * i % 8);
            seen.Add(machine.Shown);
            machine.Clock(17);
        }
        Assert.Equal(Enumerable.Range(1, 9), seen.Order());
    }
}
