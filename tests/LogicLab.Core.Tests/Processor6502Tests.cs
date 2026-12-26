using LogicLab.Core.Components;
using LogicLab.Core.Electronics.Computer;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Simulation;

namespace LogicLab.Core.Tests;

/// <summary>The 6502 made of gates, beside the model that the breadboard's 6502 uses: the same on the bus in every cycle.</summary>
public class Processor6502Tests
{
    /// <summary>The inside of the processor's chip, with its switches and lights in place of pins.</summary>
    private sealed class Gates
    {
        private readonly Circuit circuit;
        private readonly Simulator sim;
        private readonly DipSwitch data;
        private readonly Dictionary<string, ToggleSwitch> switches;
        private readonly Dictionary<string, Led> lights;
        private readonly NumberDisplay dataOut;
        private readonly Pin[][] registers;
        private readonly CustomChip flags;

        public Gates()
        {
            circuit = ExampleCircuits.Processor6502().Inside;
            data = circuit.Components.OfType<DipSwitch>().Single();
            switches = circuit.Components.OfType<ToggleSwitch>().ToDictionary(s => s.Label);
            lights = circuit.Components.OfType<Led>().ToDictionary(l => l.Label);
            dataOut = circuit.Components.OfType<NumberDisplay>().Single();
            CustomChip Chip(string label) => circuit.Components.OfType<CustomChip>().Single(c => c.Label == label);
            registers = [.. new[] { "A", "X", "Y", "Top of the stack" }.Select(l => Chip(l).Outputs.ToArray())];
            flags = Chip("Flags");
            sim = new Simulator(circuit);
            Assert.True(sim.Settle());
        }

        public BusCycle Bus
        {
            get
            {
                int address = 0;
                for (int i = 0; i < 16; i++)
                    if (lights[$"AB{i}"].IsLit) address |= 1 << i;
                bool write = lights["WR"].IsLit;
                return new((ushort)address, !write, write ? (byte)dataOut.RawValue : (byte)0, lights["SYNC"].IsLit, lights["VP"].IsLit, lights["ML"].IsLit);
            }
        }

        /// <summary>A, X, Y, S and the flags N V D I Z C.</summary>
        public string Registers => string.Join(' ', registers.Select(r => Bench.Read(r).ToString("X2"))) + " "
            + string.Concat("NVDIZC".Select(f => flags.Outputs.Single(o => o.Name == f.ToString()).Value ? f : '-'));

        public void Clock(byte value, W65C02 lines)
        {
            if (data.Value != value)
            {
                data.Value = value;
                circuit.MarkDirty(data);
            }
            Set("IRQ", lines.IrqLine);
            Set("NMI", lines.NmiLine);
            Set("RES", lines.ResetLine);
            Assert.True(sim.Propagate());
            Set("CLK", true);
            Assert.True(sim.Propagate());
            Set("CLK", false);
            Assert.True(sim.Propagate());
        }

        private void Set(string name, bool on)
        {
            if (switches[name].IsOn == on) return;
            switches[name].IsOn = on;
            circuit.MarkDirty(switches[name]);
        }
    }

    private sealed class Pair
    {
        private readonly Queue<string> before = [];

        public W65C02 Model { get; } = new();
        public Gates Gates { get; } = new();

        private string ModelRegisters => $"{Model.A:X2} {Model.X:X2} {Model.Y:X2} {Model.S:X2} "
            + string.Concat("NVDIZC".Zip([7, 6, 3, 2, 1, 0], (f, bit) => (Model.P >> bit & 1) != 0 ? f : '-'));

        /// <summary>One cycle of both, with the byte the memory gives.</summary>
        public void Clock(byte data, bool same = true)
        {
            Model.Clock(data);
            Gates.Clock(data, Model);
            before.Enqueue($"{data:X2} gives {Model.Bus}");
            if (before.Count > 10) before.Dequeue();
            if (same) Compare();
        }

        public void Compare()
        {
            string model = Model.Bus.ToString(), gates = Gates.Bus.ToString();
            if (Model.Bus.Sync) (model, gates) = ($"{model} {ModelRegisters}", $"{gates} {Gates.Registers}");
            if (model != gates) Assert.Fail($"The model: {model}\nThe gates: {gates}\nBefore:\n{string.Join('\n', before)}");
        }

        /// <summary>One instruction, from a fetch to the next.</summary>
        public void Run(params byte[] bytes)
        {
            Assert.True(Model.Bus.Sync);
            int i = 0;
            do Clock(i < bytes.Length ? bytes[i++] : (byte)0);
            while (!Model.Bus.Sync);
        }

