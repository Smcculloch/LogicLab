using System.Text.RegularExpressions;
using LogicLab.Core.Components;
using LogicLab.Core.Electronics;
using LogicLab.Core.Electronics.Computer;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Verilog;

namespace LogicLab.Core.Tests;

/// <summary>Circuits written as Verilog. With Icarus Verilog installed, what they do is compared with LogicLab itself.</summary>
public class VerilogTests
{
    private static Circuit Example(string name) => ExampleCircuits.All.Single(e => e.Name == name).Build();

    private static string Module(string text, string name) => Regex.Match(text, $@"module {name} \(.*?endmodule", RegexOptions.Singleline).Value;

    // ---- What it writes ---------------------------------------------------------------------

    [Fact]
    public void SwitchesBecomeInputsAndLightsOutputs()
    {
        var circuit = new Circuit();
        var a = circuit.Add(new ToggleSwitch { Label = "A", Y = 0 });
        var b = circuit.Add(new ToggleSwitch { Label = "B", Y = 50 });
        var gate = circuit.Add(new Gate(GateKind.Nand));
        var led = circuit.Add(new Led { Label = "Y" });
        circuit.Connect(a.Outputs[0], gate.Inputs[0]);
        circuit.Connect(b.Outputs[0], gate.Inputs[1]);
        circuit.Connect(gate.Outputs[0], led.Inputs[0]);
        var export = VerilogWriter.Export(circuit, "My gate");
        Assert.Equal("My_gate", export.TopModule);
        Assert.Equal((1L, 0L), (export.Gates, export.FlipFlops));
        Assert.Empty(export.Warnings);
        Assert.Equal("""
            // My gate, made with LogicLab.
            //
            // The whole circuit is the module My_gate. It has 1 gate and 0 flip-flops.

            `default_nettype none

            // My gate
            module My_gate (
              input  wire A,
              input  wire B,
              output wire Y
            );
              wire nand_1;

              assign nand_1 = ~(A & B);

              assign Y = nand_1;
            endmodule

            `default_nettype wire

            """.ReplaceLineEndings("\n"), export.Text);
    }

    [Fact]
    public void AnyLabelBecomesAUsableName()
    {
        var circuit = new Circuit();
        string[] labels = ["wire", "2nd", "A > B", "~CS", "é", "x y", "x_y", "D.0", "D.1", "rst_n", ""];
        double y = 0;
        foreach (string label in labels)
        {
            var from = circuit.Add(new ToggleSwitch { Label = label, Y = y += 50 });
            var to = circuit.Add(new Led { Label = label + "!", Y = y });
            circuit.Connect(from.Outputs[0], to.Inputs[0]);
        }
        var export = VerilogWriter.Export(circuit, "module");
        Assert.Equal("module_", export.TopModule);
        Assert.Equal(["wire_", "n2nd", "A_gt_B", "CS_n", "pin", "x_y", "x_y_2", "[1:0] D", "rst_n", "IN11"], export.Inputs);
        Assert.All(export.Outputs, o => Assert.Matches(@"^(\[\d+:0\] )?[A-Za-z][A-Za-z0-9_]*$", o));
        Assert.DoesNotMatch(@"[^\x00-\x7F]", Module(export.Text, "module_"));
    }

    [Fact]
    public void BreadboardsAndCircuitsWithoutOutputsAreRefused()
    {
        Assert.Contains("Breadboard", VerilogWriter.ProblemWith(Example("Chip: AND Gate")));
        Assert.Contains("Breadboard", VerilogWriter.ProblemWith(Example("LED and Resistor")));
        Assert.Contains("nothing to export", VerilogWriter.ProblemWith(new Circuit()));
        Assert.Null(VerilogWriter.ProblemWith(Example("Counter")));
    }

    [Fact]
    public void EveryReadyMadeChipCanBeWritten()
    {
        Assert.NotEmpty(Chips);
        Assert.All(Chips, id => Assert.NotNull(VerilogLibrary.For(ComponentRegistry.Create((string)id[0]))));
    }

    // ---- Flip-flops made of gates -----------------------------------------------------------

