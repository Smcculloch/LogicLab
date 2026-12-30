using LogicLab.Core.Components;
using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Simulation;
using Board = LogicLab.Core.Electronics.Breadboard;

namespace LogicLab.Core.Tests;

/// <summary>
/// The lessons of the Library's courses. Each test is a student: it does what the notes ask, checks that
/// what they promise happens, that the exercise does not work yet, and that the printed answer solves it.
/// </summary>
public class TutorialTests
{
    private sealed class Student
    {
        public Circuit Circuit { get; }
        public Simulator Sim { get; }

        public Student(string lesson)
        {
            Circuit = ExampleCircuits.All.Single(e => e.Name.StartsWith(lesson + ". ", StringComparison.Ordinal)).Build();
            Sim = new Simulator(Circuit);
            Assert.True(Sim.Settle());
        }

        // ---- Both kinds of project ----
        public T Part<T>(string? label = null) where T : Component =>
            Circuit.Components.OfType<T>().Single(c => label is null || c.Label == label);

        public void Set(Component part, string property, string value)
        {
            Circuit.SetProperty(part, property, value);
            Sim.Propagate();
        }

        public void Run(double seconds)
        {
            for (double t = 0; t < seconds - 1e-9; t += 0.015) Sim.Run(0.015);
        }

        // ---- Logic gates ----
        public void Switch(params (string Label, bool On)[] switches)
        {
            foreach (var (label, on) in switches)
            {
                var part = Part<ToggleSwitch>(label);
                part.IsOn = on;
                Circuit.MarkDirty(part);
            }
            Assert.True(Sim.Propagate());
        }

        public void Hold(string label, bool pressed)
        {
            var button = Part<PushButton>(label);
            button.Interact(pressed ? InteractionKind.Press : InteractionKind.Release, default);
            Circuit.MarkDirty(button);
            Assert.True(Sim.Propagate());
        }

        public void Press(string label)
        {
            Hold(label, true);
            Hold(label, false);
        }

        public void Dial(int value)
        {
            var dip = Circuit.Components.OfType<DipSwitch>().Single();
            dip.Value = value;
            Circuit.MarkDirty(dip);
            Assert.True(Sim.Propagate());
        }

        public bool Lit(string label) => Part<Led>(label).IsLit;
        private static int Number(Component display) => display.Inputs.Select((p, i) => p.Value ? 1 << i : 0).Sum();
        public int Shows(string label) => Number(Part<NumberDisplay>(label));

        public void Wire(Pin from, Pin to)
        {
            Circuit.Connect(from, to);
            Assert.True(Sim.Propagate());
        }

        /// <summary>Checks a light against a rule for every way to set the switches.</summary>
        public void Check(string light, Func<bool[], bool> rule, params string[] switches)
        {
            for (int v = 0; v < 1 << switches.Length; v++)
            {
                var on = switches.Select((_, i) => (v >> i & 1) != 0).ToArray();
                Switch([.. switches.Zip(on)]);
                Assert.True(rule(on) == Lit(light), $"{light} for {string.Join(", ", on)}");
            }
        }

        // ---- Breadboard ----
        public Board Board => Circuit.Components.OfType<Board>().Single();
        public double Meter => Circuit.Components.OfType<Voltmeter>().Single().Reading;

        public LightEmittingDiode Light(string color) => Circuit.Components.OfType<LightEmittingDiode>().Single(l => l.Color == color);

        /// <summary>Whether the light is on once its glow has settled.</summary>
        public bool Glows(string color)
        {
            Run(0.12);
            return Light(color).IsLit;
        }

        public void Jumper(string from, string to)
        {
            foreach (var hole in new[] { from, to })
                Assert.True(IsFree(hole), $"{hole} is taken");
            Circuit.Connect(Board.Hole(from)!, Board.Hole(to)!);
        }

        private bool IsFree(string name)
        {
            var hole = Board.Hole(name)!;
            var at = hole.WorldPosition;
            return !hole.IsConnected && !Circuit.Components.OfType<ElectricalPart>().Where(p => p.PlugsIn).SelectMany(p => p.Legs.Select(l => p.LocalToWorld(l.Local.X, l.Local.Y)))
                .Any(leg => Math.Abs(leg.X - at.X) < 1 && Math.Abs(leg.Y - at.Y) < 1);
        }

        public void RemoveJumper(string from, string to) =>
            Circuit.Disconnect(Circuit.Wires.Single(w => w.From == Board.Hole(from) && w.To == Board.Hole(to)));

        public void Slide(string label, bool on)
        {
            var part = Part<SlideSwitch>(label);
            part.IsOn = on;
            Circuit.MarkDirty(part);
        }

        public void Push(string label, bool pressed)
        {
            var part = Part<TactileButton>(label);
            part.IsPressed = pressed;
            Circuit.MarkDirty(part);
        }

        public void AssertNoWarnings() =>
            Assert.All(Circuit.Components.OfType<ElectricalPart>(), p => Assert.True(p.Warning is null && p.PlugWarning is null, $"{p.TypeId} {p.Label}: {p.Warning} {p.PlugWarning}"));
    }

    public static TheoryData<string> Lessons => [.. ExampleCircuits.All.Where(e => e.Category == ExampleCircuits.Tutorials).Select(e => e.Name)];

    // ---- All lessons ----------------------------------------------------------------------------

