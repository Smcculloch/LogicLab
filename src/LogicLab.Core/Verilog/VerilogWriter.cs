using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using LogicLab.Core.Components;
using LogicLab.Core.Model;

namespace LogicLab.Core.Verilog;

/// <summary>A circuit in Verilog, and what there is to say about it.</summary>
/// <param name="Text">The file.</param>
/// <param name="TopModule">The name of the module that is the whole circuit.</param>
/// <param name="Inputs">Its inputs as Verilog writes them, such as "[3:0] A".</param>
/// <param name="Outputs">Its outputs.</param>
/// <param name="Gates">How many gates it has, all the way down, not counting those of flip-flops.</param>
/// <param name="FlipFlops">How many flip-flops and latches, with those in ready-made chips.</param>
/// <param name="ReadyMade">How many ready-made chips.</param>
/// <param name="Warnings">What may go wrong with it on a real chip, in words for the user.</param>
public sealed record VerilogExport(string Text, string TopModule, IReadOnlyList<string> Inputs, IReadOnlyList<string> Outputs, long Gates, long FlipFlops, long ReadyMade, IReadOnlyList<string> Warnings)
{
    /// <summary>The circuit as a chip.</summary>
    internal ChipDefinition Chip { get; init; } = null!;

    /// <summary>The inputs, without the reset that was added.</summary>
    internal IReadOnlyList<VerilogPort> InputPorts { get; init; } = [];

    internal IReadOnlyList<VerilogPort> OutputPorts { get; init; } = [];

    /// <summary>Whether it has the input rst_n, which the circuit does not.</summary>
    internal bool HasReset { get; init; }

    /// <summary>How many bits of RAM it has.</summary>
    internal long MemoryBits { get; init; }

    /// <summary>Which pin of the chip each bit of the inputs is, port by port and lowest bit first.</summary>
    internal IEnumerable<int> InputPins => InputPorts.SelectMany(p => p.Pins);

    /// <summary>The same for the outputs.</summary>
    internal IEnumerable<int> OutputPins => OutputPorts.SelectMany(p => p.Pins);
}

/// <summary>A port of a module: one pin, or a bus of pins named Q0, Q1 and so on.</summary>
internal sealed record VerilogPort(string Name, bool IsBus, int[] Pins)
{
    public string Declaration => IsBus ? $"[{Pins.Length - 1}:0] {Name}" : Name;

    public VerilogBit Bit(int i) => new(Name, IsBus ? i : -1, Pins.Length);
}

/// <summary>One bit: of a wire or bus, or a fixed level.</summary>
internal readonly record struct VerilogBit(string Name, int Index, int Width)
{
    public static readonly VerilogBit Off = new("0", -1, 0), On = new("1", -1, 0);
    public bool IsLevel => Width == 0;
    public override string ToString() => IsLevel ? $"1'b{Name}" : Index < 0 ? Name : $"{Name}[{Index}]";

    /// <summary>Bits side by side, given lowest first. Neighbours from the same bus are written as one.</summary>
    public static string Join(IEnumerable<VerilogBit> lowestFirst)
    {
        var all = lowestFirst.Reverse().ToList();
        var pieces = new List<string>();
        for (int i = 0; i < all.Count;)
        {
            int start = i++;
            var first = all[start];
            if (first.IsLevel)
            {
                while (i < all.Count && all[i].IsLevel) i++;
                pieces.Add($"{i - start}'b{string.Concat(all[start..i].Select(b => b.Name))}");
                continue;
            }
            while (first.Index >= 0 && i < all.Count && all[i].Name == first.Name && all[i].Index == first.Index - (i - start)) i++;
            pieces.Add(i - start == 1 ? first.ToString() : i - start == first.Width ? first.Name : $"{first.Name}[{first.Index}:{first.Index - (i - start) + 1}]");
        }
        return pieces.Count == 1 ? pieces[0] : $"{{{string.Join(", ", pieces)}}}";
    }
}

/// <summary>
/// Writes a circuit of gates and chips as Verilog, the language that FPGAs and chip factories take. As when it becomes a
/// chip, its switches, buttons and clocks are the inputs, and its LEDs and displays the outputs. Every user-made chip is a
/// module, and the ready-made ones come from <see cref="VerilogLibrary"/>.
/// </summary>
public sealed partial class VerilogWriter
{
    private const string Reset = "rst_n";

