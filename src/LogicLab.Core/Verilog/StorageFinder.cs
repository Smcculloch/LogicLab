using LogicLab.Core.Components;
using LogicLab.Core.Model;

namespace LogicLab.Core.Verilog;

/// <summary>What a chip made of looped gates turns out to be: one bit of memory.</summary>
/// <param name="Initial">What the bit is when the power comes on.</param>
/// <param name="Inverted">For each output, whether it is the opposite of the bit.</param>
internal abstract record StorageBit(bool Initial, bool[] Inverted)
{
    /// <summary>Whether the outputs follow the inputs without waiting for a clock's edge.</summary>
    public abstract bool IsLatch { get; }

    /// <summary>What the bit becomes when one input has changed.</summary>
    public abstract bool Next(bool value, int inputs, int changed);

    public virtual bool Output(int output, bool value, int inputs) => value ^ Inverted[output];

    protected static bool Level(int inputs, int input) => (inputs >> input & 1) != 0;
}

/// <summary>A flip-flop, which takes D at the clock's edge, or a latch, which follows it for as long as the clock is on.</summary>
/// <param name="ClockActive">The level of the clock that counts: the one it goes to at the edge, or a latch follows D at.</param>
/// <param name="Force">The input that sets the bit to its initial value at any time, or -1.</param>
/// <param name="ForceActive">The level of that input that does it.</param>
internal sealed record DataBit(bool IsLatch, int Data, int Clock, bool ClockActive, int Force, bool ForceActive, bool Initial, bool[] Inverted) : StorageBit(Initial, Inverted)
{
    public override bool IsLatch { get; } = IsLatch;

    public override bool Next(bool value, int inputs, int changed) =>
        Force >= 0 && Level(inputs, Force) == ForceActive ? Initial
        : Level(inputs, Clock) == ClockActive && (IsLatch || changed == Clock) ? Level(inputs, Data)
        : value;
}

/// <summary>A latch with an input that sets the bit and one that clears it.</summary>
/// <param name="WhenBoth">What each output is while both are on, when the two sides fight.</param>
internal sealed record SetResetBit(int Set, bool SetActive, int Reset, bool ResetActive, bool[] WhenBoth, bool Initial, bool[] Inverted) : StorageBit(Initial, Inverted)
{
    public override bool IsLatch => true;

    public bool Both(int inputs) => Level(inputs, Set) == SetActive && Level(inputs, Reset) == ResetActive;

    public override bool Next(bool value, int inputs, int changed) =>
        Both(inputs) ? value : Level(inputs, Set) == SetActive || (Level(inputs, Reset) != ResetActive && value);

    public override bool Output(int output, bool value, int inputs) => Both(inputs) ? WhenBoth[output] : base.Output(output, value, inputs);
}

/// <summary>
/// Recognises flip-flops and latches made of gates. Tools that make real chips cannot work with loops of gates, so these have
/// to be written down as what they are. It does not matter how they are made: the chip is put through every state it can
/// get into, by every change of one input, and has to do the same as a flip-flop in all of them.
/// </summary>
internal static class StorageFinder
{
    private const int MaxInputs = 3, MaxOutputs = 31, MaxStates = 512;

    private sealed record State(int Inputs, int Outputs, int[] Next);

    public static StorageBit? Find(ChipSet chips, ChipDefinition chip)
    {
        if (chip.Inputs.Count is < 2 or > MaxInputs || chip.Outputs.Count > MaxOutputs || Explore(chips, chip) is not { } states) return null;
        return DataBits(states, chip).Concat(chip.Inputs.Count == 2 ? SetResetBits(states, chip) : []).FirstOrDefault(bit => Behaves(states, bit));
    }

    private static bool[] Outputs(State state, ChipDefinition chip) => [.. Enumerable.Range(0, chip.Outputs.Count).Select(o => (state.Outputs >> o & 1) != 0)];