    [Fact]
    public void TheCoursesComeFirstWithNumberedLessons()
    {
        var lessons = ExampleCircuits.All.TakeWhile(e => e.Category == ExampleCircuits.Tutorials).ToList();
        Assert.Equal(53, lessons.Count);
        Assert.Equal(53, ExampleCircuits.All.Count(e => e.Category == ExampleCircuits.Tutorials));
        var courses = lessons.GroupBy(e => e.Folder).ToList();
        Assert.Equal([(ExampleCircuits.TransistorCourse, 8), (ExampleCircuits.GateCourse, 14), (ExampleCircuits.BreadboardCourse, 12), (ExampleCircuits.BlockCourse, 9), (ExampleCircuits.ComputerCourse, 10)],
            courses.Select(c => (c.Key!, c.Count())));
        foreach (var course in courses) Assert.Equal(Enumerable.Range(1, course.Count()), course.Select(e => int.Parse(e.ShortName.Split('.')[0])));
    }

    [Theory]
    [MemberData(nameof(Lessons))]
    public void NotesCoverNothingAndPartsAreInPlace(string name)
    {
        var circuit = ExampleCircuits.All.Single(e => e.Name == name).Build();
        var sim = new Simulator(circuit);
        Assert.True(sim.Settle());
        for (int i = 0; i < 20; i++) sim.Run(0.015);
        var parts = circuit.Components.ToList();
        foreach (var note in parts.OfType<Note>())
        {
            Assert.All(note.Text.Split('\n'), line => Assert.True(line.TrimEnd().Length <= 150, line));
            var box = note.Bounds;
            foreach (var other in parts.Where(o => o != note))
            {
                // Labels are drawn above a part.
                double above = other is Note or Board || string.IsNullOrEmpty(other.Label) ? 0 : 16;
                var o = other.Bounds;
                bool apart = box.X >= o.X + o.Width || o.X >= box.X + box.Width || box.Y >= o.Y + o.Height || o.Y - above >= box.Y + box.Height;
                Assert.True(apart, $"\"{note.Text[..Math.Min(30, note.Text.Length)]}\" covers {other.TypeId} \"{(other as Note)?.Text ?? other.Label}\"");
            }
        }
        foreach (var part in parts.OfType<ElectricalPart>())
        {
            // A transistor the reader has yet to wire says so.
            bool unfinished = part is Mosfet { Gate.IsJoined: false };
            Assert.True((part.Warning is null || unfinished) && part.PlugWarning is null, $"{part.TypeId} {part.Label}: {part.Warning} {part.PlugWarning}");
            if (!part.PlugsIn) continue;
            foreach (var leg in part.Legs)
                Assert.True(Board.FindHole(circuit, part.LocalToWorld(leg.Local.X, leg.Local.Y)) is not null, $"{part.TypeId} {part.Label} leg {leg.Name} is not in a hole");
        }
    }

    /// <summary>The notes as text say the same as those on the page, without the line breaks that only fit the page.</summary>
    [Theory]
    [MemberData(nameof(Lessons))]
    public void NotesCanBeReadAsText(string name)
    {
        var lesson = ExampleCircuits.All.Single(e => e.Name == name);
        var notes = ExampleCircuits.NotesOf(lesson);
        Assert.NotEmpty(notes.Goal);
        Assert.True(notes.Steps.Count >= 2);
        Assert.True(char.IsUpper(notes.Answer[0]) || !char.IsLetter(notes.Answer[0]));
        Assert.All(notes.Steps.Prepend(notes.Goal).Append(notes.Answer), n =>
        {
            Assert.DoesNotContain(" \n", n);
            Assert.DoesNotContain("▼", n);
            Assert.DoesNotContain("NEXT:", n);
        });
        static string Words(string text) => string.Join(' ', text.Split((char[])[' ', '\n'], StringSplitOptions.RemoveEmptyEntries));
        var onPage = lesson.Build().Components.OfType<Note>().Select(n => Words(n.Text)).ToList();
        Assert.All(notes.Steps, n => Assert.Contains(Words(n), onPage));
    }

    // ---- Logic gates ----------------------------------------------------------------------------

    [Fact]
    public void Gates1OnAndOff()
    {
        var s = new Student("Gates Tutorial: 1");
        Assert.False(s.Lit("Light"));
        // Two switches are called Switch: the first is step 1's.
        var switches = s.Circuit.Components.OfType<ToggleSwitch>().Where(x => x.Label == "Switch").ToList();
        foreach (var part in switches) { part.IsOn = true; s.Circuit.MarkDirty(part); }
        s.Sim.Propagate();
        Assert.True(s.Lit("Light"));
        Assert.All(s.Circuit.Components.OfType<Led>().Where(l => l.Color == "Yellow"), l => Assert.True(l.IsLit));

        s.Switch(("My switch", true));
        Assert.False(s.Lit("My light"));
        s.Wire(s.Part<ToggleSwitch>("My switch").Outputs[0], s.Part<Led>("My light").Inputs[0]);
        Assert.True(s.Lit("My light"));
    }

