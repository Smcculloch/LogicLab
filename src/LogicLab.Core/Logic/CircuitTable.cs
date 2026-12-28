using System.Diagnostics;
using LogicLab.Core.Components;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;
using LogicLab.Core.Simulation;

namespace LogicLab.Core.Logic;

/// <summary>
/// The truth table of a circuit, found by trying every combination of its inputs on a copy. The inputs of a whole circuit are its
/// switches, buttons and clocks, and its outputs the lights, as for a chip made of it. Of some selected parts, they are the pins where
/// wires go in and out of the selection.
/// </summary>
public sealed class CircuitTable
{
    public const int MaxInputs = 8, MaxOutputs = 32;

    private const string HasMemory = "This circuit remembers: its lights depend on what happened before, not only on how the switches are now. A truth table cannot show that.";

    /// <summary>An input: the pin that gives its level, or for a pin that no wire goes to, the pin itself.</summary>
    private sealed record Source(string Name, Guid Part, int Pin, bool IsOutput, bool IsSwitch);

    private readonly List<Source> sources;

    private CircuitTable(TruthTable table, List<Source> sources)
    {
        Table = table;
        this.sources = sources;
    }

    public TruthTable Table { get; }

    /// <summary>Whether every input is a switch, which <see cref="Set"/> can flip.</summary>
    public bool CanSet => sources.All(s => s.IsSwitch);

    /// <summary>The row that a circuit is in now, or null if an input is no longer there.</summary>
    public int? CurrentRow(Circuit circuit)
    {
        var levels = new List<bool>();
        foreach (var source in sources)
        {
            var part = circuit.Find(source.Part);
            var pins = source.IsOutput ? part?.Outputs : part?.Inputs;
            if (pins is null || source.Pin >= pins.Count) return null;
            levels.Add(pins[source.Pin].Value);
        }
        return TruthTable.RowOf(levels);
    }

    /// <summary>Puts the switches of a circuit as they are in a row.</summary>
    public void Set(Circuit circuit, int row)
    {
        for (int i = 0; i < sources.Count; i++)
        {
            bool level = Table.Input(row, i);
            switch (circuit.Find(sources[i].Part))
            {
                case ToggleSwitch s when s.IsOn != level:
                    s.IsOn = level;
                    circuit.MarkDirty(s);
                    break;
                case DipSwitch d when sources[i].Pin < d.Bits && (d.Value >> sources[i].Pin & 1) != 0 != level:
                    d.Value ^= 1 << sources[i].Pin;
                    circuit.MarkDirty(d);
                    break;
            }
        }
    }

    /// <summary>
    /// Gets ready to work out the table. The function that comes back does so on a copy, so it may run on another thread. It gives
    /// the table, or in plain words why there is none.
    /// </summary>
    /// <param name="parts">Only these parts of the circuit; null for all of it.</param>
    public static Func<(CircuitTable? Table, string? Problem)> Prepare(Circuit circuit, IReadOnlyCollection<Component>? parts = null)
    {
        if (circuit.Style == CircuitStyle.Breadboard || (parts ?? circuit.Components).Any(c => c.Terminals.Count > 0))
            return () => (null, "Truth tables are for circuits of logic gates and chips. A breadboard has voltages, not only ones and zeros.");
        var document = CircuitSerializer.ToDocument(circuit);
        var chips = circuit.Chips;
        var chosen = parts?.Select(p => p.Id).ToHashSet();
        return () => new Work(CircuitSerializer.Load(document, new Circuit(chips)).Circuit, chosen).Make();
    }

    private sealed class Work(Circuit circuit, HashSet<Guid>? chosen)
    {
        private const double MaxSeconds = 6;

        private readonly List<Source> sources = [];
        private readonly List<ToggleSwitch> switches = [];
        private readonly List<(string Name, Pin Driver)> outputs = [];

        public (CircuitTable?, string?) Make()
        {
            if (chosen is null) FindPorts();
            else FindEdges();
            if (chosen is null && sources.Count == 0) return (null, "There is nothing to switch. Wire switches to the inputs of the circuit; their labels become the names in the table.");
            if (outputs.Count == 0) return (null, chosen is null ? "There is nothing to look at. Wire an LED to whatever the table should show; its label becomes the name in the table."
                : "Nothing comes out of the selected parts. Select a gate, a chip, or a group of them.");
            if (sources.Count == 0) return (null, "Nothing goes into the selected parts. Select a gate, a chip, or a group of them.");
            if (sources.Count > MaxInputs)
                return (null, $"There are {sources.Count} inputs, which makes a table of {Math.Pow(2, sources.Count):N0} rows. {MaxInputs} is the most. Select a part of the circuit for a table of only that.");
            if (outputs.Count > MaxOutputs) return (null, $"There are {outputs.Count} outputs, and {MaxOutputs} is the most. Select a part of the circuit for a table of only that.");

            // Numbers are written with the highest bit first.
            var inputOrder = BusesFirstBitLast([.. sources.Select(s => s.Name)]);
            var outputOrder = BusesFirstBitLast([.. outputs.Select(o => o.Name)]);
            Reorder(sources, inputOrder);
            Reorder(switches, inputOrder);
            Reorder(outputs, outputOrder);
            var table = new TruthTable([.. sources.Select(s => s.Name)], [.. outputs.Select(o => o.Name)]);

            var simulator = new Simulator(circuit);
            simulator.SettleLogic();
            // In order first, and then in other orders. If the answers differ, they depend on what came before.
            var clock = Stopwatch.StartNew();
            var random = new Random(1);
            int[] order = [.. Enumerable.Range(0, table.RowCount)];
            int rounds = Math.Clamp(1024 / table.RowCount, 3, 64);
            for (int round = 0; round < rounds; round++)
            {
                foreach (int row in order)
                {
                    for (int i = 0; i < switches.Count; i++)
                    {
                        if (switches[i].IsOn == table.Input(row, i)) continue;
                        switches[i].IsOn = !switches[i].IsOn;
                        circuit.MarkDirty(switches[i]);
                    }
                    if (!simulator.PropagateLogic()) return (null, "The circuit does not settle: a loop in it goes on changing for ever.");
                    for (int o = 0; o < outputs.Count; o++)
                    {
                        bool level = outputs[o].Driver.Value;
                        if (round == 0) table[row, o] = level;
                        else if (table[row, o] != level) return (null, HasMemory);
                    }
                    if (clock.Elapsed.TotalSeconds > MaxSeconds) return (null, "The circuit is too large to try every combination. Select a part of it for a table of only that.");
                }
                random.Shuffle(order);
            }
            return (new CircuitTable(table, sources), null);
        }

