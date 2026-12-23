using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;
using LogicLab.Core.Simulation;
using Board = LogicLab.Core.Electronics.Breadboard;

namespace LogicLab.Core.Tests;

/// <summary>Breadboard projects: real-size parts whose legs plug into the holes of a breadboard.</summary>
public class BreadboardModeTests
{
    private static Circuit Project() => new() { Style = CircuitStyle.Breadboard };

    private static (Circuit, Simulator) Load(string name)
    {
        var circuit = ExampleCircuits.All.Single(e => e.Name == name).Build();
        var sim = new Simulator(circuit);
        Assert.True(sim.Settle());
        return (circuit, sim);
    }

    private static void Run(Simulator sim, double seconds)
    {
        for (double t = 0; t < seconds - 1e-9; t += 0.015) sim.Run(0.015);
    }

    /// <summary>Moves a part so that one of its legs sits on a hole.</summary>
    private static void PlugLeg(ElectricalPart part, int leg, Pin hole)
    {
        part.X = part.Y = 0;
        var at = part.Legs[leg].Local;
        var offset = part.LocalToWorld(at.X, at.Y);
        part.X = hole.WorldPosition.X - offset.X;
        part.Y = hole.WorldPosition.Y - offset.Y;
    }

    [Theory]
    [InlineData(BreadboardSize.Mini, 170, 17, 0)]
    [InlineData(BreadboardSize.Starter, 270, 23, 2)]
    [InlineData(BreadboardSize.Half, 400, 30, 4)]
    [InlineData(BreadboardSize.Full, 830, 63, 4)]
    public void BoardsHaveTheRealNumberOfHoles(BreadboardSize size, int holes, int columns, int rails)
    {
        var board = new Board(size);
        Assert.Equal(holes, board.Terminals.Count);
        Assert.Equal(columns, board.Columns);
        Assert.Equal(rails, board.Rows.Count(r => r.IsRail));
        Assert.Equal(2 * columns + rails, board.Strips.Count);
        Assert.All(board.Terminals, t => Assert.True(t.LocalX % 10 == 0 && t.LocalY % 10 == 0, t.Name));
    }

    [Fact]
    public void StripsJoinFiveHolesPerHalfColumnAndWholeRails()
    {
        var board = new Board(BreadboardSize.Starter);
        Assert.Equal(["A23", "B23", "C23", "D23", "E23"], board.StripOf(board.Hole("C23")!).Select(p => p.Name));
        Assert.Equal(["F23", "G23", "H23", "I23", "J23"], board.StripOf(board.Hole("H23")!).Select(p => p.Name));
        // The kit's rails: 20 contacts in groups of five, column 18 left out.
        var rail = board.StripOf(board.Hole("X1")!);
        Assert.Equal(20, rail.Count);
        Assert.Null(board.Hole("X18"));
        Assert.NotNull(board.Hole("Y23"));
        // E and F are 0.3 inch apart, so a DIP chip straddles the channel.
        Assert.Equal(30, board.Hole("F5")!.LocalY - board.Hole("E5")!.LocalY);
    }

    [Fact]
    public void PartsTakeTheirRealShapeInABreadboardProject()
    {
        var schematic = new Circuit();
        var flat = schematic.Add(new Resistor());
        Assert.Equal(80, flat.Width);

        var project = Project();
        var resistor = project.Add(new Resistor());
        Assert.True(resistor.IsPhysical);
        Assert.Equal(60, resistor.Width); // legs 4 holes apart, plus a hole either side
        Assert.Equal(40, resistor.Terminals[1].LocalX - resistor.Terminals[0].LocalX);

        resistor.SetProperty("Spacing", "9");
        Assert.Equal(90, resistor.Terminals[1].LocalX - resistor.Terminals[0].LocalX);

        var chip = project.Add(new Ht46r47());
        Assert.Equal(30, chip.Terminals[0].LocalY - chip.Terminals[17].LocalY); // pin 1 opposite pin 18
        Assert.Equal(chip.Terminals[0].LocalX, chip.Terminals[17].LocalX);
    }

