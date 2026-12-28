using System.Diagnostics;
using LogicLab.Core.Components;
using LogicLab.Core.Examples;
using LogicLab.Core.Logic;
using LogicLab.Core.Model;
using LogicLab.Core.Simulation;

namespace LogicLab.Core.Tests;

/// <summary>Truth tables of circuits, and circuits of truth tables.</summary>
public class TruthTableTests
{
    private static Circuit Example(string name)
    {
        var circuit = ExampleCircuits.All.Single(e => e.Name == name).Build();
        new Simulator(circuit).Settle();
        return circuit;
    }

    private static CircuitTable Of(Circuit circuit, params Component[] parts)
    {
        var (table, problem) = CircuitTable.Prepare(circuit, parts.Length == 0 ? null : parts)();
        Assert.Null(problem);
        return table!;
    }

    private static string? Problem(Circuit circuit, params Component[] parts)
    {
        var (table, problem) = CircuitTable.Prepare(circuit, parts.Length == 0 ? null : parts)();
        Assert.Null(table);
        return problem;
    }

    /// <summary>An output's column, top row first.</summary>
    private static string Column(TruthTable table, string output)
    {
        int o = table.Outputs.ToList().IndexOf(output);
        return string.Concat(Enumerable.Range(0, table.RowCount).Select(r => table[r, o] is { } level ? level ? "1" : "0" : "X"));
    }

    private static TruthTable Table(string inputs, params string[] columns)
    {
        var table = new TruthTable([.. inputs.Select(c => c.ToString())], [.. columns.Select((_, i) => $"Q{i}")]);
        for (int o = 0; o < columns.Length; o++)
            for (int row = 0; row < table.RowCount; row++) table[row, o] = columns[o][row] switch { '1' => true, '0' => false, _ => null };
        return table;
    }

    [Fact]
    public void AFullAdderCountsItsInputs()
    {
        var circuit = Example("Full Adder");
        var table = Of(circuit).Table;
        Assert.Equal(3, table.Inputs.Count);
        Assert.Equal(2, table.Outputs.Count);
        var columns = table.Outputs.Select(o => Column(table, o)).ToHashSet();
        Assert.Equal(["01101001", "00010111"], columns);
        Assert.StartsWith(string.Join("\t", table.Inputs.Concat(table.Outputs)) + "\n0\t0\t0\t0\t0\n", table.ToText());
    }

    [Fact]
    public void ACircuitWithMemoryHasNoTable()
    {
        Assert.Contains("remembers", Problem(Example("SR Latch (NOR gates)")));
        Assert.Contains("remembers", Problem(Example("Counter")));
        Assert.Contains("breadboard", Problem(Example("Kit Exercise 1")));
        Assert.Contains("switches", Problem(new Circuit()));
    }

    /// <summary>Making a table leaves the circuit as it was, and the row it is in can be found and set.</summary>
    [Fact]
    public void TheTableFollowsAndSetsTheSwitches()
    {
        var circuit = Example("Full Adder");
        var simulator = new Simulator(circuit);
        simulator.Settle();
        var table = Of(circuit);
        Assert.True(table.CanSet);
        for (int row = 0; row < 8; row++)
        {
            table.Set(circuit, row);
            simulator.Propagate();
            Assert.Equal(row, table.CurrentRow(circuit));
            for (int o = 0; o < 2; o++)
                Assert.Equal(table.Table[row, o], circuit.Components.OfType<Led>().Single(l => l.Label == table.Table.Outputs[o]).Inputs[0].Value);
        }
        circuit.Remove(circuit.Components.OfType<ToggleSwitch>().First());
        Assert.Null(table.CurrentRow(circuit));
    }

    [Fact]
    public void ASelectionHasATableOfItsOwn()
    {
        var circuit = Example("Full Adder");
        var or = circuit.Components.OfType<Gate>().Single(g => g.Kind == GateKind.Or);
        var one = Of(circuit, or);
        Assert.Equal(2, one.Table.Inputs.Count);
        Assert.Equal("0111", Column(one.Table, one.Table.Outputs[0]));
        Assert.False(one.CanSet); // gates drive it, not switches
        Assert.Equal(0, one.CurrentRow(circuit));

        // A chip on its own, with nothing wired to it. Numbers have their highest bit first.
        var bare = new Circuit();
        var adder = bare.Add(ComponentRegistry.All.Single(i => i.DisplayName == "Decoder 2:4").Create());
        var table = Of(bare, adder).Table;
        Assert.Equal(["A1", "A0", "EN"], table.Inputs);
        Assert.Equal(["Y3", "Y2", "Y1", "Y0"], table.Outputs);
        Assert.Equal("00000100", Column(table, "Y2"));

        var gate = bare.Add(new Gate(GateKind.Nand));
        Assert.Equal("1110", Column(Of(bare, gate).Table, "Y"));
        Assert.Equal(["A", "B"], Of(bare, gate).Table.Inputs);
    }

    [Fact]
    public void NumbersAreWrittenWithTheHighestBitFirst()
    {
        var circuit = new Circuit();
        var dip = circuit.Add(new DipSwitch { Label = "A" });
        var led = circuit.Add(new Led { Label = "Even", X = 300 });
        var not = circuit.Add(new Gate(GateKind.Not) { X = 100 });
        circuit.Connect(dip.Outputs[0], not.Inputs[0]);
        circuit.Connect(not.Outputs[0], led.Inputs[0]);
        var more = circuit.Add(new Led { Label = "Top", X = 300, Y = 200 });
        circuit.Connect(dip.Outputs[1], more.Inputs[0]);
        var table = Of(circuit);
        Assert.Equal(["A1", "A0"], table.Table.Inputs);
        Assert.Equal("1010", Column(table.Table, "Even"));
        Assert.Equal("0011", Column(table.Table, "Top")); // a light straight on a switch
        table.Set(circuit, 2);
        Assert.Equal(2, dip.Value);
    }

