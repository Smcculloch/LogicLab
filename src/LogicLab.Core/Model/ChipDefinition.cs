using System.Security.Cryptography;
using System.Text;
using LogicLab.Core.Components;
using LogicLab.Core.Serialization;

namespace LogicLab.Core.Model;

/// <summary>Which chip a circuit is the inside of.</summary>
public sealed record ChipIdentity(Guid Id, string Name, string Description = "");

/// <summary>
/// A chip the user made: a circuit whose switches, buttons and clocks are its input pins and whose LEDs and displays are
/// its output pins, named by their labels and in order from the top. Immutable. It names the chips inside it by id only;
/// the <see cref="ChipSet"/> it is in holds those.
/// </summary>
public sealed class ChipDefinition
{
    /// <summary>One pin: which pin of which component inside it stands for, and its name.</summary>
    internal sealed record Port(Guid Component, int Pin, string Name);

    private const int MaxPinName = 16;

    private string? fingerprint;

    internal ChipDefinition(ChipDto contents)
    {
        Contents = contents;
        Name = string.IsNullOrWhiteSpace(contents.Name) ? "Chip" : contents.Name.Trim();
        Components = contents.Components ?? [];
        Wires = contents.Wires ?? [];
        Uses = [.. Components.Where(c => c.Chip is not null).Select(c => c.Chip!.Value)];
        (Inputs, Outputs) = FindPorts();
    }

    public Guid Id => Contents.Id;
    public string Name { get; }
    public string Description => Contents.Description ?? "";
    public ChipIdentity Identity => new(Id, Name, Description);

    public IEnumerable<string> InputNames => Inputs.Select(p => p.Name);
    public IEnumerable<string> OutputNames => Outputs.Select(p => p.Name);

