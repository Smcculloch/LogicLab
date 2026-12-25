using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Simulation;
using Board = LogicLab.Core.Electronics.Breadboard;

namespace LogicLab.Core.Tests;

/// <summary>The breadboard projects from Ben Eater's first videos: the 555 clock module, latches and flip-flops.</summary>
public class BenEaterExampleTests
{
    private static (Circuit, Simulator) Load(string name)
    {
        var circuit = ExampleCircuits.All.Single(e => e.Name == name).Build();
        var sim = new Simulator(circuit);
        Assert.True(sim.Settle());
        foreach (var part in circuit.Components.OfType<ElectricalPart>().Where(p => p.PlugsIn))
            foreach (var leg in part.Legs)
                Assert.True(Board.FindHole(circuit, part.LocalToWorld(leg.Local.X, leg.Local.Y)) is not null, $"{part.TypeId} leg {leg.Name} is not in a hole");
        return (circuit, sim);
    }

    private static void Run(Simulator sim, double seconds)
    {
        for (double t = 0; t < seconds - 1e-9; t += 0.015) sim.Run(0.015);
    }

    private static void AssertNoWarnings(Circuit c) =>
        Assert.All(c.Components.OfType<ElectricalPart>(), p => Assert.True(p.Warning is null, $"{p.TypeId} {p.Label}: {p.Warning}"));

    private static void Press(Simulator sim, string label, bool pressed)
    {
        var button = sim.Circuit.Components.OfType<TactileButton>().Single(b => b.Label == label);
        button.Interact(pressed ? InteractionKind.Press : InteractionKind.Release, default);
        sim.Circuit.MarkDirty(button);
        Run(sim, 0.03);
    }

    private static void Click(Simulator sim, string label)
    {
        Press(sim, label, true);
        Press(sim, label, false);
    }

    private static void Flip(Simulator sim, string label)
    {
        var slide = sim.Circuit.Components.OfType<SlideSwitch>().Single(s => s.Label == label);
        slide.Interact(InteractionKind.Click, default);
        sim.Circuit.MarkDirty(slide);
        Run(sim, 0.03);
    }

    private static LightEmittingDiode Led(Circuit c, string color) =>
        c.Components.OfType<LightEmittingDiode>().Single(l => l.Color == color);

    [Fact]
    public void TheMonostableGivesOneQuarterSecondPulse()
    {
        var (c, sim) = Load("Ben Eater: 555 Monostable");
        var led = Led(c, "Green");
        Run(sim, 0.5);
        Assert.False(led.IsLit);
        AssertNoWarnings(c);

        Click(sim, "Step");
        Assert.True(led.IsLit);
        Run(sim, 0.12);
        Assert.True(led.IsLit);   // 1.1 × 470 kΩ × 470 nF ≈ 0.24 s
        Run(sim, 0.3);
        Assert.False(led.IsLit);
        AssertNoWarnings(c);
    }

    [Fact]
    public void TheBistableRemembersSetAndReset()
    {
        var (c, sim) = Load("Ben Eater: 555 Bistable");
        var led = Led(c, "Yellow");
        Run(sim, 0.2);
        Assert.False(led.IsLit);
        Click(sim, "Set");
        Run(sim, 1);
        Assert.True(led.IsLit);
        AssertNoWarnings(c);
        Click(sim, "Reset");
        Run(sim, 1);
        Assert.False(led.IsLit);
        AssertNoWarnings(c);
    }