    [Theory]
    [InlineData("AB", "0001", "A AND B", 1)]
    [InlineData("AB", "0111", "A OR B", 1)]
    [InlineData("AB", "1110", "NOT (A AND B)", 1)]
    [InlineData("AB", "1000", "NOT (A OR B)", 1)]
    [InlineData("AB", "0110", "A XOR B", 1)]
    [InlineData("AB", "1001", "NOT (A XOR B)", 1)]
    [InlineData("AB", "0011", "A", 0)]
    [InlineData("AB", "1010", "NOT B", 1)]
    [InlineData("AB", "0000", "always 0", 0)]
    [InlineData("AB", "111X", "always 1", 0)]
    [InlineData("AB", "0XX1", "A", 0)]
    [InlineData("ABC", "00010111", "(A AND B) OR (A AND C) OR (B AND C)", 4)]
    [InlineData("ABC", "01101001", "A XOR B XOR C", 1)]
    [InlineData("SAB", "00110101", "(NOT S AND A) OR (S AND B)", 4)]
    public void FamiliarTablesGiveFamiliarGates(string inputs, string column, string formula, int gates)
    {
        var table = Table(inputs, column);
        Assert.Equal(formula, GateMaker.Formula(table, 0));
        Assert.Equal(gates, GateMaker.CountGates(GateMaker.Make(table)));
    }

    /// <summary>The table of the circuit is the table it was made from, wherever it matters.</summary>
    private static void Check(TruthTable table, bool onlyNand)
    {
        var circuit = GateMaker.Make(table, onlyNand);
        if (onlyNand) Assert.All(circuit.Components.OfType<Gate>(), g => Assert.Equal(GateKind.Nand, g.Kind));
        var parts = circuit.Components;
        for (int i = 0; i < parts.Count; i++)
            for (int j = i + 1; j < parts.Count; j++) Assert.False(parts[i].Bounds.Inflate(-1).Intersects(parts[j].Bounds.Inflate(-1)), $"{parts[i].Label} {parts[j].Label}");
        var simulator = new Simulator(circuit);
        Assert.True(simulator.Settle());
        var switches = table.Inputs.Select(n => parts.OfType<ToggleSwitch>().Single(s => s.Label == n)).ToList();
        var lights = table.Outputs.Select(n => parts.OfType<Led>().Single(l => l.Label == n)).ToList();
        for (int row = 0; row < table.RowCount; row++)
        {
            for (int i = 0; i < switches.Count; i++)
            {
                switches[i].IsOn = table.Input(row, i);
                circuit.MarkDirty(switches[i]);
            }
            Assert.True(simulator.Propagate());
            for (int o = 0; o < lights.Count; o++)
                if (table[row, o] is { } level && level != lights[o].Inputs[0].Value) Assert.Fail($"row {row}, {table.Outputs[o]}: {GateMaker.Formula(table, o)}");
        }
    }

    [Fact]
    public void EveryTableOfTwoAndThreeInputsWorks()
    {
        for (int bits = 0; bits < 16; bits++)
            foreach (bool nand in new[] { false, true })
                Check(Table("AB", Convert.ToString(bits, 2).PadLeft(4, '0')), nand);
        for (int bits = 0; bits < 256; bits++)
            foreach (bool nand in new[] { false, true })
                Check(Table("ABC", Convert.ToString(bits, 2).PadLeft(8, '0')), nand);
    }

    [Fact]
    public void LargeTablesWorkAndAreQuick()
    {
        var random = new Random(3);
        var slowest = TimeSpan.Zero;
        for (int round = 0; round < 24; round++)
        {
            int inputs = 4 + round % 3;
            string Column() => string.Concat(Enumerable.Range(0, 1 << inputs).Select(_ => "0011X"[random.Next(round % 2 == 0 ? 4 : 5)]));
            var table = Table("ABCDEF"[..inputs], [.. Enumerable.Range(0, 1 + round % 4).Select(_ => Column())]);
            var clock = Stopwatch.StartNew();
            GateMaker.Make(table);
            if (clock.Elapsed > slowest) slowest = clock.Elapsed;
            Check(table, round % 4 == 1);
        }
        Assert.True(slowest.TotalSeconds < 3, $"{slowest.TotalSeconds:0.0} s");
    }

    [Fact]
    public void OutputsShareTheirGates()
    {
        // A AND B is both an output of its own and a part of the other.
        var circuit = GateMaker.Make(Table("ABC", "00000011", "01010111"));
        Assert.Equal(2, GateMaker.CountGates(circuit));
    }

    [Fact]
    public void NamesMayComeAndGoWithoutLosingTheRest()
    {
        var table = Table("AB", "0001");
        var wider = table.With(["A", "B", "C"], ["Q0", "New"]);
        Assert.Equal("00000011", Column(wider, "Q0"));
        Assert.Equal("00000000", Column(wider, "New"));
        Assert.Equal("0001", Column(wider.With(["A", "B"], ["Q0"]), "Q0"));
        Assert.Equal("0001", Column(wider.With(["B", "A"], ["Q0"]), "Q0"));
    }
}
