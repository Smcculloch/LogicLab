using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Simulation;
using Xunit.Abstractions;
using Board = LogicLab.Core.Electronics.Breadboard;

namespace LogicLab.Core.Tests;

/// <summary>The guide that says how to build a breadboard project for real.</summary>
public class BuildGuideTests(ITestOutputHelper output)
{
    private static BuildGuide Guide(string name, out Circuit circuit)
    {
        circuit = ExampleCircuits.All.Single(e => e.Name == name || name.EndsWith('.') && e.Name.StartsWith(name, StringComparison.Ordinal)).Build();
        new Simulator(circuit).Settle();
        return BuildGuide.For(circuit);
    }

    private string Print(BuildGuide guide)
    {
        var lines = guide.Shopping.Select(i => $"{i.Count} x {i.Name} ({i.Note})")
            .Concat(guide.Wires.Select(w => $"{w.Count} x {w.Color} {BuildGuide.Length(w)}"))
            .Concat(guide.Problems.Select(p => "! " + p))
            .Concat(guide.Stages.SelectMany(s => s.Steps.Select(t => $"  {t.Text} {t.Note}").Prepend($"{s.Title}. {s.Introduction}")))
            .Concat(guide.Advice);
        string text = string.Join("\n", lines);
        output.WriteLine(text);
        return text;
    }

    [Fact]
    public void ASmallProjectReadsLikeInstructions()
    {
        var circuit = new Circuit { Style = CircuitStyle.Breadboard };
        var board = circuit.Add(new Board(BreadboardSize.Half));
        T Plug<T>(T part, string hole) where T : ElectricalPart
        {
            circuit.Add(part);
            var leg = part.LocalToWorld(part.Legs[0].Local.X, part.Legs[0].Local.Y);
            part.X += board.Hole(hole)!.WorldPosition.X - leg.X;
            part.Y += board.Hole(hole)!.WorldPosition.Y - leg.Y;
            return part;
        }
        Plug(new Ic7408(), "F5");
        Plug(new Resistor { Resistance = 1000 }, "A15");
        Plug(new Resistor { Resistance = 1000 }, "A25");
        Plug(new LightEmittingDiode { Color = "Green", Label = "Both" }, "J15");
        var battery = circuit.Add(new Battery { Voltage = 4.5, X = 0, Y = -200 });
        circuit.Connect(board.Hole("W5")!, board.Hole("A5")!).Color = "Red";
        circuit.Connect(board.Hole("G20")!, board.Hole("G10")!).Color = "Green";
        circuit.Connect(battery.Positive, board.Hole("W1")!).Color = "Red";
        circuit.Connect(board.Hole("X1")!, battery.Negative).Color = "Black";
        new Simulator(circuit).Settle();

        var guide = BuildGuide.For(circuit);
        string text = Print(guide);
        Assert.Empty(guide.Problems);
        Assert.Contains(new ShoppingItem(2, "Resistor 1 kΩ", "¼ W: brown, black, red, gold"), guide.Shopping);
        Assert.Contains(new ShoppingItem(1, "74HC08", "7408 AND, 14-pin DIP"), guide.Shopping);
        Assert.Contains(new ShoppingItem(1, "Battery holder for 3 AA cells", "4.5 V, with bare leads"), guide.Shopping);
        // Ten holes are 2.54 cm, and 1.6 cm goes into them; from the + rail to row A is three holes.
        Assert.Equal([new WireItem(1, "Green", 4.5), new WireItem(1, "Red", 2.5)], guide.Wires);
        Assert.Equal(["The breadboard", "Chips", "Wires", "Small parts", "Tall parts", "Power"], guide.Stages.Select(s => s.Title));
        Assert.Contains("74HC08, with its notch to the left: pin 1 in F5, pin 14 across from it in E5.", text);
        Assert.Contains("Red wire, 2.5 cm: from the top + rail (column 5) to A5.", text);
        Assert.Contains("Green wire, 4.5 cm: from G10 to G20.", text);
        Assert.Contains("Resistor 1 kΩ: from A15 to A19, either way round.", text);
        Assert.Contains("Green LED “Both”: long leg (+) in J15, short leg (−, by the flat side) in J16.", text);
        Assert.Contains("+ of the battery goes to the top + rail (column 1).", text);
        Assert.Contains("− of the battery goes to the top − rail (column 1).", text);

        // A wire or part that stays put keeps its tick; one that moves is work to do again.
        var before = guide.Stages.SelectMany(s => s.Steps).Select(s => s.Key).ToHashSet();
        var moved = circuit.Components.OfType<LightEmittingDiode>().Single();
        moved.X += 10;
        Assert.Single(BuildGuide.For(circuit).Stages.SelectMany(s => s.Steps), s => !before.Contains(s.Key));
    }

    public static TheoryData<string> Projects => [.. ExampleCircuits.All.Where(e => e.Name is var n
        && (n.StartsWith("Kit", StringComparison.Ordinal) || n.StartsWith("Breadboard Tutorial", StringComparison.Ordinal) || n.Contains("Clock Module") || n.Contains("6502 Computer"))).Select(e => e.Name)];

    [Theory]
    [MemberData(nameof(Projects))]
    public void EveryPartAndWireHasOneStep(string name)
    {
        var guide = Guide(name, out var circuit);
        if (circuit.Style != CircuitStyle.Breadboard) return;
        string text = Print(guide);
        var steps = guide.Stages.SelectMany(s => s.Steps).ToList();
        Assert.Equal(steps.Count, steps.Select(s => s.Key).Distinct().Count());
        Assert.Equal(circuit.Wires.Count, steps.Where(s => s.Wire is not null).Select(s => s.Wire).Distinct().Count());
        var placed = steps.Where(s => s.Wire is null && s.Part is not null).Select(s => s.Part!).ToList();
        Assert.Equal(circuit.Components.OfType<ElectricalPart>().Where(p => p.PlugsIn || p is Board).ToHashSet(), placed.ToHashSet<Component>().Cast<ElectricalPart>().ToHashSet());
        Assert.Equal(placed.Count, placed.Distinct().Count());
        Assert.Equal(guide.Problems.Count > 0, text.Contains("no hole", StringComparison.Ordinal));
        Assert.Equal(circuit.Wires.Count(w => w.From.Owner is Board && w.To.Owner is Board), guide.Wires.Sum(w => w.Count));
    }

    [Fact]
    public void ThePageHoldsEverythingAndNoMarkupFromLabels()
    {
        var guide = Guide("Breadboard Tutorial: 10.", out var circuit);
        circuit.Components.OfType<LightEmittingDiode>().First().Label = "<b>\"x\"</b>";
        guide = BuildGuide.For(circuit);
        string html = guide.ToHtml("Mine & yours", [1, 2, 3]);
        Assert.Contains("<title>Mine &amp; yours</title>", html);
        Assert.Contains("data:image/png;base64,AQID", html);
        Assert.DoesNotContain("<b>", html);
        Assert.Equal(guide.Stages.Sum(s => s.Steps.Count), html.Split("type=\"checkbox\"").Length - 1);
    }
}