    [Fact]
    public void Gates2AndOrNot()
    {
        var s = new Student("Gates Tutorial: 2");
        // The switches of each step are called A and B, so set them all.
        void SetAll(bool a, bool b)
        {
            foreach (var part in s.Circuit.Components.OfType<ToggleSwitch>())
            {
                part.IsOn = part.Label.EndsWith('A') ? a : b;
                s.Circuit.MarkDirty(part);
            }
            Assert.True(s.Sim.Propagate());
        }
        var not = s.Part<Gate>("My NOT");
        var and = s.Part<Gate>("My AND");
        s.Wire(s.Part<ToggleSwitch>("My A").Outputs[0], and.Inputs[0]);
        s.Wire(s.Part<ToggleSwitch>("My B").Outputs[0], not.Inputs[0]);
        s.Wire(not.Outputs[0], and.Inputs[1]);
        s.Wire(and.Outputs[0], s.Part<Led>("A but not B").Inputs[0]);
        for (int v = 0; v < 4; v++)
        {
            bool a = (v & 1) != 0, b = (v & 2) != 0;
            SetAll(a, b);
            Assert.Equal(a && b, s.Lit("A AND B"));
            Assert.Equal(a || b, s.Lit("A OR B"));
            Assert.Equal(!a, s.Lit("NOT A"));
            Assert.Equal(a && !b, s.Lit("A but not B"));
        }
    }

    [Fact]
    public void Gates3NandNorXor()
    {
        var s = new Student("Gates Tutorial: 3");
        var nand = s.Part<Gate>("My NAND");
        s.Wire(s.Part<ToggleSwitch>("My switch").Outputs[0], nand.Inputs[0]);
        s.Wire(s.Part<ToggleSwitch>("My switch").Outputs[0], nand.Inputs[1]);
        s.Wire(nand.Outputs[0], s.Part<Led>("NOT").Inputs[0]);
        s.Check("NOT", on => !on[0], "My switch");
        for (int v = 0; v < 4; v++)
        {
            bool a = (v & 1) != 0, b = (v & 2) != 0;
            foreach (var part in s.Circuit.Components.OfType<ToggleSwitch>())
            {
                part.IsOn = part.Label == "A" ? a : b;
                s.Circuit.MarkDirty(part);
            }
            Assert.True(s.Sim.Propagate());
            Assert.Equal(!(a && b), s.Lit("A NAND B"));
            Assert.Equal(!(a || b), s.Lit("A NOR B"));
            Assert.Equal(a != b, s.Lit("A XOR B"));
        }
    }

    [Fact]
    public void Gates4WordsToGates()
    {
        var s = new Student("Gates Tutorial: 4");
        s.Check("Alarm", on => on[0] && (on[1] || on[2]), "Armed", "Door open", "Window open");
        s.Check("Run", on => on[0] && on[1] && !on[2], "Left hand", "Right hand", "Stop");

        var and = s.Part<Gate>("My AND");
        var or = s.Part<Gate>("My OR");
        s.Wire(s.Part<ToggleSwitch>("Automatic").Outputs[0], and.Inputs[0]);
        s.Wire(s.Part<ToggleSwitch>("Hot").Outputs[0], and.Inputs[1]);
        s.Wire(and.Outputs[0], or.Inputs[0]);
        s.Wire(s.Part<ToggleSwitch>("Manual").Outputs[0], or.Inputs[1]);
        s.Wire(or.Outputs[0], s.Part<Led>("Fan").Inputs[0]);
        int rows = 0;
        s.Check("Fan", on => { bool fan = on[0] && on[1] || on[2]; if (fan) rows++; return fan; }, "Automatic", "Hot", "Manual");
        Assert.Equal(5, rows);
    }

    [Fact]
    public void Gates5Binary()
    {
        var s = new Student("Gates Tutorial: 5");
        s.Switch(("4", true), ("1", true));
        Assert.Equal(5, s.Shows("Number"));
        s.Switch(("8", true), ("2", true), ("16", true));
        Assert.Equal(15, s.Shows("Number"));
        s.Wire(s.Part<ToggleSwitch>("16").Outputs[0], s.Part<NumberDisplay>("Number").Inputs[^1]);
        Assert.Equal(31, s.Shows("Number"));

        s.Dial(11);
        Assert.Equal(11, s.Shows("Decimal"));
        Assert.Equal("B", s.Part<NumberDisplay>("Hex").Text);
    }

    [Fact]
    public void Gates6Adding()
    {
        var s = new Student("Gates Tutorial: 6");
        s.Switch(("A", true), ("B", true));
        Assert.False(s.Lit("Sum (worth 1)"));
        Assert.True(s.Lit("Carry (worth 2)"));
        s.Switch(("B", false));
        Assert.True(s.Lit("Sum (worth 1)"));
        Assert.False(s.Lit("Carry (worth 2)"));

        void Add(int a, int b)
        {
            foreach (int bit in new[] { 1, 2, 4 }) s.Switch(($"A{bit}", (a & bit) != 0), ($"B{bit}", (b & bit) != 0));
        }
        for (int v = 0; v < 16; v++)
        {
            Add(v & 3, v >> 2);
            Assert.Equal((v & 3) + (v >> 2), s.Shows("Total"));
        }

        var third = s.Part<FullAdder>("Column worth 4");
        var total = s.Part<NumberDisplay>("Total");
        s.Wire(s.Part<ToggleSwitch>("A4").Outputs[0], third.Inputs[0]);
        s.Wire(s.Part<ToggleSwitch>("B4").Outputs[0], third.Inputs[1]);
        s.Wire(s.Part<FullAdder>("Column worth 2").Outputs[1], third.Inputs[2]);
        s.Wire(third.Outputs[0], total.Inputs[2]);
        s.Wire(third.Outputs[1], total.Inputs[3]);
        for (int v = 0; v < 64; v++)
        {
            Add(v & 7, v >> 3);
            Assert.Equal((v & 7) + (v >> 3), s.Shows("Total"));
        }
    }

