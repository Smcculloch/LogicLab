using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Simulation;
using Board = LogicLab.Core.Electronics.Breadboard;

namespace LogicLab.Core.Tests;

/// <summary>Does what the notes of the building blocks course ask, and solves each exercise with the printed answer.</summary>
public class BlockTutorialTests
{
    private const int Upper = 0, Lower = 1;

    private sealed class Student
    {
        private readonly Board[] boards;
        public Circuit Circuit { get; }
        public Simulator Sim { get; }

        public Student(int lesson)
        {
            Circuit = ExampleCircuits.All.Single(e => e.Name.StartsWith($"Blocks Tutorial: {lesson}. ", StringComparison.Ordinal)).Build();
            Sim = new Simulator(Circuit);
            Assert.True(Sim.Settle());
            boards = [.. Circuit.Components.OfType<Board>().OrderBy(b => b.Y)];
            Assert.Equal(2, boards.Length);
            AssertNoWarnings();
        }

        private Board BoardOf(Component c) => boards.Single(b => c.Bounds.Center.Y > b.Y - 5 && c.Bounds.Center.Y < b.Y + b.Height + 5);
        private Pin Hole(int board, string name) => boards[board].Hole(name)!;

        public T Part<T>(int board, string label) where T : Component =>
            Circuit.Components.OfType<T>().Single(c => c.Label == label && BoardOf(c) == boards[board]);

        public void Run(double seconds)
        {
            for (double t = 0; t < seconds - 1e-9; t += 0.015) Sim.Run(0.015);
        }

        public void Slide(int board, string label, bool on)
        {
            var s = Part<SlideSwitch>(board, label);
            s.IsOn = on;
            Circuit.MarkDirty(s);
            Sim.Propagate();
        }

        public void Hold(int board, string label, bool pressed)
        {
            var s = Part<TactileButton>(board, label);
            s.IsPressed = pressed;
            Circuit.MarkDirty(s);
            Sim.Propagate();
        }

        public void Press(int board, string label)
        {
            Hold(board, label, true);
            Hold(board, label, false);
        }

        public bool Lit(int board, string label) => Part<LightEmittingDiode>(board, label).IsLit;

        /// <summary>The number the lights called 8, 4, 2 and 1 show.</summary>
        public int Number(int board) => Circuit.Components.OfType<LightEmittingDiode>()
            .Where(l => BoardOf(l) == boards[board] && l.IsLit && l.Label is "1" or "2" or "4" or "8").Sum(l => int.Parse(l.Label));

        public void Set(int board, string prefix, int value, params int[] worths)
        {
            foreach (int worth in worths) Slide(board, $"{prefix}{worth}", (value & worth) != 0);
        }

        /// <summary>A wire between two holes that are empty.</summary>
        public void Jumper(int board1, string hole1, int board2, string hole2)
        {
            foreach (var hole in new[] { Hole(board1, hole1), Hole(board2, hole2) })
            {
                Assert.False(hole.IsConnected, $"{hole.Name} has a wire in it.");
                foreach (var part in Circuit.Components.OfType<ElectricalPart>().Where(p => p.PlugsIn))
                {
                    Assert.DoesNotContain(part.Legs, l => (part.LocalToWorld(l.Local.X, l.Local.Y) - hole.WorldPosition).Length < 1);
                    var (r, at) = (part.Bounds, hole.WorldPosition);
                    Assert.False(at.X > r.X + 1 && at.X < r.Right - 1 && at.Y > r.Y + 1 && at.Y < r.Bottom - 1, $"{hole.Name} is under {part.TypeId}.");
                }
            }
            Circuit.Connect(Hole(board1, hole1), Hole(board2, hole2));
            Sim.Propagate();
        }

        /// <summary>Deletes the one wire of this colour in the strip of a hole.</summary>
        public void Unplug(int board, string hole, string color)
        {
            var strip = boards[board].StripOf(Hole(board, hole));
            Circuit.Disconnect(Circuit.Wires.Single(w => w.Color == color && (strip.Contains(w.From) || strip.Contains(w.To))));
            Sim.Propagate();
        }

