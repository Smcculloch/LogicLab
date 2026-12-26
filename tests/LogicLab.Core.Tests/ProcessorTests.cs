using LogicLab.Core.Components;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;
using LogicLab.Core.Simulation;

namespace LogicLab.Core.Tests;

/// <summary>The 8-bit processor made of gates, checked against a model of what it should do.</summary>
public class ProcessorTests
{
    /// <summary>What the processor's notes promise, in a few lines of C#. One call is one instruction, two ticks.</summary>
    private sealed class Model(IReadOnlyList<byte> rom)
    {
        public int Pc, A, Out;
        public bool Carry;
        public byte[] Ram { get; } = new byte[256];

        public void Step()
        {
            int code = rom[Pc], operand = rom[(Pc + 1) & 255];
            int m = (code & 8) != 0 ? Ram[operand] : operand, a = A;
            Pc = (Pc + 2) & 255;
            if ((code & 0x20) != 0) Ram[operand] = (byte)a;
            if ((code & 0x40) != 0) Out = a;
            if ((code & 0x80) != 0)
            {
                bool holds = (code & 3) switch { 0 => true, 1 => a == 0, 2 => Carry, _ => a > 127 };
                if (holds != ((code & 4) != 0)) Pc = operand;
            }
            if ((code & 0x10) == 0) return;
            int sum = (code & 7) switch { 1 => a + m, 2 => a + (m ^ 255) + 1, 7 => a + m + (Carry ? 1 : 0), _ => -1 };
            A = (code & 7) switch { 0 => m, 3 => a & m, 4 => a | m, 5 => a ^ m, 6 => a >> 1, _ => sum & 255 };
            if (sum >= 0) Carry = sum > 255;
            else if ((code & 7) == 6) Carry = (a & 1) != 0;
        }
    }

    private sealed class Machine
    {
        public Machine(string example, string? program = null)
        {
            Circuit = ExampleCircuits.All.Single(e => e.Name == $"8-Bit Processor: {example}").Build();
            if (program is not null) Circuit.SetProperty(Circuit.Components.OfType<Rom256x8>().Single(), "Contents", program);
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
        public IReadOnlyList<byte> Rom => Circuit.Components.OfType<Rom256x8>().Single().Memory;
        public IReadOnlyList<byte> Ram => Circuit.Components.OfType<Ram256x8>().Single().Memory;

        private Component Part(string label) => Circuit.Components.Single(c => c.Label == label);
        public int Reads(string label) => Bench.Read(Part(label).Outputs);
        public int Shown => Circuit.Components.OfType<NumberDisplay>().Single().RawValue;

        public void Step()
        {
            Sim.StepClock();
            Sim.StepClock();
            Assert.False(Sim.IsUnstable);
        }

        public void Press(string label)
        {
            var button = (PushButton)Part(label);
            foreach (var kind in new[] { InteractionKind.Press, InteractionKind.Release })
            {
                button.Interact(kind, default);
                Circuit.MarkDirty(button);
                Sim.Propagate();
            }
        }

        public (int, int, int, bool) State => (Reads("Where in the program"), Reads("A"), Shown, Reads("Carry") != 0);
    }

    private static (int, int, int, bool) StateOf(Model m) => (m.Pc, m.A, m.Out, m.Carry);