    [Fact]
    public void Gates7Choosing()
    {
        var s = new Student("Gates Tutorial: 7");
        s.Check("Chosen", on => on[2] ? on[1] : on[0], "First", "Second", "Select");

        var lights = s.Part<Decoder2To4>().Outputs.Select(o => s.Circuit.Wires.Single(w => w.From == o).To.Owner).Cast<Led>().ToList();
        Assert.All(lights, l => Assert.False(l.IsLit));
        s.Switch(("Enable", true), ("1", false), ("2", true));
        Assert.Equal([false, false, true, false], lights.Select(l => l.IsLit));

        s.Check("Any gate", _ => false, "A", "B");
        s.Switch(("0,1", true), ("1,0", true));
        s.Check("Any gate", on => on[0] != on[1], "A", "B");
        s.Switch(("0,1", false), ("1,0", false), ("1,1", true));
        s.Check("Any gate", on => on[0] && on[1], "A", "B");
        s.Switch(("1,1", false), ("0,1", true), ("A", false), ("B", true));
        Assert.True(s.Lit("Any gate"));     // the switch marked 0,1 is A = 0, B = 1
    }

    [Fact]
    public void Gates8InsideChoosers()
    {
        var s = new Student("Gates Tutorial: 8");
        var chip = new Simulator(new Circuit());
        var decoder = chip.Circuit.Add(new Decoder2To4());
        var inputs = Enumerable.Range(0, 3).Select(_ => chip.Circuit.Add(new ToggleSwitch())).ToList();
        for (int i = 0; i < 3; i++) chip.Circuit.Connect(inputs[i].Outputs[0], decoder.Inputs[i]);
        // The gates do exactly what the chip of the last lesson does.
        for (int v = 0; v < 8; v++)
        {
            for (int i = 0; i < 3; i++) { inputs[i].IsOn = (v >> i & 1) != 0; chip.Circuit.MarkDirty(inputs[i]); }
            chip.Propagate();
            s.Switch(("A0 (worth 1)", (v & 1) != 0), ("A1 (worth 2)", (v & 2) != 0), ("EN", (v & 4) != 0));
            for (int i = 0; i < 4; i++) Assert.Equal(decoder.Outputs[i].Value, s.Lit($"Y{i}"));
        }

        s.Check("Chosen", on => on[(on[4] ? 1 : 0) + (on[5] ? 2 : 0)], "I0", "I1", "I2", "I3", "S0", "S1");

        // The exercise: without EN both decoders are off.
        var a2 = s.Part<ToggleSwitch>("A2").Outputs[0];
        var not = s.Part<Gate>("My NOT");
        for (int i = 0; i < 8; i++) Assert.False(s.Lit($"{i}"));
        s.Wire(a2, s.Part<Decoder2To4>("Second").Inputs[2]);
        s.Wire(a2, not.Inputs[0]);
        s.Wire(not.Outputs[0], s.Part<Decoder2To4>("First").Inputs[2]);
        for (int v = 0; v < 8; v++)
        {
            s.Switch(("A0", (v & 1) != 0), ("A1", (v & 2) != 0), ("A2", (v & 4) != 0));
            for (int i = 0; i < 8; i++) Assert.Equal(i == v, s.Lit($"{i}"));
        }
    }

    [Fact]
    public void Gates9Remembering()
    {
        var s = new Student("Gates Tutorial: 9");
        Assert.False(s.Lit("Stuck on"));
        s.Press("Press me");
        Assert.True(s.Lit("Stuck on"));
        s.Circuit.Disconnect(s.Circuit.Wires.Single(w => w.From.Owner == w.To.Owner));
        Assert.True(s.Sim.Propagate());
        Assert.False(s.Lit("Stuck on"));

        bool Q() => s.Circuit.Components.OfType<Led>().First(l => l.Label == "Q").IsLit;
        s.Press("Set");
        Assert.True(Q());
        Assert.False(s.Lit("NOT Q"));
        s.Press("Reset");
        Assert.False(Q());
        Assert.True(s.Lit("NOT Q"));

        bool D() => s.Circuit.Components.OfType<Led>().Last(l => l.Label == "Q").IsLit;
        s.Switch(("D", true));
        Assert.False(D());
        s.Switch(("EN", true));
        Assert.True(D());
        s.Switch(("EN", false));
        s.Switch(("D", false));
        Assert.True(D());

        var not = s.Part<Gate>("My NOT");
        var and = s.Part<Gate>("My AND");
        Assert.False(s.Lit("Lamp"));
        s.Wire(s.Part<PushButton>("Off").Outputs[0], not.Inputs[0]);
        s.Wire(not.Outputs[0], and.Inputs[1]);
        s.Wire(and.Outputs[0], s.Part<Gate>("My OR").Inputs[1]);
        s.Press("On");
        Assert.True(s.Lit("Lamp"));
        s.Press("Off");
        Assert.False(s.Lit("Lamp"));
    }