    [Fact]
    public void AFlipFlopOfNandGatesIsRecognised()
    {
        var export = VerilogWriter.Export(Example("8-Bit Processor: Fibonacci"), "Processor");
        string flipFlop = Module(export.Text, "Flip_Flop");
        Assert.Contains("always @(posedge CLK or posedge clear)", flipFlop);
        Assert.Contains("assign clear = CLR | ~rst_n".Replace("assign", "wire"), flipFlop);
        Assert.DoesNotContain("&", flipFlop);
        Assert.DoesNotContain(export.Warnings, w => w.Contains("loop"));
    }

    /// <summary>A flip-flop of two latches in a row, each of four NAND gates, with nothing to clear it; and one such latch.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void OtherWaysToMakeOneAreRecognisedToo(bool onlyLatch, bool fallingEdge)
    {
        var circuit = new Circuit();
        var d = circuit.Add(new ToggleSwitch { Label = "D", Y = 0 }).Outputs[0];
        var clock = circuit.Add(new ToggleSwitch { Label = "CLK", Y = 50 }).Outputs[0];
        Pin Gate(GateKind kind, params Pin[] from)
        {
            var gate = circuit.Add(new Gate(kind));
            for (int i = 0; i < from.Length; i++) circuit.Connect(from[i], gate.Inputs[i]);
            return gate.Outputs[0];
        }
        Pin Latch(Pin data, Pin enable)
        {
            Pin set = Gate(GateKind.Nand, data, enable), reset = Gate(GateKind.Nand, set, enable);
            Pin notQ = Gate(GateKind.Nand, reset), q = Gate(GateKind.Nand, set, notQ);
            circuit.Connect(q, notQ.Owner.Inputs[1]);
            return q;
        }
        Pin off = Gate(GateKind.Not, clock);
        Pin q = onlyLatch ? Latch(d, clock) : fallingEdge ? Latch(Latch(d, clock), off) : Latch(Latch(d, off), clock);
        circuit.Connect(q, circuit.Add(new Led { Label = "Q", Y = 0 }).Inputs[0]);
        circuit.Connect(Gate(GateKind.Not, q), circuit.Add(new Led { Label = "~Q", Y = 50 }).Inputs[0]);

        var export = VerilogWriter.Export(circuit, "Mine");
        Assert.Empty(export.Warnings);
        Assert.Equal((0L, 1L), (export.Gates, export.FlipFlops));
        Assert.Contains(onlyLatch ? "always @(*)" : fallingEdge ? "always @(negedge CLK" : "always @(posedge CLK", export.Text);
        Assert.Matches(@"assign Q = ~?value;\n  assign Q_n = ~?value;", export.Text);
    }

    /// <summary>Two NOR gates that are set and cleared by a 1, and two NAND gates that are by a 0.</summary>
    [Theory]
    [InlineData(GateKind.Nor)]
    [InlineData(GateKind.Nand)]
    public void ASetResetLatchIsRecognised(GateKind kind)
    {
        var export = VerilogWriter.Export(SetResetLatch(kind), "Latch");
        Assert.Empty(export.Warnings);
        Assert.Equal((0L, 1L), (export.Gates, export.FlipFlops));
        Assert.Contains("set & clear ? " + (kind == GateKind.Nor ? "1'b0" : "1'b1"), export.Text);
    }

    [IcarusTheory]
    [InlineData(GateKind.Nor)]
    [InlineData(GateKind.Nand)]
    public void ASetResetLatchDoesTheSame(GateKind kind) => VerilogSimulation.CompareAtRandom(SetResetLatch(kind), "Latch", 500);

    private static Circuit SetResetLatch(GateKind kind)
    {
        var circuit = new Circuit();
        Gate a = circuit.Add(new Gate(kind)), b = circuit.Add(new Gate(kind));
        circuit.Connect(circuit.Add(new ToggleSwitch { Label = "1", Y = 0 }).Outputs[0], a.Inputs[0]);
        circuit.Connect(circuit.Add(new ToggleSwitch { Label = "2", Y = 50 }).Outputs[0], b.Inputs[0]);
        circuit.Connect(a.Outputs[0], b.Inputs[1]);
        circuit.Connect(b.Outputs[0], a.Inputs[1]);
        circuit.Connect(a.Outputs[0], circuit.Add(new Led { Label = "Q", Y = 0 }).Inputs[0]);
        circuit.Connect(b.Outputs[0], circuit.Add(new Led { Label = "NQ", Y = 50 }).Inputs[0]);
        return circuit;
    }

