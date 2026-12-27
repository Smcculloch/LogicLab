using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using LogicLab.App.Controls;
using LogicLab.Core.Components;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;
using ToggleSwitch = LogicLab.Core.Components.ToggleSwitch;

namespace LogicLab.App.Tests;

/// <summary>Making, using and changing the user's own chips in the window.</summary>
public class CustomChipUiTests
{
    /// <summary>A half adder with labelled switches and LEDs.</summary>
    private static Circuit HalfAdder()
    {
        var circuit = new Circuit();
        T Add<T>(T part, double x, double y, string label = "") where T : Component
        {
            (part.X, part.Y, part.Label) = (x, y, label);
            return circuit.Add(part);
        }
        var a = Add(new ToggleSwitch(), 0, 0, "A");
        var b = Add(new ToggleSwitch(), 0, 100, "B");
        var xor = Add(new Gate(GateKind.Xor), 160, 0);
        var and = Add(new Gate(GateKind.And), 160, 100);
        var s = Add(new Led(), 340, 0, "S");
        var c = Add(new Led(), 340, 100, "C");
        foreach (var gate in new[] { xor, and })
        {
            circuit.Connect(a.Outputs[0], gate.Inputs[0]);
            circuit.Connect(b.Outputs[0], gate.Inputs[1]);
        }
        circuit.Connect(xor.Outputs[0], s.Inputs[0]);
        circuit.Connect(and.Outputs[0], c.Inputs[0]);
        return circuit;
    }

    private static MainWindow OpenWith(Circuit circuit, ChipLibrary? library = null)
    {
        var w = Ui.Open(chips: library);
        w.Canvas.Workspace.Load(circuit, "Test");
        w.Canvas.FitToContent();
        Ui.Pump();
        return w;
    }

    private static ChipDefinition AddToLibrary(ChipLibrary library, Circuit circuit, string name)
    {
        var chip = ChipDefinition.FromCircuit(circuit, new ChipIdentity(Guid.NewGuid(), name));
        library.Add(chip, circuit.Chips);
        return chip;
    }

    private static Border ChipTile(MainWindow w, string name) =>
        w.Palette.GetVisualDescendants().OfType<ComponentPreview>().First(p => p.Chip?.Name == name).FindAncestorOfType<Border>()!;

    private static bool HasChipTile(MainWindow w, string name) =>
        w.Palette.GetVisualDescendants().OfType<ComponentPreview>().Any(p => p.Chip?.Name == name);

