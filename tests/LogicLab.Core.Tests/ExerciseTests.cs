using System.Diagnostics;
using LogicLab.Core.Components;
using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;
using LogicLab.Core.Simulation;
using Xunit.Abstractions;
using Board = LogicLab.Core.Electronics.Breadboard;

namespace LogicLab.Core.Tests;

/// <summary>Someone at work on an exercise, who has it checked now and then.</summary>
internal sealed class Pupil
{
    private readonly Example lesson;
    private readonly Board[] boards;
    public Circuit Circuit { get; }

    public Pupil(string lesson)
    {
        this.lesson = ExampleCircuits.All.Single(e => e.Name.StartsWith(lesson + ". ", StringComparison.Ordinal));
        Circuit = this.lesson.Build();
        boards = [.. Circuit.Components.OfType<Board>().OrderBy(b => b.Y)];
    }

    public ExerciseResult Check() => ExampleCircuits.PrepareCheck(lesson, Circuit)();

    public void AssertSolved()
    {
        var result = Check();
        Assert.True(result.IsSolved, $"{lesson.Name}: {result.Message} {string.Join(" ", result.Hints.Select(h => h.Text))}");
        Assert.Empty(result.Hints);
    }

    public ExerciseResult AssertUnsolved()
    {
        var result = Check();
        Assert.False(result.IsSolved, $"{lesson.Name}: {result.Message}");
        Assert.All(result.Hints, h => Assert.NotNull(h.Part is { } id ? Circuit.Find(id) : null));
        return result;
    }

    public T Part<T>(string? label = null) where T : Component => Circuit.Components.OfType<T>().Single(c => label is null || c.Label == label);
    public Pin Out(string label, int index = 0) => Part<Component>(label).Outputs[index];
    public Pin In(string label, int index = 0) => Part<Component>(label).Inputs[index];
    public Pin Loose<T>() where T : Component => Circuit.Components.OfType<T>().Select(s => s.Terminals[0]).Single(p => !p.IsConnected);
    public T Lowest<T>() where T : Component => Circuit.Components.OfType<T>().MaxBy(c => c.Y)!;
    public LightEmittingDiode Light(string color) => Circuit.Components.OfType<LightEmittingDiode>().Single(l => l.Color == color);

    public void Wire(Pin from, Pin to) => Circuit.Connect(from, to);

    private Pin Hole(string name) => boards[name[0] - '1'].Hole(name[2..])!;

    /// <summary>Wires such as "1:C14-1:C17", with the board first, counted from the top.</summary>
    public void Jumpers(params string[] wires)
    {
        foreach (var wire in wires)
        {
            var ends = wire.Split('-');
            Wire(Hole(ends[0]), Hole(ends[1]));
        }
    }

    /// <summary>Takes away the wire of a colour in the strip of a hole.</summary>
    public void Remove(string hole, string color)
    {
        var strip = boards[hole[0] - '1'].StripOf(Hole(hole));
        Circuit.Disconnect(Circuit.Wires.Single(w => w.Color == color && (strip.Contains(w.From) || strip.Contains(w.To))));
    }

    public void Set(Component part, string property, string value) => Circuit.SetProperty(part, property, value);

    public void Program(params (string Old, string New)[] changes)
    {
        var rom = Part<Eeprom28C256>();
        string program = rom.Program.ReplaceLineEndings("\n");
        foreach (var (before, after) in changes)
        {
            Assert.Contains(before, program);
            program = program.Replace(before, after);
        }
        Set(rom, "Program", program);
    }

    public void TurnRound(LightEmittingDiode light)
    {
        var holes = Holes(light);
        light.Rotation += 2;
        Assert.Equal(holes.Order(), Holes(light).Order());
    }

    private string?[] Holes(ElectricalPart part) => [.. part.Legs.Select(l => Board.FindHole(Circuit, part.LocalToWorld(l.Local.X, l.Local.Y))?.Name)];
}

