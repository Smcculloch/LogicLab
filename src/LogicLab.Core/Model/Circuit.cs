using LogicLab.Core.Components;
using LogicLab.Core.Serialization;

namespace LogicLab.Core.Model;

/// <summary>
/// How a circuit is drawn. A <see cref="Schematic"/> uses symbols joined by wires. A <see cref="Breadboard"/> project
/// shows parts as they really look, at real size: their legs plug into breadboard holes, and the board's metal strips
/// join them, so it can be copied hole for hole onto a real board.
/// </summary>
public enum CircuitStyle { Schematic, Breadboard }

/// <summary>A set of components and the wires between them. Tracks which components need re-evaluation.</summary>
public sealed class Circuit
{
    private readonly List<Component> components = [];
    private readonly List<Wire> wires = [];
    private readonly List<Component> dirtyOrder = [];
    private bool electricalDirty;
    private CircuitStyle style;

    public Circuit() { }

    /// <summary>A circuit that can use the given chips.</summary>
    internal Circuit(ChipSet chips) => Chips = chips;

    /// <summary>The user-made chips this circuit can use. It carries them with it when it is saved.</summary>
    public ChipSet Chips { get; private set; } = ChipSet.Empty;

    /// <summary>Set when this circuit is the inside of a user-made chip.</summary>
    public ChipIdentity? Chip { get; set; }

    public IReadOnlyList<Component> Components => components;
    public IReadOnlyList<Wire> Wires => wires;

    /// <summary>Changes whenever components or wires are added or removed, or pins are rebuilt.</summary>
    public long TopologyVersion { get; private set; }

    /// <summary>Schematic or breadboard; every component takes the shape that goes with it.</summary>
    public CircuitStyle Style
    {
        get => style;
        set
        {
            if (value == style) return;
            style = value;
            foreach (var c in components) c.ApplyStyle(value);
            TopologyVersion++;
            electricalDirty = true;
        }
    }

    /// <summary>
    /// Gives a component that is not in a circuit the shape it has in circuits of <paramref name="style"/>
    /// (for previews: the palette and the placement ghost).
    /// </summary>
    public static void Shape(Component component, CircuitStyle style) => component.ApplyStyle(style);

    public T Add<T>(T component) where T : Component
    {
        if (components.Contains(component))
            throw new InvalidOperationException("Component already in circuit.");
        component.ApplyStyle(style);
        components.Add(component);
        TopologyVersion++;
        MarkDirty(component);
        return component;
    }

    public void Remove(Component component)
    {
        foreach (var pin in component.Pins)
            foreach (var wire in pin.wires.ToList())
                Disconnect(wire);
        probes.RemoveAll(p => p.Part == component);
        components.Remove(component);
        TopologyVersion++;
        electricalDirty = true;
        if (component.IsDirty)
            dirtyOrder.Remove(component);
        component.IsDirty = false;
    }

    // ---- Oscilloscope probes ----------------------------------------------------------------

    private readonly List<Probe> probes = [];

    /// <summary>The oscilloscope's probes, in the order of their channels.</summary>
    public IReadOnlyList<Probe> Probes => probes;

    public Probe? FindProbe(Pin pin) => probes.FirstOrDefault(p => p.Pin == pin);

    /// <summary>
    /// Puts a probe on a pin, on the first free channel or the one given if that is free. Returns the one already there, or
    /// null when every channel is taken.
    /// </summary>
    public Probe? AddProbe(Pin pin, int channel = -1)
    {
        if (FindProbe(pin) is { } there) return there;
        bool Free(int c) => probes.All(p => p.Channel != c);
        if (channel is < 0 or >= Probe.Max || !Free(channel)) channel = Enumerable.Range(0, Probe.Max).FirstOrDefault(Free, -1);
        if (channel < 0 || !components.Contains(pin.Owner)) return null;
        var probe = new Probe(pin, channel);
        probes.Insert(probes.Count(p => p.Channel < channel), probe);
        return probe;
    }

    public void RemoveProbe(Probe probe) => probes.Remove(probe);

    public Component? Find(Guid id) => components.FirstOrDefault(c => c.Id == id);

