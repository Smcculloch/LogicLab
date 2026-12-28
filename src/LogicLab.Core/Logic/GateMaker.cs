using System.Numerics;
using LogicLab.Core.Components;
using LogicLab.Core.Model;

namespace LogicLab.Core.Logic;

/// <summary>
/// Makes the gates for a truth table: as few as it can find by simple means, sharing what several outputs need. Every output is NOTs, then
/// ANDs, then an OR, or the other way about when that is shorter, or an XOR when that is what it is.
/// </summary>
public static class GateMaker
{
    public const int MaxInputs = 6, MaxOutputs = 8;

    /// <summary>A gate and what goes into it, an input, or always the same. Two of the same are one gate.</summary>
    private sealed record Node(string Key, GateKind? Kind, int Input, bool Level, IReadOnlyList<Node> From)
    {
        public int Depth { get; } = From.Count == 0 ? 0 : From.Max(f => f.Depth) + 1;
        public bool Equals(Node? other) => other is not null && other.Key == Key;
        public override int GetHashCode() => Key.GetHashCode(StringComparison.Ordinal);
    }

    private static Node Input(int index) => new($"i{index}", null, index, false, []);
    private static Node Always(bool level) => new(level ? "1" : "0", null, -1, level, []);

    private static Node Make(GateKind kind, params IReadOnlyList<Node> from)
    {
        if (from.Count > Gate.MaxInputs)
        {
            // Eight at a time into the plain gate, and those into the one that may turn it round.
            var plain = kind switch { GateKind.Nand => GateKind.And, GateKind.Nor => GateKind.Or, GateKind.Xnor => GateKind.Xor, _ => kind };
            return Make(kind, [.. from.Chunk(Gate.MaxInputs).Select(c => c.Length == 1 ? c[0] : Make(plain, c))]);
        }
        return new($"{kind}({string.Join(",", from.Select(f => f.Key))})", kind, -1, false, from);
    }

    private static Node Not(Node node) => Make(GateKind.Not, node);

    /// <summary>A NOT made of a NAND, with both its inputs joined.</summary>
    private static Node NandNot(Node node) => node.Kind == GateKind.Nand && node.From.Count == 2 && node.From[0] == node.From[1] ? node.From[0] : Make(GateKind.Nand, node, node);

    /// <summary>How an output follows from the inputs.</summary>
    private sealed record Recipe(IReadOnlyList<Term> Terms, bool IsTurned, int Parity, bool? Always);

    private static Recipe Work(TruthTable table, int output)
    {
        int n = table.Inputs.Count;
        List<int> on = [], off = [], free = [];
        for (int row = 0; row < table.RowCount; row++) (table[row, output] switch { true => on, false => off, _ => free }).Add(row);
        if (on.Count == 0) return new([], false, 0, false);
        if (off.Count == 0) return new([], false, 0, true);

        // An odd (or even) number of some of the inputs: XOR says at once what takes ANDs and ORs many gates.
        for (int mask = 1; mask < 1 << n; mask++)
        {
            if (BitOperations.PopCount((uint)mask) < 2) continue;
            bool Odd(int row) => (BitOperations.PopCount((uint)(row & mask)) & 1) != 0;
            bool isOdd = on.TrueForAll(Odd) && off.TrueForAll(r => !Odd(r)), isEven = on.TrueForAll(r => !Odd(r)) && off.TrueForAll(Odd);
            if (isOdd || isEven)
            {
                // Nothing that is as short with one simple gate, which can be when many rows do not matter.
                var simple = Minimizer.Minimize(n, on, free);
                if (simple.Count == 1) return new(simple, false, 0, null);
                return new(simple, isEven, mask, null);
            }
        }
        var terms = Minimizer.Minimize(n, on, free);
        var turned = Minimizer.Minimize(n, off, free);
        return Cost(turned) < Cost(terms) ? new(turned, true, 0, null) : new(terms, false, 0, null);

        // Gates, and how much goes into them.
        static int Cost(IReadOnlyList<Term> terms)
        {
            int inverted = terms.Aggregate(0, (bits, t) => bits | t.Mask & ~t.Value);
            return 2 * BitOperations.PopCount((uint)inverted) + terms.Sum(t => t.Literals > 1 ? 2 + t.Literals : 1) + (terms.Count > 1 ? 2 : 0);
        }
    }