/// <summary>Check my work: for every lesson, the exercise as it is found is not solved, and with the printed answer it is.</summary>
public class ExerciseTests(ITestOutputHelper output)
{
    private static readonly Dictionary<string, Action<Pupil>> Answers = new()
    {
        ["Transistor Tutorial: 1"] = p =>
        {
            p.Wire(p.Lowest<MaterialSample>().Terminals[1], p.Lowest<LightEmittingDiode>().Anode);
            p.Wire(p.Lowest<LightEmittingDiode>().Cathode, p.Loose<Ground>());
        },
        ["Transistor Tutorial: 2"] = p => p.Set(p.Part<MaterialSample>("My cube"), "Material", MaterialSample.PType),
        ["Transistor Tutorial: 3"] = p =>
        {
            p.Wire(p.Loose<SupplyRail>(), p.Part<Diode>("My diode").Anode);
            p.Wire(p.Part<Diode>("My diode").Cathode, p.Lowest<LightEmittingDiode>().Anode);
        },
        ["Transistor Tutorial: 4"] = p =>
        {
            p.Wire(p.Part<TwoWaySwitch>("My switch").Common, p.Part<Mosfet>("My transistor").Gate);
            p.Wire(p.Part<Mosfet>("My transistor").Source, p.Loose<Ground>());
        },
        ["Transistor Tutorial: 5"] = p =>
        {
            p.Wire(p.Part<TwoWaySwitch>("My switch").Common, p.Part<Mosfet>("My transistor").Gate);
            p.Wire(p.Loose<SupplyRail>(), p.Part<Mosfet>("My transistor").Source);
            p.Wire(p.Part<Mosfet>("My transistor").Drain, p.Light("Orange").Anode);
        },
        ["Transistor Tutorial: 6"] = p =>
        {
            p.Wire(p.Part<TwoWaySwitch>("My in").Common, p.Part<Mosfet>("My P").Gate);
            p.Wire(p.Part<TwoWaySwitch>("My in").Common, p.Part<Mosfet>("My N").Gate);
            p.Wire(p.Part<Mosfet>("My P").Drain, p.Part<LightEmittingDiode>("My out is 1").Anode);
        },
        ["Transistor Tutorial: 7"] = p =>
        {
            p.Wire(p.Loose<SupplyRail>(), p.Part<Mosfet>("P1").Source);
            p.Wire(p.Part<Mosfet>("P1").Drain, p.Part<Mosfet>("P2").Source);
            p.Wire(p.Part<Mosfet>("P2").Drain, p.Part<Mosfet>("N1").Drain);
        },
        ["Transistor Tutorial: 8"] = p =>
        {
            p.Wire(p.Part<Mosfet>("NA").Drain, p.Part<Mosfet>("NOT P").Gate);
            p.Wire(p.Part<Mosfet>("NA").Drain, p.Part<Mosfet>("NOT N").Gate);
        },

        ["Gates Tutorial: 1"] = p => p.Wire(p.Out("My switch"), p.In("My light")),
        ["Gates Tutorial: 2"] = p =>
        {
            p.Wire(p.Out("My A"), p.In("My AND"));
            p.Wire(p.Out("My B"), p.In("My NOT"));
            p.Wire(p.Out("My NOT"), p.In("My AND", 1));
            p.Wire(p.Out("My AND"), p.In("A but not B"));
        },
        ["Gates Tutorial: 3"] = p =>
        {
            p.Wire(p.Out("My switch"), p.In("My NAND"));
            p.Wire(p.Out("My switch"), p.In("My NAND", 1));
            p.Wire(p.Out("My NAND"), p.In("NOT"));
        },
        ["Gates Tutorial: 4"] = p =>
        {
            p.Wire(p.Out("Automatic"), p.In("My AND"));
            p.Wire(p.Out("Hot"), p.In("My AND", 1));
            p.Wire(p.Out("My AND"), p.In("My OR"));
            p.Wire(p.Out("Manual"), p.In("My OR", 1));
            p.Wire(p.Out("My OR"), p.In("Fan"));
        },
        ["Gates Tutorial: 5"] = p => p.Wire(p.Out("16"), p.Part<NumberDisplay>("Number").Inputs[^1]),
        ["Gates Tutorial: 6"] = p =>
        {
            p.Wire(p.Out("A4"), p.In("Column worth 4"));
            p.Wire(p.Out("B4"), p.In("Column worth 4", 1));
            p.Wire(p.Out("Column worth 2", 1), p.In("Column worth 4", 2));
            p.Wire(p.Out("Column worth 4"), p.In("Total", 2));
            p.Wire(p.Out("Column worth 4", 1), p.In("Total", 3));
        },
        ["Gates Tutorial: 7"] = p => p.Part<ToggleSwitch>("0,1").IsOn = p.Part<ToggleSwitch>("1,0").IsOn = true,
        ["Gates Tutorial: 8"] = p =>
        {
            p.Wire(p.Out("A2"), p.In("Second", 2));
            p.Wire(p.Out("A2"), p.In("My NOT"));
            p.Wire(p.Out("My NOT"), p.In("First", 2));
        },
        ["Gates Tutorial: 9"] = p =>
        {
            p.Wire(p.Out("Off"), p.In("My NOT"));
            p.Wire(p.Out("My NOT"), p.In("My AND", 1));
            p.Wire(p.Out("My AND"), p.In("My OR", 1));
        },
        ["Gates Tutorial: 10"] = p =>
        {
            p.Wire(p.Out("Second", 1), p.In("Second"));
            p.Wire(p.Out("First", 1), p.In("Second", 1));
            p.Wire(p.Out("Second"), p.In("Quarter"));
        },
        ["Gates Tutorial: 11"] = p =>
        {
            var counter = p.Part<Counter4>();
            p.Wire(counter.Outputs[1], p.In("My AND"));
            p.Wire(counter.Outputs[3], p.In("My AND", 1));
            p.Wire(p.Out("My AND"), counter.Inputs[7]);
        },
        ["Gates Tutorial: 12"] = p =>
        {
            p.Wire(p.Out("Bit 0"), p.In("My XOR"));
            p.Wire(p.Out("Bit 1"), p.In("My XOR", 1));
            p.Wire(p.Out("My XOR"), p.In("Bit 1"));
        },
        ["Gates Tutorial: 13"] = p =>
        {
            for (int i = 0; i < 4; i++)
            {
                p.Wire(p.Part<Adder4>().Outputs[i], p.Part<Register4>().Inputs[i]);
                p.Wire(p.Part<Register4>().Outputs[i], p.Part<Adder4>().Inputs[i]);
            }
        },
        ["Gates Tutorial: 14"] = p =>
        {
            p.Wire(p.Out("First"), p.In("Second"));
            p.Wire(p.Out("Carry in"), p.In("Second", 1));
            p.Wire(p.Out("Second"), p.In("Sum"));
        },

        ["Breadboard Tutorial: 1"] = p => p.Jumpers("1:C14-1:C17", "1:E23-1:F23"),
        ["Breadboard Tutorial: 2"] = p => p.TurnRound(p.Light("Green")),
        ["Breadboard Tutorial: 3"] = p => p.Set(p.Part<Resistor>("R2"), "Resistance", "2k"),
        ["Breadboard Tutorial: 4"] = p =>
        {
            var meter = p.Part<Multimeter>();
            foreach (var wire in new[] { meter.Red, meter.Common }.SelectMany(t => t.Wires).ToList()) p.Circuit.Disconnect(wire);
            var board = p.Part<Board>();
            p.Wire(meter.Red, board.Hole("I21")!);
            p.Wire(meter.Common, board.Hole("I23")!);
            p.Set(meter, "Dial", "mA");
        },
        ["Breadboard Tutorial: 5"] = p =>
        {
            p.Remove("1:G32", "Orange");
            p.Jumpers("1:W36-1:A36", "1:G32-1:G38");
        },
        ["Breadboard Tutorial: 6"] = p => p.Set(p.Part<LightEmittingDiode>(), "Color", "Blue"),
        ["Breadboard Tutorial: 7"] = p => p.Set(p.Part<Capacitor>("C1"), "Capacitance", "2000u"),
        ["Breadboard Tutorial: 8"] = p => p.Jumpers("1:G25-1:G18"),
        ["Breadboard Tutorial: 9"] = p => p.Jumpers("1:D39-1:D45"),
        ["Breadboard Tutorial: 10"] = p => p.Jumpers("1:H26-1:H27", "1:G17-1:G28", "1:G29-1:G42"),
        ["Breadboard Tutorial: 11"] = p => p.Set(p.Circuit.Components.OfType<Resistor>().Single(r => r.Resistance == 47e3), "Resistance", "22k"),
        ["Breadboard Tutorial: 12"] = p => p.Jumpers("1:G6-1:G31", "1:B35-1:B42", "1:C34-1:C47", "1:D33-1:D52", "1:B32-1:B57"),

        ["Blocks Tutorial: 1"] = p => p.Jumpers("2:H15-2:H30", "2:I16-2:I31", "2:G29-2:D37"),
        ["Blocks Tutorial: 2"] = p => p.Jumpers("2:G36-2:D57", "2:G33-2:D53", "2:C36-2:C49", "2:D39-2:D45"),
        ["Blocks Tutorial: 3"] = p => p.Jumpers("2:H13-2:H34", "2:I27-2:I35", "2:G36-2:D57"),
        ["Blocks Tutorial: 4"] = p =>
        {
            p.Remove("2:J5", "Black");
            p.Remove("2:A6", "Black");
            p.Jumpers("1:G4-2:H5", "1:H4-1:G25", "1:G26-2:C6");
        },
        ["Blocks Tutorial: 5"] = p => p.Jumpers("2:G26-2:G34", "2:H29-2:H38", "2:H36-2:H35", "2:I33-2:I37", "2:G33-2:D47"),
        ["Blocks Tutorial: 6"] = p => p.Jumpers("2:D19-2:D23", "2:C20-2:H22", "2:A18-2:W18", "2:A21-2:W21", "2:C22-2:C31"),
        ["Blocks Tutorial: 7"] = p =>
        {
            p.Remove("2:A35", "Black");
            p.Jumpers("2:G16-2:C35");
        },
        ["Blocks Tutorial: 8"] = p =>
        {
            p.Remove("2:A24", "Red");
            p.Jumpers("2:C19-2:G28", "2:C22-2:G29", "2:G30-2:C24");
        },
        ["Blocks Tutorial: 9"] = p =>
        {
            foreach (string hole in new[] { "J31", "J29", "A29", "A31" }) p.Remove("1:" + hole, "Black");
            p.Jumpers("2:G27-1:I31", "2:G28-1:I29", "2:G29-1:B29", "2:I30-1:B31");
        },

        ["6502 Tutorial: 1"] = p => p.Jumpers("1:I12-2:C39"),
        ["6502 Tutorial: 2"] = p =>
        {
            foreach (string label in new[] { "D7", "D5", "D1" }) p.Part<SlideSwitch>(label).IsOn = false;
            p.Part<SlideSwitch>("D2").IsOn = true;
        },
        ["6502 Tutorial: 3"] = p =>
        {
            p.Remove("2:A11", "Red");
            p.Jumpers("2:I44-2:C11");
        },
        ["6502 Tutorial: 4"] = p => p.Program(("lda #2", "lda #0"), ("adc #3", "adc #1"), ("jmp done", "jmp add")),
        ["6502 Tutorial: 5"] = p => p.Program(("  lda #%01010101", "lights:\n  lda #%01010101"), ("done:\n  jmp done", "  lda #%10101010\n  sta PORTB\n  jmp lights")),
        ["6502 Tutorial: 6"] = p => p.Program(("rol ", "inc ")),
        ["6502 Tutorial: 7"] = p => p.Program(("done:\n", "  lda #'i'\n  sta PORTB\n  lda #(RS | E)\n  sta PORTA\n  lda #RS\n  sta PORTA\ndone:\n")),
        ["6502 Tutorial: 8"] = p =>
        {
            p.Remove("2:A30", "Red");
            p.Jumpers("2:I47-2:C30");
        },
        ["6502 Tutorial: 9"] = p => p.Program(("beq loop\n", "beq second\n"), ("\nloop:\n", $"\n{ExampleCircuits.SecondLine}\nloop:\n"),
            ("message: .asciiz \"Hello, world!\"\n", "message: .asciiz \"Hi\"\nname: .asciiz \"you\"\n")),
        ["6502 Tutorial: 10"] = p => p.Jumpers("3:C22-1:I6"),
    };

