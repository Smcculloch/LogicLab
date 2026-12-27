using System.Globalization;
using System.Text.RegularExpressions;
using LogicLab.Core.Components;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Verilog;

namespace LogicLab.Core.Tests;

/// <summary>Circuits as projects for Tiny Tapeout.</summary>
public class TinyTapeoutTests
{
    internal static TinyTapeoutProject Project(Circuit circuit, string name, string user = "Someone") =>
        TinyTapeout.Make(VerilogWriter.Export(circuit, name), circuit.Chips, user, "Some One");

    private static Circuit Example(string name) => ExampleCircuits.All.Single(e => e.Name == name).Build();

    /// <summary>The steps in the project's own test: the inputs, and the outputs before and after the clock goes on.</summary>
    private static List<int[]> Steps(TinyTapeoutProject project) =>
        [.. Regex.Matches(project.Files["test/test.py"], "([0-9a-f]{4})-([0-9a-f]{4})-([0-9a-f]{4})")
            .Select(m => m.Groups.Values.Skip(1).Select(g => int.Parse(g.Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray())];

    /// <summary>Does in Icarus Verilog what test.py does.</summary>
    internal static void CompareProject(TinyTapeoutProject project)
    {
        static string Bits(int value) => Convert.ToString(value, 2).PadLeft(16, '0');
        var steps = new List<(string, string)>();
        int before = 0;
        foreach (var step in Steps(project))
        {
            steps.Add(("10" + Bits(before), new string('x', 16)));
            steps.Add(("10" + Bits(step[0]), Bits(step[1])));
            steps.Add(("11" + Bits(step[0]), Bits(step[2])));
            before = step[0];
        }
        Assert.Equal(3000, steps.Count);
        VerilogSimulation.Compare(project.Files["src/project.v"], project.TopModule, ["rst_n", "[7:0] ui_in", "[7:0] uio_in", "clk", "ena"], ["[7:0] uo_out", "[7:0] uio_out"], steps);
    }

    [Theory]
    [InlineData("4-bit Adder")]
    [InlineData("Counter")]
    [InlineData("Accumulator")]
    [InlineData("ALU Playground")]
    [InlineData("Gates Tutorial: 7. Choosing")]
    public void EveryPinHasItsSignal(string example)
    {
        var circuit = Example(example);
        var project = Project(circuit, example);
        var export = VerilogWriter.Export(circuit, example);
        Assert.Equal(project.Pins.Count, project.Pins.Select(p => p.Pin).Distinct().Count());
        int clocks = circuit.Components.OfType<ClockSource>().Count();
        Assert.Equal(export.InputPins.Count() + export.OutputPins.Count() - clocks, project.Pins.Count);
        foreach (var (pin, signal) in project.Pins) Assert.Contains($"  {pin}: \"{signal}\"\n", project.Files["info.yaml"]);
        Assert.Contains($"top_module:  \"{project.TopModule}\"", project.Files["info.yaml"]);
        Assert.Contains($"module {project.TopModule} (", project.Files["src/project.v"]);
        // How their tools find the top module (find_top_verilog in tt-support-tools): once, or they stop.
        Assert.Single(Regex.Matches(project.Files["src/project.v"], @"(?:^|\s)module\s+(\w+)"), m => m.Groups[1].Value == project.TopModule);
        Assert.Contains($"  {project.TopModule} user_project (", project.Files["test/tb.v"]);
        Assert.Matches("^tt_um_someone_[a-z0-9_]+$", project.TopModule);
        Assert.Contains(clocks > 0 ? "clock_hz:     10000000\n" : "clock_hz:     0\n", project.Files["info.yaml"]);
        Assert.True(Steps(project).Select(s => s[2]).Distinct().Count() > 3, "The recorded test tries next to nothing.");
    }

    [IcarusTheory]
    [InlineData("4-bit Adder")]
    [InlineData("Counter")]
    [InlineData("Accumulator")]
    [InlineData("ALU Playground")]
    [InlineData("Gates Tutorial: 7. Choosing")]
    public void TheProjectDoesTheSame(string example) => CompareProject(Project(Example(example), example));

    [Fact]
    public void TooManyPinsAreRefused()
    {
        var export = VerilogWriter.Export(ExampleCircuits.Processor6502().Inside, "6502");
        Assert.Contains("11 inputs and 28 outputs", TinyTapeout.ProblemWith(export));
        Assert.Throws<InvalidOperationException>(() => TinyTapeout.Make(export, ChipSet.Empty, "a", "b"));
    }

    [Fact]
    public void RamIsNotComparedAndNeedsRoom()
    {
        var project = Project(Example("8-Bit Processor: Fibonacci"), "Processor");
        Assert.Empty(Steps(project));
        Assert.Contains("write a test of your own", project.Files["test/test.py"]);
        Assert.Contains(project.Notes, n => n.Contains("bits of RAM"));
        Assert.Equal("4x2", project.Tiles);
    }

    [Fact]
    public void AnyNameIsWrittenSafely()
    {
        var circuit = new Circuit();
        var a = circuit.Add(new ToggleSwitch { Label = "say \"hi\" \\ | x" });
        circuit.Connect(a.Outputs[0], circuit.Add(new Led { Label = "clk" }).Inputs[0]);
        var project = Project(circuit, "My \"best\"\nchip: #1", "St. O'Someone");
        Assert.Equal("tt_um_st_o_someone_my_best_chip_1", project.TopModule);
        Assert.Contains("title:        \"My \\\"best\\\" chip: #1\"", project.Files["info.yaml"]);
        Assert.Contains("ui[0]: \"say \\\"hi\\\" \\\\ | x\"", project.Files["info.yaml"]);
        Assert.Contains("wire clk_2;", project.Files["src/project.v"]); // clk is the clock of the project
    }
}