    /// <summary>Why a circuit cannot be written as Verilog, in words for the user, or null if it can.</summary>
    public static string? ProblemWith(Circuit circuit)
    {
        if (circuit.Style == CircuitStyle.Breadboard || circuit.Components.Any(c => c.Terminals.Count > 0))
            return "Verilog describes logic: gates and chips that are on or off. Breadboard parts work with voltages, so they cannot be in it.";
        return ChipDefinition.ProblemWith(circuit) is null
            ? null
            : "There is nothing to export yet. Wire an LED or a display to whatever should come out of the circuit, and a switch, button or " +
              "clock to whatever goes in. Their labels become the names of the pins.";
    }

    /// <summary>Writes a circuit. Check <see cref="ProblemWith"/> first.</summary>
    public static VerilogExport Export(Circuit circuit, string name)
    {
        if (ProblemWith(circuit) is { } problem) throw new InvalidOperationException(problem);
        var identity = circuit.Chip ?? new ChipIdentity(Guid.NewGuid(), name);
        return new VerilogWriter(circuit.Chips).Write(ChipDefinition.FromCircuit(circuit, identity));
    }

    // ---- Ports and names --------------------------------------------------------------------

    internal sealed class Names
    {
        private readonly HashSet<string> taken = [];

        /// <summary>A name that Verilog accepts and that is not used yet.</summary>
        public string Take(string wanted, string otherwise = "part")
        {
            string clean = wanted.Trim().Replace(">", "_gt_").Replace("<", "_lt_").Replace("=", "_eq_");
            if (clean.StartsWith('~')) clean = clean[1..] + "_n";
            if (clean.StartsWith('!')) clean = "not_" + clean[1..];
            clean = Unusable().Replace(clean, "_").Trim('_');
            clean = Repeated().Replace(clean, "_");
            if (clean.Length == 0) clean = otherwise;
            if (char.IsDigit(clean[0])) clean = "n" + clean;
            if (Keywords.Contains(clean)) clean += "_";
            string name = clean;
            for (int n = 2; !taken.Add(name); n++) name = $"{clean}_{n}";
            return name;
        }

        /// <summary>The next of a series: and_1, and_2.</summary>
        public string Next(string series)
        {
            int n = 1;
            while (taken.Contains($"{series}_{n}")) n++;
            return Take($"{series}_{n}");
        }
    }

    [GeneratedRegex("[^A-Za-z0-9_]")]
    private static partial Regex Unusable();

    [GeneratedRegex("__+")]
    private static partial Regex Repeated();

    [GeneratedRegex(@"^(.+?)\.?(0|[1-9]\d*)$")]
    private static partial Regex Numbered();

    /// <summary>The words Verilog and SystemVerilog keep for themselves, as far as anyone might name a pin or a chip so.</summary>
    private static readonly HashSet<string> Keywords =
    [
        "always", "and", "assert", "assign", "assume", "automatic", "begin", "bind", "bit", "break", "buf", "byte", "case", "casex", "casez", "cell",
        "chandle", "checker", "class", "clocking", "cmos", "config", "const", "context", "continue", "cover", "cross", "deassign", "default", "design",
        "disable", "dist", "do", "edge", "else", "end", "endcase", "endmodule", "enum", "event", "expect", "export", "extends", "extern", "final",
        "first_match", "for", "force", "foreach", "forever", "fork", "function", "generate", "genvar", "global", "highz0", "highz1", "if", "iff", "import",
        "include", "initial", "inout", "input", "inside", "instance", "int", "integer", "interface", "join", "large", "let", "liblist", "library", "local",
        "localparam", "logic", "longint", "medium", "modport", "module", "nand", "negedge", "new", "nmos", "nor", "not", "null", "or", "output", "package",
        "packed", "parameter", "pmos", "posedge", "primitive", "priority", "program", "property", "protected", "pull0", "pull1", "pulldown", "pullup",
        "pure", "rand", "real", "ref", "reg", "release", "repeat", "restrict", "return", "scalared", "sequence", "shortint", "shortreal", "signed", "small",
        "solve", "specify", "static", "string", "strong", "strong0", "strong1", "struct", "super", "supply0", "supply1", "table", "tagged", "task", "this",
        "throughout", "time", "timeprecision", "timeunit", "tran", "tri", "tri0", "tri1", "triand", "trior", "trireg", "type", "typedef", "union", "unique",
        "unsigned", "until", "use", "uwire", "var", "vectored", "virtual", "void", "wait", "wand", "weak", "while", "wildcard", "wire", "with", "within",
        "wor", "xnor", "xor",
    ];