    public static TheoryData<string> Lessons => [.. Answers.Keys];

    [Fact]
    public void EveryLessonIsHere() =>
        Assert.Equal(ExampleCircuits.All.Where(e => e.IsLesson).Select(e => e.Name.Split(". ")[0]), Answers.Keys);

    [Theory]
    [MemberData(nameof(Lessons))]
    public void TheAnswerSolvesItAndNothingElseDoes(string lesson)
    {
        var pupil = new Pupil(lesson);
        var watch = Stopwatch.StartNew();
        var before = pupil.AssertUnsolved();
        output.WriteLine($"{watch.Elapsed.TotalSeconds:0.0} s: {before.Message}");
        foreach (var hint in before.Hints) output.WriteLine($"  • {hint.Text}");
        Answers[lesson](pupil);
        pupil.AssertSolved();
    }

    [Theory]
    [InlineData("Gates Tutorial: 7")]
    [InlineData("Breadboard Tutorial: 6")]
    [InlineData("Blocks Tutorial: 7")]
    public void CheckingLeavesTheCircuitAlone(string lesson)
    {
        var pupil = new Pupil(lesson);
        Answers[lesson](pupil);
        new Simulator(pupil.Circuit).Settle();
        string before = CircuitSerializer.ToJson(CircuitSerializer.ToDocument(pupil.Circuit));
        pupil.AssertSolved();
        Assert.Equal(before, CircuitSerializer.ToJson(CircuitSerializer.ToDocument(pupil.Circuit)));
    }