    [Fact]
    public void ALoopThatIsNoFlipFlopGivesAWarning()
    {
        var export = VerilogWriter.Export(Example("Gates Tutorial: 9. Remembering"), "Lesson");
        Assert.Contains("loop", Assert.Single(export.Warnings));
        // A counter that feeds back into its own inputs is no such loop: its flip-flops are in between.
        Assert.Empty(VerilogWriter.Export(Example("3-bit Ripple Counter"), "Counter").Warnings);
        Assert.Empty(VerilogWriter.Export(Example("Accumulator"), "Accumulator").Warnings);
    }

    [Fact]
    public void The6502HasNoLoopsLeft()
    {
        var export = VerilogWriter.Export(ExampleCircuits.Processor6502().Inside, "CPU");
        Assert.Empty(export.Warnings);
        Assert.InRange(export.FlipFlops, 90, 200);
        Assert.Equal(["rst_n", "[7:0] D", "IRQ", "NMI", "RES", "CLK"], export.Inputs.Order(Comparer<string>.Create((a, b) => Rank(a) - Rank(b))));
        Assert.Contains("[15:0] AB", export.Outputs);

        static int Rank(string port) => Array.FindIndex(["rst_n", "D", "IRQ", "NMI", "RES", "CLK"], n => port.EndsWith(n, StringComparison.Ordinal));
    }

    // ---- What it does, in a Verilog simulator -----------------------------------------------

    public static TheoryData<string> ChipTypes => [.. Chips.Select(c => (string)c[0])];

    private static IEnumerable<object[]> Chips => ComponentRegistry.All
        .Where(i => i.Group == PaletteGroup.Chips && i.TypeId != CustomChip.TypeIdentifier).Select(i => new object[] { i.TypeId });

    [IcarusTheory]
    [MemberData(nameof(ChipTypes))]
    public void EachReadyMadeChipDoesTheSame(string type)
    {
        var circuit = new Circuit();
        var part = circuit.Add(ComponentRegistry.Create(type));
        if (part is Rom256x8 rom) rom.Contents = "12 34 00 FF 80: 55 AA FF: 81";
        foreach (var pin in part.Inputs) circuit.Connect(circuit.Add(new ToggleSwitch { Label = pin.Name, Y = pin.Index * 50 }).Outputs[0], pin);
        foreach (var pin in part.Outputs) circuit.Connect(pin, circuit.Add(new Led { Label = pin.Name.Replace("~Q", "NQ"), Y = pin.Index * 50 }).Inputs[0]);
        VerilogSimulation.CompareAtRandom(circuit, type, 4000);
    }

    [IcarusFact]
    public void TheComparisonNoticesADifference()
    {
        (string, string)[] steps = [("0", "1"), ("1", "0"), ("0", "x"), ("1", "1")];
        var problem = Assert.ThrowsAny<Exception>(() => VerilogSimulation.Compare("module inverter(input wire A, output wire Y); assign Y = ~A; endmodule", "inverter", ["A"], ["Y"], steps));
        Assert.Contains("step 3: with 1 it gives 0, not 1", problem.Message);
    }

    [IcarusFact]
    public void EveryKindOfGateDoesTheSame()
    {
        var circuit = new Circuit();
        var dip = circuit.Add(new DipSwitch { Label = "A" });
        circuit.SetProperty(dip, "Bits", "5");
        double y = 0;
        foreach (var kind in Enum.GetValues<GateKind>())
            foreach (int inputs in kind is GateKind.Buffer or GateKind.Not ? [1] : new[] { 2, 3, 5 })
            {
                var gate = circuit.Add(new Gate(kind));
                if (inputs > 2) circuit.SetProperty(gate, "Inputs", $"{inputs}");
                for (int i = 0; i < inputs - (inputs == 5 ? 1 : 0); i++) circuit.Connect(dip.Outputs[i], gate.Inputs[i]); // the fifth stays open
                if (inputs == 1) circuit.Connect(dip.Outputs[4], gate.Inputs[0]);
                circuit.Connect(gate.Outputs[0], circuit.Add(new Led { Label = $"{kind} {inputs} in", Y = y += 50 }).Inputs[0]);
            }
        VerilogSimulation.CompareAtRandom(circuit, "Gates", 500);
    }

