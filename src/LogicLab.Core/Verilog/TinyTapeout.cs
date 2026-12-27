using System.Globalization;
using System.Text;
using LogicLab.Core.Components;
using LogicLab.Core.Model;
using LogicLab.Core.Simulation;

namespace LogicLab.Core.Verilog;

/// <summary>What a circuit is on Tiny Tapeout's chip.</summary>
/// <param name="TopModule">The name of the module they need, with the user's name in it to make it the only one.</param>
/// <param name="Tiles">How much room to ask for, such as "1x2". An estimate.</param>
/// <param name="Pins">What is on each pin that is used: "ui[0]" and "D0".</param>
/// <param name="Files">The files by their path in the project, with / between folders.</param>
/// <param name="Notes">What to know about it, in words for the user.</param>
public sealed record TinyTapeoutProject(string TopModule, string Tiles, IReadOnlyList<(string Pin, string Signal)> Pins, IReadOnlyDictionary<string, string> Files, IReadOnlyList<string> Notes);

/// <summary>
/// Writes a circuit as a project for Tiny Tapeout, which puts many small designs together on one chip and has it made. Each
/// has the same pins: 8 inputs (ui), 8 outputs (uo), 8 that can be either (uio), a clock and a reset. The files take the
/// place of those in Tiny Tapeout's template for Verilog projects, whose own actions then make the layout and test it.
/// </summary>
public static class TinyTapeout
{
    private const int Pins = 8;

    /// <summary>How fast to ask for: easy for circuits like these, whose signals go through many gates between two ticks.</summary>
    private const int ClockHz = 10_000_000;

    /// <summary>The most ticks in the recorded test, which is also run on the finished layout, gate by gate.</summary>
    private const int TestTicks = 1000;

    // In square micrometres, for the 130 nm process of IHP. A tile is 202 by 155, of which half is a safe amount to fill.
    private const double GateArea = 6.5, FlipFlopArea = 49, ReadyMadeArea = 80, MemoryBitArea = 57, TileArea = 202 * 155 * 0.5;

    private static readonly (string Name, int Count)[] Tiles = [("1x1", 1), ("1x2", 2), ("2x2", 4), ("3x2", 6), ("4x2", 8), ("6x2", 12), ("8x2", 16)];

    /// <summary>Why a circuit does not fit on the pins, in words for the user, or null if it does.</summary>
    public static string? ProblemWith(VerilogExport export)
    {
        var (inputs, outputs) = Signals(export, out _);
        int shared = Math.Max(0, inputs.Count - Pins) + Math.Max(0, outputs.Count - Pins);
        return shared <= Pins
            ? null
            : $"A design for Tiny Tapeout has 8 inputs, 8 outputs and 8 pins that can be either, besides a clock. This circuit has {inputs.Count} inputs and {outputs.Count} outputs.";
    }

    /// <summary>One bit of a port, and the pin of the chip it is.</summary>
    private readonly record struct Signal(VerilogPort Port, int Index, int Pin);

    /// <summary>What goes on the pins, whole buses first so that they stay together. The clock has a pin of its own.</summary>
    private static (List<Signal> Inputs, List<Signal> Outputs) Signals(VerilogExport export, out VerilogPort? clock)
    {
        bool Named(VerilogPort port) => port.Name.ToUpperInvariant() is "CLK" or "CLOCK";
        var single = export.InputPorts.Where(p => !p.IsBus).ToList();
        var found = clock = single.Find(p => export.Chip.Components.Any(c => c.Id == export.Chip.Inputs[p.Pins[0]].Component && c.Type == ClockSource.TypeIdentifier)) ?? single.Find(Named);
        static List<Signal> Bits(IEnumerable<VerilogPort> ports) =>
            [.. ports.OrderByDescending(p => p.IsBus ? p.Pins.Length : 0).SelectMany(p => p.Pins.Select((pin, i) => new Signal(p, i, pin)))];
        return (Bits(export.InputPorts.Where(p => p != found)), Bits(export.OutputPorts));
    }

