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
    private readonly HashSet<Component> dirtySet = [];
    private bool electricalDirty;
    private CircuitStyle style;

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
        components.Remove(component);
        TopologyVersion++;
        electricalDirty = true;
        if (dirtySet.Remove(component))
            dirtyOrder.Remove(component);
    }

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
        TopologyVersion++;
        MarkDirty(component);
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
        if (dirtySet.Add(component))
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

    internal List<Component> TakeDirty()
    {
        var list = new List<Component>(dirtyOrder);
        dirtyOrder.Clear();
        dirtySet.Clear();
        return list;
    }
}
