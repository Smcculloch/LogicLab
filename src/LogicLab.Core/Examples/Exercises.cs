using LogicLab.Core.Components;
using LogicLab.Core.Electronics;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;
using LogicLab.Core.Simulation;

namespace LogicLab.Core.Examples;

// ---- Check my work ------------------------------------------------------------------------------
//
// Every lesson ends in an exercise, and every exercise has a check. A check is a reader who works the circuit: it flips the
// switches, presses the buttons and looks at the lights, so any wiring that does the job is right, not only the printed answer.
// It works on a copy, and starts that from switched off, so the reader's own circuit is left as it was.

/// <summary>Something that may be the reason why an exercise does not work yet.</summary>
/// <param name="Part">The <see cref="Component.Id"/> of the part it is about.</param>
public sealed record ExerciseHint(string Text, Guid? Part = null);

/// <summary>What came of checking an exercise: whether it is solved, what happened, and where to look if it is not.</summary>
public sealed record ExerciseResult(bool IsSolved, string Message, IReadOnlyList<ExerciseHint> Hints);

public static partial class ExampleCircuits
{
    /// <summary>
    /// Copies the circuit and returns the check of the lesson's exercise. The check can take seconds, since some circuits must be
    /// watched for a while, and touches only the copy: run it on another thread.
    /// </summary>
    public static Func<ExerciseResult> PrepareCheck(Example lesson, Circuit circuit)
    {
        var check = lesson.Check ?? throw new ArgumentException("This example has no exercise.", nameof(lesson));
        var document = CircuitSerializer.ToDocument(circuit);
        return () =>
        {
            var attempt = new Attempt(CircuitSerializer.Load(document).Circuit, lesson);
            try
            {
                return new ExerciseResult(true, check(attempt), []);
            }
            catch (NotYetException e)
            {
                return new ExerciseResult(false, e.Message, attempt.LookForReasons(e.Part));
            }
        };
    }
}

/// <summary>Ends a check at the first thing that is not as it should be.</summary>
internal sealed class NotYetException(string message, Component? part = null) : Exception(message)
{
    public Component? Part { get; } = part;
}

/// <summary>The reader's circuit, and hands to work it with.</summary>
internal sealed class Attempt
{
    private const double Tick = 0.015;

    private readonly Example lesson;
    private readonly List<Breadboard> boards;

    public Attempt(Circuit circuit, Example lesson)
    {
        this.lesson = lesson;
        Circuit = circuit;
        Sim = new Simulator(circuit);
        Sim.Reset();
        boards = [.. circuit.Components.OfType<Breadboard>().OrderBy(b => b.Y)];
    }

    public Circuit Circuit { get; }
    public Simulator Sim { get; }

    /// <summary>The same lesson as it was at the start.</summary>
    public Attempt Untouched() => new(lesson.Build(), lesson);

    // ---- Finding parts ----

    public T Part<T>(string? label = null, int? board = null, Func<T, bool>? where = null, string? what = null) where T : Component
    {
        var found = Circuit.Components.OfType<T>().FirstOrDefault(c => (label is null || c.Label == label)
            && (board is not { } b || BoardOf(c) == b) && (where is null || where(c)));
        if (found is not null) return found;
        string name = what ?? (label is null ? "one of the lesson's parts" : $"the part called \"{label}\"");
        throw new NotYetException($"I cannot find {name}. File > Start Lesson Again brings back all that is gone.");
    }

    /// <summary>The light of a colour.</summary>
    public LightEmittingDiode Light(string color) => Part<LightEmittingDiode>(where: l => l.Color == color, what: $"the {color.ToLowerInvariant()} light");

    /// <summary>A light by its label, on one of the boards.</summary>
    public LightEmittingDiode Light(int board, string label) => Part<LightEmittingDiode>(label, board);

    public double Meter => Part<Voltmeter>().Reading;

    /// <summary>The board a part is on, counted from the top.</summary>
    private int BoardOf(Component c) => boards.FindIndex(b => c.Bounds.Center.Y > b.Y - 5 && c.Bounds.Center.Y < b.Y + b.Height + 5);

    // ---- Working it ----

    public void Run(double seconds)
    {
        for (double t = 0; t < seconds - 1e-9; t += Tick) Sim.Run(Tick);
    }

    /// <summary>Works a switch or a button.</summary>
    public void Set(string label, bool on, int? board = null) => Set(Switch(label, board), on);

    private Component Switch(string label, int? board = null) => Part<Component>(label, board, c => c is ToggleSwitch or PushButton or SlideSwitch or TactileButton or TwoWaySwitch);

