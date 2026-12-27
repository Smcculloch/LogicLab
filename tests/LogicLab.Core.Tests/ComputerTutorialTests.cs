using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Simulation;
using Board = LogicLab.Core.Electronics.Breadboard;

namespace LogicLab.Core.Tests;

/// <summary>
/// The lessons in which the 6502 computer is built. As in <see cref="TutorialTests"/>, each test does what the notes ask, checks what they
/// promise, that the exercise does not work yet, and that the printed answer solves it.
/// </summary>
public class ComputerTutorialTests
{
    private sealed class Student
    {
        public Circuit Circuit { get; }
        public Simulator Sim { get; }
        private readonly Board[] boards;

        public Student(int lesson)
        {
            Circuit = ExampleCircuits.All.Single(e => e.Name.StartsWith($"6502 Tutorial: {lesson}. ", StringComparison.Ordinal)).Build();
            Sim = new Simulator(Circuit);
            Assert.True(Sim.Settle());
            boards = [.. Circuit.Components.OfType<Board>().OrderBy(b => b.Y)];
        }

        public T Part<T>(string? label = null) where T : Component => Circuit.Components.OfType<T>().Single(c => label is null || c.Label == label);
        public W65C02Chip Cpu => Part<W65C02Chip>();
        public long Ticks => Cpu.Cpu.Cycles;
        public string Line(int line) => Part<Lcd1602>().Line(line).TrimEnd();

        /// <summary>The last bus cycles, as the panel lists them: "FFFC r 00".</summary>
        public string[] Bus(int count) => [.. Cpu.History.TakeLast(count).Select(h => $"{h.Address:X4} {(h.IsRead ? 'r' : 'w')} {h.Data:X2}")];

        public void Run(double seconds)
        {
            for (double t = 0; t < seconds - 1e-9; t += 0.015) Sim.Run(0.015);
        }

        /// <summary>Runs in small steps until <paramref name="done"/>, or fails after so many seconds.</summary>
        public void Until(Func<bool> done, double seconds, string what)
        {
            for (double t = 0; t < seconds; t += 0.003)
            {
                if (done()) return;
                Sim.Run(0.003);
            }
            Assert.Fail($"{what} did not happen. {Cpu.CurrentInstruction} {string.Join(", ", Bus(12))}");
        }

        public void RunTicks(int ticks, double seconds = 60)
        {
            long end = Ticks + ticks;
            Until(() => Ticks >= end, seconds, $"{ticks} ticks");
        }

        public void Hold(string label, bool pressed)
        {
            var button = Part<TactileButton>(label);
            button.IsPressed = pressed;
            Circuit.MarkDirty(button);
            Sim.Propagate();
        }

        /// <summary>Holds Reset down until the clock has ticked, and lets go.</summary>
        public void Reset()
        {
            Hold("Reset", true);
            RunTicks(2);
            Hold("Reset", false);
        }

        public void Slide(string label, bool on)
        {
            var part = Part<SlideSwitch>(label);
            part.IsOn = on;
            Circuit.MarkDirty(part);
            Sim.Propagate();
        }

        /// <summary>Joins two holes that are free, on the first, second or third board from above.</summary>
        public void Jumper(int board1, string hole1, int board2, string hole2)
        {
            Circuit.Connect(Free(board1, hole1), Free(board2, hole2));
            Sim.Propagate();
        }

        private Pin Free(int board, string name)
        {
            var hole = boards[board - 1].Hole(name)!;
            var at = hole.WorldPosition;
            Assert.False(hole.IsConnected, $"{name} is taken");
            foreach (var part in Circuit.Components.OfType<ElectricalPart>().Where(p => p.PlugsIn))
            {
                Assert.DoesNotContain(part.Legs, l => (part.LocalToWorld(l.Local.X, l.Local.Y) - at).Length < 1);
                var body = part.Bounds;
                Assert.False(at.X > body.X + 1 && at.X < body.Right - 1 && at.Y > body.Y + 1 && at.Y < body.Bottom - 1, $"{name} is under {part.TypeId} {part.Label}");
            }
            return hole;
        }

        /// <summary>Takes away the only wire of this colour in the strip of a hole.</summary>
        public void RemoveWire(int board, string hole, string color)
        {
            var strip = boards[board - 1].StripOf(boards[board - 1].Hole(hole)!);
            Circuit.Disconnect(Circuit.Wires.Single(w => w.Color == color && (strip.Contains(w.From) || strip.Contains(w.To))));
            Sim.Propagate();
        }

        /// <summary>Changes the program as it is printed, one piece at a time, and clicks Program chip and Reset.</summary>
        public void Program(params (string Old, string New)[] changes)
        {
            var rom = Part<Eeprom28C256>();
            string program = rom.Program.ReplaceLineEndings("\n");
            foreach (var (before, after) in changes)
            {
                Assert.Equal(2, program.Split(before).Length);
                program = program.Replace(before, after);
            }
            Circuit.SetProperty(rom, "Program", program);
            Assert.True(rom.Assembled.IsValid, string.Join(" ", rom.Assembled.Errors));
            Reset();
        }