        /// <summary>The different numbers <paramref name="read"/> gives, one after another, leaving out what lasts under a tenth of a second.</summary>
        public List<int> Watch(double seconds, Func<int> read)
        {
            var seen = new List<int>();
            int steady = 0, last = -1;
            for (double t = 0; t < seconds; t += 0.015)
            {
                Run(0.015);
                int now = read();
                steady = now == last ? steady + 1 : 0;
                last = now;
                if (steady == 7) seen.Add(now);
            }
            return seen;
        }

        public void AssertNoWarnings() =>
            Assert.Empty(Circuit.Components.OfType<ElectricalPart>().Where(p => p.Warning is not null).Select(p => $"{p.TypeId} {p.Label}: {p.Warning}"));
    }

    private static void AssertCounts(int modulus, List<int> seen)
    {
        Assert.True(seen.Count > modulus + 1, string.Join(" ", seen));
        for (int i = 1; i < seen.Count; i++) Assert.True((seen[i - 1] + 1) % modulus == seen[i], string.Join(" ", seen));
    }

    [Fact]
    public void Lesson1GateChips()
    {
        var s = new Student(1);
        void Check(bool nor)
        {
            for (int v = 0; v < 4; v++)
            {
                var (a, b) = ((v & 1) != 0, (v & 2) != 0);
                s.Slide(Upper, "A", a);
                s.Slide(Upper, "B", b);
                Assert.Equal(a && b, s.Lit(Upper, "A AND B"));
                Assert.Equal(a || b, s.Lit(Upper, "A OR B"));
                Assert.Equal(a != b, s.Lit(Upper, "A XOR B"));
                Assert.Equal(!(a && b), s.Lit(Lower, "A NAND B"));
                Assert.Equal(!a, s.Lit(Lower, "NOT A"));
                Assert.Equal(nor && !(a || b), s.Lit(Lower, "A NOR B"));
            }
        }
        Check(nor: false);
        s.Jumper(Lower, "H15", Lower, "H30");
        s.Jumper(Lower, "I16", Lower, "I31");
        s.Jumper(Lower, "G29", Lower, "D37");
        Check(nor: true);
        s.AssertNoWarnings();
    }

    [Fact]
    public void Lesson2Adder()
    {
        var s = new Student(2);
        for (int v = 0; v < 8; v++)
        {
            s.Slide(Upper, "A", (v & 1) != 0);
            s.Slide(Upper, "B", (v & 2) != 0);
            s.Slide(Upper, "Carry in", (v & 4) != 0);
            int sum = System.Numerics.BitOperations.PopCount((uint)v);
            Assert.Equal((sum & 1) != 0, s.Lit(Upper, "Sum"));
            Assert.Equal(sum > 1, s.Lit(Upper, "Carry"));
        }
        s.Set(Lower, "A", 5, 4, 2, 1);
        s.Set(Lower, "B", 3, 4, 2, 1);
        Assert.Equal(0, s.Number(Lower));
        s.Jumper(Lower, "G36", Lower, "D57");
        s.Jumper(Lower, "G33", Lower, "D53");
        s.Jumper(Lower, "C36", Lower, "C49");
        s.Jumper(Lower, "D39", Lower, "D45");
        Assert.Equal(8, s.Number(Lower));
        for (int a = 0; a < 8; a++)
            for (int b = 0; b < 8; b++)
            {
                s.Set(Lower, "A", a, 4, 2, 1);
                s.Set(Lower, "B", b, 4, 2, 1);
                Assert.Equal(a + b, s.Number(Lower));
            }
        s.AssertNoWarnings();
    }