    [Theory]
    [InlineData("Fibonacci", 300)]
    [InlineData("Multiply", 120)]
    [InlineData("Prime Numbers", 600)]
    public void RunsItsProgramAsTheModelDoes(string example, int instructions)
    {
        var machine = new Machine(example);
        var model = new Model(machine.Rom);
        for (int i = 0; i < instructions; i++)
        {
            Assert.Equal((i, StateOf(model)), (i, machine.State));
            machine.Step();
            model.Step();
        }
        Assert.Equal(model.Ram, machine.Ram);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void RunsAnyBytesAsTheModelDoes(int seed)
    {
        var random = new Random(seed);
        var machine = new Machine("Fibonacci");
        var rom = machine.Circuit.Components.OfType<Rom256x8>().Single();
        var model = new Model(rom.Memory);
        var done = new HashSet<int>();
        for (int program = 0; program < 30; program++)
        {
            // A new program while it runs: random ones soon get stuck in a loop.
            var bytes = new byte[256];
            random.NextBytes(bytes);
            for (int i = 0; i < 256; i += 2)
            {
                if (random.Next(8) == 0) continue; // any byte at all: several things at once
                bytes[i] = (byte)(random.Next(8) switch { 0 or 1 => 0x20, 2 => 0x80 | random.Next(8), 3 => 0x40, _ => 0x10 | random.Next(16) });
                if (bytes[i] < 0x80 && random.Next(2) == 0) bytes[i + 1] = (byte)random.Next(8); // few addresses, so data is read again
            }
            machine.Circuit.SetProperty(rom, "Contents", string.Join(' ', bytes.Select(x => x.ToString("X2"))));
            machine.Sim.Propagate();
            for (int i = 0; i < 20; i++)
            {
                done.Add(rom.Memory[model.Pc]);
                machine.Step();
                model.Step();
                Assert.Equal((program, i, StateOf(model)), (program, i, machine.State));
            }
        }
        Assert.Equal(model.Ram, machine.Ram);
        Assert.Superset(new HashSet<int>([.. Enumerable.Range(0x10, 16), 0x20, 0x40, .. Enumerable.Range(0x80, 8)]), done);
    }

    private static List<int> Outputs(Machine machine, int count, int limit)
    {
        var seen = new List<int>();
        var model = new Model(machine.Rom);
        for (int i = 0; i < limit && seen.Count < count; i++)
        {
            bool shows = (machine.Rom[model.Pc] & 0x40) != 0;
            machine.Step();
            model.Step();
            if (shows) seen.Add(machine.Shown);
        }
        return seen;
    }

    [Fact]
    public void CountsFibonacciNumbers() =>
        Assert.Equal([0, 1, 1, 2, 3, 5, 8, 13, 21, 34, 55, 89, 144, 233, 0, 1, 1], Outputs(new Machine("Fibonacci"), 17, 500));

    [Fact]
    public void Multiplies() => Assert.Equal([156], Outputs(new Machine("Multiply"), 1, 200));

    [Fact]
    public void FindsPrimes() => Assert.Equal([2, 3, 5, 7, 11, 13, 17], Outputs(new Machine("Prime Numbers"), 7, 2000));

    [Fact]
    public void ResetStartsAgain()
    {
        var machine = new Machine("Fibonacci");
        for (int i = 0; i < 25; i++) machine.Step();
        machine.Sim.StepClock(); // between the two ticks of an instruction
        machine.Press("Reset");
        Assert.Equal((0, 0, 0, false), machine.State);
        Assert.Equal([0, 1, 1, 2], Outputs(machine, 4, 100));

        for (int i = 0; i < 25; i++) machine.Step();
        machine.Sim.StepClock();
        machine.Sim.Reset();    // Simulation > Reset
        Assert.Equal((0, 0, 0, false), machine.State);
        Assert.Equal([0, 1, 1, 2], Outputs(machine, 4, 100));
    }

    [Fact]
    public void CarriesOnAfterSavingInTheMiddle()
    {
        var machine = new Machine("Multiply");
        for (int i = 0; i < 31; i++) machine.Step();
        machine.Sim.StepClock();
        string json = CircuitSerializer.ToJson(CircuitSerializer.ToDocument(machine.Circuit));
        var again = new Machine(CircuitSerializer.Load(CircuitSerializer.FromJson(json)).Circuit);
        Assert.Equal(json, CircuitSerializer.ToJson(CircuitSerializer.ToDocument(again.Circuit)));
        for (int i = 0; i < 80; i++)
        {
            machine.Step();
            again.Step();
            Assert.Equal(machine.State, again.State);
        }
    }

    // ---- What its notes say -----------------------------------------------------------------

    [Fact]
    public void ItHasAsManyGatesAsItSays()
    {
        var circuit = new Machine("Fibonacci").Circuit;
        int Gates(Circuit c) => c.Components.OfType<Gate>().Count() + c.Components.OfType<CustomChip>().Sum(x => Gates(x.Definition.ToCircuit(circuit.Chips)));
        Assert.Contains(circuit.Components.OfType<Note>(), n => n.Text.Contains($"built from {Gates(circuit)} gates"));
    }

    [Theory]
    [InlineData("Fibonacci", "10 01", "10 03", new[] { 0, 3, 3, 6, 9, 15, 24 })]
    [InlineData("Multiply", "10 0C", "10 07", new[] { 7 * 13 })]
    [InlineData("Multiply", "10 0D", "10 09", new[] { 12 * 9 })]
    [InlineData("Prime Numbers", "10 02", "10 64", new[] { 101 })]
    public void ChangingTheProgramDoesWhatTheNotesSay(string example, string line, string change, int[] shown)
    {
        string program = new Machine(example).Circuit.Components.OfType<Rom256x8>().Single().Contents;
        int at = program.IndexOf(line, StringComparison.Ordinal);
        Assert.True(at >= 0);
        var machine = new Machine(example, program[..at] + change + program[(at + line.Length)..]);
        Assert.Equal(shown, Outputs(machine, shown.Length, 2500));
    }

    [Fact]
    public void NotesCoverNothing()
    {
        foreach (var example in ExampleCircuits.All.Where(e => e.Category == ExampleCircuits.Processor))
        {
            var parts = example.Build().Components.ToList();
            foreach (var note in parts.OfType<Note>())
                foreach (var other in parts.Where(o => o != note))
                    Assert.False(note.Bounds.X < other.Bounds.Right && other.Bounds.X < note.Bounds.Right
                                 && note.Bounds.Y < other.Bounds.Bottom && other.Bounds.Y - 16 < note.Bounds.Bottom, $"{example.Name}: {note.Lines[0]} covers {(other as Note)?.Lines[0] ?? other.Label}");
        }
    }
}