    /// <summary>Pins as ports. Those numbered from 0 without a gap become a bus.</summary>
    private static List<VerilogPort> PortsOf(IReadOnlyList<string> pins, Names names)
    {
        var numbered = pins.Select((name, pin) => (Match: Numbered().Match(name), Pin: pin)).Where(p => p.Match.Success)
            .Select(p => (Base: p.Match.Groups[1].Value, Number: p.Match.Groups[2].Value.Length < 5 ? int.Parse(p.Match.Groups[2].Value, CultureInfo.InvariantCulture) : -1, p.Pin))
            .GroupBy(p => p.Base)
            .Select(g => (Name: g.Key, Pins: g.OrderBy(p => p.Number).ToList()))
            .Where(g => g.Pins.Count > 1 && g.Pins.Select(p => p.Number).SequenceEqual(Enumerable.Range(0, g.Pins.Count)))
            .ToList();
        var ports = new List<VerilogPort>();
        for (int pin = 0; pin < pins.Count; pin++)
        {
            if (numbered.FirstOrDefault(g => g.Pins.Any(p => p.Pin == pin)) is not { Pins: { } bus } group) ports.Add(new(names.Take(pins[pin], "pin"), false, [pin]));
            else if (bus.Min(p => p.Pin) == pin) ports.Add(new(names.Take(group.Name, "bus"), true, [.. bus.Select(p => p.Pin)]));
        }
        return ports;
    }

    // ---- Modules ----------------------------------------------------------------------------

    /// <summary>A module that is written, or about to be.</summary>
    private sealed class Module(string name, string title, IReadOnlyList<string> inputs, IReadOnlyList<string> outputs, bool hasMemory)
    {
        public string Name { get; } = name;
        public string Title { get; } = title;
        public Names Names { get; } = new();
        public List<VerilogPort> Inputs { get; private set; } = [];
        public List<VerilogPort> Outputs { get; private set; } = [];
        public string? ResetPort { get; private set; }
        public string Body { get; set; } = "";
        public long Gates { get; set; }
        public long FlipFlops { get; set; }
        public long ReadyMade { get; set; }

        /// <summary>Whether an output follows an input at once, by pin.</summary>
        public Func<int, int, bool> Through { get; set; } = (_, _) => true;

        public Module Named()
        {
            if (hasMemory) ResetPort = Names.Take(Reset);
            Inputs = PortsOf(inputs, Names);
            Outputs = PortsOf(outputs, Names);
            return this;
        }

        public string Text()
        {
            var ports = Inputs.Select(p => "input  wire " + p.Declaration).Concat(Outputs.Select(p => "output wire " + p.Declaration));
            if (ResetPort is not null) ports = ports.Prepend("input  wire " + ResetPort);
            return $"{Title}module {Name} (\n  {string.Join(",\n  ", ports)}\n);\n{Body.TrimEnd()}\nendmodule\n";
        }
    }

    private readonly ChipSet chips;
    private readonly Names moduleNames = new();
    private readonly Dictionary<Guid, Module> made = [];
    private readonly Dictionary<string, Module> library = [];
    private readonly Dictionary<Guid, StorageBit?> storage = [];
    private readonly List<Module> modules = [];
    private readonly SortedSet<string> looped = new(StringComparer.Ordinal);
    private long memoryBits;

    private VerilogWriter(ChipSet chips) => this.chips = chips;

