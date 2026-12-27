using System.Diagnostics;
using LogicLab.Core.Components;
using LogicLab.Core.Model;
using LogicLab.Core.Simulation;
using LogicLab.Core.Verilog;

namespace LogicLab.Core.Tests;

/// <summary>
/// A test that needs Icarus Verilog (iverilog and vvp), a free Verilog simulator: on the path, or in the folder that the
/// environment variable LOGICLAB_IVERILOG names. Without it the test is skipped. CI has it on Linux.
/// </summary>
public sealed class IcarusFactAttribute : FactAttribute
{
    public IcarusFactAttribute()
    {
        if (VerilogSimulation.Folder is null) Skip = "Icarus Verilog is not installed.";
    }
}

/// <inheritdoc cref="IcarusFactAttribute"/>
public sealed class IcarusTheoryAttribute : TheoryAttribute
{
    public IcarusTheoryAttribute()
    {
        if (VerilogSimulation.Folder is null) Skip = "Icarus Verilog is not installed.";
    }
}

/// <summary>Runs exported Verilog in Icarus Verilog and compares it with what LogicLab does.</summary>
internal static class VerilogSimulation
{
    /// <summary>Where Icarus Verilog is, or null.</summary>
    public static string? Folder { get; } = new[] { Environment.GetEnvironmentVariable("LOGICLAB_IVERILOG") ?? "" }
        .Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        .FirstOrDefault(d => d.Length > 0 && File.Exists(Path.Combine(d, OperatingSystem.IsWindows() ? "iverilog.exe" : "iverilog")));

    /// <summary>
    /// Sets the inputs step by step and compares the outputs after each. A step is a string of inputs and one of outputs,
    /// both as bits from the last pin to the first; an output bit "x" may be anything.
    /// </summary>
    public static void Compare(string verilog, string top, IReadOnlyList<string> inputs, IReadOnlyList<string> outputs, IReadOnlyList<(string Inputs, string Outputs)> steps)
    {
        static int Width(string port) => port.StartsWith('[') ? int.Parse(port[1..port.IndexOf(':')]) + 1 : 1;
        static string Name(string port) => port[(port.IndexOf(' ') + 1)..];
        string Slices(IEnumerable<string> ports, string bus)
        {
            int at = 0;
            return string.Join(", ", ports.Select(p =>
            {
                int low = at;
                at += Width(p);
                return $".{Name(p)}({bus}[{at - 1}:{low}])";
            }));
        }

        bool reset = inputs.Count > 0 && inputs[0] == "rst_n";
        var pins = reset ? inputs.Skip(1).ToList() : inputs;
        int inBits = Math.Max(1, pins.Sum(Width)), outBits = outputs.Sum(Width);
        var connections = new[] { reset ? ".rst_n(rst_n)" : "", Slices(pins, "in"), Slices(outputs, "out") }.Where(c => c.Length > 0);
        string bench = $$"""
            `timescale 1ns/1ns
            module testbench;
              reg rst_n = 1'b0;
              reg [{{inBits - 1}}:0] in = 0;
              wire [{{outBits - 1}}:0] out;
              reg [{{outBits - 1}}:0] matters, right;
              reg [{{inBits + 2 * outBits - 1}}:0] steps [0:{{steps.Count - 1}}];
              integer i;
              {{top}} dut ({{string.Join(", ", connections)}});
              initial begin
                $readmemb("steps.txt", steps);
                #10 rst_n = 1'b1;
                for (i = 0; i < {{steps.Count}}; i = i + 1) begin
                  #10 {in, matters, right} = steps[i];
                  #10 if (((out ^ right) & matters) !== 0) begin
                    $display("step %0d: with %b it gives %b, not %b (of which %b matters)", i, in, out, right, matters);
                    $finish(0);
                  end
                end
                $display("all the same");
                $finish(0);
              end
            endmodule
            """;

        string folder = Path.Combine(Path.GetTempPath(), "logiclab-tests", $"verilog-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "design.v"), verilog);
            File.WriteAllText(Path.Combine(folder, "bench.v"), bench);
            File.WriteAllLines(Path.Combine(folder, "steps.txt"), steps.Select(s => (s.Inputs.Length > 0 ? s.Inputs : "0") + s.Outputs.Replace('0', '1').Replace('x', '0') + s.Outputs.Replace('x', '0')));
            string problems = Run(folder, "iverilog", "-g2005", "-Wall", "-Wno-timescale", "-s", "testbench", "-o", "design.vvp", "design.v", "bench.v");
            Assert.True(problems.Length == 0, problems);
            string result = Run(folder, "vvp", "-n", "design.vvp").Trim();
            Assert.True(result.EndsWith("all the same", StringComparison.Ordinal), result);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static string Run(string folder, string tool, params string[] arguments)
    {
        var start = new ProcessStartInfo(Path.Combine(Folder!, tool), arguments) { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true };
        // A portable copy on Windows has its libraries in a folder beside bin.
        start.Environment["PATH"] = string.Join(Path.PathSeparator, Folder, Path.Combine(Folder!, "..", "lib"), Environment.GetEnvironmentVariable("PATH"));
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return output + errors.Result + (process.ExitCode == 0 ? "" : $" ({tool} ended with {process.ExitCode})");
    }

    /// <summary>Drives a circuit's switches, buttons and clocks at random, one at a time, and compares every output.</summary>
    public static VerilogExport CompareAtRandom(Circuit circuit, string name, int count, int seed = 1)
    {
        var export = VerilogWriter.Export(circuit, name);
        var chip = ChipDefinition.FromCircuit(circuit, new ChipIdentity(Guid.NewGuid(), name));
        Assert.Null(circuit.UseChips([chip]));
        var inside = new Circuit();
        Assert.Null(inside.UseChips(circuit.Chips.WithInner([chip.Id])));
        var part = inside.Add(new CustomChip(inside.Chips, chip.Id));
        var switches = part.Inputs.Select(p =>
        {
            var s = inside.Add(new ToggleSwitch());
            inside.Connect(s.Outputs[0], p);
            return s;
        }).ToList();
        var sim = new Simulator(inside);
        sim.Reset();

        var random = new Random(seed);
        var steps = new List<(string, string)>();
        int clock = Enumerable.Range(0, switches.Count).FirstOrDefault(i => part.Inputs[i].Name.StartsWith("CLK", StringComparison.OrdinalIgnoreCase) || part.Inputs[i].Name.StartsWith("Clock", StringComparison.Ordinal), -1);
        for (int n = 0; n < count; n++)
        {
            if (switches.Count > 0 && n > 0)
            {
                var flip = switches[clock >= 0 && random.Next(3) == 0 ? clock : random.Next(switches.Count)];
                flip.IsOn = !flip.IsOn;
                inside.MarkDirty(flip);
            }
            Assert.True(sim.Propagate());
            steps.Add((Bits(export.InputPins.Select(i => switches[i].IsOn)), Bits(export.OutputPins.Select(i => part.Outputs[i].Value))));
        }
        Compare(export.Text, export.TopModule, export.Inputs, export.Outputs, steps);
        return export;
    }

    public static string Bits(IEnumerable<bool> lowestFirst) => string.Concat(lowestFirst.Reverse().Select(b => b ? '1' : '0'));
}