    /// <summary>Changes with anything about the chip itself (but not with the chips inside it).</summary>
    public string Fingerprint => fingerprint ??=
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(CircuitSerializer.ToJson(Contents))), 0, 8);

    internal ChipDto Contents { get; }
    internal IReadOnlyList<ComponentDto> Components { get; }
    internal IReadOnlyList<WireDto> Wires { get; }
    internal IReadOnlyList<Port> Inputs { get; }
    internal IReadOnlyList<Port> Outputs { get; }

    /// <summary>The chips directly inside this one, one entry per copy.</summary>
    internal IReadOnlyList<Guid> Uses { get; }

    /// <summary>
    /// Makes a chip of a circuit. Whatever its memory holds right now is left out: a new chip starts empty. Check
    /// <see cref="ProblemWith"/> first.
    /// </summary>
    /// <param name="parts">Only these parts of the circuit, and the wires between them; null for all of it.</param>
    public static ChipDefinition FromCircuit(Circuit circuit, ChipIdentity identity, IReadOnlyCollection<Component>? parts = null)
    {
        if (ProblemWith(circuit, parts) is { } problem) throw new InvalidOperationException(problem);
        return Make(CircuitSerializer.ToDocument(circuit, parts), identity);
    }

    internal static ChipDefinition Make(CircuitDocument doc, ChipIdentity identity) => new(new ChipDto
    {
        Id = identity.Id,
        Name = identity.Name,
        Description = string.IsNullOrWhiteSpace(identity.Description) ? null : identity.Description,
        Components = [.. doc.Components.Select(c => new ComponentDto
        {
            Id = c.Id,
            Type = c.Type,
            Chip = c.Chip,
            X = c.X,
            Y = c.Y,
            Rotation = c.Rotation,
            Properties = c.Properties,
        })],
        Wires = doc.Wires,
    });

    /// <summary>Why a circuit cannot be a chip, in words for the user, or null if it can.</summary>
    public static string? ProblemWith(Circuit circuit, IReadOnlyCollection<Component>? parts = null)
    {
        if (circuit.Style == CircuitStyle.Breadboard || (parts ?? circuit.Components).Any(c => c.Terminals.Count > 0))
            return "Only logic gates and chips can go inside a chip, not breadboard parts.";
        if (Make(CircuitSerializer.ToDocument(circuit, parts), new ChipIdentity(Guid.Empty, "Chip")).Outputs.Count == 0)
            return "A chip needs at least one output. Wire an LED to whatever should come out of it, and a switch to whatever goes in. " +
                   "Their labels become the names of its pins.";
        return null;
    }

    /// <summary>The circuit inside, ready to edit.</summary>
    /// <param name="chips">Where to find the chips inside it.</param>
    public Circuit ToCircuit(ChipSet chips)
    {
        var circuit = CircuitSerializer.Load(new CircuitDocument { Components = [.. Components], Wires = [.. Wires] }, new Circuit(chips)).Circuit;
        circuit.Chip = Identity;
        return circuit;
    }

    // ---- Pins -------------------------------------------------------------------------------

    private (IReadOnlyList<Port> Inputs, IReadOnlyList<Port> Outputs) FindPorts()
    {
        var driving = Wires.Select(w => (w.From, w.FromPin)).ToHashSet();
        var driven = Wires.Select(w => (w.To, w.ToPin)).ToHashSet();
        List<Port> inputs = [], outputs = [];
        // From the top down, then left to right: the order they are read in.
        foreach (var dto in Components.OrderBy(c => c.Y).ThenBy(c => c.X))
        {
            if (dto.Chip is not null || ComponentRegistry.Find(dto.Type) is not { } info) continue;
            var part = info.Create();
            bool isInput = IsInput(part);
            if (!isInput && !IsOutput(part)) continue;
            foreach (var p in part.GetProperties())
                if (dto.Properties.TryGetValue(p.Name, out var value))
                    part.SetProperty(p.Name, value);

            var (pins, used, ports) = isInput ? (part.Outputs, driving, inputs) : (part.Inputs, driven, outputs);
            foreach (var pin in pins)
                if (used.Contains((dto.Id, pin.Index)))  // a switch wired to nothing is not a pin
                    ports.Add(new Port(dto.Id, pin.Index, Unique(PinName(part, pin, pins.Count, ports.Count), ports)));
        }
        return (inputs, outputs);
    }

    internal static bool IsInput(Component c) => c is ToggleSwitch or PushButton or ClockSource or DipSwitch;
    internal static bool IsOutput(Component c) => c is ColoredDisplay;

    private static string PinName(Component part, Pin pin, int pinCount, int number)
    {
        string label = part.Label.Trim();
        if (label.Length > MaxPinName) label = label[..MaxPinName];
        if (part is SevenSegmentDisplay) return label + pin.Name;
        if (pinCount > 1)
        {
            string bus = label.Length > 0 ? label : part is DipSwitch ? "D" : "Q";
            return $"{bus}{(char.IsDigit(bus[^1]) ? "." : "")}{pin.Index}";
        }
        if (label.Length > 0) return label;
        return part is ClockSource ? "CLK" : IsInput(part) ? $"IN{number + 1}" : $"OUT{number + 1}";
    }

    private static string Unique(string name, List<Port> taken)
    {
        string result = name;
        for (int n = 2; taken.Any(p => p.Name == result); n++) result = $"{name}_{n}";
        return result;
    }

    // ---- Changing versions ------------------------------------------------------------------

    /// <summary>This chip with its wires moved over to another version of a chip inside it.</summary>
    internal ChipDefinition Rewired(ChipDefinition from, ChipDefinition to)
    {
        if (!Uses.Contains(from.Id)) return this;
        return new ChipDefinition(new ChipDto
        {
            Id = Id,
            Name = Contents.Name,
            Description = Contents.Description,
            Components = Contents.Components,
            Wires = Rewire(Components, Wires, from, to),
        });
    }

    /// <summary>
    /// Wires are stored by pin number. When a chip changes version, its pins may have moved: each wire goes to the pin
    /// of the same name, and is dropped if there is none.
    /// </summary>
    internal static List<WireDto> Rewire(IEnumerable<ComponentDto> components, IEnumerable<WireDto> wires, ChipDefinition from, ChipDefinition to)
    {
        var copies = components.Where(c => c.Chip == from.Id).Select(c => c.Id).ToHashSet();
        var result = new List<WireDto>();
        foreach (var w in wires)
        {
            int source = copies.Contains(w.From) ? Moved(from.Outputs, to.Outputs, w.FromPin) : w.FromPin;
            int target = copies.Contains(w.To) ? Moved(from.Inputs, to.Inputs, w.ToPin) : w.ToPin;
            if (source >= 0 && target >= 0) result.Add(new WireDto { From = w.From, FromPin = source, To = w.To, ToPin = target });
        }
        return result;
    }

    private static int Moved(IReadOnlyList<Port> from, IReadOnlyList<Port> to, int pin)
    {
        if (pin < 0 || pin >= from.Count) return -1;
        for (int i = 0; i < to.Count; i++)
            if (to[i].Name == from[pin].Name) return i;
        return -1;
    }
}

/// <summary>
/// The chips a project can use, one version of each, with every chip inside another one also in the set. Immutable, so
/// circuits can share it.
/// </summary>
public sealed class ChipSet
{
    /// <summary>The most parts a chip may contain, all the way down: chips in chips multiply quickly.</summary>
    public const int MaxParts = 200_000;

    public static ChipSet Empty { get; } = new([]);

    private readonly Dictionary<Guid, ChipDefinition> byId;

    private ChipSet(IEnumerable<ChipDefinition> chips)
    {
        byId = [];
        foreach (var chip in chips) byId.TryAdd(chip.Id, chip);
        All = [.. byId.Values];
    }

    public IReadOnlyList<ChipDefinition> All { get; }

    public ChipDefinition? Find(Guid id) => byId.GetValueOrDefault(id);