    [Fact]
    public void Gates10FlipFlops()
    {
        var s = new Student("Gates Tutorial: 10");
        s.Switch(("Clock", true));
        s.Switch(("D", true));
        Assert.True(s.Lit("Latch"));
        Assert.False(s.Lit("Flip-flop"));
        s.Switch(("Clock", false));
        s.Switch(("Clock", true));
        Assert.True(s.Lit("Flip-flop"));

        var first = s.Part<DFlipFlop>("First");
        var second = s.Part<DFlipFlop>("Second");
        s.Wire(second.Outputs[1], second.Inputs[0]);
        s.Wire(first.Outputs[1], second.Inputs[1]);
        s.Wire(second.Outputs[0], s.Part<Led>("Quarter").Inputs[0]);
        s.Sim.Reset();
        for (int tick = 0; tick < 9; tick++)
        {
            Assert.Equal(tick % 4, (s.Lit("Quarter") ? 2 : 0) + (s.Lit("Half") ? 1 : 0));
            s.Sim.StepClock();
        }
    }

    [Fact]
    public void Gates11Counters()
    {
        var s = new Student("Gates Tutorial: 11");
        s.Dial(6);
        s.Press("Store");
        Assert.Equal(0, s.Shows("Stored"));
        s.Switch(("Load", true));
        s.Press("Store");
        s.Dial(9);
        Assert.Equal(6, s.Shows("Stored"));
        s.Press("Store");
        Assert.Equal(9, s.Shows("Stored"));

        for (int tick = 0; tick < 18; tick++)
        {
            Assert.Equal(tick % 16, s.Shows("Count"));
            s.Sim.StepClock();
        }
        var counter = s.Part<Counter4>();
        var and = s.Part<Gate>("My AND");
        s.Wire(counter.Outputs[1], and.Inputs[0]);
        s.Wire(counter.Outputs[3], and.Inputs[1]);
        s.Wire(and.Outputs[0], counter.Inputs[7]);
        s.Sim.Reset();
        for (int tick = 0; tick < 23; tick++)
        {
            Assert.Equal(tick % 10, s.Shows("Count"));
            s.Sim.StepClock();
        }
    }

    [Fact]
    public void Gates12InsideMemory()
    {
        var s = new Student("Gates Tutorial: 12");
        // 1. The latch made of gates.
        Assert.False(s.Lit("Latch"));
        s.Switch(("D", true));
        Assert.True(s.Lit("Latch"));
        s.Switch(("D", false));
        Assert.False(s.Lit("Latch"));
        s.Switch(("EN", false));
        s.Switch(("D", true));
        Assert.False(s.Lit("Latch"));
        s.Switch(("EN", true));
        s.Switch(("EN", false));
        s.Switch(("D", false));
        Assert.True(s.Lit("Latch"));

        // 2. Two latches: Q changes only when the clock goes on.
        s.Switch(("Data", true));
        Assert.True(s.Lit("Waiting"));
        Assert.False(s.Lit("Q"));
        s.Switch(("Clock", true));
        Assert.True(s.Lit("Q"));
        s.Switch(("Data", false));
        Assert.True(s.Lit("Waiting") && s.Lit("Q"));
        s.Switch(("Clock", false));
        Assert.False(s.Lit("Waiting"));
        Assert.True(s.Lit("Q"));
        s.Switch(("Clock", true));
        Assert.False(s.Lit("Q"));

        // 3. The register's bit stores itself again until Load is on.
        s.Switch(("New", true));
        s.Sim.StepClock();
        Assert.False(s.Lit("Kept"));
        s.Switch(("Load", true));
        Assert.False(s.Lit("Kept"));
        s.Sim.StepClock();
        Assert.True(s.Lit("Kept"));
        s.Switch(("Load", false), ("New", false));
        s.Sim.StepClock();
        Assert.True(s.Lit("Kept"));

        // The exercise: only the bit worth 1 works before the wires are in.
        DFlipFlop bit0 = s.Part<DFlipFlop>("Bit 0"), bit1 = s.Part<DFlipFlop>("Bit 1");
        var xor = s.Part<Gate>("My XOR");
        for (int i = 0; i < 4; i++) { Assert.False(s.Lit("Worth 2")); s.Sim.StepClock(); }
        s.Wire(bit0.Outputs[0], xor.Inputs[0]);
        s.Wire(bit1.Outputs[0], xor.Inputs[1]);
        s.Wire(xor.Outputs[0], bit1.Inputs[0]);
        s.Sim.Reset();
        for (int tick = 0; tick < 9; tick++)
        {
            Assert.Equal(tick % 4, (s.Lit("Worth 2") ? 2 : 0) + (s.Lit("Worth 1") ? 1 : 0));
            s.Sim.StepClock();
        }
    }

    [Fact]
    public void Gates13AddingMachine()
    {
        var s = new Student("Gates Tutorial: 13");
        s.Press("Add");
        Assert.Equal(0, s.Shows("Total"));
        var adder = s.Part<Adder4>();
        var register = s.Part<Register4>();
        for (int i = 0; i < 4; i++)
        {
            s.Wire(adder.Outputs[i], register.Inputs[i]);
            s.Wire(register.Outputs[i], adder.Inputs[i]);
        }
        s.Press("Clear");
        s.Dial(3);
        s.Press("Add");
        Assert.Equal(3, s.Shows("Total"));
        s.Dial(5);
        s.Press("Add");
        Assert.Equal(8, s.Shows("Total"));
        s.Dial(9);
        s.Press("Add");
        Assert.Equal(1, s.Shows("Total"));      // 17 is more than four bits can hold
    }