    private void Set(Component part, bool on)
    {
        switch (part)
        {
            case ToggleSwitch s: s.IsOn = on; break;
            case PushButton b: b.Interact(on ? InteractionKind.Press : InteractionKind.Release, default); break;
            case SlideSwitch s: s.IsOn = on; break;
            case TactileButton b: b.IsPressed = on; break;
            case TwoWaySwitch s: s.IsUp = on; break;
        }
        Circuit.MarkDirty(part);
        if (!Sim.Propagate()) throw new NotYetException("The circuit never settles: a loop of gates keeps changing its mind.", part);
    }

    public void Press(string label, int? board = null)
    {
        Set(label, true, board);
        if (boards.Count > 0) Run(0.06);
        Set(label, false, board);
        if (boards.Count > 0) Run(0.06);
    }

    /// <summary>Sets the switches of a number, which are called by what each is worth: A4, A2, A1.</summary>
    public void SetNumber(string prefix, int value, int[] worths, int? board = null)
    {
        foreach (int worth in worths) Set($"{prefix}{worth}", (value & worth) != 0, board);
    }

    public void Dial(int value)
    {
        var dip = Part<DipSwitch>();
        dip.Value = value;
        Circuit.MarkDirty(dip);
        Sim.Propagate();
    }

    // ---- Looking ----

    /// <summary>Whether a light is on, once its glow has settled.</summary>
    public bool IsLit(Component light)
    {
        if (light is LightEmittingDiode led)
        {
            Run(0.15);
            return led.IsLit;
        }
        return ((Led)light).IsLit;
    }

    public int Shows(string display) => Part<NumberDisplay>(display).Inputs.Select((p, i) => p.Value ? 1 << i : 0).Sum();

    /// <summary>The number that the lights show which are called by what each is worth.</summary>
    public int Number(int board) => Circuit.Components.OfType<LightEmittingDiode>()
        .Where(l => l.IsLit && l.Label is "8" or "4" or "2" or "1" && BoardOf(l) == board).Sum(l => l.Label[0] - '0');

    /// <summary>The number a row of lights shows, the highest bit on the left.</summary>
    public int Row(string color) => Circuit.Components.OfType<LightEmittingDiode>().Where(l => l.Color == color).OrderBy(l => l.Bounds.Center.X)
        .Aggregate(0, (n, l) => n * 2 + (l.IsLit ? 1 : 0));

    /// <summary>Whether two terminals are joined, by wires or strips.</summary>
    public static bool AreJoined(Pin a, Pin b) => a.IsJoined && b.IsJoined && a.NetworkNode == b.NetworkNode;

    /// <summary>
    /// What <paramref name="read"/> gives, one after another: each value that lasts longer than the glow of the lights before it,
    /// until there are <paramref name="count"/> of them or the time is up.
    /// </summary>
    public List<int> Watch(int count, double seconds, Func<int> read)
    {
        var seen = new List<int>();
        int steady = 0, last = -1;
        for (double t = 0; t < seconds && seen.Count < count; t += Tick)
        {
            Sim.Run(Tick);
            int now = read();
            steady = now == last ? steady + 1 : 0;
            last = now;
            if (steady == 6 && (seen.Count == 0 || seen[^1] != now)) seen.Add(now);
        }
        return seen;
    }

    // ---- Judging ----

    public static void Expect(bool isSo, string otherwise, Component? part = null)
    {
        if (!isSo) throw new NotYetException(otherwise, part);
    }

    /// <summary>Checks a light against a rule for every way to set the switches.</summary>
    public void ExpectRule(Component light, Func<bool[], bool> rule, string[] switches, int? board = null)
    {
        var parts = switches.Select(s => Switch(s, board)).ToList();
        // From all on to all off: a light that never comes on is found out first by the case that people try first.
        for (int v = (1 << parts.Count) - 1; v >= 0; v--)
        {
            var on = parts.Select((_, i) => (v >> i & 1) != 0).ToArray();
            for (int i = 0; i < on.Length; i++) Set(parts[i], on[i]);
            bool wanted = rule(on);
            Expect(IsLit(light) == wanted, $"With {Join(parts.Zip(on, State))}, {Name(light)} should be {(wanted ? "on, but it is off" : "off, but it is on")}.", light);
        }
    }

    private static string State(Component part, bool on) => part switch
    {
        TwoWaySwitch => $"{part.Label} at {(on ? 1 : 0)}",
        PushButton or TactileButton => $"{part.Label} {(on ? "pressed" : "not pressed")}",
        _ => $"{part.Label} {(on ? "on" : "off")}",
    };