        /// <summary>The number the lights of a colour show, the leftmost being the highest bit.</summary>
        public int Lights(string color) => Circuit.Components.OfType<LightEmittingDiode>().Where(l => l.Color == color).OrderBy(l => l.Bounds.Center.X)
            .Aggregate(0, (n, l) => n * 2 + (l.IsLit ? 1 : 0));

        /// <summary>What the red lights show, one after another, each time that they change and the light before has died away.</summary>
        public List<int> Watch(int changes, double seconds)
        {
            var seen = new List<int>();
            int last = -1, steady = 0;
            for (double t = 0; t < seconds && seen.Count < changes; t += 0.015)
            {
                Sim.Run(0.015);
                int now = Lights("Red");
                steady = now == last ? steady + 1 : 0;
                last = now;
                if (steady == 6 && (seen.Count == 0 || seen[^1] != now)) seen.Add(now);
            }
            return seen;
        }


        public void AssertNoWarnings() =>
            Assert.All(Circuit.Components.OfType<ElectricalPart>(), p => Assert.True(p.Warning is null && p.PlugWarning is null, $"{p.TypeId} {p.Label}: {p.Warning} {p.PlugWarning}"));
    }

    [Fact]
    public void Lesson1Nothing()
    {
        var s = new Student(1);
        s.Reset();
        s.RunTicks(22);
        // It starts at EAEA after eight ticks, and goes on by one for every two.
        Assert.Equal(["FFFC r EA", "FFFD r EA", "EAEA r EA", "EAEB r EA", "EAEB r EA", "EAEC r EA", "EAEC r EA", "EAED r EA"], [.. s.Bus(16).Take(8)]);
        Assert.Equal("NOP", s.Cpu.CurrentInstruction!.Value.Text);

        // The lights show the address, but for A1, which has no wire.
        int Address() => s.Cpu.Cpu.Bus.Address & 255;
        void Check(int mask)
        {
            for (int i = 0; i < 5; i++)
            {
                s.RunTicks(1);
                s.Run(0.09);
                Assert.Equal(Address() & mask, s.Lights("Yellow"));
            }
        }
        Check(0xFD);
        s.Jumper(1, "I12", 2, "C39");
        Check(0xFF);

        // E2 also does nothing, one address for every tick.
        s.Slide("D3", false);
        s.RunTicks(4);
        int from = Address();
        s.RunTicks(6);
        Assert.Equal(from + 6 & 255, Address());
        s.AssertNoWarnings();
    }

    [Fact]
    public void Lesson2Steps()
    {
        var s = new Student(2);
        void Step(int times = 1)
        {
            for (int i = 0; i < times; i++)
            {
                long before = s.Ticks;
                s.Hold("Step", true);
                s.Run(0.03);
                s.Hold("Step", false);
                s.Run(0.35);
                Assert.Equal(before + 1, s.Ticks);
            }
        }
        void Restart()
        {
            s.Slide("Reset", true);
            Step(2);
            s.Slide("Reset", false);
        }
        Step();
        Restart();
        Step(10);
        Assert.Equal(["FFFC r EA", "FFFD r EA", "EAEA r EA", "EAEB r EA"], s.Bus(4));
        Assert.True(s.Cpu.History.ToArray()[^2].Sync);

        foreach (string label in new[] { "D7", "D5", "D1" }) s.Slide(label, false);
        s.Slide("D2", true);
        Restart();
        Step(13);
        Assert.Equal(["FFFC r 4C", "FFFD r 4C", "4C4C r 4C", "4C4D r 4C", "4C4E r 4C", "4C4C r 4C", "4C4D r 4C"], s.Bus(7));

        // Enough of pressing.
        s.RemoveWire(1, "I41", "White");
        s.Jumper(1, "I48", 1, "C6");
        long ticks = s.Ticks;
        s.Run(4);
        Assert.InRange(s.Ticks - ticks, 5, 7);
        s.AssertNoWarnings();
    }

    [Fact]
    public void Lesson3Rom()
    {
        var s = new Student(3);
        s.Reset();
        s.RunTicks(12);
        Assert.All(s.Cpu.History.TakeLast(10).Where(h => h.IsRead), h => Assert.Equal(0, h.Data));
        s.RemoveWire(2, "A11", "Red");
        s.Jumper(2, "I44", 2, "C11");
        s.Reset();
        s.RunTicks(16);
        Assert.Equal(["FFFC r 00", "FFFD r 80", "8000 r A9", "8001 r 42", "8002 r EA"], [.. s.Bus(64)[Array.LastIndexOf(s.Bus(64), "FFFC r 00")..].Take(5)]);
        Assert.Equal(0x42, s.Cpu.Cpu.A);
        s.AssertNoWarnings();
    }