    [Fact]
    public void LegsInTheSameStripAreConnected()
    {
        var c = Project();
        var board = c.Add(new Board(BreadboardSize.Half));
        var battery = c.Add(new Battery { Voltage = 5 });
        var r1 = c.Add(new Resistor { Resistance = 1000 });
        var r2 = c.Add(new Resistor { Resistance = 1000 });
        // Two resistors in series across the battery: r1 from A1 to A5, r2 from B5 (same strip as A5) to B9.
        PlugLeg(r1, 0, board.Hole("A1")!);
        PlugLeg(r2, 0, board.Hole("B5")!);
        c.Connect(battery.Positive, board.Hole("E1")!);
        c.Connect(battery.Negative, board.Hole("E9")!);
        var sim = new Simulator(c);
        sim.Settle();

        Assert.Equal(2.5, r1.Terminals[1].Voltage - battery.Negative.Voltage, 2);
        Assert.Equal(2.5e-3, r1.Current, 4);
        Assert.Null(r1.Warning);

        // Pull r2 out of the board: the circuit is broken.
        r2.Y -= 200;
        sim.Propagate();
        Assert.Equal(0, r1.Current, 6);
    }

    [Fact]
    public void TwoLegsInOneHoleAreFlagged()
    {
        var c = Project();
        var board = c.Add(new Board(BreadboardSize.Mini));
        var a = c.Add(new LightEmittingDiode());
        var b = c.Add(new LightEmittingDiode());
        PlugLeg(a, 0, board.Hole("C5")!);
        PlugLeg(b, 0, board.Hole("C5")!);
        new Simulator(c).Settle();
        Assert.Contains("Two legs in hole C5", a.Warning);
        Assert.Contains("Two legs in hole C5", b.Warning);
    }

    [Fact]
    public void APartHalfOnTheBoardIsFlagged()
    {
        var c = Project();
        var board = c.Add(new Board(BreadboardSize.Mini));
        var resistor = c.Add(new Resistor());
        resistor.Rotation = 1;
        PlugLeg(resistor, 0, board.Hole("C5")!); // the other leg lands in the centre channel
        new Simulator(c).Settle();
        Assert.Contains("partly plugged in", resistor.Warning);
    }

    [Fact]
    public void KitExerciseOnTheBreadboardMatchesTheSchematic()
    {
        var (c, sim) = Load("Kit Exercise 1");
        var led = c.Components.OfType<LightEmittingDiode>().Single();
        var button = c.Components.OfType<TactileButton>().Single();
        var board = c.Components.OfType<Board>().Single();
        Assert.All(c.Components.OfType<ElectricalPart>(), p => Assert.True(p.Warning is null, $"{p.TypeId}: {p.Warning}"));

        // The legs are where the kit's diagram puts them.
        Assert.Same(board.Hole("A14"), Board.FindHole(c, led.Anode.WorldPosition));
        Assert.Same(board.Hole("A15"), Board.FindHole(c, led.Cathode.WorldPosition));
        Assert.Equal(["X19", "X22", "A19", "A22"],
            button.Legs.Select(l => Board.FindHole(c, button.LocalToWorld(l.Local.X, l.Local.Y))!.Name));

        Assert.InRange(led.Current, 20e-6, 30e-6);
        button.Interact(InteractionKind.Press, default);
        c.MarkDirty(button);
        Run(sim, 0.1);
        Assert.True(led.IsLit);
        Assert.True(led.Current > LightEmittingDiode.MaxCurrent);
    }

    [Fact]
    public void FixedKitExerciseOnTheBreadboardIsSafe()
    {
        var (c, sim) = Load("Kit Exercise 1 (Fixed)");
        var led = c.Components.OfType<LightEmittingDiode>().Single();
        var button = c.Components.OfType<TactileButton>().Single();
        button.Interact(InteractionKind.Press, default);
        c.MarkDirty(button);
        Run(sim, 0.1);
        Assert.InRange(led.Current, 0.008, 0.013);
        Assert.All(c.Components.OfType<ElectricalPart>(), p => Assert.True(p.Warning is null, $"{p.TypeId}: {p.Warning}"));
    }

    [Fact]
    public void ProjectsSaveAndLoadWithStyleSpacingAndWireColours()
    {
        var original = ExampleCircuits.All.Single(e => e.Name == "Kit Exercise 1").Build();
        var json = CircuitSerializer.ToJson(CircuitSerializer.ToDocument(original));
        Assert.Contains("\"style\": \"breadboard\"", json);

        var loaded = CircuitSerializer.Load(CircuitSerializer.FromJson(json)).Circuit;
        Assert.Equal(CircuitStyle.Breadboard, loaded.Style);
        Assert.Equal(json, CircuitSerializer.ToJson(CircuitSerializer.ToDocument(loaded)));
        Assert.Equal(9, loaded.Components.OfType<Resistor>().Single().LeadSpacing);
        Assert.Contains(loaded.Wires, w => w.Color == "Red");

        var sim = new Simulator(loaded);
        sim.Settle();
        Assert.InRange(loaded.Components.OfType<LightEmittingDiode>().Single().Current, 20e-6, 30e-6);
    }

