using LogicLab.Core.Model;

namespace LogicLab.Core.Components;

/// <summary>
/// Integrated-circuit style block: title header, inputs down the left, outputs down the right.
/// An input named "CLK" is drawn as an edge-triggered clock pin.
/// </summary>
public abstract class Chip : Component
{
    public const double HeaderHeight = 30;
    public const double PinSpacing = 20;
    public const double FirstPinOffset = 40;

    protected Chip(string typeId, string title, IReadOnlyList<string> inputNames, IReadOnlyList<string> outputNames)
        : base(typeId)
    {
        Title = title;
        LayoutPins(inputNames, outputNames);
    }

    public string Title { get; protected set; }

    /// <summary>Additional body width for chips that show their contents. Read during construction, so keep it constant.</summary>
    protected virtual double ExtraWidth => 0;

    protected void LayoutPins(IReadOnlyList<string> inputNames, IReadOnlyList<string> outputNames)
    {
        ClearPins();
        int rows = Math.Max(1, Math.Max(inputNames.Count, outputNames.Count));
        Height = FirstPinOffset + rows * PinSpacing;

        // Rough text metrics (monospace pin labels ~6px/char, title ~7.5px/char) so the core stays UI-agnostic.
        double labels = MaxLength(inputNames) * 6.2 + MaxLength(outputNames) * 6.2 + 40;
        double title = Title.Length * 7.6 + 28;
        Width = Math.Max(80, Math.Ceiling(Math.Max(labels, title) / 20) * 20) + ExtraWidth;

        for (int i = 0; i < inputNames.Count; i++)
            AddInput(inputNames[i], 0, FirstPinOffset + i * PinSpacing, PinSide.Left, inputNames[i] == "CLK");
        for (int i = 0; i < outputNames.Count; i++)
            AddOutput(outputNames[i], Width, FirstPinOffset + i * PinSpacing);
    }

    private static int MaxLength(IReadOnlyList<string> names) =>
        names.Count == 0 ? 0 : names.Max(n => n.TrimStart('~').Length);

    protected static string[] Bus(string prefix, int count) =>
        Enumerable.Range(0, count).Select(i => prefix + i).ToArray();

    protected static string[] Concat(params IEnumerable<string>[] groups) => groups.SelectMany(g => g).ToArray();
}

/// <summary>
/// Chip with memory. Tracks the previous clock level for rising-edge detection and persists it,
/// so reloading a saved circuit never fabricates a clock edge.
/// </summary>
public abstract class SequentialChip : Chip
{
    private bool previousClock;

    [ThreadStatic] private static bool suppressEdges;

    /// <summary>While set (power-on settling), clock inputs adopt their level without registering an edge.</summary>
    internal static bool SuppressEdges
    {
        get => suppressEdges;
        set => suppressEdges = value;
    }

    protected SequentialChip(string typeId, string title, IReadOnlyList<string> inputNames, IReadOnlyList<string> outputNames)
        : base(typeId, title, inputNames, outputNames)
    {
        ClockIndex = inputNames.ToList().IndexOf("CLK");
    }

    protected int ClockIndex { get; }

    /// <summary>Call exactly once per <see cref="Component.Evaluate"/>.</summary>
    protected bool RisingEdge()
    {
        if (ClockIndex < 0) return false;
        bool clock = In(ClockIndex);
        bool rising = clock && !previousClock && !SuppressEdges;
        previousClock = clock;
        return rising;
    }

    public override void Reset() => ResetState(); // the simulator's settle pass then adopts clock levels

    protected abstract void ResetState();

    public override void SaveState(IDictionary<string, string> state)
    {
        state["clk"] = Flag(previousClock);
        SaveMemory(state);
    }

    public override void LoadState(IReadOnlyDictionary<string, string> state)
    {
        previousClock = ReadFlag(state, "clk");
        LoadMemory(state);
    }

    protected abstract void SaveMemory(IDictionary<string, string> state);
    protected abstract void LoadMemory(IReadOnlyDictionary<string, string> state);
}