    [Fact]
    public void Gates14OwnChips()
    {
        var s = new Student("Gates Tutorial: 14");
        s.Check("S", on => on[0] != on[1], "A", "B");
        s.Check("C", on => on[0] && on[1], "A", "B");
        Assert.Equal(2, s.Circuit.Components.OfType<CustomChip>().First().Definition.ToCircuit(s.Circuit.Chips).Components.OfType<Gate>().Count());

        // The exercise: not a full adder until the three wires are in.
        s.Switch(("P", true), ("Q", false), ("Carry in", false));
        Assert.False(s.Lit("Sum"));
        CustomChip first = s.Part<CustomChip>("First"), second = s.Part<CustomChip>("Second");
        s.Wire(first.Outputs[0], second.Inputs[0]);
        s.Wire(s.Part<ToggleSwitch>("Carry in").Outputs[0], second.Inputs[1]);
        s.Wire(second.Outputs[0], s.Part<Led>("Sum").Inputs[0]);
        s.Check("Sum", on => on.Count(x => x) % 2 == 1, "P", "Q", "Carry in");
        s.Check("Carry out", on => on.Count(x => x) >= 2, "P", "Q", "Carry in");

        // Four full adders in a row.
        Assert.Equal(14, s.Shows("Answer"));
        var numbers = s.Circuit.Components.OfType<DipSwitch>().ToList();
        for (int i = 0; i < 256; i++)
        {
            numbers[0].Value = i & 15;
            numbers[1].Value = i >> 4;
            foreach (var n in numbers) s.Circuit.MarkDirty(n);
            Assert.True(s.Sim.Propagate());
            Assert.Equal((i & 15) + (i >> 4), s.Shows("Answer"));
        }
    }

    [Fact]
    public void TheLessonsChipsAreTheSameEachTime()
    {
        var chips = Enumerable.Range(0, 2).Select(_ => new Student("Gates Tutorial: 14").Circuit.Chips).ToList();
        Assert.Equal(2, chips[0].All.Count);
        Assert.All(chips[0].All, c => Assert.True(chips[0].HasSame(c.Id, chips[1])));
    }

    // ---- Breadboard -----------------------------------------------------------------------------

    [Fact]
    public void Breadboard1HowItWorks()
    {
        var s = new Student("Breadboard Tutorial: 1");
        Assert.True(s.Glows("Green"));
        Assert.False(s.Glows("Yellow"));
        Assert.False(s.Glows("Blue"));
        s.Jumper("C14", "C17");
        Assert.True(s.Glows("Yellow"));
        s.Jumper("E23", "F23");
        Assert.True(s.Glows("Blue"));
        s.AssertNoWarnings();
    }

    [Fact]
    public void Breadboard2LightingAnLed()
    {
        var s = new Student("Breadboard Tutorial: 2");
        var r1 = s.Part<Resistor>("R1");
        s.Run(0.1);
        Assert.InRange(Math.Abs(r1.Current), 0.0085, 0.0098);
        double bright = s.Light("Red").Brightness;
        s.Set(r1, "Resistance", "1k");
        s.Run(0.1);
        Assert.True(s.Light("Red").Brightness < bright);
        s.AssertNoWarnings();
        s.Set(r1, "Resistance", "47");
        s.Run(0.1);
        Assert.NotNull(s.Light("Red").Warning);
        Assert.False(s.Light("Red").IsBurnt);
        s.Run(2);                           // "after a second or two it burns out"
        Assert.True(s.Light("Red").IsBurnt);
        Assert.False(s.Glows("Red"));
        s.Set(r1, "Resistance", "330");
        Assert.False(s.Glows("Red"));
        s.Light("Red").Replace();
        s.Circuit.MarkDirty(s.Light("Red"));
        Assert.True(s.Glows("Red"));
        s.AssertNoWarnings();
        Assert.False(s.Glows("Green"));     // turned round in BreadboardModeUiTests, with the R key
    }

    [Fact]
    public void Breadboard3OhmsLaw()
    {
        var s = new Student("Breadboard Tutorial: 3");
        s.Run(0.03);
        Assert.Equal(2.5, s.Meter, 0.02);
        Assert.Equal(2.5e-3, Math.Abs(s.Part<Resistor>("R1").Current), 2e-5);
        s.Set(s.Part<Resistor>("R2"), "Resistance", "2k");
        Assert.Equal(3.33, s.Meter, 0.02);
        s.Set(s.Part<Resistor>("R1"), "Resistance", "10k");
        s.Set(s.Part<Resistor>("R2"), "Resistance", "10k");
        Assert.Equal(2.5, s.Meter, 0.02);
        Assert.Equal(0.25e-3, Math.Abs(s.Part<Resistor>("R1").Current), 2e-6);
    }

