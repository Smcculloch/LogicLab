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

        // A lead offset plugs the part in at a slant: the second leg goes that many holes to the side, the part grows
        // to hold both legs, and the body stays midway between them.
        resistor.SetProperty("Offset", "-2");
        Assert.Equal(-20, resistor.Terminals[1].LocalY - resistor.Terminals[0].LocalY);
        Assert.Equal(90, resistor.Terminals[1].LocalX - resistor.Terminals[0].LocalX);
        Assert.Equal(40, resistor.Height);
        Assert.Equal(10, resistor.Terminals[1].LocalY);
        Assert.Equal((resistor.Terminals[0].LocalY + resistor.Terminals[1].LocalY) / 2, resistor.Body.Y + resistor.Body.Height / 2);
        resistor.SetProperty("Offset", "0");
        Assert.Equal(resistor.Terminals[0].LocalY, resistor.Terminals[1].LocalY);
        Assert.Equal(20, resistor.Height);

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
        Assert.InRange(led.Current, 0.002, 0.003);
        Assert.Null(led.Warning);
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

        // Lead offsets too: the kit game's leaning capacitors come back in the same holes.
        var game = ExampleCircuits.All.Single(e => e.Name == "Kit Game: Heads or Tails").Build();
        var gameJson = CircuitSerializer.ToJson(CircuitSerializer.ToDocument(game));
        var gameLoaded = CircuitSerializer.Load(CircuitSerializer.FromJson(gameJson)).Circuit;
        Assert.Equal(gameJson, CircuitSerializer.ToJson(CircuitSerializer.ToDocument(gameLoaded)));
        Assert.Equal([0, 1, 1], gameLoaded.Components.OfType<Capacitor>().Select(c => c.LeadOffset));
        Assert.Equal(
            game.Components.OfType<Capacitor>().Select(c => c.Terminals[1].WorldPosition),
            gameLoaded.Components.OfType<Capacitor>().Select(c => c.Terminals[1].WorldPosition));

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

        // The kit's holder lies turned a quarter counter-clockwise beside the board. In the usual lead order the + lead
        // (to row C) would come out below the − lead (to row H) and the wires would cross.
        Assert.Equal(3, battery.Rotation);
        Assert.Contains(battery.GetProperties(), p => p.Name == "Leads");
        c.SetProperty(battery, "Leads", "+ −");
        Assert.True(battery.Positive.WorldPosition.Y > battery.Negative.WorldPosition.Y);

        // So the example swaps them: + comes out above −, level with the rows it goes to.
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

    [Fact]
    public void KitLedsHaveAResistorInside()
    {
        // Straight across 4.5 V: an ordinary LED would burn out, a kit LED takes (4.5 V − about 2 V) / 1 kΩ.
        var c = Project();
        var battery = new Battery { Voltage = 4.5 };
        var led = new LightEmittingDiode { Color = "Green" };
        c.Add(battery);
        c.Add(led);
        c.Connect(battery.Positive, led.Anode);
        c.Connect(led.Cathode, battery.Negative);
        var sim = new Simulator(c);
        sim.Settle();
        Assert.True(led.Current > LightEmittingDiode.MaxCurrent);

        Assert.Equal("None", led.GetProperty("Resistor"));
        c.SetProperty(led, "Resistor", "1 kΩ");
        Assert.Equal(LightEmittingDiode.KitResistance, led.BuiltInResistance);
        c.MarkDirty(led);
        sim.Settle();
        Run(sim, 0.1);
        Assert.InRange(led.Current, 0.0022, 0.0026);
        Assert.InRange(led.Anode.Voltage - led.Cathode.Voltage, 4.4, 4.5);
        Assert.True(led.Brightness > 0.9);
        Assert.Null(led.Warning);

        var loaded = CircuitSerializer.Load(CircuitSerializer.FromJson(CircuitSerializer.ToJson(CircuitSerializer.ToDocument(c)))).Circuit;
        Assert.Equal(LightEmittingDiode.KitResistance, loaded.Components.OfType<LightEmittingDiode>().Single().BuiltInResistance);
    }

    private static void Press(Circuit c, TactileButton button, bool pressed)
    {
        button.Interact(pressed ? InteractionKind.Press : InteractionKind.Release, default);
        c.MarkDirty(button);
    }

    private static string HoleOf(Circuit c, Pin pin) => Board.FindHole(c, pin.WorldPosition)!.Name;

    [Fact]
    public void HeadsOrTailsFlickersUntilTheButtonStopsItOnOneColour()
    {
        var (c, sim) = Load("Kit Game: Heads or Tails");
        var chip = c.Components.OfType<Ht46r47>().Single();
        var leds = c.Components.OfType<LightEmittingDiode>().ToList();
        var green = leds.Single(l => l.Color == "Green");
        var red = leds.Single(l => l.Color == "Red");
        var button = c.Components.OfType<TactileButton>().Single();

        // Where the kit puts them: the chip's pin 1 in F8, the LEDs either side of column 4, the button in J17.
        Assert.Equal("F8", HoleOf(c, chip.Terminals[0]));
        Assert.Equal("E8", HoleOf(c, chip.Terminals[17]));
        Assert.Equal(["G4", "G3"], [HoleOf(c, green.Anode), HoleOf(c, green.Cathode)]);
        Assert.Equal(["I5", "I4"], [HoleOf(c, red.Anode), HoleOf(c, red.Cathode)]);
        Assert.Equal("J17", HoleOf(c, button.Terminals[0]));
        Assert.All(leds, l => Assert.Equal(LightEmittingDiode.KitResistance, l.BuiltInResistance));

        // The clock and reset parts, as on the kit: 47 kΩ standing on the X rail, a 100 nF disc lying across OSC1 and
        // VDD, two 100 nF leaning from the rail one column over, and 27 kΩ at a slant from VDD to RES.
        string Holes(ElectricalPart part) => HoleOf(c, part.Terminals[0]) + "-" + HoleOf(c, part.Terminals[1]);
        Assert.Equal(["X13-A13", "C14-D15"], c.Components.OfType<Resistor>().OrderBy(r => r.Resistance).Reverse().Select(Holes));
        Assert.Equal(["D13-D14", "X15-A14", "X16-A15"], c.Components.OfType<Capacitor>().Select(Holes));

        // The reset circuit is plugged in, not wired: the chip still sees it. At power-on the 100 nF capacitor holds
        // RES low; 27 kΩ then charges it and the program starts.
        Assert.True(chip.Res.IsJoined);
        sim.Run(0.001);
        Assert.Equal("Reset (held low)", chip.PinStates.Single(p => p.Number == 11).Function);

        // Flickering: both look lit, each about half the time.
        Run(sim, 0.5);
        Assert.Equal("Reset (high: run)", chip.PinStates.Single(p => p.Number == 11).Function);
        Assert.Contains(chip.Status, new[] { ChipStatus.Running, ChipStatus.Waiting });
        Assert.All(c.Components.OfType<ElectricalPart>(), p => Assert.True(p.Warning is null,
            $"{p.TypeId}: {p.Warning}"));
        Assert.All(leds, l => Assert.InRange(l.Brightness, 0.3, 0.95));

        // Held, it stops on one colour; released, it flickers again. Try a few times: both colours turn up.
        var seen = new HashSet<string>();
        for (int round = 0; round < 12; round++)
        {
            Run(sim, 0.015 * (1 + round % 3));
            Press(c, button, true);
            Run(sim, 0.15);
            Assert.True(green.IsLit ^ red.IsLit, $"one colour should stay on: green {green.Brightness:0.00}, red {red.Brightness:0.00}");
            Assert.True(Math.Max(green.Brightness, red.Brightness) > 0.9);
            seen.Add(green.IsLit ? "green" : "red");
            Press(c, button, false);
        }
        Assert.Equal(2, seen.Count);
    }

    [Fact]
    public void SlotMachineSpinsUntilTheButtonStopsTheReels()
    {
        var (c, sim) = Load("Kit Game: Slot Machine");
        var chip = c.Components.OfType<Ht46r47>().Single();
        var button = c.Components.OfType<TactileButton>().Single();
        var leds = c.Components.OfType<LightEmittingDiode>().OrderBy(l => l.X).ToList();
        Assert.Equal(["Yellow", "Green", "Red", "Green"], leds.Select(l => l.Color));
        Assert.Equal(["J8", "J9", "J10", "J11"], leds.Select(l => HoleOf(c, l.Anode)));
        Assert.Equal(["Y8", "Y9", "Y10", "Y11"], leds.Select(l => HoleOf(c, l.Cathode)));

        Run(sim, 0.5);
        Assert.Contains(chip.Status, new[] { ChipStatus.Running, ChipStatus.Waiting });
        Assert.All(c.Components.OfType<ElectricalPart>(), p => Assert.True(p.Warning is null,
            $"{p.TypeId}: {p.Warning}"));
        Assert.All(leds, l => Assert.InRange(l.Brightness, 0.2, 0.95));

        // Stopped: each LED is fully on or off, showing the reels' number on PA3-PA0, and stays so while held.
        var patterns = new HashSet<string>();
        for (int round = 0; round < 10; round++)
        {
            Run(sim, 0.015 * (1 + round % 4));
            Press(c, button, true);
            Run(sim, 0.15);
            Assert.All(leds, l => Assert.True(l.Brightness > 0.9 || l.Brightness < 0.05, $"{l.Color}: {l.Brightness:0.00}"));
            string pattern = string.Concat(leds.Select(l => l.IsLit ? '1' : '0'));
            Run(sim, 0.2);
            Assert.Equal(pattern, string.Concat(leds.Select(l => l.IsLit ? '1' : '0')));
            patterns.Add(pattern);
            Press(c, button, false);
        }
        Assert.True(patterns.Count > 1);
    }
}