    /// <summary>
    /// Logic wires join an output to an input. Electrical terminals join other terminals only: a breadboard part
    /// cannot be wired straight to a logic pin, because one carries a voltage and the other a bit.
    /// </summary>
    public static bool CanConnect(Pin a, Pin b) =>
        a != b && (a.IsTerminal || b.IsTerminal ? a.IsTerminal && b.IsTerminal : a.Kind != b.Kind);

    /// <summary>
    /// Wires an output to an input (argument order does not matter). An input accepts a single driver,
    /// so any existing wire into it is replaced. Terminals accept any number of wires.
    /// </summary>
    public Wire Connect(Pin a, Pin b)
    {
        if (!CanConnect(a, b))
            throw new InvalidOperationException(a.IsTerminal || b.IsTerminal
                ? "Breadboard terminals can only be wired to other terminals."
                : "A wire must join an output to an input.");
        if (!components.Contains(a.Owner) || !components.Contains(b.Owner))
            throw new InvalidOperationException("Both components must belong to this circuit.");

        if (a.IsTerminal)
        {
            var same = a.wires.FirstOrDefault(w => w.From == b || w.To == b);
            if (same is not null) return same;
            var link = new Wire(a, b);
            a.wires.Add(link);
            b.wires.Add(link);
            wires.Add(link);
            TopologyVersion++;
            electricalDirty = true;
            return link;
        }

        var (from, to) = a.Kind == PinKind.Output ? (a, b) : (b, a);

        var existing = to.wires.FirstOrDefault();
        if (existing is not null)
        {
            if (existing.From == from) return existing;
            Disconnect(existing);
        }

        var wire = new Wire(from, to);
        from.wires.Add(wire);
        to.wires.Add(wire);
        wires.Add(wire);
        TopologyVersion++;
        MarkDirty(to.Owner);
        return wire;
    }

    public void Disconnect(Wire wire)
    {
        if (!wires.Remove(wire)) return;
        wire.From.wires.Remove(wire);
        wire.To.wires.Remove(wire);
        TopologyVersion++;
        MarkDirty(wire.To.Owner);
    }

    public void BringToFront(Component component)
    {
        if (components.Remove(component))
            components.Add(component);
    }

    /// <summary>
    /// Sets a property, preserving wires by pin index when the change rebuilds the component's pins
    /// (for example changing a gate's input count). Wires to pins that no longer exist are dropped.
    /// </summary>
    public void SetProperty(Component component, string name, string value)
    {
        var attached = component.Pins.SelectMany(p => p.wires).Distinct().ToList();
        var links = attached.Select(w => (Electrical: w.IsElectrical, From: w.From.Owner, FromIndex: w.From.Index, To: w.To.Owner, ToIndex: w.To.Index, w.Color, w.Bends)).ToList();
        foreach (var wire in attached) Disconnect(wire);

        component.SetProperty(name, value);

        foreach (var (electrical, from, fromIndex, to, toIndex, color, bends) in links)
        {
            if (electrical)
            {
                if (fromIndex < from.Terminals.Count && toIndex < to.Terminals.Count)
                {
                    var wire = Connect(from.Terminals[fromIndex], to.Terminals[toIndex]);
                    wire.Color = color;
                    wire.Bends = bends;
                }
            }
            else if (fromIndex < from.Outputs.Count && toIndex < to.Inputs.Count)
            {
                Connect(from.Outputs[fromIndex], to.Inputs[toIndex]);
            }
        }
        probes.RemoveAll(p => p.Pin is null);
        TopologyVersion++;
        MarkDirty(component);
    }

    // ---- User-made chips --------------------------------------------------------------------