    private VerilogExport Write(ChipDefinition top)
    {
        var main = ModuleOf(top);
        var warnings = new List<string>();
        if (looped.Count > 0)
            warnings.Add($"Gates are wired in a loop in {string.Join(", ", looped.Select(n => $"\"{n}\""))}. A simulator can run that, but the tools that make real chips " +
                         "cannot rely on it. If it is a latch or flip-flop, make a chip of just those gates, or use a ready-made one: those are recognised.");
        if (memoryBits > 0)
            warnings.Add($"It has {memoryBits.ToString("N0", CultureInfo.InvariantCulture)} bits of RAM. Many FPGAs have memory for that. Otherwise, as on a small chip of your own, each bit takes the room of several gates.");

        var text = new StringBuilder();
        text.Append($"// {OneLine(top.Name)}, made with LogicLab.\n//\n");
        text.Append($"// The whole circuit is the module {main.Name}. It has {Count(main.Gates, "gate")} and {Count(main.FlipFlops, "flip-flop")}.\n");
        if (main.ResetPort is not null)
            text.Append($"// {main.ResetPort} is for when the power comes on: keep it low for a moment, and all flip-flops start as they do in\n// LogicLab. After that it stays high.\n");
        text.Append("\n`default_nettype none\n");
        foreach (var module in Enumerable.Reverse(modules)) text.Append('\n').Append(module.Text());
        text.Append("\n`default_nettype wire\n");

        List<string> inputs = [.. main.Inputs.Select(p => p.Declaration)];
        if (main.ResetPort is not null) inputs.Insert(0, main.ResetPort);
        return new(text.ToString().ReplaceLineEndings("\n"), main.Name, inputs, [.. main.Outputs.Select(p => p.Declaration)], main.Gates, main.FlipFlops, main.ReadyMade, warnings)
        {
            Chip = top,
            InputPorts = main.Inputs,
            OutputPorts = main.Outputs,
            HasReset = main.ResetPort is not null,
            MemoryBits = memoryBits,
        };
    }

    internal static string Count(long n, string thing) => $"{n.ToString("N0", CultureInfo.InvariantCulture)} {thing}{(n == 1 ? "" : "s")}";

    /// <summary>User text in a comment: a line break in it would end the comment.</summary>
    internal static string OneLine(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private Module ModuleOf(ChipDefinition chip)
    {
        if (made.TryGetValue(chip.Id, out var known)) return known;
        string name = moduleNames.Take(chip.Name, "circuit");
        string title = chip.Description.Length > 0 ? $"// {OneLine(chip.Name)}: {OneLine(chip.Description)}\n" : $"// {OneLine(chip.Name)}\n";
        string[] inputs = [.. chip.InputNames], outputs = [.. chip.OutputNames];

        if (StorageIn(chip) is { } bit)
        {
            var memory = new Module(name, title, inputs, outputs, hasMemory: true).Named();
            memory.Body = StorageBody(memory, bit);
            memory.FlipFlops = 1;
            memory.Through = (_, _) => bit.IsLatch;
            modules.Add(memory);
            return made[chip.Id] = memory;
        }

        var module = new Module(name, title, inputs, outputs, HasMemory(chip)).Named();
        new Contents(this, module, chip).Write();
        modules.Add(module); // after the modules it uses
        return made[chip.Id] = module;
    }

    private Module ModuleOf(Component part)
    {
        if (part is CustomChip custom) return ModuleOf(custom.Definition);
        var entry = VerilogLibrary.For(part) ?? throw new InvalidOperationException($"There is no Verilog for {part.TypeId}.");
        string key = entry.Name + entry.Body;
        if (library.TryGetValue(key, out var known)) return known;
        string title = $"// {ComponentRegistry.Find(part.TypeId)!.DisplayName}, one of LogicLab's ready-made chips.\n";
        var module = new Module(moduleNames.Take(entry.Name), title, [.. part.Inputs.Select(p => p.Name)], [.. part.Outputs.Select(p => p.Name)], entry.Bits > 0).Named();
        module.Body = entry.Body;
        module.FlipFlops = entry.Bits;
        module.ReadyMade = 1;
        if (entry.Through is not null) module.Through = entry.Through;
        modules.Add(module);
        return library[key] = module;
    }

    /// <summary>Whether a chip needs to be told when the power comes on.</summary>
    private bool HasMemory(ChipDefinition chip) =>
        StorageIn(chip) is not null
        || chip.Components.Any(c => c.Chip is { } id ? HasMemory(chips.Find(id)!) : VerilogLibrary.For(ComponentRegistry.Create(c.Type)) is { Bits: > 0 });

    private StorageBit? StorageIn(ChipDefinition chip)
    {
        if (storage.TryGetValue(chip.Id, out var known)) return known;
        // The circuit being exported is no chip in the set, and only a chip with a loop of its own can be a flip-flop.
        return storage[chip.Id] = ChipSet.Merge([chip], chips.All) is ({ } set, null) && HasOwnLoop(chip) ? StorageFinder.Find(set, chip) : null;
    }

    /// <summary>Whether its parts, taken as black boxes, are wired in a ring.</summary>
    private static bool HasOwnLoop(ChipDefinition chip)
    {
        var from = chip.Wires.ToLookup(w => w.To, w => w.From);
        var state = new Dictionary<Guid, bool>(); // false while it is being looked at, true when done
        bool Rings(Guid part)
        {
            if (state.TryGetValue(part, out bool done)) return !done;
            state[part] = false;
            bool found = from[part].Any(Rings);
            state[part] = true;
            return found;
        }
        return chip.Components.Any(c => Rings(c.Id));
    }

    private static string StorageBody(Module module, StorageBit bit)
    {
        string Pin(int input) => module.Inputs.Select(p => Array.IndexOf(p.Pins, input) is var i and >= 0 ? p.Bit(i).ToString() : null).First(n => n is not null)!;
        string When(int input, bool active) => (active ? "" : "~") + Pin(input);
        string Level(bool on) => on ? "1'b1" : "1'b0";
        string value = module.Names.Take("value");
        var body = new StringBuilder($"  // Made of gates in LogicLab. Those remember by feeding back into one another; this is the {(bit.IsLatch ? "latch" : "flip-flop")} they make.\n");
        Func<int, string> output = o => (bit.Inverted[o] ? "~" : "") + value;
        if (bit is SetResetBit pair)
        {
            string set = module.Names.Take("set"), clear = module.Names.Take("clear");
            body.Append($"  wire {set} = {When(pair.Set, pair.SetActive)};\n  wire {clear} = {When(pair.Reset, pair.ResetActive)};\n");
            body.Append($"  reg {value};\n  always @(*)\n    if (~{module.ResetPort}) {value} = {Level(bit.Initial)};\n    else if ({set} ^ {clear}) {value} = {set};\n");
            output = o => $"{set} & {clear} ? {Level(pair.WhenBoth[o])} : {(bit.Inverted[o] ? "~" : "")}{value}";
        }
        else if (bit is DataBit data)
        {
            string force = module.Names.Take(bit.Initial ? "set" : "clear");
            body.Append($"  reg {value};\n  wire {force} = {(data.Force < 0 ? "" : When(data.Force, data.ForceActive) + " | ")}~{module.ResetPort};\n");
            if (bit.IsLatch)
                body.Append($"  always @(*)\n    if ({force}) {value} = {Level(bit.Initial)};\n    else if ({When(data.Clock, data.ClockActive)}) {value} = {Pin(data.Data)};\n");
            else
                body.Append($"  always @({(data.ClockActive ? "posedge" : "negedge")} {Pin(data.Clock)} or posedge {force})\n    if ({force}) {value} <= {Level(bit.Initial)};\n    else {value} <= {Pin(data.Data)};\n");
        }
        foreach (var port in module.Outputs)
            for (int i = 0; i < port.Pins.Length; i++)
                body.Append($"  assign {port.Bit(i)} = {output(port.Pins[i])};\n");
        return body.ToString();
    }

    // ---- What is inside a module ------------------------------------------------------------

    private sealed class Contents(VerilogWriter writer, Module module, ChipDefinition chip)
    {
        private readonly Circuit circuit = chip.ToCircuit(writer.chips);
        private readonly Dictionary<Pin, VerilogBit> bits = [];
        private readonly Dictionary<Component, Module> parts = [];

        public void Write()
        {
            foreach (var port in module.Inputs)
                for (int i = 0; i < port.Pins.Length; i++)
                {
                    var inside = chip.Inputs[port.Pins[i]];
                    bits[circuit.Find(inside.Component)!.Outputs[inside.Pin]] = port.Bit(i);
                }

            // Names first, since anything may be wired to anything.
            var wires = new List<string>();
            var buses = new List<string>();
            var statements = new List<Action<StringBuilder>>();
            foreach (var part in circuit.Components)
            {
                if (part is Constant constant) bits[part.Outputs[0]] = constant.Value ? VerilogBit.On : VerilogBit.Off;
                else if (part is Gate gate)
                {
                    string name = gate.Label.Length > 0 ? module.Names.Take(gate.Label) : module.Names.Next(gate.Kind.ToString().ToLowerInvariant());
                    wires.Add(name);
                    bits[gate.Outputs[0]] = new VerilogBit(name, -1, 1);
                    module.Gates++;
                    statements.Add(text => text.Append($"  assign {name} = {Expression(gate)};\n"));
                }
                else if (part is CustomChip || VerilogLibrary.For(part) is not null)
                {
                    var kind = parts[part] = writer.ModuleOf(part);
                    writer.memoryBits += VerilogLibrary.MemoryBits(part);
                    module.Gates += kind.Gates;
                    module.FlipFlops += kind.FlipFlops;
                    module.ReadyMade += kind.ReadyMade;
                    string name = part.Label.Length > 0 ? module.Names.Take(part.Label) : module.Names.Next(kind.Name.Replace("logiclab_", "").ToLowerInvariant());
                    var connections = new List<Func<string>>();
                    if (kind.ResetPort is not null) connections.Add(() => $".{kind.ResetPort}({module.ResetPort})");
                    foreach (var port in kind.Inputs) connections.Add(() => $".{port.Name}({VerilogBit.Join(port.Pins.Select(p => Driver(part.Inputs[p])))})");
                    foreach (var port in kind.Outputs)
                    {
                        if (port.Pins.All(p => part.Outputs[p].Wires.Count == 0))
                        {
                            connections.Add(() => $".{port.Name}()");
                            continue;
                        }
                        string wire = module.Names.Take($"{name}_{port.Name}");
                        if (port.IsBus) buses.Add($"  wire [{port.Pins.Length - 1}:0] {wire};\n");
                        else wires.Add(wire);
                        for (int i = 0; i < port.Pins.Length; i++) bits[part.Outputs[port.Pins[i]]] = new VerilogBit(wire, port.IsBus ? i : -1, port.Pins.Length);
                        connections.Add(() => $".{port.Name}({wire})");
                    }
                    statements.Add(text => text.Append($"  {kind.Name} {name} ({string.Join(", ", connections.Select(c => c()))});\n"));
                }
            }

            var body = new StringBuilder();
            foreach (var line in wires.Chunk(8)) body.Append($"  wire {string.Join(", ", line)};\n");
            foreach (var bus in buses) body.Append(bus);
            if (body.Length > 0) body.Append('\n');
            foreach (var statement in statements) statement(body);
            if (statements.Count > 0) body.Append('\n');
            foreach (var port in module.Outputs) body.Append($"  assign {port.Name} = {VerilogBit.Join(port.Pins.Select(p => Driver(Inside(p))))};\n");
            module.Body = body.ToString();
            FollowSignals();
        }

        /// <summary>The LED or display that is an output pin.</summary>
        private Pin Inside(int output) => circuit.Find(chip.Outputs[output].Component)!.Inputs[chip.Outputs[output].Pin];

        /// <summary>What drives an input. An open one reads 0.</summary>
        private VerilogBit Driver(Pin input) => input.Wires.Count > 0 ? bits[input.Wires[0].From] : VerilogBit.Off;

        private string Expression(Gate gate)
        {
            string inputs = string.Join(gate.Kind switch
            {
                GateKind.And or GateKind.Nand => " & ",
                GateKind.Or or GateKind.Nor => " | ",
                _ => " ^ ",
            }, gate.Inputs.Select(p => Driver(p).ToString()));
            return !gate.IsInverted ? inputs : gate.Inputs.Count == 1 ? "~" + inputs : $"~({inputs})";
        }

        /// <summary>
        /// Finds out which outputs follow which inputs at once, and whether any signal goes round in a circle without a
        /// flip-flop on the way.
        /// </summary>
        private void FollowSignals()
        {
            var inputs = new Dictionary<Pin, int>();
            for (int i = 0; i < chip.Inputs.Count; i++) inputs[circuit.Find(chip.Inputs[i].Component)!.Outputs[chip.Inputs[i].Pin]] = i;
            var reaches = new Dictionary<Pin, HashSet<int>>();
            var open = new HashSet<Pin>();

            HashSet<int> From(Pin output)
            {
                if (reaches.TryGetValue(output, out var known)) return known;
                if (inputs.TryGetValue(output, out int input)) return reaches[output] = [input];
                if (!open.Add(output))
                {
                    writer.looped.Add(chip.Name);
                    return [];
                }
                var result = new HashSet<int>();
                foreach (var pin in output.Owner.Inputs)
                    if (pin.Wires.Count > 0 && (!parts.TryGetValue(output.Owner, out var kind) || kind.Through(pin.Index, output.Index)))
                        result.UnionWith(From(pin.Wires[0].From));
                open.Remove(output);
                return reaches[output] = result;
            }

            foreach (var part in circuit.Components)
                foreach (var output in part.Outputs) From(output);
            var through = Enumerable.Range(0, chip.Outputs.Count).Select(o => Inside(o) is { Wires.Count: > 0 } pin ? From(pin.Wires[0].From) : []).ToList();
            module.Through = (input, output) => through[output].Contains(input);
        }
    }
}