    /// <summary>Every flip-flop and D latch it could be.</summary>
    private static IEnumerable<StorageBit> DataBits(List<State> states, ChipDefinition chip)
    {
        int inputs = chip.Inputs.Count;
        bool[] first = Outputs(states[0], chip), inverted = [.. first.Select(o => o != first[0])];
        return from isLatch in new[] { false, true }
               from data in Enumerable.Range(0, inputs)
               from clock in Enumerable.Range(0, inputs)
               from force in Enumerable.Range(-1, inputs + 1)
               // Every input has to have a job.
               where data != clock && force != data && force != clock && inputs == (force < 0 ? 2 : 3)
               from clockActive in new[] { true, false }
               from forceActive in force < 0 ? [true] : new[] { true, false }
               select new DataBit(isLatch, data, clock, clockActive, force, forceActive, first[0], inverted);
    }

    /// <summary>Every latch it could be that one input sets and the other clears.</summary>
    private static IEnumerable<StorageBit> SetResetBits(List<State> states, ChipDefinition chip) =>
        from set in new[] { 0, 1 }
        from setActive in new[] { true, false }
        from resetActive in new[] { true, false }
        let both = (setActive ? 1 << set : 0) | (resetActive ? 2 >> set : 0)
        let fighting = states.Find(s => s.Inputs == both)
        let calm = states.Find(s => s.Inputs != both)
        where fighting is not null && calm is not null
        let levels = Outputs(calm, chip)
        from initial in new[] { false, true }
        select new SetResetBit(set, setActive, 1 - set, resetActive, Outputs(fighting, chip), initial, [.. levels.Select(o => o != levels[0])]);

    /// <summary>Every state the chip can get into from power-on, and where each input takes it; null if there is no end to them.</summary>
    private static List<State>? Explore(ChipSet chips, ChipDefinition definition)
    {
        var chip = new CustomChip(chips, definition.Id);
        chip.Reset();
        if (chip.IsUnstable) return null;

        var numbers = new Dictionary<string, int>();
        var saved = new List<Dictionary<string, string>>();
        var states = new List<State>();
        int Number(int levels)
        {
            var state = new Dictionary<string, string>();
            chip.SaveState(state);
            string key = $"{levels}|" + string.Join('|', state.OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => $"{s.Key}={s.Value}"));
            if (numbers.TryGetValue(key, out int number)) return number;
            numbers[key] = number = states.Count;
            int outputs = 0;
            foreach (var pin in chip.Outputs)
                if (pin.Next) outputs |= 1 << pin.Index;
            states.Add(new State(levels, outputs, new int[definition.Inputs.Count]));
            saved.Add(state);
            return number;
        }

        Number(0);
        for (int from = 0; from < states.Count; from++)
        {
            if (states.Count > MaxStates) return null;
            for (int input = 0; input < definition.Inputs.Count; input++)
            {
                chip.LoadState(saved[from]);
                int levels = states[from].Inputs ^ 1 << input;
                foreach (var pin in chip.Inputs) pin.Value = (levels >> pin.Index & 1) != 0;
                chip.Evaluate();
                if (chip.IsUnstable) return null;
                states[from].Next[input] = Number(levels);
            }
        }
        return states;
    }

    /// <summary>Follows both through every state side by side.</summary>
    private static bool Behaves(List<State> states, StorageBit bit)
    {
        var seen = new HashSet<(int, bool)>();
        var waiting = new Stack<(int State, bool Value)>();
        waiting.Push((0, bit.Initial));
        while (waiting.TryPop(out var at))
        {
            if (!seen.Add(at)) continue;
            var (inputs, outputs, next) = states[at.State];
            for (int o = 0; o < bit.Inverted.Length; o++)
                if ((outputs >> o & 1) != 0 != bit.Output(o, at.Value, inputs)) return false;
            for (int input = 0; input < next.Length; input++)
                waiting.Push((next[input], bit.Next(at.Value, inputs ^ 1 << input, input)));
        }
        // A chip whose output never changes would pass for anything.
        return seen.Any(s => s.Item2 != bit.Initial);
    }
}