    private static IEnumerable<(int Input, bool Level)> Literals(Term term, int inputs)
    {
        for (int i = 0; i < inputs; i++)
            if ((term.Mask >> (inputs - 1 - i) & 1) != 0) yield return (i, (term.Value >> (inputs - 1 - i) & 1) != 0);
    }

    private static Node ToGates(Recipe recipe, int inputs)
    {
        if (recipe.Always is { } level) return Always(level);
        if (recipe.Parity != 0)
            return Make(recipe.IsTurned ? GateKind.Xnor : GateKind.Xor, [.. Enumerable.Range(0, inputs).Where(i => (recipe.Parity >> (inputs - 1 - i) & 1) != 0).Select(Input)]);
        Node[] TermInputs(Term t) => [.. Literals(t, inputs).Select(l => l.Level ? Input(l.Input) : Not(Input(l.Input)))];
        if (recipe.Terms.Count == 1)
        {
            var only = TermInputs(recipe.Terms[0]);
            if (only.Length > 1) return Make(recipe.IsTurned ? GateKind.Nand : GateKind.And, only);
            return !recipe.IsTurned ? only[0] : only[0].Kind == GateKind.Not ? only[0].From[0] : Not(only[0]);
        }
        return Make(recipe.IsTurned ? GateKind.Nor : GateKind.Or, [.. recipe.Terms.Select(t => TermInputs(t) is var all && all.Length == 1 ? all[0] : Make(GateKind.And, all))]);
    }

    /// <summary>The same with nothing but NAND: an OR of ANDs is a NAND of NANDs.</summary>
    private static Node ToNands(TruthTable table, int output)
    {
        int n = table.Inputs.Count;
        List<int> on = [], free = [];
        for (int row = 0; row < table.RowCount; row++)
            if (table[row, output] is not false) (table[row, output] is null ? free : on).Add(row);
        if (on.Count == 0) return Always(false);
        if (on.Count + free.Count == table.RowCount) return Always(true);
        var terms = Minimizer.Minimize(n, on, free);
        Node Literal((int Input, bool Level) l) => l.Level ? Input(l.Input) : NandNot(Input(l.Input));
        // Each term the wrong way round, which the last NAND puts right.
        var parts = terms.Select(t => Literals(t, n).ToList()).Select(l => l.Count == 1 ? Literal((l[0].Input, !l[0].Level)) : Nand([.. l.Select(Literal)])).ToList();
        return parts.Count == 1 ? NandNot(parts[0]) : Nand(parts);

        static Node Nand(IReadOnlyList<Node> from) => from.Count <= Gate.MaxInputs ? Make(GateKind.Nand, from)
            : Make(GateKind.Nand, [.. from.Chunk(Gate.MaxInputs).Select(c => c.Length == 1 ? c[0] : NandNot(Make(GateKind.Nand, c)))]);
    }

    /// <summary>What an output is, in words: "(A AND B) OR NOT C".</summary>
    public static string Formula(TruthTable table, int output)
    {
        var recipe = Work(table, output);
        int n = table.Inputs.Count;
        if (recipe.Always is { } level) return level ? "always 1" : "always 0";
        if (recipe.Parity != 0)
        {
            string xor = string.Join(" XOR ", Enumerable.Range(0, n).Where(i => (recipe.Parity >> (n - 1 - i) & 1) != 0).Select(i => table.Inputs[i]));
            return recipe.IsTurned ? $"NOT ({xor})" : xor;
        }
        string Term(Term t) => string.Join(" AND ", Literals(t, n).Select(l => l.Level ? table.Inputs[l.Input] : $"NOT {table.Inputs[l.Input]}"));
        string all = recipe.Terms.Count == 1 ? Term(recipe.Terms[0]) : string.Join(" OR ", recipe.Terms.Select(t => t.Literals > 1 ? $"({Term(t)})" : Term(t)));
        if (!recipe.IsTurned) return all;
        if (recipe.Terms is [{ Literals: 1 } one]) return Literals(one, n).First() is var l && l.Level ? $"NOT {table.Inputs[l.Input]}" : table.Inputs[l.Input];
        return $"NOT ({all})";
    }