    [Fact]
    public void TheClockModuleRunsStepsAndHalts()
    {
        var (c, sim) = Load("Ben Eater: Clock Module");
        var clock = Led(c, "Red");

        int Edges(double seconds)
        {
            int edges = 0;
            bool last = clock.IsLit;
            for (double t = 0; t < seconds; t += 0.015)
            {
                sim.Run(0.015);
                if (clock.IsLit != last) edges++;
                last = clock.IsLit;
            }
            return edges;
        }

        // Automatic: the astable's 1.5 Hz comes through.
        Assert.InRange(Edges(3), 6, 12);
        AssertNoWarnings(c);

        // Manual: nothing until Step, then one pulse.
        Click(sim, "Manual");
        Assert.True(Led(c, "Yellow").IsLit);
        Run(sim, 0.5);
        Assert.Equal(0, Edges(1.5));
        Assert.False(clock.IsLit);
        Press(sim, "Step", true);
        Assert.True(clock.IsLit);
        Press(sim, "Step", false);
        Run(sim, 0.4);
        Assert.False(clock.IsLit);
        AssertNoWarnings(c);

        // Back to automatic, then halted.
        Click(sim, "Auto");
        Assert.InRange(Edges(3), 6, 12);
        Flip(sim, "HLT");
        Run(sim, 0.2);
        Assert.Equal(0, Edges(2));
        Assert.False(clock.IsLit);
        AssertNoWarnings(c);
    }

    [Fact]
    public void TheSrLatchRemembersTheLastButton()
    {
        var (c, sim) = Load("Ben Eater: SR Latch");
        var q = Led(c, "Green");
        var notQ = Led(c, "Red");
        Run(sim, 0.1);
        Assert.NotEqual(q.IsLit, notQ.IsLit);
        AssertNoWarnings(c);

        Click(sim, "S");
        Run(sim, 0.5);
        Assert.True(q.IsLit);
        Assert.False(notQ.IsLit);
        Click(sim, "R");
        Run(sim, 0.5);
        Assert.False(q.IsLit);
        Assert.True(notQ.IsLit);
        AssertNoWarnings(c);
    }

    [Fact]
    public void TheDLatchIsTransparentWhileEnabled()
    {
        var (c, sim) = Load("Ben Eater: D Latch");
        var q = Led(c, "Green");
        Click(sim, "E");
        Assert.False(q.IsLit);    // D is off

        Flip(sim, "D");           // D on, but E is not held: Q keeps its value
        Assert.False(q.IsLit);
        Press(sim, "E", true);
        Assert.True(q.IsLit);
        Assert.False(Led(c, "Red").IsLit);
        Flip(sim, "D");           // while E is held, Q follows D
        Assert.False(q.IsLit);
        Flip(sim, "D");
        Assert.True(q.IsLit);
        Press(sim, "E", false);
        Flip(sim, "D");           // let go: Q stays on
        Assert.True(q.IsLit);
        AssertNoWarnings(c);
    }

    [Fact]
    public void TheDFlipFlopTakesDOnlyOnTheClockEdge()
    {
        var (c, sim) = Load("Ben Eater: D Flip-Flop");
        var q = Led(c, "Green");
        Click(sim, "CLK");
        Run(sim, 0.2);
        Assert.False(q.IsLit);

        Flip(sim, "D");
        Press(sim, "CLK", true);
        Assert.True(q.IsLit);
        Run(sim, 0.2);
        Flip(sim, "D");           // held down, but the edge is over: Q stays
        Run(sim, 0.2);
        Assert.True(q.IsLit);
        AssertNoWarnings(c);
        Press(sim, "CLK", false);
        Run(sim, 0.2);
        Assert.True(q.IsLit);     // letting go is not an edge either
        Press(sim, "CLK", true);
        Assert.False(q.IsLit);    // the next press takes D = 0
        Run(sim, 0.2);
        AssertNoWarnings(c);
    }

    [Fact]
    public void TheBreadboardProjectsSitInFolders()
    {
        var projects = ExampleCircuits.All.Where(e => e.Category == ExampleCircuits.BreadboardProjects).ToList();
        Assert.All(projects, e => Assert.NotNull(e.Folder));
        var ben = projects.Where(e => e.Folder == ExampleCircuits.BenEaterFolder).Select(e => e.ShortName).ToList();
        Assert.Equal(["555 Astable", "555 Monostable", "555 Bistable", "Clock Module", "SR Latch", "D Latch", "D Flip-Flop"], ben);
        Assert.Equal("Kit Exercise 1", projects[0].ShortName);
    }
}
