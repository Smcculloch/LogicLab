using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Simulation;

namespace LogicLab.Core.Tests;

/// <summary>The first course, done as its notes say. Parts of a kind are counted from the top of the page.</summary>
public class TransistorTutorialTests
{
    private sealed class Student
    {
        public Circuit Circuit { get; }
        public Simulator Sim { get; }

        public Student(int lesson)
        {
            Circuit = ExampleCircuits.All.Single(e => e.Name.StartsWith($"Transistor Tutorial: {lesson}. ", StringComparison.Ordinal)).Build();
            Sim = new Simulator(Circuit);
            Assert.True(Sim.Settle());
        }

        public List<T> All<T>() where T : Component => [.. Circuit.Components.OfType<T>()];
        public T Part<T>(string label) where T : Component => All<T>().Single(c => c.Label == label);
        public LightEmittingDiode Mine => All<LightEmittingDiode>().Single(l => l.Color == "Orange");

        /// <summary>The end of a symbol the exercise has left loose.</summary>
        public Pin Loose<T>() where T : Component => All<T>().Select(s => s.Terminals[0]).Single(p => !p.IsConnected);

        public void Flip(string label, bool up)
        {
            var part = Part<TwoWaySwitch>(label);
            if (part.IsUp == up) return;
            Assert.True(part.Interact(InteractionKind.Click, default));
            Circuit.MarkDirty(part);
        }

        public void Run(double seconds = 0.3)
        {
            for (double t = 0; t < seconds; t += 0.015)
            {
                Sim.Run(0.015);
                Assert.False(Sim.Electrical.DidNotConverge);
            }
        }

        public bool Lit(LightEmittingDiode light)
        {
            Run();
            return light.IsLit;
        }

        public void Wire(Pin a, Pin b)
        {
            Assert.True(Circuit.CanConnect(a, b));
            Circuit.Connect(a, b);
        }

        /// <summary>Whether a light follows a rule for all four ways to set two switches.</summary>
        public bool Follows(LightEmittingDiode light, string a, string b, Func<bool, bool, bool> rule)
        {
            bool all = true;
            for (int v = 0; v < 4; v++)
            {
                var (x, y) = ((v & 1) != 0, (v & 2) != 0);
                Flip(a, x);
                Flip(b, y);
                all &= Lit(light) == rule(x, y);
            }
            return all;
        }

        public void NoWarnings() => Assert.All(Circuit.Components.OfType<ElectricalPart>(), p => Assert.Null(p.Warning));
    }

    [Fact]
    public void Lesson1Silicon()
    {
        var s = new Student(1);
        var (cubes, lights) = (s.All<MaterialSample>(), s.All<LightEmittingDiode>());
        s.Run();
        Assert.Equal([true, false, false, false], lights.Select(l => l.IsLit));
        Assert.True(cubes[0].Charges.Drift > 5);
        Assert.Equal(0, cubes[1].Charges.Drift, 1e-3);
        // "A tiny current does flow", and the panel says so.
        Assert.InRange(cubes[2].Current, 1e-6, 20e-6);
        Assert.Contains(cubes[2].Readings, r => r.Value.EndsWith("µA"));
        Assert.Contains(cubes[1].Readings, r => r.Value == "0 A");

        s.Wire(cubes[3].Terminals[1], lights[3].Anode);
        Assert.False(s.Lit(lights[3])); // "a way all round"
        s.Wire(lights[3].Cathode, s.Loose<Ground>());
        Assert.True(s.Lit(lights[3]));
        s.NoWarnings();
    }

    [Fact]
    public void Lesson2Doping()
    {
        var s = new Student(2);
        var lights = s.All<LightEmittingDiode>();
        s.Run();
        Assert.Equal([true, true, false], lights.Select(l => l.IsLit));
        foreach (var (material, works) in new[] { (MaterialSample.NType, true), (MaterialSample.Glass, false), (MaterialSample.PType, true) })
        {
            s.Circuit.SetProperty(s.Part<MaterialSample>("My cube"), "Material", material);
            Assert.Equal(works, s.Lit(lights[2]));
        }
    }