    /// <summary>What counts is what the circuit does, not where the wires are.</summary>
    [Fact]
    public void OtherWaysToSolveItAreRightToo()
    {
        var timer = new Pupil("Breadboard Tutorial: 11");
        timer.Set(timer.Circuit.Components.OfType<Capacitor>().Single(c => c.Capacitance > 1e-6), "Capacitance", "4.7u");
        timer.AssertSolved();

        var doping = new Pupil("Transistor Tutorial: 2");
        doping.Set(doping.Part<MaterialSample>("My cube"), "Material", MaterialSample.NType);
        doping.AssertSolved();

        // Another hole in each strip, and by way of a strip that nothing uses.
        var fix = new Pupil("Breadboard Tutorial: 1");
        fix.Jumpers("1:E14-1:E29", "1:D29-1:E17", "1:D23-1:G23");
        fix.AssertSolved();

        // Two gates more than it takes.
        var not = new Pupil("Gates Tutorial: 1");
        var first = not.Circuit.Add(new Gate(GateKind.Not));
        var second = not.Circuit.Add(new Gate(GateKind.Not));
        not.Wire(not.Out("My switch"), first.Inputs[0]);
        not.Wire(first.Outputs[0], second.Inputs[0]);
        not.Wire(second.Outputs[0], not.In("My light"));
        not.AssertSolved();
    }