    [Fact]
    public void Lesson3Mux()
    {
        var s = new Student(3);
        for (int v = 0; v < 8; v++)
        {
            var (first, second, select) = ((v & 1) != 0, (v & 2) != 0, (v & 4) != 0);
            s.Slide(Upper, "First", first);
            s.Slide(Upper, "Second", second);
            s.Slide(Upper, "Select", select);
            Assert.Equal(select ? second : first, s.Lit(Upper, "Chosen"));
        }
        s.Slide(Upper, "Select", false);
        s.Set(Lower, "A", 5, 4, 2, 1);
        s.Set(Lower, "B", 3, 4, 2, 1);
        Assert.Equal(4, s.Number(Lower));       // the bit worth 1 is missing
        s.Jumper(Lower, "H13", Lower, "H34");
        s.Jumper(Lower, "I27", Lower, "I35");
        s.Jumper(Lower, "G36", Lower, "D57");
        Assert.Equal(5, s.Number(Lower));
        s.Slide(Upper, "Select", true);
        Assert.Equal(3, s.Number(Lower));
        s.AssertNoWarnings();
    }

    [Fact]
    public void Lesson4Decoder()
    {
        var s = new Student(4);
        int[] Shining() => [.. Enumerable.Range(0, 8).Where(n => s.Lit(Lower, $"{n}"))];
        void Choose(int n)
        {
            for (int bit = 0; bit < 3; bit++) s.Slide(Upper, $"A{bit}", (n >> bit & 1) != 0);
        }
        for (int n = 0; n < 4; n++)
        {
            Choose(n);
            Assert.Equal([n], Enumerable.Range(0, 4).Where(g => s.Lit(Upper, $"Gate {g}")));
            Assert.Equal([n, n + 4], Shining());
        }
        s.Unplug(Lower, "J5", "Black");
        s.Unplug(Lower, "A6", "Black");
        s.Jumper(Upper, "G4", Lower, "H5");
        s.Jumper(Upper, "H4", Upper, "G25");
        s.Jumper(Upper, "G26", Lower, "C6");
        for (int n = 0; n < 8; n++)
        {
            Choose(n);
            Assert.Equal([n], Shining());
        }
        s.AssertNoWarnings();
    }

    [Fact]
    public void Lesson5Latch()
    {
        var s = new Student(5);
        foreach (bool on in new[] { true, false, true })
        {
            s.Press(Upper, on ? "Set" : "Reset");
            Assert.Equal(on, s.Lit(Upper, "Q"));
            Assert.Equal(!on, s.Lit(Upper, "NOT Q"));
        }
        s.Slide(Lower, "D", true);
        s.Slide(Lower, "EN", true);
        Assert.False(s.Lit(Lower, "Copy of D"));
        s.Jumper(Lower, "G26", Lower, "G34");
        s.Jumper(Lower, "H29", Lower, "H38");
        s.Jumper(Lower, "H36", Lower, "H35");
        s.Jumper(Lower, "I33", Lower, "I37");
        s.Jumper(Lower, "G33", Lower, "D47");
        foreach (bool d in new[] { true, false, true, false })
        {
            s.Slide(Lower, "EN", true);
            s.Slide(Lower, "D", d);
            Assert.Equal(d, s.Lit(Lower, "Copy of D"));
            s.Slide(Lower, "EN", false);
            s.Slide(Lower, "D", !d);
            Assert.Equal(d, s.Lit(Lower, "Copy of D"));
        }
        s.AssertNoWarnings();
    }