        /// <summary>The switches and lights of the whole circuit, as for a chip.</summary>
        private void FindPorts()
        {
            var ports = ChipDefinition.Make(CircuitSerializer.ToDocument(circuit), new ChipIdentity(Guid.Empty, "Table"));
            foreach (var port in ports.Outputs)
                outputs.Add((port.Name, circuit.Find(port.Component)!.Inputs[port.Pin].Wires[0].From));
            foreach (var port in ports.Inputs)
            {
                var part = circuit.Find(port.Component)!;
                AddInput(port.Name, part.Outputs[port.Pin], [.. part.Outputs[port.Pin].Wires.Select(w => w.To)]);
            }
        }

        /// <summary>Where wires cross the edge of the selection, or end in nothing.</summary>
        private void FindEdges()
        {
            var parts = circuit.Components.Where(c => chosen!.Contains(c.Id) && c is not Note && !ChipDefinition.IsOutput(c) && !ChipDefinition.IsInput(c))
                .OrderBy(c => c.Y).ThenBy(c => c.X).ToList();
            var inside = parts.ToHashSet();
            string NameIn(Component part, Pin pin) => parts.Count == 1 ? pin.Name : $"{(part.Label.Trim() is { Length: > 0 } label ? label : ComponentRegistry.Describe(part)?.DisplayName ?? "?")} {pin.Name}";

            foreach (var part in parts)
                foreach (var pin in part.Outputs)
                {
                    var to = pin.Wires.Select(w => w.To.Owner).ToList();
                    if (to.Count > 0 && to.All(inside.Contains)) continue;
                    var light = to.FirstOrDefault(c => ChipDefinition.IsOutput(c) && c.Inputs.Count == 1 && c.Label.Trim().Length > 0);
                    outputs.Add((Unique(light?.Label.Trim() ?? NameIn(part, pin), outputs.Select(o => o.Name)), pin));
                }

            var entering = new List<(string Name, Pin? Driver, List<Pin> To)>();
            foreach (var part in parts)
                foreach (var pin in part.Inputs)
                {
                    var driver = pin.Wires.FirstOrDefault()?.From;
                    if (driver is not null && inside.Contains(driver.Owner)) continue;
                    if (driver?.Owner is Constant) continue; // always the same
                    if (driver is not null && entering.FirstOrDefault(e => e.Driver == driver) is { To: not null } known)
                    {
                        known.To.Add(pin);
                        continue;
                    }
                    string name = driver is not null && driver.Owner.Outputs.Count == 1 && driver.Owner.Label.Trim() is { Length: > 0 } label ? label : NameIn(part, pin);
                    entering.Add((Unique(name, entering.Select(e => e.Name)), driver, [pin]));
                }
            foreach (var (name, driver, to) in entering) AddInput(name, driver, to);
        }

        /// <summary>Puts a switch of our own in the place of whatever drives these pins.</summary>
        private void AddInput(string name, Pin? driver, List<Pin> to)
        {
            sources.Add(driver is not null
                ? new Source(name, driver.Owner.Id, driver.Index, true, driver.Owner is ToggleSwitch or DipSwitch)
                : new Source(name, to[0].Owner.Id, to[0].Index, false, false));
            var ours = circuit.Add(new ToggleSwitch());
            foreach (var pin in to) circuit.Connect(ours.Outputs[0], pin);
            for (int i = 0; i < outputs.Count; i++)
                if (outputs[i].Driver == driver) outputs[i] = (outputs[i].Name, ours.Outputs[0]); // a light straight on a switch
            switches.Add(ours);
        }

        private static string Unique(string name, IEnumerable<string> taken)
        {
            var names = taken.ToHashSet();
            string result = name;
            for (int n = 2; names.Contains(result); n++) result = $"{name}_{n}";
            return result;
        }

        private static void Reorder<T>(List<T> list, int[] order)
        {
            T[] old = [.. list];
            for (int i = 0; i < order.Length; i++) list[i] = old[order[i]];
        }

        /// <summary>The order with runs such as D0, D1, D2 turned round.</summary>
        internal static int[] BusesFirstBitLast(string[] names)
        {
            var order = Enumerable.Range(0, names.Length).ToArray();
            for (int start = 0; start < names.Length; start++)
            {
                if (!names[start].EndsWith('0') || names[start].Length > 1 && char.IsDigit(names[start][^2])) continue;
                string bus = names[start][..^1];
                int end = start + 1;
                while (end < names.Length && names[end] == $"{bus}{end - start}") end++;
                Array.Reverse(order, start, end - start);
                start = end - 1;
            }
            return order;
        }
    }
}
