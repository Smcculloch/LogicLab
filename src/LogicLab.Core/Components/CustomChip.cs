using System.Globalization;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;
using LogicLab.Core.Simulation;

namespace LogicLab.Core.Components;

/// <summary>
/// A chip the user made, with its own copy of the circuit inside. When its inputs change, the inside settles completely
/// before the outputs do, so from outside it has one unit of gate delay like any other chip.
/// </summary>
public sealed class CustomChip : Chip
{
    public const string TypeIdentifier = "CUSTOM";

    private Circuit inside = null!;
    private Simulator simulator = null!;
    private ChipInputs inputPins = null!;

    /// <summary>For each output pin, the output inside that drives it.</summary>
    private Pin?[] drivers = [];

    public CustomChip(ChipSet chips, Guid id) : base(TypeIdentifier, "CHIP", [], []) =>
        Use(chips, chips.Find(id) ?? throw new ArgumentException("There is no such chip.", nameof(id)));

    public ChipDefinition Definition { get; private set; } = null!;

    /// <summary>The set the definition is from, with the chips inside it.</summary>
    public ChipSet Chips { get; private set; } = null!;

    /// <summary>How the palette and the properties panel describe it.</summary>
    public ComponentInfo Info { get; private set; } = null!;

    /// <summary>True when the circuit inside does not settle (a loop that oscillates).</summary>
    public bool IsUnstable { get; private set; }

    /// <summary>Takes the shape and contents of a definition. Only while no wires are attached.</summary>
    internal void Use(ChipSet chips, ChipDefinition definition)
    {
        Chips = chips;
        Definition = definition;
        Info = Describe(chips, definition);
        Title = definition.Name;
        LayoutPins([.. definition.InputNames], [.. definition.OutputNames]);

        var contents = new CircuitDocument { Components = [.. definition.Components], Wires = [.. definition.Wires] };
        inside = CircuitSerializer.Load(contents, new Circuit(chips)).Circuit;

        // The switches, buttons and clocks inside give way to this chip's input pins.
        inputPins = inside.Add(new ChipInputs(definition.Inputs.Count));
        for (int i = 0; i < definition.Inputs.Count; i++)
        {
            var port = definition.Inputs[i];
            foreach (var wire in inside.Find(port.Component)?.Outputs[port.Pin].Wires.ToList() ?? [])
                inside.Connect(inputPins.Outputs[i], wire.To);
        }
        drivers = [.. definition.Outputs.Select(p => inside.Find(p.Component)?.Inputs[p.Pin].Wires.FirstOrDefault()?.From)];
        foreach (var part in inside.Components.Where(c => ChipDefinition.IsInput(c) || ChipDefinition.IsOutput(c) || c is Note).ToList())
            inside.Remove(part);

        simulator = new Simulator(inside);
        IsUnstable = !simulator.SettleLogic();
        CopyOutputs();
        foreach (var pin in Outputs) pin.Value = pin.Next;
    }

    /// <summary>A palette entry for one of these chips.</summary>
    public static ComponentInfo Describe(ChipSet chips, ChipDefinition definition) =>
        new(TypeIdentifier, definition.Name, PaletteGroup.Chips, ComponentRegistry.CategoryMyChips,
            definition.Description.Length > 0 ? definition.Description : "A chip made of a circuit. Double-click it to see and change what is inside.",
            () => new CustomChip(chips, definition.Id), CircuitStyle.Schematic);

    public override void Evaluate()
    {
        for (int i = 0; i < Inputs.Count; i++)
        {
            if (inputPins.Levels[i] == In(i)) continue;
            inputPins.Levels[i] = In(i);
            inside.MarkDirty(inputPins);
        }
        IsUnstable = !simulator.PropagateLogic();
        CopyOutputs();
    }

    private void CopyOutputs()
    {
        for (int i = 0; i < drivers.Length; i++) Out(i, drivers[i]?.Value ?? false);
    }