    [Fact]
    public void TheHintsSayWhereToLook()
    {
        // Two wires the wrong way round.
        var counter = new Pupil("Breadboard Tutorial: 12");
        counter.Jumpers("1:G6-1:G31", "1:B35-1:B42", "1:C34-1:C47", "1:D33-1:D57", "1:B32-1:B52");
        Assert.Contains("one at a time from 0 to 15, but went ", counter.AssertUnsolved().Message);

        // A light that was dragged one hole along by accident, so that its leg is beside the resistor's.
        var light = new Pupil("Breadboard Tutorial: 2");
        var green = light.Light("Green");
        light.TurnRound(green);
        green.X += 10;
        var result = light.AssertUnsolved();
        Assert.Equal("The green light has moved. It was in X19 and A19 when the lesson began, and is in A20 and X20 now.", result.Hints[0].Text);
        Assert.Equal(green.Id, result.Hints[0].Part);

        // A gate with a loose input.
        var gates = new Pupil("Gates Tutorial: 2");
        gates.Wire(gates.Out("My A"), gates.In("My AND"));
        gates.Wire(gates.Out("My NOT"), gates.In("My AND", 1));
        gates.Wire(gates.Out("My AND"), gates.In("A but not B"));
        Assert.Equal(["Nothing goes into My NOT yet.", "What comes out of My B goes nowhere yet."], gates.AssertUnsolved().Hints.Select(h => h.Text));

        // A program that means nothing.
        var program = new Pupil("6502 Tutorial: 4");
        program.Program(("lda #2", "ldq #0"));
        Assert.Contains("The program has a mistake. Line ", program.AssertUnsolved().Message);

        // A part that is gone.
        var gone = new Pupil("Gates Tutorial: 1");
        gone.Circuit.Remove(gone.Part<Led>("My light"));
        Assert.Contains("I cannot find the part called \"My light\"", gone.AssertUnsolved().Message);
    }

    [Fact]
    public void ABurntLightIsMentionedFirst()
    {
        var pupil = new Pupil("Breadboard Tutorial: 2");
        var sim = new Simulator(pupil.Circuit);
        pupil.TurnRound(pupil.Light("Green"));
        pupil.Set(pupil.Part<Resistor>("R2"), "Resistance", "10");
        for (int i = 0; i < 300; i++) sim.Run(0.015);
        Assert.True(pupil.Light("Green").IsBurnt);
        pupil.Set(pupil.Part<Resistor>("R2"), "Resistance", "330");
        Assert.Equal("The green light has burnt out. Click it and choose Replace LED.", pupil.AssertUnsolved().Hints[0].Text);
    }
}