    [Fact]
    public void Lesson4Sum()
    {
        var s = new Student(4);
        s.Reset();
        s.Until(() => s.Cpu.Cpu.A == 2, 3, "2 in A");
        s.Until(() => s.Cpu.Cpu.A == 5, 1, "5 in A");
        s.RunTicks(10);
        Assert.Equal((5, "JMP $8005"), (s.Cpu.Cpu.A, s.Cpu.CurrentInstruction!.Value.Text));

        s.Program(("lda #2", "lda #0"), ("adc #3", "adc #1"), ("jmp done", "jmp add"));
        s.Until(() => s.Cpu.Cpu.A == 0, 3, "0 in A");
        for (int n = 1; n < 5; n++) s.Until(() => s.Cpu.Cpu.A == n, 0.6, $"{n} in A"); // twice a second
        s.AssertNoWarnings();
    }

    [Fact]
    public void Lesson5Port()
    {
        var s = new Student(5);
        s.Reset();
        s.RunTicks(26);
        Assert.Equal(["6002 w FF", "6000 w 55"], s.Bus(26).Where(l => l.Contains('w')));
        s.Run(0.15);
        Assert.Equal(0x55, s.Lights("Red"));

        s.Program(("  lda #%01010101", "lights:\n  lda #%01010101"), ("done:\n  jmp done", "  lda #%10101010\n  sta PORTB\n  jmp lights"));
        s.Until(() => s.Lights("Red") == 0x55, 3, "the first pattern");
        Assert.Equal([0x55, 0xAA, 0x55], s.Watch(3, 3));
        s.AssertNoWarnings();
    }

    [Fact]
    public void Lesson6Loop()
    {
        var s = new Student(6);
        s.Reset();
        s.Until(() => s.Lights("Red") == 0x20, 3, "a light in the middle");
        Assert.Equal([0x20, 0x40, 0x80, 0, 1], s.Watch(5, 2));

        s.Program(("rol ", "ror "));
        s.Until(() => s.Lights("Red") == 0x80, 2, "a light on the left");
        Assert.Equal([0x80, 0x40], s.Watch(2, 1));

        s.Program(("ror ", "inc "));
        s.Until(() => s.Lights("Red") == 1, 2, "the first number");
        Assert.Equal([1, 2, 3, 4], s.Watch(4, 2));
        s.AssertNoWarnings();
    }

    [Fact]
    public void Lesson7Letter()
    {
        var s = new Student(7);
        s.Reset();
        s.Until(() => s.Line(0) == "H", 3, "an H");
        const string letter = "\n  sta PORTB\n  lda #(RS | E)\n  sta PORTA\n  lda #RS\n  sta PORTA\n";
        Assert.Contains(letter, s.Part<Eeprom28C256>().Program.ReplaceLineEndings("\n"));
        s.Program(("done:\n", "  lda #'i'" + letter + "done:\n"));
        s.Until(() => s.Line(0) == "Hi", 3, "Hi");
        s.AssertNoWarnings();
    }

    [Fact]
    public void Lesson8Stack()
    {
        var s = new Student(8);
        s.Reset();
        s.Run(0.4);
        Assert.Equal("", s.Line(0));
        s.RemoveWire(2, "A30", "Red");
        s.Jumper(2, "I47", 2, "C30");
        s.Reset();
        var stack = new HashSet<int>();
        s.Until(() =>
        {
            if (s.Cpu.Cpu.PC >= 0x8003) stack.Add(s.Cpu.Cpu.S);
            return s.Line(0) == "Hi";
        }, 1, "Hi");
        Assert.True(stack.IsSupersetOf([0xFF, 0xFD]));
        s.AssertNoWarnings();
    }

    [Fact]
    public void Lesson9Hello()
    {
        var s = new Student(9);
        Assert.Contains(s.Circuit.Components.OfType<Components.Note>(), n => n.Text.Contains(ExampleCircuits.SecondLine));
        s.Program(("beq loop\n", "beq second\n"), ("\nloop:\n", $"\n{ExampleCircuits.SecondLine}\nloop:\n"),
            ("message: .asciiz \"Hello, world!\"\n", "message: .asciiz \"Hi\"\nname: .asciiz \"you\"\n"));
        s.Until(() => s.Line(0) == "Hi" && s.Line(1) == "you", 3, "both lines");
        s.RunTicks(100);
        Assert.Equal(("Hi", "you"), (s.Line(0), s.Line(1)));
        s.AssertNoWarnings();
    }

    [Fact]
    public void Lesson10Interrupt()
    {
        var s = new Student(10);
        void Press()
        {
            s.Hold("Press me", true);
            s.Run(0.06);
            s.Hold("Press me", false);
            s.Run(0.03);
        }
        s.Reset();
        s.Until(() => s.Line(0) == "0", 2, "the 0");
        Assert.Equal(0, s.Part<W65C22Chip>().Via.Ifr);
        Press();
        s.Run(0.2);
        Assert.Equal("0", s.Line(0));
        Assert.Equal(0x82, s.Part<W65C22Chip>().Via.Ifr);

        s.Jumper(3, "C22", 1, "I6");
        s.Until(() => s.Line(0) == "1", 0.3, "the press that waited");
        for (int n = 2; n < 12; n++)
        {
            Press();
            s.Until(() => s.Line(0) == $"{n % 10}", 0.3, $"{n % 10}");
        }
        s.AssertNoWarnings();
    }
}