    [Fact]
    public void Breadboard4Multimeter()
    {
        var s = new Student("Breadboard Tutorial: 4");
        var meter = s.Part<Multimeter>();
        void Turn(string dial) => s.Set(meter, "Dial", dial);
        string Shown()
        {
            s.Run(0.03);
            return $"{meter.Display.Digits} {meter.Display.Unit}";
        }
        void Probe(Pin lead, string hole)
        {
            foreach (var wire in lead.Wires.ToList()) s.Circuit.Disconnect(wire);
            s.Circuit.Connect(lead, s.Board.Hole(hole)!);
        }
        Assert.Equal(" ", Shown());

        // Volts, with the power on.
        Turn("V⎓");
        Assert.Equal("2.500 V", Shown());
        s.AssertNoWarnings();

        // Ohms, with it off.
        Turn("Ω");
        Shown();
        Assert.Contains("Switch the circuit off first", meter.Warning);
        s.Slide("Power", false);
        Assert.Equal("1.000 kΩ", Shown());
        s.AssertNoWarnings();

        // Current, across the switch that is off.
        Turn("mA");
        Probe(meter.Red, "I4");
        Probe(meter.Common, "I5");
        Assert.Equal("2.50 mA", Shown());
        s.AssertNoWarnings();

        // The mistake: from + to −.
        Probe(meter.Common, "Y19");
        s.Run(0.5);
        Assert.True(meter.IsFuseBlown);
        Assert.Equal("0.00 mA", Shown());
        Turn("V⎓");
        Assert.Equal("5.00 V", Shown());
        meter.ReplaceFuse();

        // The red light's current.
        Assert.False(s.Glows("Red"));
        Turn("mA");
        Probe(meter.Red, "I21");
        Probe(meter.Common, "I23");
        Assert.True(s.Glows("Red"));
        string current = Shown();
        double through = double.Parse(meter.Display.Digits, System.Globalization.CultureInfo.InvariantCulture);
        s.AssertNoWarnings();

        // By the rule: the volts across R3, with the gap closed.
        Turn("V⎓");
        s.Jumper("G21", "G23");
        Probe(meter.Red, "I23");
        Probe(meter.Common, "I27");
        string volts = Shown();
        Assert.Equal(through, double.Parse(meter.Display.Digits, System.Globalization.CultureInfo.InvariantCulture) / 330 * 1000, 0.1);

        string answer = ExampleCircuits.NotesOf(ExampleCircuits.All.Single(e => e.Name.StartsWith("Breadboard Tutorial: 4."))).Answer;
        Assert.True(answer.Contains(FormattableString.Invariant($"about {through:0.0} mA")) && answer.Contains($"about {volts[..4]} V"), $"{current}, {volts}: {answer}");
    }

    [Fact]
    public void Breadboard5Buttons()
    {
        var s = new Student("Breadboard Tutorial: 5");
        Assert.False(s.Glows("Green"));
        s.Push("Push", true);
        Assert.True(s.Glows("Green"));
        s.Slide("Slide", true);
        Assert.True(s.Glows("Yellow"));

        void Check(Func<bool, bool, bool> rule)
        {
            for (int v = 0; v < 4; v++)
            {
                bool a = (v & 1) != 0, b = (v & 2) != 0;
                s.Push("A", a);
                s.Push("B", b);
                Assert.Equal(rule(a, b), s.Glows("Red"));
            }
        }
        Check((a, b) => a && b);
        s.RemoveJumper("G32", "C36");
        s.Jumper("W36", "A36");
        s.Jumper("G32", "G38");
        Check((a, b) => a || b);
        s.AssertNoWarnings();
    }

    [Fact]
    public void Breadboard6Dimmer()
    {
        var s = new Student("Breadboard Tutorial: 6");
        var knob = s.Part<Potentiometer>();
        int FirstLit(string color)
        {
            for (int position = 0; position <= 100; position += 10)
            {
                s.Set(knob, "Position", position.ToString());
                if (s.Glows(color)) return position;
            }
            return -1;
        }
        int red = FirstLit("Red");
        s.Set(knob, "Position", "0");
        Assert.Equal(0, s.Meter, 0.05);
        s.Set(knob, "Position", "100");
        Assert.Equal(5, s.Meter, 0.1);
        s.Set(s.Light("Red"), "Color", "Blue");
        int blue = FirstLit("Blue");
        Assert.Equal((40, 60), (red, blue));
        s.AssertNoWarnings();
    }

    [Fact]
    public void Breadboard7Capacitors()
    {
        var s = new Student("Breadboard Tutorial: 7");
        double Fade()
        {
            s.Push("Fill", true);
            s.Run(1);
            Assert.True(s.Light("Green").IsLit);
            s.Push("Fill", false);
            double t = 0;
            while (s.Light("Green").IsLit && t < 60) { s.Run(0.015); t += 0.015; }
            return t;
        }
        double before = Fade();
        Assert.InRange(before, 1, 6);
        s.Set(s.Part<Capacitor>("C1"), "Capacitance", "2000u");
        Assert.InRange(Fade() / before, 1.8, 2.2);

        s.Slide("Charge", true);
        s.Sim.Reset();
        s.Run(4.7);
        Assert.InRange(s.Meter, 3.05, 3.3);
        s.Slide("Charge", false);
        double held = s.Meter;
        s.Run(2);
        Assert.Equal(held, s.Meter, 0.1);
        s.AssertNoWarnings();
    }

    [Fact]
    public void Breadboard8Transistor()
    {
        var s = new Student("Breadboard Tutorial: 8");
        Assert.False(s.Glows("Red"));
        s.Slide("Switch", true);
        Assert.True(s.Glows("Red"));
        var q1 = s.Part<Transistor>("Q1");
        Assert.InRange(q1.BaseCurrent, 0.38e-3, 0.46e-3);
        Assert.InRange(q1.CollectorCurrent, 8e-3, 10e-3);

        s.Push("Button", true);
        Assert.False(s.Glows("Green"));
        s.Jumper("G25", "G18");
        Assert.True(s.Glows("Green"));
        s.Push("Button", false);
        Assert.False(s.Glows("Green"));
        s.AssertNoWarnings();
    }