    private static string Join(IEnumerable<string> items)
    {
        var list = items.ToList();
        return list.Count < 2 ? string.Concat(list) : $"{string.Join(", ", list[..^1])} and {list[^1]}";
    }

    /// <summary>Checks that numbers go up by one, and begin again at 0 after the highest.</summary>
    public static void ExpectCounting(List<int> seen, int wanted, int highest, string what, Component part, bool mayEndEarlier = false)
    {
        string shown = seen.Count == 0 ? "nothing that stays" : string.Join(", ", seen);
        Expect(seen.Count > 1, $"{what} should count, but nothing changes.", part);
        for (int i = 1; i < seen.Count; i++)
        {
            bool next = seen[i] == seen[i - 1] + 1 && seen[i] <= highest || seen[i] == 0 && (seen[i - 1] == highest || mayEndEarlier && seen[i - 1] == 9);
            Expect(next, $"{what} should count one at a time from 0 to {highest}, but went {string.Join(", ", seen[..(i + 1)].TakeLast(5))}.", part);
        }
        Expect(seen.Count >= wanted, $"{what} should keep counting, but showed only {shown}.", part);
    }

    // ---- Looking for the reason ----

    private const int MostHints = 3;

    /// <summary>
    /// What is wrong with the circuit whatever it is meant to do: loose ends, legs in the wrong hole, a light in backwards. The
    /// nearest to <paramref name="focus"/>, the part that did not do as it should, come first.
    /// </summary>
    public IReadOnlyList<ExerciseHint> LookForReasons(Component? focus)
    {
        var found = new List<(int Rank, Component Part, string Text)>();
        FindMoved(found);
        FindBadlyJoined(found);
        FindLooseInputs(focus, found);
        double Away(Component c) => focus is null ? 0 : (c.Bounds.Center - focus.Bounds.Center).Length;
        return [.. found.DistinctBy(f => f.Text).OrderBy(f => f.Rank).ThenBy(f => Away(f.Part)).Take(MostHints).Select(f => new ExerciseHint(f.Text, f.Part.Id))];
    }

    /// <summary>Parts that are in other holes than at the start: easily done, with a click that slips.</summary>
    private void FindMoved(List<(int, Component, string)> found)
    {
        if (boards.Count == 0) return;
        var before = Untouched();
        foreach (var group in Circuit.Components.OfType<ElectricalPart>().Where(p => p.PlugsIn).GroupBy(p => p.TypeId))
        {
            // Leave out those that are where they were: what remains is paired with the nearest.
            var moved = group.Select(p => (Part: p, Holes: Holes(p))).ToList();
            var left = before.Circuit.Components.OfType<ElectricalPart>().Where(p => p.TypeId == group.Key).Select(p => (Part: p, Holes: before.Holes(p))).ToList();
            foreach (var now in moved.ToList())
            {
                int same = left.FindIndex(then => now.Holes.Order().SequenceEqual(then.Holes.Order()));
                if (same < 0) continue;
                left.RemoveAt(same);
                moved.Remove(now);
            }
            foreach (var (now, holes) in moved)
            {
                if (left.Count == 0) break;
                var then = left.MinBy(t => (t.Part.Bounds.Center - now.Bounds.Center).Length);
                left.Remove(then);
                string place = holes.All(h => h == NoHole) ? "not in the board" : $"in {Join(holes.Distinct())}";
                found.Add((1, now, now.Legs.Count > 4
                    ? $"{Name(now, true)} has moved. Its pin 1 was in {then.Holes[0]} when the lesson began."
                    : $"{Name(now, true)} has moved. It was in {Join(then.Holes.Distinct())} when the lesson began, and is {place} now."));
            }
        }
    }

    private const string NoHole = "no hole";

    private List<string> Holes(ElectricalPart part) =>
        [.. part.Legs.Select(l => HoleName(Breadboard.FindHole(Circuit, part.LocalToWorld(l.Local.X, l.Local.Y))))];

    private string HoleName(Pin? hole) => hole is null ? NoHole
        : boards.Count == 1 ? hole.Name
        : $"{hole.Name} of the {(boards.IndexOf((Breadboard)hole.Owner), boards.Count) switch { (0, _) => "top", (1, 3) => "middle", _ => "bottom" }} board";

