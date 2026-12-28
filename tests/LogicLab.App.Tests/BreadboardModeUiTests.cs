using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using LogicLab.App.Controls;
using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using Board = LogicLab.Core.Electronics.Breadboard;

namespace LogicLab.App.Tests;

/// <summary>Breadboard projects: real-size parts plugged into breadboards.</summary>
public class BreadboardModeUiTests
{
    private static Board NewProject(MainWindow w)
    {
        w.Key(Key.N, KeyModifiers.Control | KeyModifiers.Shift);
        Ui.Pump();
        Assert.Equal(CircuitStyle.Breadboard, w.Circuit().Style);
        return Assert.Single(w.Circuit().Components.OfType<Board>());
    }

    private static void OpenKit(MainWindow w, string name = "Kit Exercise 1")
    {
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name == name));
        Ui.Pump();
    }

    private static void Advance(MainWindow w, double seconds)
    {
        for (double t = 0; t < seconds; t += 0.015) w.Canvas.Workspace.Simulator.Run(0.015);
        w.Properties.RefreshLiveValues();
        w.Canvas.InvalidateVisual();
        Ui.Pump();
    }

    /// <summary>Zooms in on a board, for a detailed snapshot.</summary>
    private static void CloseUp(MainWindow w, Board board, double zoom = 3) => CloseUp(w, board.Bounds.Center + new Point2(40, 0), zoom);

    /// <summary>Zooms in on a point, for a detailed snapshot.</summary>
    private static void CloseUp(MainWindow w, Point2 center, double zoom = 3)
    {
        var size = w.Canvas.Bounds.Size;
        w.Canvas.SetView(new() { Zoom = zoom, PanX = size.Width / 2 - center.X * zoom, PanY = size.Height / 2 - center.Y * zoom });
        Ui.Pump();
    }

    [AvaloniaFact]
    public void NewBreadboardProjectOffersOnlyBreadboardParts()
    {
        var w = Ui.Open();
        var board = NewProject(w);
        Assert.Equal(BreadboardSize.Half, board.Size);

        var previews = w.Palette.GetVisualDescendants().OfType<ComponentPreview>().Select(p => p.TypeId).ToList();
        Assert.Contains("BREADBOARD_830", previews);
        Assert.Contains("RESISTOR", previews);
        Assert.DoesNotContain("AND", previews);
        Assert.DoesNotContain("GROUND", previews); // a real board has no ground symbol: wire to the battery
        w.Snapshot("50-new-breadboard-project");

        // A schematic tab gets its full palette back.
        w.Key(Key.N, KeyModifiers.Control);
        Ui.Pump();
        Assert.Contains(w.Palette.GetVisualDescendants().OfType<ComponentPreview>(), p => p.TypeId == "AND");
        Assert.DoesNotContain(w.Palette.GetVisualDescendants().OfType<ComponentPreview>(), p => p.TypeId == "BREADBOARD_830");
    }

    [AvaloniaFact]
    public void PlacedPartsPlugIntoHolesAndJumpersJoinThem()
    {
        var w = Ui.Open();
        var board = NewProject(w);

        // Place a resistor with the pointer over A5: it is centred there, so its legs land in A3 and A7.
        w.Click(w.Tile("RESISTOR").Center(w));
        w.Click(w.At(board.Hole("A5")!.WorldPosition));
        var resistor = Assert.Single(w.Circuit().Components.OfType<Resistor>());
        Assert.True(resistor.IsPhysical);
        Assert.Equal("A3", Board.FindHole(w.Circuit(), resistor.Terminals[0].WorldPosition)?.Name);
        Assert.Equal("A7", Board.FindHole(w.Circuit(), resistor.Terminals[1].WorldPosition)?.Name);

        // Dragging from a hole to another hole adds a jumper.
        w.Drag(w.At(board.Hole("E7")!.WorldPosition), w.At(board.Hole("E15")!.WorldPosition));
        var jumper = Assert.Single(w.Circuit().Wires);
        Assert.Equal(JumperColors.Default, jumper.Color);
        Assert.Equal(["E15", "E7"], new[] { jumper.From.Name, jumper.To.Name }.Order(StringComparer.Ordinal));

        // Clicking the resistor selects it (not the hole under its leg) and lists its holes.
        w.Click(w.At(resistor.Bounds.Center));
        Assert.Same(resistor, Assert.Single(w.Canvas.Selection));
        var texts = w.Properties.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("  in A3", texts);
        Assert.Contains("  in A7", texts);
        w.Snapshot("51-placed-resistor");
    }

    [AvaloniaFact]
    public void MovingABoardTakesItsPartsAlong()
    {
        var w = Ui.Open();
        OpenKit(w);
        var board = w.Circuit().Components.OfType<Board>().Single();
        var led = w.Circuit().Components.OfType<LightEmittingDiode>().Single();
        var battery = w.Circuit().Components.OfType<Battery>().Single();
        double ledX = led.X, boardX = board.X, batteryX = battery.X;

        // Grab the board by its centre channel, where there are no holes.
        var e = board.Hole("E3")!.WorldPosition;
        var f = board.Hole("F3")!.WorldPosition;
        var grab = new Point2(e.X, (e.Y + f.Y) / 2);
        w.Drag(w.At(grab), w.At(new Point2(grab.X - 100, grab.Y)));

        Assert.Equal(boardX - 100, board.X);
        Assert.Equal(ledX - 100, led.X);
        Assert.Equal(batteryX, battery.X); // off the board: its leads stretch
        Assert.Equal("A14", Board.FindHole(w.Circuit(), led.Anode.WorldPosition)?.Name);
        Assert.Null(led.Warning);
    }

    [AvaloniaFact]
    public void KitExerciseOnTheBreadboardRunsInTheWindow()
    {
        var w = Ui.Open();
        OpenKit(w, "Kit Exercise 1 (Fixed)");
        w.Canvas.FitToContent();
        var board = w.Circuit().Components.OfType<Board>().Single();
        var button = w.Circuit().Components.OfType<TactileButton>().Single();
        var led = w.Circuit().Components.OfType<LightEmittingDiode>().Single();
        Advance(w, 0.1);
        Assert.False(led.IsLit);

        w.Snapshot("52-kit-on-breadboard");
        // Hover a hole: its strip lights up (see the snapshot).
        CloseUp(w, board);
        w.MouseMove(w.At(board.Hole("H10")!.WorldPosition));
        w.Snapshot("56-kit-strip-hover");
        w.Canvas.FitToContent();
        Ui.Pump();

        w.MouseDown(w.At(button.Bounds.Center), MouseButton.Left);
        Advance(w, 0.1);
        Assert.True(led.IsLit);
        Assert.InRange(led.Current, 0.008, 0.013);
        w.Snapshot("53-kit-on-breadboard-pressed");
        CloseUp(w, board);
        w.Snapshot("55-kit-close-up");
        w.MouseUp(w.At(button.Bounds.Center), MouseButton.Left);
    }

    [AvaloniaFact]
    public void TurnedBatteryHolderCanSwapItsLeads()
    {
        var w = Ui.Open();
        OpenKit(w);
        // The kit's holder lies turned a quarter counter-clockwise, its leads swapped so red (+) is above black (−).
        var battery = w.Circuit().Components.OfType<Battery>().Single();
        Assert.Equal(3, battery.Rotation);
        Assert.True(battery.LeadsSwapped);
        Assert.True(battery.Positive.WorldPosition.Y < battery.Negative.WorldPosition.Y);
        w.Canvas.FitToContent();
        w.Snapshot("57-battery-leads-swapped");

        // Back to the usual order, the leads cross; undo swaps them again.
        w.Click(w.At(battery.Bounds.Center));
        var leads = w.Properties.GetVisualDescendants().OfType<ComboBox>().Single(b => b.ItemsSource is IEnumerable<string> items && items.Contains("+ −"));
        leads.SelectedItem = "+ −";
        Ui.Pump();
        Assert.False(battery.LeadsSwapped);
        Assert.True(battery.Positive.WorldPosition.Y > battery.Negative.WorldPosition.Y);

        w.Key(Key.Z, KeyModifiers.Control);
        Ui.Pump();
        Assert.True(w.Circuit().Components.OfType<Battery>().Single().LeadsSwapped);
    }

    [AvaloniaFact]
    public void JumpersBendWithTheMouse()
    {
        var w = Ui.Open();
        OpenKit(w);
        var board = w.Circuit().Components.OfType<Board>().Single();
        var bent = w.Circuit().Wires.Single(x => x.Bends.Count == 2);
        var jumper = w.Circuit().Wires.Single(x => x.From.Name is "D14" or "D23" && x.To.Name is "D14" or "D23");
        Assert.Empty(jumper.Bends);

        // Select the straight D14–D23 jumper, then drag its middle down: that adds a bend.
        var middle = board.Hole("D18")!.WorldPosition;
        var on = new Point2(middle.X + 5, middle.Y);
        w.Click(w.At(on));
        Assert.Same(jumper, w.Canvas.SelectedWire);
        w.Drag(w.At(on), w.At(new Point2(on.X, on.Y + 30)));
        Assert.Equal([new Point2(on.X, on.Y + 30)], jumper.Bends);
        Assert.Equal(["D14", "D23"], new[] { jumper.From.Name, jumper.To.Name }.Order(StringComparer.Ordinal)); // still joins the same holes

        // Drag the bend somewhere else.
        w.Drag(w.At(jumper.Bends[0]), w.At(new Point2(on.X, on.Y - 25)));
        Assert.Equal([new Point2(on.X, on.Y - 25)], jumper.Bends);
        w.Snapshot("58-bent-jumper");

        // Clicking the wire alone adds nothing.
        var elsewhere = board.Hole("D15")!.WorldPosition;
        w.Click(w.At(new Point2(elsewhere.X + 2, elsewhere.Y - 2)));
        Assert.Single(jumper.Bends);

        // Double-click the bend to remove it; undo brings it back.
        var bend = w.At(jumper.Bends[0]);
        w.CanvasClick(bend, 1);
        Assert.Single(jumper.Bends);
        w.CanvasClick(bend, 2);
        Assert.Empty(jumper.Bends);
        w.Key(Key.Z, KeyModifiers.Control);
        Ui.Pump();
        Assert.Contains(w.Circuit().Wires, x => x.Bends.Count == 1);

        // Moving the board takes the kit's bent wire with it, shape and all.
        board = w.Circuit().Components.OfType<Board>().Single();
        bent = w.Circuit().Wires.Single(x => x.Bends.Count == 2);
        var before = bent.Bends.ToList();
        var e = board.Hole("E3")!.WorldPosition;
        var grab = new Point2(e.X, e.Y + 15);
        w.Drag(w.At(grab), w.At(new Point2(grab.X, grab.Y + 40)));
        Assert.Equal(before.Select(p => new Point2(p.X, p.Y + 40)), bent.Bends);
    }

    /// <summary>A jumper lies over a row of holes, and has to be within reach there all the same.</summary>
    /// <summary>Dragging or nudging a part moves its jumpers too, in one step to undo. With Alt, or after Esc, they stay.</summary>
    [AvaloniaFact]
    public void AMovedPartTakesItsJumpersAlong()
    {
        var w = Ui.Open();
        var board = NewProject(w);
        w.Canvas.Workspace.Edit(() =>
        {
            var part = w.Circuit().Add(new Resistor { Rotation = 0 });
            var (leg, at) = (part.LocalToWorld(part.Legs[0].Local.X, part.Legs[0].Local.Y), board.Hole("C5")!.WorldPosition);
            part.X += at.X - leg.X;
            part.Y += at.Y - leg.Y;
            w.Circuit().Connect(board.Hole("X5")!, board.Hole("A5")!).Color = "Black";
            w.Circuit().Connect(board.Hole("E9")!, board.Hole("F9")!).Color = "Red";
        });
        CloseUp(w, board);
        Resistor Part() => w.Circuit().Components.OfType<Resistor>().Single();
        string Wires() => string.Join(" ", w.Circuit().Wires.Select(x => $"{x.From.Name}-{x.To.Name}").Order());
        const string before = "E9-F9 X5-A5", after = "E12-F9 X5-A8";
        Assert.Equal(before, Wires());

        var from = w.At(Part().Bounds.Center);
        var to = w.At(Part().Bounds.Center + new Point2(30, 0));
        w.MouseMove(from);
        w.MouseDown(from, MouseButton.Left);
        w.MouseMove(new Avalonia.Point((from.X + to.X) / 2, from.Y));
        w.MouseMove(to);
        Ui.Pump();
        w.Snapshot("134-carrying-jumpers");
        Assert.Equal(before, Wires()); // drawn where they will go, and moved when the part is let go
        w.MouseUp(to, MouseButton.Left);
        Ui.Pump();
        Assert.Equal(after, Wires());
        w.Snapshot("134-carried-jumpers");
        w.Key(Key.Z, KeyModifiers.Control);
        Assert.Equal(before, Wires());

        w.MouseMove(from);
        w.MouseDown(from, MouseButton.Left);
        w.MouseMove(to);
        w.Key(Key.Escape);
        w.MouseUp(to, MouseButton.Left);
        Ui.Pump();
        Assert.Equal(before, Wires());

        w.MouseMove(from);
        w.MouseDown(from, MouseButton.Left);
        w.MouseMove(new Avalonia.Point((from.X + to.X) / 2, from.Y), RawInputModifiers.Alt);
        w.MouseMove(to, RawInputModifiers.Alt);
        w.MouseUp(to, MouseButton.Left);
        Ui.Pump();
        Assert.Equal(before, Wires());
        w.Key(Key.Z, KeyModifiers.Control);

        w.Canvas.Select([Part()]);
        for (int i = 0; i < 3; i++) w.Key(Key.Right);
        Assert.Equal(after, Wires());
        for (int i = 0; i < 3; i++) w.Key(Key.Left);
        Assert.Equal(before, Wires());
    }

    [AvaloniaFact]
    public void AJumperCanBeTakenHoldOfAlongItsWholeLength()
    {
        var w = Ui.Open();
        w.Key(Key.N, KeyModifiers.Control | KeyModifiers.Shift);
        var board = w.Circuit().Components.OfType<Board>().Single();
        Avalonia.Point At(string hole, double dy = 0) => w.At(new Point2(board.Hole(hole)!.WorldPosition.X, board.Hole(hole)!.WorldPosition.Y + dy));
        Wire Only() => Assert.Single(w.Circuit().Wires);
        string Ends(Wire x) => $"{x.From.Name}-{x.To.Name}";
        w.Drag(At("C5"), At("C15"));
        w.Canvas.SetWireColor(Only(), "Orange");

        // Right on each hole it covers, and between them.
        foreach (var hole in new[] { "C6", "C9", "C10", "C14" })
        {
            w.Key(Key.Escape);
            w.Click(At("H20"));
            w.Canvas.ClearSelection();
            w.Click(At(hole));
            Assert.Same(Only(), w.Canvas.SelectedWire);
        }
        Assert.Empty(Only().Bends);

        // The holes beside it are still holes.
        w.Canvas.ClearSelection();
        w.Click(At("D10"));
        Assert.Null(w.Canvas.SelectedWire);
        w.Drag(At("D10"), At("D12"));
        Assert.Equal(["C5-C15", "D10-D12"], w.Circuit().Wires.Select(Ends));
        w.Key(Key.Z, KeyModifiers.Control);

        // Dragging bends it in one go.
        w.Canvas.ClearSelection();
        w.Drag(At("C10"), At("C10", 45));
        Assert.Single(Only().Bends);
        Assert.Equal("C5-C15", Ends(Only()));

        // A click on the hole it ends in selects it; then that end can go to another hole, and keeps colour and shape.
        w.Canvas.ClearSelection();
        w.Click(At("C15"));
        Assert.Same(Only(), w.Canvas.SelectedWire);
        w.Snapshot("140-jumper-selected");
        var bends = Only().Bends.ToList();
        w.Drag(At("C15"), At("H18"));
        Assert.Equal("C5-H18", Ends(Only()));
        Assert.Equal(("Orange", bends.Count), (Only().Color, Only().Bends.Count));
        Assert.Equal(bends, Only().Bends);
        Assert.Same(Only(), w.Canvas.SelectedWire);
        w.Drag(At("C5"), At("B3"));
        Assert.Equal("B3-H18", Ends(Only()));
        w.Key(Key.Z, KeyModifiers.Control);
        Assert.Equal("C5-H18", Ends(Only()));

        // Let go beside the board, or on Escape, it stays where it was.
        w.Click(At("H18"));
        w.Drag(At("H18"), w.At(new Point2(board.Bounds.X - 60, board.Bounds.Y - 40)));
        Assert.Equal("C5-H18", Ends(Only()));
        w.MouseDown(At("H18"), MouseButton.Left);
        w.MouseMove(At("H22"));
        w.Snapshot("141-jumper-in-the-hand");
        w.Key(Key.Escape);
        w.MouseUp(At("H22"), MouseButton.Left);
        Assert.Equal("C5-H18", Ends(Only()));

        // Not selected, a drag from the hole starts another wire there, as before. Clicks then take turns.
        w.Canvas.ClearSelection();
        w.Drag(At("H18"), At("J25"));
        Assert.Equal(["C5-H18", "H18-J25"], w.Circuit().Wires.Select(Ends));
        w.Canvas.ClearSelection();
        w.Click(At("H18"));
        Assert.Equal("H18-J25", Ends(w.Canvas.SelectedWire!));
        w.Click(At("H18"));
        Assert.Equal("C5-H18", Ends(w.Canvas.SelectedWire!));
        // An end cannot go where the same two holes would be joined twice.
        w.Drag(At("C5"), At("J25"));
        Assert.Equal(["C5-H18", "H18-J25"], w.Circuit().Wires.Select(Ends).Order());

        w.Key(Key.Delete);
        Assert.Equal("H18-J25", Ends(Only()));
    }

    [AvaloniaFact]
    public void JumperColourCanBeChangedAndUndone()
    {
        var w = Ui.Open();
        OpenKit(w);
        var board = w.Circuit().Components.OfType<Board>().Single();
        var jumper = w.Circuit().Wires.Single(x => x.From.Name is "D14" or "D23" && x.To.Name is "D14" or "D23");
        Assert.Equal("Blue", jumper.Color);

        // D18 is on the jumper, between its ends.
        var on = board.Hole("D18")!.WorldPosition;
        w.Click(w.At(new Point2(on.X + 5, on.Y)));
        Assert.Same(jumper, w.Canvas.SelectedWire);

        var red = w.Properties.GetVisualDescendants().OfType<Button>().Single(b => ToolTip.GetTip(b) as string == "Red");
        w.Click(red.Center(w));
        Assert.Equal("Red", jumper.Color);
        w.Snapshot("54-jumper-colour");

        w.Key(Key.Z, KeyModifiers.Control);
        Ui.Pump();
        Assert.Contains(w.Circuit().Wires, x => x.Color == "Blue" && x.From.Name is "D14" or "D23");
        Assert.DoesNotContain(w.Circuit().Wires, x => x.Color == "Red" && x.From.Owner is Board && x.To.Owner is Board);
    }

    [AvaloniaTheory]
    [InlineData("Kit Game: Heads or Tails", "60-kit-heads-or-tails")]
    [InlineData("Kit Game: Slot Machine", "62-kit-slot-machine")]
    public void KitGamesPlayInTheWindow(string example, string snapshot)
    {
        var w = Ui.Open();
        OpenKit(w, example);
        w.Canvas.FitToContent();
        var circuit = w.Circuit();
        var chip = circuit.Components.OfType<Ht46r47>().Single();
        var button = circuit.Components.OfType<TactileButton>().Single();
        Advance(w, 0.3);
        Assert.All(circuit.Components.OfType<ElectricalPart>(), p => Assert.True(p.Warning is null, $"{p.TypeId}: {p.Warning}"));
        w.Snapshot(snapshot);

        // Hold the button: the LEDs stop flickering. Selecting the chip shows the game's program.
        button.Interact(InteractionKind.Press, default);
        circuit.MarkDirty(button);
        Advance(w, 0.2);
        Assert.All(circuit.Components.OfType<LightEmittingDiode>(), l => Assert.True(l.Brightness > 0.9 || l.Brightness < 0.05));
        w.Click(w.At(chip.Bounds.Center));
        var texts = w.Properties.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
        Assert.True(chip.Warning is null, chip.Warning);
        Assert.Contains("PROGRAM", texts);
        CloseUp(w, circuit.Components.OfType<Board>().Single());
        w.Snapshot(snapshot + "-held");
    }

    [AvaloniaTheory]
    [InlineData("Chip: AND Gate", "64-chip-and-gate")]
    [InlineData("Ben Eater: 555 Astable", "65-chip-555-blinker")]
    [InlineData("Chip: Binary Counter", "66-chip-binary-counter")]
    [InlineData("Transistors vs Chip: AND", "67-transistors-vs-chip-and")]
    [InlineData("Transistors vs Chip: NOR", "68-transistors-vs-chip-nor")]
    [InlineData("Ben Eater: 555 Monostable", "70-ben-555-monostable")]
    [InlineData("Ben Eater: 555 Bistable", "71-ben-555-bistable")]
    [InlineData("Ben Eater: Clock Module", "72-ben-clock-module")]
    [InlineData("Ben Eater: SR Latch", "73-ben-sr-latch")]
    [InlineData("Ben Eater: D Latch", "74-ben-d-latch")]
    [InlineData("Ben Eater: D Flip-Flop", "75-ben-d-flip-flop")]
    [InlineData("Ben Eater: JK Flip-Flop", "78-ben-jk-flip-flop")]
    [InlineData("Ben Eater: 4-Bit Adder", "79-ben-adder")]
    [InlineData("Ben Eater: Registers on a Bus", "80-ben-registers")]
    [InlineData("Ben Eater: ALU", "81-ben-alu")]
    [InlineData("Ben Eater: Program Counter", "82-ben-program-counter")]
    [InlineData("Neural Net: One Neuron", "76-one-neuron")]
    [InlineData("Neural Net: XOR Network", "77-xor-network")]
    [InlineData("Neural Net: A Neuron That Learns", "78-learning-neuron")]
    [InlineData("Neural Net: Multiply and Add", "83-multiply-and-add")]
    public void LogicChipProjectsRunInTheWindow(string example, string snapshot)
    {
        var w = Ui.Open();
        OpenKit(w, example);
        w.Canvas.FitToContent();
        var circuit = w.Circuit();
        Advance(w, 1.5);
        Assert.All(circuit.Components.OfType<ElectricalPart>(), p => Assert.True(p.Warning is null, $"{p.TypeId}: {p.Warning}"));
        w.Snapshot(snapshot);

        // Selecting a chip shows its pins, each with what it is doing.
        var chip = circuit.Components.OfType<DipPart>().OrderByDescending(c => c.PinCount).First();
        w.Click(w.At(chip.Bounds.Center));
        Assert.Equal([chip], w.Canvas.Selection);
        var texts = w.Properties.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
        Assert.Contains("PINS", texts);
        Assert.Contains(texts, t => t.StartsWith("Supply (+)"));
        CloseUp(w, circuit.Components.OfType<Board>().First());
        w.Snapshot(snapshot + "-chip");
        if (circuit.Components.OfType<Transistor>().FirstOrDefault() is { } transistor)
        {
            CloseUp(w, transistor.Bounds.Center + new Point2(60, 40));
            w.Snapshot(snapshot + "-transistors");
        }
    }

    /// <summary>The window's own timer runs the simulation (the other tests turn it off and advance time themselves).</summary>
    [AvaloniaFact]
    public async Task TheSimulationFollowsRealTime()
    {
        var w = Ui.Open();
        OpenKit(w, "Ben Eater: 555 Astable");
        var sim = w.Canvas.Workspace.Simulator;
        Assert.Equal(0, sim.Time);
        w.FollowsRealTime = true;
        for (int i = 0; i < 200 && sim.Time < 0.1; i++)
        {
            await Task.Delay(15, TestContext.Current.CancellationToken); // lets the window's event loop run, timers and all
        }
        w.FollowsRealTime = false;
        Assert.True(sim.Time >= 0.1, $"only {sim.Time:0.000} s simulated");
    }

    /// <summary>
    /// Two quick clicks at one point of the screen are not a double-click when the view moved in between and another
    /// part is there now: the second click selects that part, like any first click.
    /// </summary>
    [AvaloniaFact]
    public void QuickClicksOnTwoPartsAreNotADoubleClick()
    {
        var w = Ui.Open();
        OpenKit(w, "Ben Eater: Clock Module");
        var chips = w.Circuit().Components.OfType<DipPart>().Take(2).ToList();
        int activated = 0;
        w.Canvas.ComponentActivated += (_, _) => activated++;

        CloseUp(w, chips[0].Bounds.Center, 2);
        w.CanvasClick(w.At(chips[0].Bounds.Center), 1);
        Assert.Equal([chips[0]], w.Canvas.Selection);
        CloseUp(w, chips[1].Bounds.Center, 2);
        w.CanvasClick(w.At(chips[1].Bounds.Center), 2);
        Assert.Equal([chips[1]], w.Canvas.Selection);
        Assert.Equal(0, activated);

        // On the part the first click selected, it is one.
        w.CanvasClick(w.At(chips[1].Bounds.Center), 2);
        Assert.Equal(1, activated);
    }

    [AvaloniaFact]
    public void TheComputerRunsInTheWindow()
    {
        var w = Ui.Open();
        OpenKit(w, "6502 Computer: Hello, World");
        w.Canvas.FitToContent();
        var circuit = w.Circuit();
        var lcd = circuit.Components.OfType<Lcd1602>().Single();
        for (int i = 0; i < 100 && lcd.Line(0).TrimEnd() != "Hello, world!"; i++) Advance(w, 0.3);
        Assert.Equal("Hello, world!", lcd.Line(0).TrimEnd());
        Assert.All(circuit.Components.OfType<ElectricalPart>(), p => Assert.True(p.Warning is null, $"{p.TypeId}: {p.Warning}"));
        w.Snapshot("69-computer");
        CloseUp(w, lcd.Bounds.Center, 2.5);
        w.Snapshot("69-computer-lcd");

        // The processor shows its registers and a bus monitor.
        var cpu = circuit.Components.OfType<W65C02Chip>().Single();
        CloseUp(w, cpu.Bounds.Center, 2);
        w.Click(w.At(cpu.Bounds.Center));
        Assert.Equal([cpu], w.Canvas.Selection);
        var texts = w.Properties.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
        Assert.Contains("BUS MONITOR", texts);
        Assert.Contains(texts, t => t.Contains("JMP $", StringComparison.Ordinal));
        w.Snapshot("69-computer-cpu");

        // The EEPROM shows its program, and double-clicking it opens the 6502 editor.
        var rom = circuit.Components.OfType<Eeprom28C256>().Single();
        CloseUp(w, rom.Bounds.Center, 2);
        w.Click(w.At(rom.Bounds.Center));
        texts = w.Properties.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
        Assert.Contains("PROGRAM", texts);
        var editor = w.OpenProgramEditor(rom);
        Ui.Pump();
        Assert.Contains("28C256", editor.Title);
        Assert.Equal(rom.Program, editor.Editor.Text);
        editor.CloseWithoutAsking();
    }

    /// <summary>An EEPROM is filled from the files of chip programmers, and written to them.</summary>
    [AvaloniaFact]
    public void AnEepromGoesToAFileAndBack()
    {
        var w = Ui.Open();
        NewProject(w);
        w.Canvas.Workspace.Edit(() => w.Circuit().Add(new Eeprom28C256 { X = 100, Y = 400 }));
        Eeprom28C256 Rom() => w.Circuit().Components.OfType<Eeprom28C256>().Single();
        string hello = Rom().Program;
        var bin = MainWindow.RomToFile(Rom(), "hello.bin");
        var hex = MainWindow.RomToFile(Rom(), "HELLO.HEX");
        Assert.Equal(Eeprom28C256.Size, bin.Length);
        Assert.Equal((byte)':', hex[0]);

        // The same bytes: the program keeps its names and comments.
        w.LoadRom(Rom(), "hello.hex", hex);
        Assert.Equal(hello, Rom().Program);

        var editor = w.OpenProgramEditor(Rom());
        w.LoadRom(Rom(), "chase.s", System.Text.Encoding.UTF8.GetBytes(LogicLab.Core.Electronics.Computer.ExampleRoms.Leds.Source.Replace("\n", "\r\n")));
        Assert.Contains(".org", Rom().Program);
        Assert.False(bin.AsSpan().SequenceEqual(Rom().Contents));
        w.LoadRom(Rom(), "hello.bin", bin);
        Assert.True(bin.AsSpan().SequenceEqual(Rom().Contents));
        Assert.StartsWith("; Read from hello.bin.", Rom().Program);
        Assert.Contains("\"Hello, world!\"", Rom().Program);
        Assert.Equal(Rom().Program, editor.Editor.Text);
        editor.CloseWithoutAsking();

        w.Canvas.Select([Rom()]);
        Ui.Pump();
        w.Snapshot("135-eeprom-files");
        var buttons = w.Properties.GetVisualDescendants().OfType<Button>().Select(b => b.Content as string).ToList();
        Assert.Contains("Load file…", buttons);
        Assert.Contains("Save file…", buttons);

        w.Key(Key.Z, KeyModifiers.Control);
        w.Key(Key.Z, KeyModifiers.Control);
        Assert.Equal(hello, Rom().Program);

        Assert.Throws<LogicLab.Core.Electronics.Computer.RomFileException>(() => w.LoadRom(Rom(), "big.bin", new byte[40000]));
        w.Circuit().SetProperty(Rom(), "Program", "  nonsense");
        Assert.Throws<LogicLab.Core.Electronics.Computer.RomFileException>(() => MainWindow.RomToFile(Rom(), "x.bin"));
        Assert.Equal("  nonsense"u8.ToArray(), MainWindow.RomToFile(Rom(), "x.s"));
    }

    [AvaloniaFact]
    public void LogicChipsAreInTheBreadboardPalette()
    {
        var w = Ui.Open();
        NewProject(w);
        var previews = w.Palette.GetVisualDescendants().OfType<ComponentPreview>().Select(p => p.TypeId).ToList();
        foreach (var typeId in new[] { "IC7400", "IC7474", "IC74161", "IC74595", "NE555" })
            Assert.Contains(typeId, previews);
    }
}