    /// <summary>
    /// Back to how it was when new. A latch made of gates remembers in its wires, so those go low too; the circuit
    /// around the chip then settles and passes its inputs in again.
    /// </summary>
    public override void Reset()
    {
        Array.Clear(inputPins.Levels);
        foreach (var part in inside.Components)
        {
            part.Reset();
            foreach (var pin in part.Outputs) pin.Value = pin.Next = false;
        }
        IsUnstable = !simulator.SettleLogic();
        CopyOutputs();
    }

    // ---- State ------------------------------------------------------------------------------
    //
    // Everything inside, all the way down, in one flat dictionary: "levels" holds the output levels of each part, in
    // order, and "3.q" is entry "q" of part 3, which may itself be a chip.

    internal const string VersionKey = "version";
    private const string LevelsKey = "levels";

    public override void SaveState(IDictionary<string, string> state)
    {
        state[VersionKey] = Definition.Fingerprint;
        state[LevelsKey] = string.Join('.', inside.Components.Select(Pack));
        var part = new Dictionary<string, string>();
        for (int i = 0; i < inside.Components.Count; i++)
        {
            part.Clear();
            inside.Components[i].SaveState(part);
            foreach (var (key, value) in part) state[$"{i.ToString(CultureInfo.InvariantCulture)}.{key}"] = value;
        }
    }

    public override void LoadState(IReadOnlyDictionary<string, string> state)
    {
        // Saved by another version of the chip, the parts would not match: start afresh instead.
        if (state.GetValueOrDefault(VersionKey) != Definition.Fingerprint) return;

        var parts = new Dictionary<int, Dictionary<string, string>>();
        foreach (var (key, value) in state)
        {
            int dot = key.IndexOf('.');
            if (dot <= 0 || !int.TryParse(key.AsSpan(0, dot), NumberStyles.None, CultureInfo.InvariantCulture, out int index)) continue;
            if (!parts.TryGetValue(index, out var part)) parts[index] = part = [];
            part[key[(dot + 1)..]] = value;
        }
        foreach (var (index, part) in parts)
            if (index < inside.Components.Count) inside.Components[index].LoadState(part);

        // Level by part, so that a chip inside that has gained a pin since does not upset the others.
        string[] levels = (state.GetValueOrDefault(LevelsKey) ?? "").Split('.');
        for (int i = 0; i < Math.Min(levels.Length, inside.Components.Count); i++) Unpack(levels[i], inside.Components[i]);
        for (int i = 0; i < inputPins.Levels.Length; i++) inputPins.Levels[i] = inputPins.Outputs[i].Value;
        IsUnstable = !simulator.SettleLogic();
        CopyOutputs();
    }

    /// <summary>A part's output levels, four to a hexadecimal digit.</summary>
    private static string Pack(Component part) =>
        string.Concat(part.Outputs.Chunk(4).Select(pins => pins.Select((p, i) => p.Value ? 1 << i : 0).Sum().ToString("X1", CultureInfo.InvariantCulture)));

    private static void Unpack(string levels, Component part)
    {
        foreach (var pin in part.Outputs)
            if (pin.Index / 4 < levels.Length && Uri.IsHexDigit(levels[pin.Index / 4]))
                pin.Next = pin.Value = (Convert.ToInt32(levels[pin.Index / 4].ToString(), 16) >> pin.Index % 4 & 1) != 0;
    }

    /// <summary>Stands inside a chip for its input pins.</summary>
    private sealed class ChipInputs : Component
    {
        public ChipInputs(int count) : base("CHIP_INPUTS")
        {
            Levels = new bool[count];
            for (int i = 0; i < count; i++) AddOutput("", 0, 0);
        }

        public bool[] Levels { get; }

        public override void Evaluate()
        {
            for (int i = 0; i < Levels.Length; i++) Out(i, Levels[i]);
        }
    }
}