    public static TheoryData<string> Exportable =>
        [.. ExampleCircuits.All.Where(e => e.Build() is var c && VerilogWriter.ProblemWith(c) is null && !e.Name.StartsWith("6502", StringComparison.Ordinal)
            && VerilogWriter.Export(c, "x").Warnings.All(w => !w.Contains("loop"))).Select(e => e.Name)];

    [IcarusTheory]
    [MemberData(nameof(Exportable))]
    public void EachExampleDoesTheSame(string example) =>
        VerilogSimulation.CompareAtRandom(Example(example), example, example.Contains("Processor") ? 400 : 1500);

    /// <summary>
    /// The 6502 made of gates, as Verilog, beside the model that the breadboard's 6502 uses: the same on the bus in every cycle,
    /// running on random bytes with interrupts thrown in. Resets are for the other test: the gates and the model show
    /// different addresses during one, which nothing looks at.
    /// </summary>
    [IcarusFact]
    public void The6502DoesTheSameInEveryCycle()
    {
        var export = VerilogWriter.Export(ExampleCircuits.Processor6502().Inside, "CPU");
        var model = new W65C02();
        var random = new Random(6502);
        var steps = new List<(string, string)>();
        byte data = 0;
        bool irq = false, nmi = false;
        var opcodes = new HashSet<byte>();

        string Ports(IEnumerable<string> ports, Func<string, int> value) => string.Concat(ports.Reverse().Select(p =>
            Convert.ToString(value(p[(p.IndexOf(' ') + 1)..]), 2).PadLeft(p.StartsWith('[') ? int.Parse(p[1..p.IndexOf(':')]) + 1 : 1, '0')));
        void Step(bool clock, bool compare)
        {
            var bus = model.Bus;
            steps.Add((Ports(export.Inputs.Skip(1), n => n switch { "D" => data, "IRQ" => irq ? 1 : 0, "NMI" => nmi ? 1 : 0, "RES" => 0, "CLK" => clock ? 1 : 0, _ => throw new ArgumentException(n) }),
                compare
                    ? string.Concat(export.Outputs.Reverse().Select(p => p.EndsWith("DO", StringComparison.Ordinal) && bus.IsRead ? "xxxxxxxx" : Ports([p], n => n switch
                    {
                        "AB" => bus.Address,
                        "DO" => bus.Data,
                        "WR" => bus.IsRead ? 0 : 1,
                        "SYNC" => bus.Sync ? 1 : 0,
                        "VP" => bus.VectorPull ? 1 : 0,
                        "ML" => bus.MemoryLock ? 1 : 0,
                        _ => throw new ArgumentException(n),
                    })))
                    : new string('x', export.Outputs.Sum(o => o.StartsWith('[') ? int.Parse(o[1..o.IndexOf(':')]) + 1 : 1))));
        }

        for (int cycle = 0; cycle < 30_000; cycle++)
        {
            data = (byte)random.Next(256);
            if (model.Bus.Sync && data == 0xDB) data = 0xEA; // STP would stop it for good
            if (model.Bus.Sync) opcodes.Add(data);
            if (random.Next(40) == 0) irq = !irq;
            if (random.Next(60) == 0) nmi = !nmi;
            (model.IrqLine, model.NmiLine) = (irq, nmi);
            Step(false, compare: false);
            Step(true, compare: false);
            model.Clock(data);
            Step(false, compare: cycle > 20);
        }
        Assert.Equal(255, opcodes.Count);
        VerilogSimulation.Compare(export.Text, export.TopModule, export.Inputs, export.Outputs, steps);
    }

    /// <summary>Beside the gates themselves, with every output the same at all times: inputs change at any moment, resets too.</summary>
    [IcarusFact]
    public void The6502DoesTheSameAsItsGates() => VerilogSimulation.CompareAtRandom(ExampleCircuits.Processor6502().Inside, "CPU", 3000);
}
