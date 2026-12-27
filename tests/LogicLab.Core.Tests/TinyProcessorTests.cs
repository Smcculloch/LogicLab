using LogicLab.Core.Components;
using LogicLab.Core.Electronics.Computer;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Simulation;
using LogicLab.Core.Verilog;

namespace LogicLab.Core.Tests;

/// <summary>The 6502 that shares its pins out, seen from outside: only what is on them, as the board it is on would.</summary>
public class TinyProcessorTests
{
    private sealed class Board
    {
        private readonly Circuit circuit = ExampleCircuits.Tiny6502();
        private readonly Simulator sim;
        private readonly DipSwitch data;
        private readonly NumberDisplay output;
        private readonly Random random = new(7);

        public Board()
        {
            data = circuit.Components.OfType<DipSwitch>().Single();
            output = circuit.Components.OfType<NumberDisplay>().Single();
            sim = new Simulator(circuit);
            Assert.True(sim.Settle());
        }

        /// <summary>When the power comes on the first step has begun already, halfway through its first tick. It has nothing to say yet.</summary>
        public void FinishFirstStep()
        {
            for (int half = 0; half < 7; half++) Set("CLK", half % 2 == 0);
        }

        private int Out => output.RawValue;
        private bool On(string light) => circuit.Components.OfType<Led>().Single(l => l.Label == light).IsLit;

        public void Set(string name, bool on)
        {
            var part = circuit.Components.OfType<ToggleSwitch>().Single(s => s.Label == name);
            part.IsOn = on;
            circuit.MarkDirty(part);
            Assert.True(sim.Propagate());
        }

        private void Data(int value)
        {
            data.Value = value;
            circuit.MarkDirty(data);
            Assert.True(sim.Propagate());
        }

        /// <summary>
        /// The four ticks of a step, from just after the clock went on to just before it does so for the next, and the bus cycle
        /// they make. The byte is there only while the chip reads; at all other times D has anything at all.
        /// </summary>
        public BusCycle Step(byte byteIn)
        {
            var bytes = new int[8];
            bool reads = false, writes = false, sync = On("SYNC");
            for (int half = 0; half < 8; half++)
            {
                if (half > 0) Set("CLK", half % 2 == 0);
                if (half == 4) (reads, writes) = (On("READ"), !On("READ"));
                Data(reads ? byteIn : random.Next(256));
                bytes[half] = Out;
                Assert.Equal((half is 1 or 2, half is 3 or 4, writes && half is 5 or 6), (On("LO"), On("HI"), On("WRITE")));
                Assert.Equal((reads && half >= 4, half >= 4, sync), (On("READ"), On("PHI2"), On("SYNC")));
            }
            // Each byte is there for half a tick before it is taken.
            Assert.Equal((bytes[1], bytes[3]), (bytes[0], bytes[2]));
            if (writes) Assert.Equal((bytes[5], bytes[5], bytes[5]), (bytes[4], bytes[6], bytes[7]));
            else Assert.Equal([0, 0, 0, 0], bytes[4..]);
            Set("CLK", true);
            return new BusCycle((ushort)(bytes[3] << 8 | bytes[1]), reads, (byte)bytes[5], sync, false, false);
        }
    }

    [Fact]
    public void DoesWhatTheModelDoesInEveryStep()
    {
        var board = new Board();
        var model = new W65C02();
        var random = new Random(65);
        var opcodes = new HashSet<byte>();
        board.FinishFirstStep();
        model.Clock(0);
        for (int step = 0; step < 900; step++)
        {
            byte data = (byte)random.Next(256);
            if (model.Bus.Sync && data == 0xDB) data = 0xEA; // STP would stop it for good
            if (model.Bus.Sync) opcodes.Add(data);
            if (random.Next(20) == 0) board.Set("IRQ", model.IrqLine = !model.IrqLine);
            if (random.Next(30) == 0) board.Set("NMI", model.NmiLine = !model.NmiLine);
            Assert.Equal(model.Bus with { VectorPull = false, MemoryLock = false }, board.Step(data));
            model.Clock(data);
        }
        Assert.InRange(opcodes.Count, 120, 255);
    }

    [Fact]
    public void ItsComputerCountsFibonacciNumbers()
    {
        var circuit = ExampleCircuits.All.Single(e => e.Name == "6502 from Gates: Tiny Tapeout").Build();
        var sim = new Simulator(circuit);
        Assert.True(sim.Settle());
        int Holds(string label) => Bench.Read(circuit.Components.Single(c => c.Label == label).Outputs);
        var seen = new List<int>();
        for (int tick = 0; tick < 6000 && seen.Count < 9; tick++)
        {
            sim.StepClock();
            Assert.False(sim.IsUnstable);
            int shown = Holds("Address 0201") << 8 | Holds("Address 0200");
            if (seen.Count == 0 || seen[^1] != shown) seen.Add(shown);
        }
        Assert.Equal([0, 1, 2, 3, 5, 8, 0x13, 0x21, 0x34], seen);
    }

    [Fact]
    public void ItsPinsFitTinyTapeout()
    {
        var project = TinyTapeoutTests.Project(ExampleCircuits.Tiny6502(), "Tiny 6502");
        Assert.Equal("tt_um_someone_tiny_6502", project.TopModule);
        Assert.Empty(project.Notes);
        Assert.Equal("1x2", project.Tiles);
        var pins = project.Pins.ToDictionary(p => p.Pin, p => p.Signal);
        Assert.Equal(("D0", "D7", "OUT0", "OUT7"), (pins["ui[0]"], pins["ui[7]"], pins["uo[0]"], pins["uo[7]"]));
        Assert.Equal(["LO", "HI", "READ", "WRITE", "SYNC", "PHI2", "IRQ", "NMI"], Enumerable.Range(0, 8).Select(i => pins[$"uio[{i}]"]));
        Assert.Contains("assign uio_oe = 8'b00111111;", project.Files["src/project.v"]);
        Assert.Contains(".CLK(clk)", project.Files["src/project.v"]);
    }

    [IcarusFact]
    public void ItsProjectForTinyTapeoutDoesTheSame() => TinyTapeoutTests.CompareProject(TinyTapeoutTests.Project(ExampleCircuits.Tiny6502(), "Tiny 6502"));
}
