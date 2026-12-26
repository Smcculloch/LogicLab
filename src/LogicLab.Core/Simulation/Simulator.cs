using LogicLab.Core.Components;
using LogicLab.Core.Electronics;
using LogicLab.Core.Model;

namespace LogicLab.Core.Simulation;

/// <summary>Implemented by components whose output changes with simulated time.</summary>
public interface IClockSource
{
    double Frequency { get; }

    /// <summary>Advances time; returns true if the output toggled. Toggles at most once per call.</summary>
    bool Advance(double seconds);

    /// <summary>Forces an immediate toggle (single stepping).</summary>
    void Toggle();
}

/// <summary>
/// Event-driven, unit-delay simulator. Each wave evaluates every dirty component against the current signal
/// values, then commits all output changes together, so feedback loops (latches, oscillators) behave like
/// real hardware with gate delay. Breadboard parts are solved separately by <see cref="Electrical"/>.
/// </summary>
public sealed class Simulator(Circuit circuit)
{
    public Circuit Circuit { get; } = circuit;

    /// <summary>The analogue side: voltages and currents of the breadboard parts.</summary>
    public ElectricalNetwork Electrical => electrical ??= new(Circuit);

    private ElectricalNetwork? electrical; // made when first asked for: the circuits inside chips never need one
    private List<Component> current = [], next = [];
    private readonly List<Component> unstableChips = [];

    /// <summary>Waves allowed per <see cref="Propagate"/> before the circuit is declared unstable.</summary>
    public int MaxWaves { get; set; } = 1000;

    /// <summary>Upper bound on clock sub-steps per <see cref="Run"/> call.</summary>
    public int MaxSubSteps { get; set; } = 256;

    /// <summary>True when the last propagation did not settle (e.g. a ring oscillator).</summary>
    public bool IsUnstable { get; private set; }

    /// <summary>Incremented whenever any signal changes; lets views skip redundant repaints.</summary>
    public long Generation { get; private set; }

    public double Time { get; private set; }

    /// <summary>
    /// Evaluates dirty components until the circuit settles, and re-solves the breadboard parts if anything about
    /// them changed (with time standing still). Returns false if the logic failed to settle.
    /// </summary>
    public bool Propagate()
    {
        bool settled = PropagateLogic();
        if (Circuit.TakeElectricalDirty() | Electrical.PlacementChanged())
        {
            Electrical.SolveStatic();
            Generation++;
        }
        return settled;
    }

    internal bool PropagateLogic()
    {
        Circuit.TakeDirty(current);
        unstableChips.Clear();
        int waves = 0;

        while (current.Count > 0)
        {
            if (waves++ >= MaxWaves)
            {
                foreach (var c in current)
                {
                    c.IsQueued = false;
                    Circuit.MarkDirty(c);
                }
                IsUnstable = true;
                return false;
            }

            // A symmetric feedback loop (e.g. an SR latch powered up with both outputs equal) can flip
            // back and forth forever under simultaneous updates. Real hardware breaks the tie through
            // unequal delays; after half the budget we emulate that by committing one component at a time.
            bool sequential = waves > MaxWaves / 2;

            next.Clear();
            foreach (var c in current) c.IsQueued = false;
            if (!sequential)
            {
                foreach (var c in current)
                {
                    c.ReadInputs();
                    c.Evaluate();
                }
            }
            foreach (var c in current)
            {
                if (sequential)
                {
                    c.ReadInputs();
                    c.Evaluate();
                }
                if (c is CustomChip { IsUnstable: true }) unstableChips.Add(c);
                foreach (var output in c.outputs)
                {
                    if (output.Next == output.Value) continue;
                    output.Value = output.Next;
                    Generation++;
                    foreach (var wire in output.wires)
                    {
                        var target = wire.To.Owner;
                        if (target.IsQueued) continue;
                        target.IsQueued = true;
                        next.Add(target);
                    }
                }
            }
            (current, next) = (next, current);
        }

        // A chip whose inside oscillates makes the whole circuit unstable. It gets another try next time.
        IsUnstable = false;
        foreach (var chip in unstableChips)
        {
            if (chip is not CustomChip { IsUnstable: true }) continue;
            Circuit.MarkDirty(chip);
            IsUnstable = true;
        }
        return !IsUnstable;
    }

    /// <summary>
    /// Advances simulated time by <paramref name="seconds"/>, splitting into sub-steps so every clock edge
    /// is propagated before the next one.
    /// </summary>
    public void Run(double seconds)
    {
        var clocks = Circuit.Components.OfType<IClockSource>().ToList();
        if (seconds <= 0)
        {
            Propagate();
            return;
        }
        if (clocks.Count == 0)
        {
            Propagate();
            Time += seconds;
            AdvanceElectrical(seconds);
            return;
        }

        double maxFrequency = clocks.Max(c => c.Frequency);
        int steps = Math.Clamp((int)Math.Ceiling(seconds * maxFrequency * 2 + 1e-9), 1, MaxSubSteps);
        double dt = seconds / steps;
        for (int i = 0; i < steps; i++)
        {
            Time += dt;
            foreach (var clock in clocks)
                if (clock.Advance(dt))
                    Circuit.MarkDirty((Component)clock);
            Propagate();
        }
        AdvanceElectrical(seconds);
    }

    /// <summary>Lets time pass for capacitors, LEDs' persistence and microcontrollers.</summary>
    private void AdvanceElectrical(double seconds)
    {
        if (!Electrical.HasParts) return;
        if (Electrical.IsDynamic)
        {
            Circuit.TakeElectricalDirty();
            Electrical.Advance(seconds);
            Generation++;
        }
        else if (Circuit.TakeElectricalDirty() | Electrical.PlacementChanged())
        {
            Electrical.SolveStatic();
            Generation++;
        }
    }

    /// <summary>Toggles every clock twice, producing one full pulse (and one rising edge).</summary>
    public void StepClock()
    {
        var clocks = Circuit.Components.OfType<IClockSource>().ToList();
        for (int half = 0; half < 2; half++)
        {
            foreach (var clock in clocks)
            {
                clock.Toggle();
                Circuit.MarkDirty((Component)clock);
            }
            Propagate();
        }
    }

    /// <summary>
    /// Settles every component as if power had just been applied: memory keeps its contents and clock
    /// inputs take on their current level without counting as an edge, so chained flip-flops do not glitch.
    /// </summary>
    public bool Settle()
    {
        bool before = SequentialChip.SuppressEdges; // chips settle their insides while the circuit around them settles
        SequentialChip.SuppressEdges = true;
        try
        {
            Circuit.MarkAllDirty();
            return Propagate();
        }
        finally
        {
            SequentialChip.SuppressEdges = before;
            Generation++;
        }
    }

    /// <summary><see cref="Settle"/> for the circuit inside a chip, which has no electrical side.</summary>
    internal bool SettleLogic()
    {
        bool before = SequentialChip.SuppressEdges;
        SequentialChip.SuppressEdges = true;
        try
        {
            Circuit.MarkAllDirty();
            return PropagateLogic();
        }
        finally
        {
            SequentialChip.SuppressEdges = before;
        }
    }

    /// <summary>Clears all memory elements and clocks, then re-settles the circuit.</summary>
    public void Reset()
    {
        Time = 0;
        foreach (var c in Circuit.Components) c.Reset();
        Electrical.Reset();
        Settle();
    }
}