    /// <param name="export">The circuit. Check <see cref="ProblemWith"/> first.</param>
    /// <param name="chips">The chips it is made of.</param>
    /// <param name="user">The user's name on GitHub.</param>
    public static TinyTapeoutProject Make(VerilogExport export, ChipSet chips, string user, string author)
    {
        if (ProblemWith(export) is { } problem) throw new InvalidOperationException(problem);
        var (inputs, outputs) = Signals(export, out var clock);
        string top = $"tt_um_{Clean(user)}_{Clean(export.TopModule)}";

        // The first eight have pins of their own. The rest of the outputs start at uio[0], and the inputs end at uio[7].
        int extraOut = Math.Max(0, outputs.Count - Pins), extraIn = Math.Max(0, inputs.Count - Pins), firstIn = Pins - extraIn;
        string InputPin(int i) => i < Pins ? $"ui[{i}]" : $"uio[{firstIn + i - Pins}]";
        string OutputPin(int i) => i < Pins ? $"uo[{i}]" : $"uio[{i - Pins}]";
        var pins = new List<(string Pin, string Signal)>();
        for (int i = 0; i < inputs.Count; i++) pins.Add((InputPin(i), export.Chip.Inputs[inputs[i].Pin].Name));
        for (int i = 0; i < outputs.Count; i++) pins.Add((OutputPin(i), export.Chip.Outputs[outputs[i].Pin].Name));

        double area = export.Gates * GateArea + (export.FlipFlops * FlipFlopArea) + (export.ReadyMade * ReadyMadeArea) + (export.MemoryBits * MemoryBitArea);
        var size = Tiles.FirstOrDefault(t => t.Count * TileArea >= area, Tiles[^1]);
        var notes = new List<string>(export.Warnings);
        if (area > size.Count * TileArea) notes.Add("It is probably too big, even for the largest size there is.");

        var files = new Dictionary<string, string>
        {
            ["src/project.v"] = Wrapper(),
            ["info.yaml"] = Info(),
            ["docs/info.md"] = Document(),
            ["test/tb.v"] = TestBench(top),
            ["test/test.py"] = Test(),
        };
        return new(top, size.Name, pins, files.ToDictionary(f => f.Key, f => f.Value.ReplaceLineEndings("\n")), notes);

        string Wrapper()
        {
            var names = new VerilogWriter.Names();
            foreach (string taken in (string[])["ui_in", "uo_out", "uio_in", "uio_out", "uio_oe", "ena", "clk", "rst_n", "_unused", "design"]) names.Take(taken);
            VerilogBit Input(int i) => i < Pins ? new("ui_in", i, Pins) : new("uio_in", firstIn + i - Pins, Pins);

            var wires = export.OutputPorts.ToDictionary(p => p, p => p with { Name = names.Take(p.Name) });
            List<VerilogBit> bits = [.. outputs.Select(o => wires[o.Port].Bit(o.Index))];
            IEnumerable<VerilogBit> Eight(IEnumerable<VerilogBit> some) => some.Concat(Enumerable.Repeat(VerilogBit.Off, Pins)).Take(Pins);

            var connections = new List<string>();
            if (export.HasReset) connections.Add(".rst_n(rst_n)");
            if (clock is not null) connections.Add($".{clock.Name}(clk)");
            foreach (var port in export.InputPorts.Where(p => p != clock))
                connections.Add($".{port.Name}({VerilogBit.Join(port.Pins.Select(pin => Input(inputs.FindIndex(s => s.Pin == pin))))})");
            foreach (var port in export.OutputPorts) connections.Add($".{port.Name}({wires[port].Name})");

            var unused = new List<string> { "ena" };
            if (clock is null) unused.Add("clk");
            if (!export.HasReset) unused.Add("rst_n");
            if (inputs.Count < Pins) unused.Add(VerilogBit.Join(Enumerable.Range(inputs.Count, Pins - inputs.Count).Select(i => new VerilogBit("ui_in", i, Pins))));
            if (firstIn > 0) unused.Add(VerilogBit.Join(Enumerable.Range(0, firstIn).Select(i => new VerilogBit("uio_in", i, Pins))));

            // Their tools look for the word before the name anywhere, comments included, and stop if it is there twice.
            return $$"""
                {{Header("//")}}
                // First the pins that every Tiny Tapeout project has. The circuit itself is {{export.TopModule}}, below.

                `default_nettype none

                module {{top}} (
                  input  wire [7:0] ui_in,   // Dedicated inputs
                  output wire [7:0] uo_out,  // Dedicated outputs
                  input  wire [7:0] uio_in,  // The shared pins, as inputs
                  output wire [7:0] uio_out, // The shared pins, as outputs
                  output wire [7:0] uio_oe,  // Which of the shared pins are outputs
                  input  wire ena,           // Always 1 while the design has power
                  input  wire clk,
                  input  wire rst_n
                );
                {{string.Concat(wires.Values.Select(w => $"  wire {w.Declaration};\n"))}}
                  {{export.TopModule}} design_ ({{string.Join(", ", connections)}});

                  assign uo_out = {{VerilogBit.Join(Eight(bits.Take(Pins)))}};
                  assign uio_out = {{VerilogBit.Join(Eight(bits.Skip(Pins)))}};
                  assign uio_oe = 8'b{{Convert.ToString((1 << extraOut) - 1, 2).PadLeft(Pins, '0')}};

                  // Not used; saying so prevents warnings.
                  wire _unused = &{{{string.Join(", ", unused)}}, 1'b0};
                endmodule

                {{export.Text}}
                """;
        }

        string Header(string comment) => $"{comment} {VerilogWriter.OneLine(export.Chip.Name)}, for Tiny Tapeout. Made with LogicLab.";

        string Info()
        {
            string PinList(string group) => string.Concat(Enumerable.Range(0, Pins).Select(i =>
                $"  {group}[{i}]: {Quoted(pins.Find(p => p.Pin == $"{group}[{i}]").Signal ?? "")}\n"));
            string description = VerilogWriter.OneLine(export.Chip.Description);
            int end = description.IndexOf(". ", StringComparison.Ordinal);
            if (end >= 0) description = description[..end];
            return $"""
                {Header("#")}
                project:
                  title:        {Quoted(export.Chip.Name)}
                  author:       {Quoted(author)}
                  discord:      ""
                  description:  {Quoted(description.Length > 0 ? description.TrimEnd('.') : "A circuit of logic gates")}
                  language:     "Verilog"
                  clock_hz:     {(clock is null ? 0 : ClockHz)}

                  # An estimate. When the layout is made, its report says how full it is: it may fit in less, or need more.
                  # Valid values: 1x1, 1x2, 2x2, 3x2, 4x2, 6x2 or 8x2, and some more on some chips.
                  tiles: "{size.Name}"

                  top_module:  "{top}"

                  source_files:
                    - "project.v"

                pinout:
                  # Inputs
                {PinList("ui")}
                  # Outputs
                {PinList("uo")}
                  # Bidirectional pins
                {PinList("uio")}
                # Do not change!
                yaml_version: 6

                """;
        }

        string Document()
        {
            string Table(string group) => string.Concat(pins.Where(p => p.Pin.StartsWith(group + "[", StringComparison.Ordinal)).OrderBy(p => p.Pin, StringComparer.Ordinal)
                .Select(p => $"| {p.Pin} | {(group == "ui" || (group == "uio" && int.Parse(p.Pin[4..^1], CultureInfo.InvariantCulture) >= firstIn) ? "in" : "out")} | {Escaped(p.Signal)} |\n"));
            string description = VerilogWriter.OneLine(export.Chip.Description);
            return $"""
                ## How it works

                {(description.Length > 0 ? Escaped(description) : "A circuit of logic gates.")}

                It was drawn as gates in LogicLab, and has {VerilogWriter.Count(export.Gates, "gate")} and {VerilogWriter.Count(export.FlipFlops, "flip-flop")}.

                | Pin | | Signal |
                | --- | --- | --- |
                {Table("ui")}{Table("uo")}{Table("uio")}
                ## How to test

                {(clock is null ? "Set the inputs, and compare the outputs with those in LogicLab." : "Keep rst_n low for a moment, then give it a clock.")}
                test/test.py has inputs that were tried in LogicLab, and the outputs it gave.

                ## External hardware

                Whatever gives the inputs and shows the outputs in the table above.

                """;
        }

        string Test()
        {
            var steps = export.MemoryBits > 0 ? [] : Record(export, chips, inputs, outputs, clock);
            string rows = string.Concat(steps.Chunk(8).Select(row => $"    {string.Join(" ", row)}\n"));
            return $$""""
                {{Header("#")}}
                #
                # What LogicLab gave when the inputs were set at random. A step is three groups of four hexadecimal digits: the inputs
                # (uio and ui), the outputs (uio and uo) at the end of the first half of a clock tick, and those after the clock went on.
                {{(export.MemoryBits > 0 ? "# This circuit has RAM, which starts with anything at all in a real chip, so there is nothing to compare: write a test of your own.\n" : "")}}
                import cocotb
                from cocotb.triggers import Timer

                STEPS = """
                {{rows}}""".split()


                def outputs(dut):
                    return f"{int(dut.uio_out.value):02x}{int(dut.uo_out.value):02x}"


                @cocotb.test()
                async def test_project(dut):
                    dut.ena.value = 1
                    dut.clk.value = 0
                    dut.ui_in.value = 0
                    dut.uio_in.value = 0
                    dut.rst_n.value = 0
                    await Timer(1, unit="us")
                    dut.rst_n.value = 1
                    await Timer(1, unit="us")

                    for number, step in enumerate(STEPS):
                        inputs, low, high = step.split("-")
                        dut.uio_in.value = int(inputs[:2], 16)
                        dut.ui_in.value = int(inputs[2:], 16)
                        await Timer(1, unit="us")
                        assert outputs(dut) == low, f"step {number}, before the clock goes on"
                        dut.clk.value = 1
                        await Timer(1, unit="us")
                        assert outputs(dut) == high, f"step {number}, after the clock went on"
                        dut.clk.value = 0
                        await Timer(1, unit="us")

                """";
        }
    }