    [Fact]
    public void Lesson6FlipFlop()
    {
        var s = new Student(6);
        foreach (bool d in new[] { true, false })
        {
            s.Slide(Upper, "D", d);
            Assert.Equal(!d, s.Lit(Upper, "Q"));
            s.Hold(Upper, "Clock", true);
            Assert.Equal(d, s.Lit(Upper, "Q"));
            s.Slide(Upper, "D", !d);            // while the button is held
            Assert.Equal(d, s.Lit(Upper, "Q"));
            s.Hold(Upper, "Clock", false);
            Assert.Equal(d, s.Lit(Upper, "Q"));
        }

        var tick = s.Circuit.Components.OfType<LightEmittingDiode>().Single(l => l.Color == "Blue");
        int Half() => s.Lit(Lower, "Half") ? 1 : 0;
        var together = s.Watch(12, () => Half() * 2 + (tick.IsLit ? 1 : 0)).Select(n => n / 2).ToList();
        for (int i = 2; i < together.Count; i++) Assert.NotEqual(together[i - 2], together[i]);  // changes once for every on and off
        Assert.False(s.Lit(Lower, "Quarter"));

        s.Jumper(Lower, "D19", Lower, "D23");
        s.Jumper(Lower, "C20", Lower, "H22");
        s.Jumper(Lower, "A18", Lower, "W18");
        s.Jumper(Lower, "A21", Lower, "W21");
        s.Jumper(Lower, "C22", Lower, "C31");
        AssertCounts(4, s.Watch(8, () => (s.Lit(Lower, "Quarter") ? 2 : 0) + Half()));
        s.AssertNoWarnings();
    }

    [Fact]
    public void Lesson7Register()
    {
        var s = new Student(7);
        void Choose(int n) => s.Set(Upper, "", n, 8, 4, 2, 1);
        foreach (int n in new[] { 9, 6, 15, 0, 5 })
        {
            Choose(n);
            s.Press(Upper, "Store");
            Choose(n ^ 15);
            Assert.Equal(n, s.Number(Upper));
            Assert.Equal(n, s.Number(Lower));
        }
        s.Unplug(Lower, "A35", "Black");
        s.Jumper(Lower, "G16", Lower, "C35");
        Choose(12);
        s.Press(Upper, "Store");
        Assert.Equal(12, s.Number(Upper));
        Assert.Equal(5, s.Number(Lower));       // Load is off
        s.Slide(Lower, "Load", true);
        Assert.Equal(5, s.Number(Lower));
        s.Press(Upper, "Store");
        Assert.Equal(12, s.Number(Lower));
        s.AssertNoWarnings();
    }

    [Fact]
    public void Lesson8Counter()
    {
        var s = new Student(8);
        s.Run(3);
        s.Press(Upper, "Reset");
        Assert.Equal(0, s.Number(Upper));
        AssertCounts(16, s.Watch(13, () =>
        {
            Assert.Equal(s.Number(Upper), s.Number(Lower));
            return s.Number(Upper);
        }));
        s.Unplug(Lower, "A24", "Red");
        s.Jumper(Lower, "C19", Lower, "G28");
        s.Jumper(Lower, "C22", Lower, "G29");
        s.Jumper(Lower, "G30", Lower, "C24");
        s.Press(Upper, "Reset");
        AssertCounts(10, s.Watch(9, () => s.Number(Lower)));
        s.AssertNoWarnings();
    }

    [Fact]
    public void Lesson9AddingMachine()
    {
        var s = new Student(9);
        void Choose(int n) => s.Set(Upper, "", n, 8, 4, 2, 1);
        Choose(3);
        s.Press(Lower, "Add");
        Assert.Equal(3, s.Number(Lower));
        s.Press(Lower, "Add");
        Assert.Equal(3, s.Number(Lower));
        foreach (string hole in new[] { "J31", "J29", "A29", "A31" }) s.Unplug(Upper, hole, "Black");
        s.Jumper(Lower, "G27", Upper, "I31");
        s.Jumper(Lower, "G28", Upper, "I29");
        s.Jumper(Lower, "G29", Upper, "B29");
        s.Jumper(Lower, "I30", Upper, "B31");
        s.Press(Lower, "Clear");
        Assert.Equal(0, s.Number(Lower));
        int total = 0;
        foreach (int n in new[] { 3, 3, 3, 1, 5, 8, 15 })
        {
            Choose(n);
            s.Hold(Lower, "Add", true);
            s.Run(0.3);                         // holding it adds only once
            s.Hold(Lower, "Add", false);
            total = (total + n) & 15;
            Assert.Equal(total, s.Number(Lower));
        }
        s.AssertNoWarnings();
    }
}
