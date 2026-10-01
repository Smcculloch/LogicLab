using LogicLab.Core.Components;
using LogicLab.Core.Model;
using LogicLab.Core.Simulation;

namespace LogicLab.Core.Tests;

internal sealed class Bench
{
    public Circuit Circuit { get; } = new();
    public Simulator Sim { get; }

    public Bench() => Sim = new Simulator(Circuit);

    public T Add<T>(T c) where T : Component => Circuit.Add(c);

    public ToggleSwitch Switch() => Add(new ToggleSwitch());

    public ToggleSwitch[] Switches(int n) => Enumerable.Range(0, n).Select(_ => Switch()).ToArray();

    public void Wire(Pin a, Pin b) => Circuit.Connect(a, b);

    public void Set(ToggleSwitch s, bool on)
    {
        s.IsOn = on;
        Circuit.MarkDirty(s);
    }

    public void SetBits(ToggleSwitch[] switches, int value)
    {
        for (int i = 0; i < switches.Length; i++) Set(switches[i], ((value >> i) & 1) != 0);
    }

    public void Settle() => Assert.True(Sim.Propagate(), "circuit did not settle");

    public static int Read(IEnumerable<Pin> pins) =>
        pins.Select((p, i) => p.Value ? 1 << i : 0).Sum();
}