        public Pair Started()
        {
            for (int i = 0; i < 20 && !Model.Bus.Sync; i++) Clock(0x34);
            Assert.True(Model.Bus.Sync);
            return this;
        }
    }

    /// <summary>
    /// The two get the same bytes, whatever they ask for. The instructions come in a random order in which each has its turn,
    /// but for STP, and the rest is random too, so every way through an instruction comes by.
    /// </summary>
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void DoesWhatTheModelDoesInEveryCycle(int seed, bool interrupts)
    {
        var random = new Random(seed);
        var pair = new Pair();
        pair.Compare();
        var left = new List<byte>();
        var done = new HashSet<int>();
        for (int cycle = 0; cycle < 1200 || done.Count < 255; cycle++)
        {
            Assert.True(cycle < 20000, "It never got round to some instructions.");
            byte data = (byte)random.Next(256);
            if (pair.Model.Bus.Sync)
            {
                if (left.Count == 0) left.AddRange(Enumerable.Range(0, 256).Where(i => i != 0xDB).Select(i => (byte)i).OrderBy(_ => random.Next()));
                data = left[^1];
                left.RemoveAt(left.Count - 1);
            }
            if (interrupts)
            {
                pair.Model.IrqLine = random.Next(20) == 0;
                pair.Model.NmiLine = random.Next(30) == 0;
            }
            else pair.Model.IrqLine = pair.Model.IsWaiting; // so WAI ends
            pair.Clock(data);
            if (pair.Model.CurrentOpcode >= 0) done.Add(pair.Model.CurrentOpcode);
            else if (pair.Model.Bus.Sync) done.Add(data); // over in one cycle
            else if (data is 0xCB) done.Add(data);
        }
    }

    [Fact]
    public void AddsAndSubtractsInDecimalAsTheModelDoes()
    {
        var pair = new Pair().Started();
        var random = new Random(5);
        pair.Run(0xF8); // SED
        for (int i = 0; i < 120; i++)
        {
            pair.Run((byte)(random.Next(2) == 0 ? 0x18 : 0x38));       // CLC, SEC
            pair.Run(0xA9, (byte)random.Next(256));                    // LDA; not always a decimal number
            pair.Run((byte)(random.Next(2) == 0 ? 0x69 : 0xE9), (byte)random.Next(256)); // ADC, SBC
        }
    }

    [Fact]
    public void StopsUntilReset()
    {
        var pair = new Pair().Started();
        pair.Run(0xA9, 0x5A);
        for (int i = 0; i < 12; i++)
        {
            pair.Model.NmiLine = i == 6;
            pair.Clock(0xDB, same: false);
            Assert.True(i == 0 || pair.Model.IsStopped || i < 3);
            Assert.True(pair.Gates.Bus is { IsRead: true, Sync: false });
        }
        Reset(pair, 1);
        pair.Run(0xE8);
    }

    [Fact]
    public void CanBeResetAtAnyTime()
    {
        var pair = new Pair().Started();
        var random = new Random(6);
        for (int time = 0; time < 40; time++)
        {
            for (int i = random.Next(12); i > 0; i--) pair.Clock(pair.Model.Bus.Sync ? (byte)0x9D : (byte)random.Next(256)); // STA $xxxx,X
            Reset(pair, 1 + random.Next(4));
        }
    }

    /// <summary>What is on the address bus during a reset does not matter, nor S, but when it is over the same follows.</summary>
    private static void Reset(Pair pair, int cycles)
    {
        pair.Model.ResetLine = true;
        for (int i = 0; i < cycles; i++)
        {
            pair.Clock(0xEA, same: false);
            Assert.True(pair.Gates.Bus is { IsRead: true, Sync: false });
        }
        pair.Model.ResetLine = false;
        while (!pair.Model.Bus.Sync)
        {
            pair.Clock(0x12, same: false);
            Assert.True(pair.Gates.Bus.IsRead);
            Assert.Equal((pair.Model.Bus.Sync, pair.Model.Bus.VectorPull), (pair.Gates.Bus.Sync, pair.Gates.Bus.VectorPull));
            if (pair.Model.Bus.VectorPull) Assert.Equal(pair.Model.Bus, pair.Gates.Bus);
        }
        Assert.Equal(0x1212, pair.Gates.Bus.Address);
        pair.Run(0xA2, 0xFF); // LDX, TXS
        pair.Model.S = 0xFF;
        pair.Clock(0x9A, same: false);
        pair.Clock(0, same: false);
        pair.Compare();
    }
}