    /// <summary>These chips and all the chips inside them, inner ones first.</summary>
    public IReadOnlyList<ChipDefinition> WithInner(IEnumerable<Guid> ids)
    {
        var result = new List<ChipDefinition>();
        var seen = new HashSet<Guid>();
        void Visit(Guid id)
        {
            if (!seen.Add(id) || Find(id) is not { } chip) return;
            foreach (var inner in chip.Uses) Visit(inner);
            result.Add(chip);
        }
        foreach (var id in ids) Visit(id);
        return result;
    }

    /// <summary>How many parts a chip contains, counting those inside its chips.</summary>
    public long CountParts(Guid id)
    {
        var counts = new Dictionary<Guid, long>();
        foreach (var chip in WithInner([id]))
            counts[chip.Id] = Math.Min(int.MaxValue, chip.Components.Count(c => c.Chip is null) + chip.Uses.Sum(u => counts.GetValueOrDefault(u)));
        return counts.GetValueOrDefault(id);
    }

    /// <summary>Whether a chip, and every chip inside it, is the same version in both sets.</summary>
    public bool HasSame(Guid id, ChipSet other) =>
        WithInner([id]).Select(c => (c.Id, c.Fingerprint)).SequenceEqual(other.WithInner([id]).Select(c => (c.Id, c.Fingerprint)));

    /// <summary>
    /// Gathers the chips whose insides these documents are, such as a folder of chip files. Each document carries copies
    /// of the chips inside it, perhaps old ones: a chip's own document counts before copies in others. Documents that are
    /// no chip, have no outputs, or would end up inside themselves are left out.
    /// </summary>
    public static ChipSet FromInsides(IEnumerable<CircuitDocument> documents)
    {
        var chips = documents
            .Where(d => d.Chip is not null)
            .Select(d => (Own: ChipDefinition.Make(d, new ChipIdentity(d.Chip!.Id, d.Chip.Name, d.Chip.Description ?? "")), Copies: Of(d.Chips ?? [])))
            .Where(c => c.Own.Outputs.Count > 0)
            .ToList();

        var result = Empty;
        for (int count = 1; count <= chips.Count; count++)
        {
            var newest = new ChipSet(chips.Take(count).Select(c => c.Own).Concat(chips.Take(count).SelectMany(c => c.Copies.All)));
            // Each comes from a document with versions of its own: move its wires to the versions chosen here.
            var origins = chips.Take(count).Select(c => (c.Own.Id, c.Copies))
                .Concat(chips.Take(count).SelectMany(c => c.Copies.All.Select(copy => (copy.Id, c.Copies))))
                .DistinctBy(o => o.Id).ToDictionary(o => o.Id, o => o.Copies);
            var (merged, problem) = Merge(newest.All.Select(chip =>
                Conflicts(newest, origins[chip.Id]).Aggregate(chip, (c, change) => c.Rewired(change.From, change.To))), []);
            if (problem is null) result = merged;
            else chips.RemoveAt(--count);
        }
        return result;
    }

    /// <summary>
    /// Puts two sets together. Of a chip in both, <paramref name="preferred"/>'s version stays, and the chips that only
    /// <paramref name="other"/> has are rewired to it. Returns a problem instead when that would put a chip inside
    /// itself, or make one too big.
    /// </summary>
    internal static (ChipSet Chips, string? Problem) Merge(IEnumerable<ChipDefinition> preferred, IEnumerable<ChipDefinition> other)
    {
        var first = new ChipSet(preferred);
        var second = new ChipSet(other);
        var conflicts = Conflicts(first, second);
        var merged = new ChipSet(first.All.Concat(second.All
            .Where(c => first.Find(c.Id) is null)
            .Select(c => conflicts.Aggregate(c, (chip, change) => chip.Rewired(change.From, change.To)))));

        if (merged.HasLoop()) return (Empty, "A chip cannot contain itself.");
        foreach (var chip in merged.All)
            if (merged.CountParts(chip.Id) > MaxParts) return (Empty, $"The chip \"{chip.Name}\" is too big: it contains more than {MaxParts:N0} parts.");
        return (merged, null);
    }

    /// <summary>The chips <paramref name="other"/> has in another version than <paramref name="preferred"/>.</summary>
    internal static List<(ChipDefinition From, ChipDefinition To)> Conflicts(ChipSet preferred, ChipSet other) =>
        [.. other.All.Select(c => (From: c, To: preferred.Find(c.Id))).Where(p => p.To is not null && p.To.Fingerprint != p.From.Fingerprint).Select(p => (p.From, p.To!))];

    internal static ChipSet Of(IEnumerable<ChipDto> chips) => new(chips.Select(c => new ChipDefinition(c)));

    private bool HasLoop()
    {
        var done = new HashSet<Guid>();
        var open = new HashSet<Guid>();
        bool Loops(ChipDefinition chip)
        {
            if (done.Contains(chip.Id)) return false;
            if (!open.Add(chip.Id)) return true;
            foreach (var id in chip.Uses.Distinct())
                if (Find(id) is { } inner && Loops(inner)) return true;
            open.Remove(chip.Id);
            done.Add(chip.Id);
            return false;
        }
        return All.Any(Loops);
    }
}