    private static Button? PanelButton(MainWindow w, string text) =>
        w.Properties.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Content as string == text);

    private static CustomChip OnlyChip(MainWindow w) => w.Circuit().Components.OfType<CustomChip>().Single();

    private static CustomChip Place(MainWindow w, string name, double x, double y)
    {
        w.Palette.SelectGroup(PaletteGroup.Chips);
        Ui.Pump();
        w.Click(ChipTile(w, name).Center(w));
        w.Click(w.At(x, y));
        return w.Circuit().Components.OfType<CustomChip>().Last();
    }

    private static void SaveWithKey(MainWindow w) => w.Key(Key.S, KeyModifiers.Control);

    private static string Hint(MainWindow w) => w.FindControl<TextBlock>("HintText")!.Text ?? "";

    [AvaloniaFact]
    public void ACircuitBecomesAChipThatWorksInAnotherCircuit()
    {
        var w = OpenWith(HalfAdder());
        w.Canvas.Focus();
        w.Key(Key.M, KeyModifiers.Control);
        var dialog = Assert.IsType<MakeChipDialog>(Assert.Single(w.OwnedWindows));
        dialog.NameBox.Text = "Half Adder";
        dialog.DescriptionBox.Text = "Adds two bits.";
        Ui.Pump();
        dialog.Snapshot("95-make-chip");
        dialog.Accept();
        Ui.Pump();
        Assert.False(w.Canvas.Workspace.IsDirty); // the circuit itself is left alone
        Assert.Equal("Half Adder", Assert.Single(w.Chips.Items).Name);

        w.Key(Key.N, KeyModifiers.Control);
        var chip = Place(w, "Half Adder", 300, 200);
        Assert.Equal(["A", "B"], chip.Inputs.Select(p => p.Name));

        // Wire a switch to each input by dragging, and flip both.
        for (int i = 0; i < 2; i++)
        {
            var s = new ToggleSwitch { X = chip.X - 200, Y = chip.Y + 20 + 60 * i };
            w.Canvas.Workspace.Edit(() => w.Circuit().Add(s));
            Ui.Pump();
            w.Drag(w.At(s.Outputs[0].WorldPosition), w.At(chip.Inputs[i].WorldPosition));
            w.Click(w.At(s.Bounds.Center));
        }
        Assert.Equal([false, true], chip.Outputs.Select(p => p.Value));
        w.Canvas.Select([chip]);
        Ui.Pump();
        w.Snapshot("96-chip-in-use");
        Assert.Contains(w.Properties.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Adds two bits.");

        // Undo and redo bring the chip back with everything in it.
        for (int i = 0; i < 6; i++) w.Key(Key.Z, KeyModifiers.Control);
        Assert.Empty(w.Circuit().Components);
        for (int i = 0; i < 6; i++) w.Key(Key.Y, KeyModifiers.Control);
        Assert.Equal([false, true], OnlyChip(w).Outputs.Select(p => p.Value));
    }

    [AvaloniaFact]
    public void ACircuitWithoutOutputsSaysWhatIsMissing()
    {
        var w = Ui.Open();
        w.Key(Key.M, KeyModifiers.Control);
        var message = Assert.Single(w.OwnedWindows);
        Assert.IsNotType<MakeChipDialog>(message);
        Assert.Contains(message.GetVisualDescendants().OfType<SelectableTextBlock>(), t => t.Text!.Contains("at least one output"));
        message.Close();
    }

    [AvaloniaFact]
    public void SavingTheInsideOfAChipChangesItInOpenCircuits()
    {
        var library = new ChipLibrary(Ui.TempChipFolder());
        AddToLibrary(library, HalfAdder(), "HALF");
        var w = OpenWith(new Circuit(), library);
        var chip = Place(w, "HALF", 300, 200);
        var led = new Led { X = chip.X + 200, Y = chip.Y };
        w.Canvas.Workspace.Edit(() =>
        {
            w.Circuit().Add(led);
            w.Circuit().Connect(chip.Outputs[0], led.Inputs[0]);
        });
        var project = w.ActiveDocument;

        w.Canvas.Select([chip]);
        Ui.Pump();
        w.CanvasClick(w.At(chip.Bounds.Center), 2);
        Assert.Equal(2, w.Documents.Count);
        Assert.Equal("HALF", w.Circuit().Chip!.Name);
        w.Snapshot("97-inside-a-chip");

        // Swap the LEDs' places: C becomes the first output, and S the second.
        var s = w.Circuit().Components.OfType<Led>().First(l => l.Label == "S");
        w.Canvas.Workspace.Edit(() => s.Y = 300);
        SaveWithKey(w);
        Assert.Equal(["C", "S"], chip.Outputs.Select(p => p.Name));
        Assert.Equal("S", led.Inputs[0].Wires[0].From.Name);
        Assert.Contains("updated it in 1 open tab", Hint(w));

        project.Workspace.Undo();
        Assert.Equal(["S", "C"], project.Workspace.Circuit.Components.OfType<CustomChip>().Single().Outputs.Select(p => p.Name));
    }

    [AvaloniaFact]
    public void AnOlderCopyInAFileCanBeUpdated()
    {
        var library = new ChipLibrary(Ui.TempChipFolder());
        var half = AddToLibrary(library, HalfAdder(), "HALF");
        var circuit = new Circuit();
        circuit.UseChips([half]);
        circuit.Add(new CustomChip(circuit.Chips, half.Id));

        // Meanwhile the chip gets a new name.
        var inside = half.ToCircuit(ChipSet.Empty);
        inside.Chip = inside.Chip! with { Name = "HALF 2" };
        CircuitSerializer.Save(library.PathOf(half.Id)!, inside);
        library.Refresh();

        var w = OpenWith(circuit, library);
        Assert.Equal("HALF", OnlyChip(w).Title);
        w.Canvas.Select([OnlyChip(w)]);
        Ui.Pump();
        w.Click(PanelButton(w, "Update to Latest Version")!.Center(w));
        Assert.Equal("HALF 2", OnlyChip(w).Title);
        Assert.Null(PanelButton(w, "Update to Latest Version"));
        w.Key(Key.Z, KeyModifiers.Control);
        Assert.Equal("HALF", OnlyChip(w).Title);
    }

    [AvaloniaFact]
    public void AChipThatCameWithACircuitJoinsTheLibraryWhenItsInsideIsSaved()
    {
        var circuit = new Circuit();
        var half = ChipDefinition.FromCircuit(HalfAdder(), new ChipIdentity(Guid.NewGuid(), "HALF"));
        circuit.UseChips([half]);
        circuit.Add(new CustomChip(circuit.Chips, half.Id));
        var w = OpenWith(circuit);
        w.Palette.SelectGroup(PaletteGroup.Chips);
        Ui.Pump();
        Assert.True(HasChipTile(w, "HALF")); // it can be placed again all the same
        Assert.Empty(w.Chips.Items);

        w.EditChip(half);
        Ui.Pump();
        Assert.Empty(w.Chips.Items);        // only looking
        SaveWithKey(w);
        Assert.Equal(half.Id, Assert.Single(w.Chips.Items).Id);
        w.EditChip(half);
        Assert.Equal(2, w.Documents.Count); // the same tab, not another
    }

    [AvaloniaFact]
    public void AChipCannotBePlacedInsideItself()
    {
        var library = new ChipLibrary(Ui.TempChipFolder());
        var half = AddToLibrary(library, HalfAdder(), "HALF");
        var w = OpenWith(new Circuit(), library);
        w.EditChip(half);
        Ui.Pump();
        int before = w.Circuit().Components.Count;
        w.Palette.SelectGroup(PaletteGroup.Chips);
        Ui.Pump();
        w.Click(ChipTile(w, "HALF").Center(w));
        Assert.False(w.Canvas.IsPlacing);
        Assert.Contains("cannot contain itself", Hint(w));
        w.Drag(ChipTile(w, "HALF").Center(w), w.At(200, 300));
        Assert.Equal(before, w.Circuit().Components.Count);
        Assert.Contains("cannot contain itself", Hint(w));
    }

    [AvaloniaFact]
    public void AChipIsRenamedInItsOwnTab()
    {
        var library = new ChipLibrary(Ui.TempChipFolder());
        var half = AddToLibrary(library, HalfAdder(), "HALF");
        var w = OpenWith(new Circuit(), library);
        w.EditChip(half);
        Ui.Pump();
        var name = w.Properties.GetVisualDescendants().OfType<TextBox>().First(b => b.Text == "HALF");
        name.Focus();
        name.Text = "ADDER";
        w.Key(Key.Enter);
        Assert.Equal("ADDER", w.Circuit().Chip!.Name);
        SaveWithKey(w);
        Assert.Equal("ADDER", Assert.Single(library.Items).Name);
        Assert.Equal(half.Id, library.Items[0].Id);
    }

    [AvaloniaFact]
    public void DeletingAChipLeavesTheCircuitsThatUseIt()
    {
        var library = new ChipLibrary(Ui.TempChipFolder());
        var half = AddToLibrary(library, HalfAdder(), "HALF");
        var w = OpenWith(new Circuit(), library);
        var chip = Place(w, "HALF", 300, 200);
        _ = w.DeleteChipAsync(half);
        Ui.Pump();
        var ask = Assert.Single(w.OwnedWindows);
        ask.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "Delete").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Ui.Pump();
        Assert.Empty(library.Items);
        Assert.Contains(chip, w.Circuit().Components);
        Assert.True(HasChipTile(w, "HALF"));
    }

    [AvaloniaFact]
    public void ABreadboardProjectHasNoUseForThem()
    {
        var library = new ChipLibrary(Ui.TempChipFolder());
        AddToLibrary(library, HalfAdder(), "HALF");
        var w = OpenWith(new Circuit(), library);
        w.Key(Key.N, KeyModifiers.Control | KeyModifiers.Shift);
        Assert.False(w.FindControl<MenuItem>("MakeChipMenu")!.IsEnabled);
        Assert.False(HasChipTile(w, "HALF"));
        w.Search("half");
        Assert.False(HasChipTile(w, "HALF"));
    }

    [Fact]
    public void TheLibraryPassesOverFilesItCannotRead()
    {
        string folder = Ui.TempChipFolder();
        var library = new ChipLibrary(folder);
        AddToLibrary(library, HalfAdder(), "A/B: 1?"); // characters a file name cannot have
        AddToLibrary(library, HalfAdder(), "A/B: 1?");
        File.WriteAllText(Path.Combine(folder, "broken.logic"), "{ not json");
        File.WriteAllText(Path.Combine(folder, "plain.logic"), CircuitSerializer.ToJson(CircuitSerializer.ToDocument(HalfAdder())));
        Assert.Equal(["A/B: 1?", "A/B: 1?"], new ChipLibrary(folder).Items.Select(c => c.Name));
    }

    [AvaloniaFact]
    public void MemoriesShowTheBytesAroundTheirAddress()
    {
        var circuit = new Circuit();
        var rom = circuit.Add(new Rom256x8 { X = 300, Contents = "3E 05 47 C6 01 32 FF 00 18 F6" });
        circuit.Add(new Ram256x8 { X = 600 });
        var address = circuit.Add(new DipSwitch { Y = 40, Label = "ADDRESS" });
        for (int i = 0; i < 4; i++) circuit.Connect(address.Outputs[i], rom.Inputs[i]);
        address.Value = 5;
        var w = OpenWith(circuit);
        w.Canvas.Select([rom]);
        Ui.Pump();
        w.Snapshot("98-memories");
        Assert.Equal(0x32, rom.Outputs.Select((p, i) => p.Value ? 1 << i : 0).Sum());
    }

    /// <summary>What lesson 14 asks for: a box around part of the page, and Ctrl+M.</summary>
    [AvaloniaFact]
    public void ABoxAroundPartOfTheLessonMakesAChipOfJustThat()
    {
        var w = Ui.Open();
        w.OpenExample(LogicLab.Core.Examples.ExampleCircuits.All.First(e => e.Name.StartsWith("Gates Tutorial: 14.", StringComparison.Ordinal)));
        Ui.Pump();
        T Part<T>(string label) where T : Component => w.Circuit().Components.OfType<T>().Single(c => c.Label == label);
        var (p, second, sum, carry) = (Part<ToggleSwitch>("P"), Part<CustomChip>("Second"), Part<Led>("Sum"), Part<Led>("Carry out"));
        w.Canvas.Workspace.Edit(() =>
        {
            w.Circuit().Connect(Part<CustomChip>("First").Outputs[0], second.Inputs[0]);
            w.Circuit().Connect(Part<ToggleSwitch>("Carry in").Outputs[0], second.Inputs[1]);
            w.Circuit().Connect(second.Outputs[0], sum.Inputs[0]);
        });
        w.Drag(w.At(p.X - 15, p.Y - 25), w.At(carry.Bounds.Right + 15, Part<ToggleSwitch>("Carry in").Bounds.Bottom + 10));
        Assert.Equal(8, w.Canvas.Selection.Count);
        w.Snapshot("99-box-for-a-chip");
        w.Key(Key.M, KeyModifiers.Control);
        var dialog = Assert.IsType<MakeChipDialog>(Assert.Single(w.OwnedWindows));
        dialog.NameBox.Text = "My Adder";
        dialog.Accept();
        Ui.Pump();
        var chip = Assert.Single(w.Chips.Items);
        Assert.Equal(["P", "Q", "Carry in"], chip.InputNames);
        Assert.Equal(["Sum", "Carry out"], chip.OutputNames);
        Assert.Equal(18, w.Chips.Chips.CountParts(chip.Id));
        Assert.True(HasChipTile(w, "My Adder"));
        w.Canvas.ClearSelection();
        Ui.Pump();
        w.Snapshot("99-lesson-12-chips");
    }
}