    /// <summary>A circuit with a switch for every input, a light for every output, and the gates between them.</summary>
    /// <param name="onlyNand">Whether to use nothing but NAND gates, of which everything can be made.</param>
    public static Circuit Make(TruthTable table, bool onlyNand = false)
    {
        if (table.Inputs.Count is 0 or > MaxInputs || table.Outputs.Count is 0 or > MaxOutputs)
            throw new ArgumentException($"A table needs 1 to {MaxInputs} inputs and 1 to {MaxOutputs} outputs.", nameof(table));
        Node[] outputs = [.. Enumerable.Range(0, table.Outputs.Count).Select(o => onlyNand ? ToNands(table, o) : ToGates(Work(table, o), table.Inputs.Count))];

        // Every gate once, however many need it, in columns by how many gates come before it.
        var nodes = new List<Node>();
        void Visit(Node node)
        {
            if (nodes.Contains(node)) return;
            foreach (var from in node.From) Visit(from);
            nodes.Add(node);
        }
        foreach (var node in outputs) Visit(node);

        const double left = 100, top = 100, switchGap = 80, columnGap = 200;
        var circuit = new Circuit();
        var pins = new Dictionary<Node, Pin>();
        for (int i = 0; i < table.Inputs.Count; i++)
            pins[Input(i)] = circuit.Add(new ToggleSwitch { Label = table.Inputs[i], X = left, Y = top + i * switchGap }).Outputs[0];

        double Middle(Node node) => node.From.Average(f => pins[f].WorldPosition.Y);
        int depth = nodes.Count == 0 ? 0 : nodes.Max(n => n.Depth);
        for (int column = 1; column <= depth; column++)
        {
            double free = double.MinValue;
            foreach (var node in nodes.Where(n => n.Depth == column).OrderBy(Middle).ToList())
            {
                var gate = new Gate(node.Kind!.Value);
                if (!gate.IsUnary) gate.SetProperty("Inputs", node.From.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                gate.X = left + column * columnGap;
                gate.Y = Math.Max(free, Math.Round((Middle(node) - gate.Height / 2) / 20) * 20);
                free = gate.Y + gate.Height + 40;
                circuit.Add(gate);
                for (int i = 0; i < node.From.Count; i++) circuit.Connect(pins[node.From[i]], gate.Inputs[i]);
                pins[node] = gate.Outputs[0];
            }
        }
        double lightX = left + (depth + 1) * columnGap, lightFree = double.MinValue;
        var constants = new Dictionary<bool, Pin>();
        foreach (int o in Enumerable.Range(0, outputs.Length).OrderBy(o => pins.TryGetValue(outputs[o], out var pin) ? pin.WorldPosition.Y : double.MaxValue))
        {
            var light = new Led { Label = table.Outputs[o], X = lightX };
            var driver = pins.GetValueOrDefault(outputs[o]);
            double at = driver?.WorldPosition.Y ?? Math.Max(top, lightFree + light.Height / 2);
            light.Y = Math.Max(lightFree, Math.Round((at - light.Height / 2) / 20) * 20);
            lightFree = light.Y + light.Height + 40;
            circuit.Add(light);
            if (driver is null)
            {
                if (!constants.TryGetValue(outputs[o].Level, out driver))
                    constants[outputs[o].Level] = driver = circuit.Add(new Constant { Value = outputs[o].Level, X = lightX - columnGap / 2, Y = light.Y }).Outputs[0];
            }
            circuit.Connect(driver, light.Inputs[0]);
        }
        return circuit;
    }

    /// <summary>How many gates a circuit has, chips not counted.</summary>
    public static int CountGates(Circuit circuit) => circuit.Components.Count(c => c is Gate);
}