    /// <summary>
    /// Brings in chips, with the chips inside them. Those already here in another version are replaced everywhere,
    /// inside other chips too; wires stay on the pins of the same name. Returns why not, if it cannot be done.
    /// </summary>
    public string? UseChips(IReadOnlyCollection<ChipDefinition> latest)
    {
        if (ProblemWithChips(latest.Select(c => c.Id)) is { } self) return self;
        var (merged, problem) = ChipSet.Merge(latest, Chips.All);
        if (problem is not null) return problem;

        var before = Chips;
        Chips = merged;
        foreach (var chip in components.OfType<CustomChip>().ToList())
        {
            var id = chip.Definition.Id;
            if (before.HasSame(id, merged)) continue;

            var into = chip.Inputs.SelectMany(p => p.Wires.Select(w => (p.Name, w.From))).ToList();
            var from = chip.Outputs.SelectMany(p => p.Wires.Select(w => (p.Name, w.To))).ToList();
            foreach (var wire in chip.Pins.SelectMany(p => p.Wires).ToList()) Disconnect(wire);
            var state = new Dictionary<string, string>();
            chip.SaveState(state);
            // A wire from the chip to itself is in both lists, by pins that are about to go.
            var loops = into.Where(w => w.From.Owner == chip).Select(w => (From: w.From.Name, To: w.Name)).ToList();

            chip.Use(merged, merged.Find(id)!);
            chip.LoadState(state);
            Pin? Input(string name) => chip.Inputs.FirstOrDefault(p => p.Name == name);
            Pin? Output(string name) => chip.Outputs.FirstOrDefault(p => p.Name == name);
            foreach (var (name, source) in into)
                if (source.Owner != chip && Input(name) is { } pin) Connect(source, pin);
            foreach (var (name, target) in from)
                if (target.Owner != chip && Output(name) is { } pin) Connect(pin, target);
            foreach (var (source, target) in loops)
                if (Output(source) is { } a && Input(target) is { } b) Connect(a, b);
            foreach (var probe in probes.Where(p => p.Part == chip).ToList())
            {
                if (probe.Pins.FirstOrDefault(p => p.Name == probe.Name) is { } pin) probe.Index = pin.Index;
                else probes.Remove(probe);
            }
            TopologyVersion++;
            MarkDirty(chip);
        }
        return null;
    }

    /// <summary>
    /// Why these chips cannot go in this circuit, or null if they can: the circuit may itself be the inside of one of them.
    /// </summary>
    public string? ProblemWithChips(IEnumerable<Guid> chips) =>
        Chip is { } self && chips.Contains(self.Id) ? $"A chip cannot contain itself, and this circuit is the inside of \"{self.Name}\"." : null;

    /// <summary>
    /// Makes room for a document's chips before its components are added. A chip that is already here in another version
    /// stays as it is here. Returns the document's wires, moved to match.
    /// </summary>
    internal IReadOnlyList<WireDto> TakeChips(CircuitDocument doc, List<string> warnings)
    {
        if (doc.Chips is not { Count: > 0 }) return doc.Wires;
        var incoming = ChipSet.Of(doc.Chips);
        var (merged, problem) = ChipSet.Merge(Chips.All, incoming.All);
        if (problem is not null)
        {
            warnings.Add(problem);
            return doc.Wires;
        }
        var conflicts = ChipSet.Conflicts(Chips, incoming);
        Chips = merged;
        return conflicts.Aggregate(doc.Wires, (wires, change) => ChipDefinition.Rewire(doc.Components, wires, change.From, change.To));
    }

    // ---- Dirty tracking ---------------------------------------------------------------------

    /// <summary>
    /// Queues a component for re-evaluation. For a breadboard part this means the electrical network must be
    /// solved again (its switch was flipped, a property changed, and so on).
    /// </summary>
    public void MarkDirty(Component component)
    {
        if (component.Terminals.Count > 0)
        {
            electricalDirty = true;
            if (component.Inputs.Count == 0 && component.Outputs.Count == 0) return; // nothing for the logic simulator
        }
        if (component.IsDirty) return;
        component.IsDirty = true;
        dirtyOrder.Add(component);
    }

    public void MarkAllDirty()
    {
        foreach (var c in components) MarkDirty(c);
        electricalDirty = true;
    }

    public bool HasPendingChanges => dirtyOrder.Count > 0 || electricalDirty;

    /// <summary>Returns whether the electrical network needs solving, and clears the flag.</summary>
    internal bool TakeElectricalDirty()
    {
        bool dirty = electricalDirty;
        electricalDirty = false;
        return dirty;
    }

    /// <summary>Moves the components waiting to be evaluated into <paramref name="list"/>.</summary>
    internal void TakeDirty(List<Component> list)
    {
        list.Clear();
        if (dirtyOrder.Count == 0) return;
        list.AddRange(dirtyOrder);
        foreach (var c in dirtyOrder) c.IsDirty = false;
        dirtyOrder.Clear();
    }
}