    [Fact]
    public void Lesson3Junction()
    {
        var s = new Student(3);
        var (lights, mine) = (s.All<LightEmittingDiode>(), s.Part<Diode>("My diode"));
        s.Run();
        Assert.Equal([true, false, false], lights.Select(l => l.IsLit));

        // The P side is on the right, as the answer says.
        Assert.True(mine.Anode.WorldPosition.X > mine.Cathode.WorldPosition.X);
        var plus = s.Loose<SupplyRail>();
        s.Wire(plus, mine.Anode);
        s.Wire(mine.Cathode, lights[2].Anode);
        Assert.True(s.Lit(lights[2]));

        // The lazy answer: straight across.
        s = new Student(3);
        (lights, mine) = (s.All<LightEmittingDiode>(), s.Part<Diode>("My diode"));
        s.Wire(s.Loose<SupplyRail>(), mine.Cathode);
        s.Wire(mine.Anode, lights[2].Anode);
        Assert.False(s.Lit(lights[2]));
    }

    [Fact]
    public void Lesson4Transistor()
    {
        var s = new Student(4);
        var lights = s.All<LightEmittingDiode>();
        Assert.False(s.Lit(lights[0]));
        s.Flip("Switch", true);
        Assert.True(s.Lit(lights[0]));
        s.Flip("Switch", false);
        Assert.False(s.Lit(lights[0]));

        // The knob, a click at a time, until the light comes on.
        var knob = s.Part<Potentiometer>("Knob");
        double before = 0;
        for (int i = 0; i < 10 && !s.Lit(lights[1]); i++)
        {
            before = s.Part<Voltmeter>("Gate").Reading;
            Assert.True(knob.Interact(InteractionKind.Click, new Point2(knob.Width - 5, 10)));
            s.Circuit.MarkDirty(knob);
        }
        Assert.True(lights[1].IsLit);
        Assert.InRange(before, 1.4, 2.05);
        Assert.InRange(s.Part<Voltmeter>("Gate").Reading, 2, 2.6);

        var mine = s.Part<Mosfet>("My transistor");
        s.Flip("My switch", true);
        Assert.False(s.Lit(s.Mine));
        s.Wire(s.Part<TwoWaySwitch>("My switch").Common, mine.Gate);
        Assert.False(s.Lit(s.Mine));
        s.Wire(mine.Source, s.Loose<Ground>());
        Assert.True(s.Lit(s.Mine));
        s.Flip("My switch", false);
        Assert.False(s.Lit(s.Mine));
        s.NoWarnings();
    }

    [Fact]
    public void Lesson5TwoKinds()
    {
        var s = new Student(5);
        var first = s.All<LightEmittingDiode>()[0];
        Assert.False(s.Lit(first));
        s.Flip("Switch", false);
        Assert.True(s.Lit(first));
        foreach (bool up in new[] { true, false })
        {
            s.Flip("Both", up);
            Assert.Equal(up, s.Lit(s.Part<LightEmittingDiode>("On at 1")));
            Assert.Equal(!up, s.Lit(s.Part<LightEmittingDiode>("On at 0")));
        }

        var mine = s.Part<Mosfet>("My transistor");
        Assert.True(mine.Source.WorldPosition.Y < mine.Drain.WorldPosition.Y); // the upper leg on this kind
        s.Wire(s.Part<TwoWaySwitch>("My switch").Common, mine.Gate);
        s.Wire(s.Loose<SupplyRail>(), mine.Source);
        Assert.False(s.Lit(s.Mine));
        s.Wire(mine.Drain, s.Mine.Anode);
        Assert.True(s.Lit(s.Mine));
        s.Flip("My switch", true);
        Assert.False(s.Lit(s.Mine));
        s.NoWarnings();
    }