    private void FindBadlyJoined(List<(int, Component, string)> found)
    {
        foreach (var part in Circuit.Components.OfType<ElectricalPart>())
        {
            if (part is LightEmittingDiode { IsBurnt: true })
                found.Add((0, part, $"{Name(part, true)} has burnt out. Click it and choose Replace LED."));
            if (part is Multimeter { IsFuseBlown: true })
                found.Add((0, part, $"{Name(part, true)} has a blown fuse. Click it and choose Replace fuse."));
            if (part.PlugWarning is { } badlyPlugged) found.Add((0, part, $"{Name(part, true)}: {badlyPlugged}"));
            // The junction lesson has a diode that is backwards on purpose.
            if (part is DiodeBase diode && (part is LightEmittingDiode || part.Label.StartsWith("My ", StringComparison.Ordinal)) && diode.Anode.IsJoined && diode.Cathode.IsJoined && diode.Anode.Voltage < diode.Cathode.Voltage - 0.5)
                found.Add((2, part, $"{Name(part, true)} is in backwards. Current goes only from its + side to its − side, and here the − side has the higher voltage."));

            if (part is Resistor or DiodeBase or Capacitor or Transistor or Mosfet or MaterialSample)
                foreach (var pin in part.Terminals.Where(t => !t.IsJoined))
                {
                    var leg = part.IsPhysical ? part.Legs.FirstOrDefault(l => l.Terminal == pin) : default;
                    string where = !part.IsPhysical ? $"Nothing is joined to {Name(part)} at {SideOf(pin)}."
                        : Breadboard.FindHole(Circuit, part.LocalToWorld(leg.Local.X, leg.Local.Y)) is { } hole
                            ? $"{Name(part, true)} has a leg in {HoleName(hole)}, and nothing else is in that strip."
                            : $"{Name(part, true)} has a leg that is in no hole.";
                    found.Add((3, part, where));
                }
            else if (part.PlugWarning is null && part.Warning is { } warning) found.Add((4, part, $"{Name(part, true)}: {warning}"));
        }
    }

    private static string SideOf(Pin pin) => pin.WorldSide switch
    {
        PinSide.Left => "the left",
        PinSide.Right => "the right",
        PinSide.Top => "the top",
        _ => "the bottom",
    };

    /// <summary>Follows the wires back from the part that did wrong to inputs that nothing goes into.</summary>
    private void FindLooseInputs(Component? focus, List<(int, Component, string)> found)
    {
        if (focus is null || focus.Inputs.Count == 0) return;
        var visited = new HashSet<Component> { focus };
        var waiting = new Queue<Component>(visited);
        while (waiting.TryDequeue(out var part))
            foreach (var pin in part.Inputs)
            {
                if (!pin.IsConnected && !MayBeLoose(pin)) found.Add((3, part, $"Nothing goes into {InputName(pin)} yet."));
                else if (pin.IsConnected && visited.Add(pin.Wires[0].From.Owner)) waiting.Enqueue(pin.Wires[0].From.Owner);
            }
        foreach (var part in Circuit.Components.Where(c => c.Label.StartsWith("My ", StringComparison.Ordinal) && c.Outputs.Count > 0 && c.Outputs.All(o => !o.IsConnected)))
            found.Add((3, part, $"What comes out of {Name(part)} goes nowhere yet."));
    }

    /// <summary>Inputs that a circuit can do without: loading a counter, clearing a flip-flop, the carry into the first adder.</summary>
    private static bool MayBeLoose(Pin pin) => pin.Owner is Counter4 ? pin.Name != "CLR"
        : pin.Name is "CLR" or "Cin" && pin.Owner.Inputs.Any(i => i.IsConnected);

    private static string InputName(Pin pin) => pin.Owner switch
    {
        { Inputs.Count: 1 } => Name(pin.Owner),
        Gate { Inputs.Count: 2 } => $"the {(pin.Index == 0 ? "upper" : "lower")} input of {Name(pin.Owner)}",
        _ => $"{pin.Name} of {Name(pin.Owner)}",
    };

    /// <summary>What to call a part: by its label, or by what can be seen of it.</summary>
    private static string Name(Component part, bool first = false)
    {
        string the = first ? "The" : "the";
        return part switch
        {
            LightEmittingDiode or Led when part.Label.Length > 0 => $"{the} light \"{part.Label}\"",
            _ when part.Label.Length > 0 => part.Label,
            LightEmittingDiode l => $"{the} {l.Color.ToLowerInvariant()} light",
            Led l => $"{the} {l.Color.ToLowerInvariant()} light",
            Resistor r => $"{the} {Units.Format(r.Resistance, "Ω")} resistor",
            Capacitor c => $"{the} {Units.Format(c.Capacitance, "F")} capacitor",
            _ => $"{the} {ComponentRegistry.Describe(part)?.DisplayName ?? part.TypeId}",
        };
    }
}