    [Fact]
    public void BatteryLeadsCanBeSwappedSoATurnedHolderDoesNotCrossItsWires()
    {
        var c = ExampleCircuits.All.Single(e => e.Name == "Kit Exercise 1").Build();
        var battery = c.Components.OfType<Battery>().Single();
        var led = c.Components.OfType<LightEmittingDiode>().Single();

        // Turned a quarter counter-clockwise beside the board, the + lead (to row C) is below the − lead (to row H).
        battery.Rotation = 3;
        Assert.True(battery.Positive.WorldPosition.Y > battery.Negative.WorldPosition.Y);

        Assert.Contains(battery.GetProperties(), p => p.Name == "Leads");
        c.SetProperty(battery, "Leads", "− +");
        Assert.Equal("− +", battery.GetProperty("Leads"));
        Assert.True(battery.Positive.WorldPosition.Y < battery.Negative.WorldPosition.Y);

        // Same wires, same poles: only where the leads come out has changed.
        Assert.Contains(c.Wires, w => (w.From == battery.Positive || w.To == battery.Positive) && w.Color == "Red");
        var sim = new Simulator(c);
        Assert.True(sim.Settle());
        Assert.InRange(led.Current, 20e-6, 30e-6);

        var loaded = CircuitSerializer.Load(CircuitSerializer.FromJson(CircuitSerializer.ToJson(CircuitSerializer.ToDocument(c)))).Circuit;
        var reloaded = loaded.Components.OfType<Battery>().Single();
        Assert.True(reloaded.LeadsSwapped);
        Assert.Equal(battery.Positive.WorldPosition, reloaded.Positive.WorldPosition);

        // The schematic symbol has no lead order: + is always at the top.
        Assert.DoesNotContain(new Circuit().Add(new Battery()).GetProperties(), p => p.Name == "Leads");
    }

    [Fact]
    public void JumperBendsSurviveSavePasteAndPropertyChanges()
    {
        var c = ExampleCircuits.All.Single(e => e.Name == "Kit Exercise 1").Build();
        var board = c.Components.OfType<Board>().Single();
        Wire Bent() => c.Wires.Single(w => w.Bends.Count > 0);

        // The kit's X23–G23 jumper runs outside the board's right edge, as in the kit's diagram.
        var jumper = Bent();
        Assert.Equal(["G23", "X23"], new[] { jumper.From.Name, jumper.To.Name }.Order(StringComparer.Ordinal));
        Assert.Equal(2, jumper.Bends.Count);
        Assert.All(jumper.Bends, p => Assert.True(p.X > board.Bounds.Right));

        // Saved and loaded.
        var json = CircuitSerializer.ToJson(CircuitSerializer.ToDocument(c));
        Assert.Contains("\"bends\"", json);
        var loaded = CircuitSerializer.Load(CircuitSerializer.FromJson(json)).Circuit;
        Assert.Equal(jumper.Bends, loaded.Wires.Single(w => w.Bends.Count > 0).Bends);

        // Pasted elsewhere: the bends move with the parts.
        var pasted = CircuitSerializer.Load(CircuitSerializer.FromJson(json), new Circuit { Style = CircuitStyle.Breadboard }, freshIds: true, offset: new Point2(100, 50)).Circuit;
        Assert.Equal(jumper.Bends.Select(p => new Point2(p.X + 100, p.Y + 50)), pasted.Wires.Single(w => w.Bends.Count > 0).Bends);

        // Changing a property of a part on either end reconnects its wires; the shape is kept.
        var bends = jumper.Bends;
        c.SetProperty(board, "Label", "Kit board");
        Assert.Equal(bends, Bent().Bends);

        // Straight jumpers are saved without the field.
        var straight = c.Wires.First(w => w.IsElectrical && w.Bends.Count == 0);
        Assert.Empty(straight.Bends);
    }

    [Fact]
    public void OlderFilesStillOpenAsSchematics()
    {
        var circuit = ExampleCircuits.All.Single(e => e.Name == "Kit Exercise 1: First Circuit").Build();
        var json = CircuitSerializer.ToJson(CircuitSerializer.ToDocument(circuit));
        Assert.DoesNotContain("style", json);
        Assert.Equal(CircuitStyle.Schematic, CircuitSerializer.Load(CircuitSerializer.FromJson(json)).Circuit.Style);
    }
}
