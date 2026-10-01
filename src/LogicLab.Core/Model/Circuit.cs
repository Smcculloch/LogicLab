namespace LogicLab.Core.Model;

/// <summary>A set of components and the wires between them. Tracks which components need re-evaluation.</summary>
public sealed class Circuit
{
    private readonly List<Component> components = [];
    private readonly List<Wire> wires = [];
    private readonly List<Component> dirtyOrder = [];
    private readonly HashSet<Component> dirtySet = [];

    public IReadOnlyList<Component> Components => components;
    public IReadOnlyList<Wire> Wires => wires;

    public T Add<T>(T component) where T : Component
    {
        if (components.Contains(component))
            throw new InvalidOperationException("Component already in circuit.");
        components.Add(component);
        MarkDirty(component);
        return component;
    }

    public void Remove(Component component)
    {
        foreach (var pin in component.Pins)
            foreach (var wire in pin.wires.ToList())
                Disconnect(wire);
        components.Remove(component);
        if (dirtySet.Remove(component))
            dirtyOrder.Remove(component);
    }

    public Component? Find(Guid id) => components.FirstOrDefault(c => c.Id == id);

    public static bool CanConnect(Pin a, Pin b) => a.Kind != b.Kind;

    /// <summary>
    /// Wires an output to an input (argument order does not matter). An input accepts a single driver,
    /// so any existing wire into it is replaced.
    /// </summary>
    public Wire Connect(Pin a, Pin b)
    {
        if (!CanConnect(a, b))
            throw new InvalidOperationException("A wire must join an output to an input.");
        var (from, to) = a.Kind == PinKind.Output ? (a, b) : (b, a);
        if (!components.Contains(from.Owner) || !components.Contains(to.Owner))
            throw new InvalidOperationException("Both components must belong to this circuit.");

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
        MarkDirty(to.Owner);
        return wire;
    }

    public void Disconnect(Wire wire)
    {
        if (!wires.Remove(wire)) return;
        wire.From.wires.Remove(wire);
        wire.To.wires.Remove(wire);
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
        var links = attached.Select(w => (From: w.From.Owner, FromIndex: w.From.Index, To: w.To.Owner, ToIndex: w.To.Index)).ToList();
        foreach (var wire in attached) Disconnect(wire);

        component.SetProperty(name, value);

        foreach (var (from, fromIndex, to, toIndex) in links)
        {
            if (fromIndex < from.Outputs.Count && toIndex < to.Inputs.Count)
                Connect(from.Outputs[fromIndex], to.Inputs[toIndex]);
        }
        MarkDirty(component);
    }

    // ---- Dirty tracking ---------------------------------------------------------------------

    public void MarkDirty(Component component)
    {
        if (dirtySet.Add(component))
            dirtyOrder.Add(component);
    }

    public void MarkAllDirty()
    {
        foreach (var c in components) MarkDirty(c);
    }

    public bool HasPendingChanges => dirtyOrder.Count > 0;

    internal List<Component> TakeDirty()
    {
        var list = new List<Component>(dirtyOrder);
        dirtyOrder.Clear();
        dirtySet.Clear();
        return list;
    }
}