    private static string TestBench(string top) => $"""
        `default_nettype none
        `timescale 1ns / 1ps

        // The project with something on its pins, for test.py.
        module tb ();
          initial begin
            $dumpfile("tb.fst");
            $dumpvars(0, tb);
            #1;
          end

          reg clk;
          reg rst_n;
          reg ena;
          reg [7:0] ui_in;
          reg [7:0] uio_in;
          wire [7:0] uo_out;
          wire [7:0] uio_out;
          wire [7:0] uio_oe;

          {top} user_project (
            .ui_in(ui_in),
            .uo_out(uo_out),
            .uio_in(uio_in),
            .uio_out(uio_out),
            .uio_oe(uio_oe),
            .ena(ena),
            .clk(clk),
            .rst_n(rst_n)
          );
        endmodule

        """;

    /// <summary>
    /// Runs the circuit with random inputs. In each step either the buses get new numbers or one single input changes, never both:
    /// it may be a button that works as a clock, and what it takes must not change at the same moment.
    /// </summary>
    private static List<string> Record(VerilogExport export, ChipSet chips, List<Signal> inputs, List<Signal> outputs, VerilogPort? clock)
    {
        var circuit = new Circuit();
        circuit.UseChips([.. chips.WithInner(export.Chip.Uses), export.Chip]);
        var part = circuit.Add(new CustomChip(circuit.Chips, export.Chip.Id));
        List<ToggleSwitch> switches = [.. part.Inputs.Select(p =>
        {
            var s = circuit.Add(new ToggleSwitch());
            circuit.Connect(s.Outputs[0], p);
            return s;
        })];
        var sim = new Simulator(circuit);
        sim.Reset();
        void Set(int pin, bool on)
        {
            if (switches[pin].IsOn == on) return;
            switches[pin].IsOn = on;
            circuit.MarkDirty(switches[pin]);
        }
        string Hex(IEnumerable<bool> eights, int from) =>
            eights.Select((on, i) => on ? 1 << (i < Pins ? i : i + from) : 0).Sum().ToString("x4", CultureInfo.InvariantCulture);
        string Outputs()
        {
            sim.Propagate();
            return Hex(outputs.Select(o => part.Outputs[o.Pin].Value), 0);
        }

        var random = new Random(1);
        List<Signal> buses = [.. inputs.Where(i => i.Port.IsBus)], single = [.. inputs.Where(i => !i.Port.IsBus)];
        var steps = new List<string>();
        for (int step = 0; step < TestTicks && !sim.IsUnstable; step++)
        {
            if (single.Count > 0 && (buses.Count == 0 || random.Next(4) == 0))
            {
                int pin = single[random.Next(single.Count)].Pin;
                Set(pin, !switches[pin].IsOn);
            }
            else foreach (var signal in buses) Set(signal.Pin, random.Next(2) == 1);
            string levels = Hex(inputs.Select(i => switches[i.Pin].IsOn), Math.Max(0, 2 * Pins - inputs.Count)), low = Outputs();
            if (clock is not null) Set(clock.Pins[0], true);
            string high = Outputs();
            if (clock is not null) Set(clock.Pins[0], false);
            sim.Propagate();
            steps.Add($"{levels}-{low}-{high}");
        }
        return steps;
    }

    /// <summary>A name as part of the module's: small letters, digits and single underscores.</summary>
    private static string Clean(string name)
    {
        string clean = string.Join('_', new string([.. name.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : ' ')]).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return clean.Length > 0 ? clean : "project";
    }

    private static string Quoted(string text) => $"\"{VerilogWriter.OneLine(text).Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";

    /// <summary>User text in Markdown, where it may have signs that mean something.</summary>
    private static string Escaped(string text)
    {
        var escaped = new StringBuilder();
        foreach (char c in text)
        {
            if ("\\`*_{}[]<>#|~".Contains(c)) escaped.Append('\\');
            escaped.Append(c);
        }
        return escaped.ToString();
    }
}
