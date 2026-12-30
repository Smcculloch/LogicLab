using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Simulation;
using Board = LogicLab.Core.Electronics.Breadboard;

namespace LogicLab.Core.Tests;

/// <summary>Parts that move on a breadboard take their jumper wires along.</summary>
public class JumperCarrierTests
{
    private readonly Circuit circuit = new() { Style = CircuitStyle.Breadboard };
    private readonly Board board;

    public JumperCarrierTests() => board = circuit.Add(new Board(BreadboardSize.Half));

    private T Plug<T>(T part, string hole) where T : ElectricalPart
    {
        circuit.Add(part);
        var leg = part.LocalToWorld(part.Legs[0].Local.X, part.Legs[0].Local.Y);
        var at = board.Hole(hole)!.WorldPosition;
        part.X += at.X - leg.X;
        part.Y += at.Y - leg.Y;
        return part;
    }

    private Wire Jumper(string from, string to, string color = "Green")
    {
        var wire = circuit.Connect(board.Hole(from)!, board.Hole(to)!);
        wire.Color = color;
        return wire;
    }

    private void Move(Component part, int columns, int rows = 0)
    {
        var carrier = new JumperCarrier(circuit, [part]);
        part.X += columns * 10;
        part.Y += rows * 10;
        carrier.Apply();
    }

    private string[] Wires => [.. circuit.Wires.Select(w => $"{w.From.Name}-{w.To.Name}").Order()];

    [Fact]
    public void WiresFollowTheLegsToTheirNewStrips()
    {
        var resistor = Plug(new Resistor(), "C5"); // to C9
        Jumper("X4", "A5", "Red");
        Jumper("E9", "F9", "Yellow").Bends = [new Point2(1, 2)];
        Jumper("A20", "A25");
        Move(resistor, 3);
        Assert.Equal(["A20-A25", "E12-F9", "X4-A8"], Wires);
        var yellow = circuit.Wires.Single(w => w.Color == "Yellow");
        Assert.Equal([new Point2(1, 2)], yellow.Bends);
        Assert.Contains(circuit.Wires, w => w.Color == "Red");
    }

    [Fact]
    public void AStripThatAnotherPartIsInKeepsItsWires()
    {
        var resistor = Plug(new Resistor(), "C5");
        Plug(new Resistor(), "D9");
        Jumper("A5", "X5");
        Jumper("A9", "X9");
        Move(resistor, 2);
        Assert.Equal(["A7-X5", "A9-X9"], Wires);
    }

    [Fact]
    public void WithinItsStripAPartOnlyPushesAWireAside()
    {
        var resistor = Plug(new Resistor(), "C5");
        Jumper("A5", "X5");
        Jumper("D5", "J20");
        Move(resistor, 0, 1); // to row D
        var (a, b) = (circuit.Wires[0], circuit.Wires[1]);
        Assert.Equal("A5", a.From.Name);
        Assert.Contains(b.From.Name, new[] { "C5", "E5" });
        Assert.Contains(b.From, board.StripOf(board.Hole("D5")!));
    }

    [Fact]
    public void NoTwoWiresInOneHoleAndNoneUnderALeg()
    {
        var resistor = Plug(new Resistor(), "C5");
        Jumper("A5", "X5");
        Jumper("B5", "X8");
        Plug(new Resistor(), "A15");
        Jumper("B15", "X17");
        Move(resistor, 10);
        var ends = circuit.Wires.Select(w => w.From.Name).ToList();
        Assert.Equal(3, ends.Distinct().Count());
        Assert.All(ends, n => Assert.EndsWith("15", n));
        Assert.DoesNotContain("A15", ends);
        Assert.DoesNotContain("C15", ends);
    }

    [Fact]
    public void OffTheBoardOrIntoAFullStripWiresStay()
    {
        var resistor = Plug(new Resistor(), "C5");
        Jumper("A5", "X5");
        Move(resistor, 0, 60);
        Assert.Equal(["A5-X5"], Wires);
    }

    /// <summary>A step at a time past another part, as with the arrow keys: the wires stay with the part that took them.</summary>
    [Fact]
    public void InStepsPastOtherPartsWiresEndUpWithTheirOwn()
    {
        var resistor = Plug(new Resistor(), "C5");
        Plug(new Resistor(), "D10");
        Jumper("A5", "X5", "Red");
        Jumper("A10", "X10", "Black");
        var carrier = new JumperCarrier(circuit, [resistor]);
        for (int i = 0; i < 12; i++)
        {
            resistor.X += 10;
            carrier.Apply();
        }
        Assert.Equal(["A10-X10", "A17-X5"], Wires);
    }

    [Fact]
    public void AChipMovesWithAllItsWiresAndStillWorks()
    {
        var lesson = ExampleCircuits.All.Single(e => e.Name.StartsWith("Breadboard Tutorial: 10.")).Build();
        var chip = lesson.Components.OfType<Ic7408>().Single();
        var sim = new Simulator(lesson);
        sim.Settle();
        var before = chip.Terminals.Select(t => t.IsJoined).ToList();
        Assert.True(before.Count(j => j) >= 5);
        var carrier = new JumperCarrier(lesson, [chip]);
        chip.X += 10;
        carrier.Apply();
        sim.Settle();
        Assert.Equal(before, chip.Terminals.Select(t => t.IsJoined));
        Assert.Null(chip.Warning);
        foreach (string label in new[] { "A", "B" })
        {
            var button = lesson.Components.OfType<TactileButton>().Single(b => b.Label == label);
            button.IsPressed = true;
            lesson.MarkDirty(button);
        }
        sim.Run(0.1);
        Assert.True(lesson.Components.OfType<LightEmittingDiode>().Single(l => l.Color == "Green").IsLit);
    }

    [Fact]
    public void ABoardThatMovesNeedsNoHelp()
    {
        var resistor = Plug(new Resistor(), "C5");
        Jumper("A5", "X5");
        var carrier = new JumperCarrier(circuit, [board, resistor]);
        board.X += 50;
        resistor.X += 50;
        Assert.Empty(carrier.Plan());
    }
}