    [Fact]
    public void Breadboard9TransistorGates()
    {
        var s = new Student("Breadboard Tutorial: 9");
        Assert.True(s.Glows("Red"));
        s.Slide("NOT in", true);
        Assert.False(s.Glows("Red"));

        void Check(string color, string a, string b, Func<bool, bool, bool> rule)
        {
            for (int v = 0; v < 4; v++)
            {
                s.Slide(a, (v & 1) != 0);
                s.Slide(b, (v & 2) != 0);
                Assert.Equal(rule((v & 1) != 0, (v & 2) != 0), s.Glows(color));
            }
        }
        Check("Green", "AND A", "AND B", (a, b) => a && b);
        Check("Yellow", "OR A", "OR B", (a, _) => a);
        s.Jumper("D39", "D45");
        Check("Yellow", "OR A", "OR B", (a, b) => a || b);
        s.AssertNoWarnings();
    }

    [Fact]
    public void Breadboard10Chip()
    {
        var s = new Student("Breadboard Tutorial: 10");
        void Hold(bool a, bool b, bool c)
        {
            s.Push("A", a);
            s.Push("B", b);
            s.Push("C", c);
        }
        Hold(true, false, false);
        Assert.False(s.Glows("Green"));
        Hold(true, true, true);
        Assert.True(s.Glows("Green"));
        Assert.False(s.Glows("Red"));
        s.Jumper("H26", "H27");
        s.Jumper("G17", "G28");
        s.Jumper("G29", "G42");
        for (int v = 0; v < 8; v++)
        {
            Hold((v & 1) != 0, (v & 2) != 0, (v & 4) != 0);
            Assert.Equal((v & 3) == 3, s.Glows("Green"));
            Assert.Equal(v == 7, s.Glows("Red"));
        }
        // With one mouse: a wire holds A on.
        s.Jumper("Z4", "H5");
        Hold(false, true, false);
        Assert.True(s.Glows("Green"));
        s.AssertNoWarnings();
    }

    [Fact]
    public void Breadboard11Timer()
    {
        var s = new Student("Breadboard Tutorial: 11");
        double low = 0, high = 0;
        double Blinks()
        {
            s.Sim.Reset();
            s.Run(1.5);     // the first charge starts from empty
            int edges = 0;
            bool before = s.Light("Blue").IsLit;
            (low, high) = (9, 0);
            for (double t = 0; t < 12; t += 0.015)
            {
                s.Run(0.015);
                (low, high) = (Math.Min(low, s.Meter), Math.Max(high, s.Meter));
                if (s.Light("Blue").IsLit && !before) edges++;
                before = s.Light("Blue").IsLit;
            }
            return edges / 12.0;
        }
        Assert.InRange(Blinks(), 1.4, 1.65);
        Assert.InRange(low, 1.55, 1.8);
        Assert.InRange(high, 3.2, 3.45);
        var rb = s.Circuit.Components.OfType<Resistor>().Single(r => r.Resistance == 47e3);
        s.Set(rb, "Resistance", "22k");
        Assert.InRange(Blinks(), 2.9, 3.4);
        s.Set(rb, "Resistance", "47k");
        s.Set(s.Circuit.Components.OfType<Capacitor>().Single(c => c.Capacitance > 1e-6), "Capacitance", "5u");
        Assert.InRange(Blinks(), 2.8, 3.2);
        s.AssertNoWarnings();
    }

    [Fact]
    public void Breadboard12Counter()
    {
        var s = new Student("Breadboard Tutorial: 12");
        var counter = s.Part<Ic74161>();
        s.Run(2);
        Assert.Equal(0, counter.Count);
        s.Jumper("G6", "G31");
        s.Jumper("B35", "B42");
        s.Jumper("C34", "C47");
        s.Jumper("D33", "D52");
        s.Jumper("B32", "B57");

        // The numbers the lights show, one after another, each read just before the count moves on.
        List<int> Watch(double seconds)
        {
            var seen = new List<int>();
            int steady = 0, last = -1;
            for (double t = 0; t < seconds; t += 0.015)
            {
                s.Run(0.015);
                int shown = s.Circuit.Components.OfType<LightEmittingDiode>().Where(l => l.Color == "Red").OrderBy(l => l.Bounds.Center.X).Aggregate(0, (n, l) => n * 2 + (l.IsLit ? 1 : 0));
                steady = shown == last ? steady + 1 : 0;
                last = shown;
                if (steady == 10) seen.Add(shown);
            }
            return seen;
        }
        void AssertCounts(int modulus, List<int> seen)
        {
            Assert.True(seen.Count > modulus, string.Join(" ", seen));
            for (int i = 1; i < seen.Count; i++) Assert.True((seen[i - 1] + 1) % modulus == seen[i], string.Join(" ", seen));
        }
        AssertCounts(16, Watch(13));
        s.AssertNoWarnings();

        // Take it further: back to 0 after 9.
        s.RemoveJumper("J30", "Z30");
        var nand = s.Circuit.Add(new Ic7400());
        var leg = nand.Legs[0];
        var pin1 = s.Board.Hole("F20")!.WorldPosition;
        var at = nand.LocalToWorld(leg.Local.X, leg.Local.Y);
        nand.X += pin1.X - at.X;
        nand.Y += pin1.Y - at.Y;
        s.Jumper("A20", "W21");
        s.Jumper("J26", "Y27");
        s.Jumper("C33", "G20");
        s.Jumper("D35", "G21");
        s.Jumper("G22", "H30");
        s.Sim.Reset();
        AssertCounts(10, Watch(9));
    }
}