    [Fact]
    public void Lesson6Not()
    {
        var s = new Student(6);
        var (upper, lower) = (s.Part<Mosfet>("Joins to +"), s.Part<Mosfet>("Joins to −"));
        var (one, zero) = (s.Part<LightEmittingDiode>("Out is 1"), s.Part<LightEmittingDiode>("Out is 0"));
        foreach (bool up in new[] { false, true })
        {
            s.Flip("In", up);
            Assert.Equal((!up, up), (s.Lit(one), s.Lit(zero)));
            Assert.True(Math.Max(one.Current, zero.Current) > 2.5e-3); // full brightness
            Assert.True(upper.IsOn == !up && lower.IsOn == up); // "always exactly one on"
        }
        void BothDim(LightEmittingDiode a, LightEmittingDiode b)
        {
            s.Run();
            Assert.All(new[] { a, b }, l => Assert.InRange(l.Current, 0.2e-3, 1e-3));
        }
        var (myOne, myZero) = (s.Part<LightEmittingDiode>("My out is 1"), s.Part<LightEmittingDiode>("My out is 0"));
        BothDim(myOne, myZero); // "nothing drives them yet"
        var (p, n, input) = (s.Part<Mosfet>("My P"), s.Part<Mosfet>("My N"), s.Part<TwoWaySwitch>("My in").Common);
        s.Wire(input, p.Gate);
        s.Wire(p.Drain, myOne.Anode);
        s.Flip("My in", true);
        BothDim(myOne, myZero); // "Leave the second one until last, and flip the switch without it"
        s.Wire(input, n.Gate);
        Assert.Equal((false, true), (s.Lit(myOne), s.Lit(myZero)));
        s.Flip("My in", false);
        Assert.Equal((true, false), (s.Lit(myOne), s.Lit(myZero)));
        s.NoWarnings();

        // Without the lower transistor, and the switch at 1 as it was left.
        s.Circuit.Remove(lower);
        BothDim(one, zero);
        Assert.InRange(one.Anode.Voltage, 1.5, 3.5);
    }

    [Fact]
    public void Lesson7NandNor()
    {
        var s = new Student(7);
        Assert.True(s.Follows(s.Part<LightEmittingDiode>("A NAND B"), "A", "B", (a, b) => !(a && b)));
        // "Some trillionths of an ampere (pA)", with A and B still at 1.
        Assert.Contains(s.All<Battery>().Single().Readings, r => r.Name == "Current" && r.Value.EndsWith(" pA"));

        Assert.True(s.Follows(s.Mine, "C", "D", (_, _) => false));
        var (p1, p2) = (s.Part<Mosfet>("P1"), s.Part<Mosfet>("P2"));
        s.Wire(s.Loose<SupplyRail>(), p1.Source);
        s.Wire(p1.Drain, p2.Source);
        s.Wire(p2.Drain, s.Part<Mosfet>("N1").Drain);
        Assert.True(s.Follows(s.Mine, "C", "D", (c, d) => !(c || d)));
        s.NoWarnings();
    }

    [Fact]
    public void Lesson8And()
    {
        var s = new Student(8);
        Assert.Equal(6, s.All<Mosfet>().Count);
        Assert.False(s.Follows(s.Mine, "A", "B", (a, b) => a && b));
        Assert.Equal(["NOT P", "NOT N"], s.All<Mosfet>().Where(m => m.Warning is not null).Select(m => m.Label)); // "what the warning signs say"
        var output = s.Part<Mosfet>("NA").Drain;
        s.Wire(output, s.Part<Mosfet>("NOT P").Gate);
        s.Wire(output, s.Part<Mosfet>("NOT N").Gate);
        Assert.True(s.Follows(s.Mine, "A", "B", (a, b) => a && b));
        s.NoWarnings();
    }
}
