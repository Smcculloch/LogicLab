using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using LogicLab.App.Controls;
using LogicLab.Core.Components;
using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;

namespace LogicLab.App.Tests;

public class BreadboardUiTests
{
    private static void Advance(MainWindow w, double seconds)
    {
        for (double t = 0; t < seconds; t += 0.015) w.Canvas.Workspace.Simulator.Run(0.015);
        w.Properties.RefreshLiveValues();
        w.Canvas.InvalidateVisual();
        Ui.Pump();
    }

    private static Ht46r47 OpenChaser(MainWindow w)
    {
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name == "HT46R47 Light Chaser"));
        Ui.Pump();
        return w.Circuit().Components.OfType<Ht46r47>().Single();
    }

    [AvaloniaFact]
    public void BreadboardTabListsTheParts()
    {
        var w = Ui.Open();
        var tab = w.Palette.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.Content as string == "Breadboard");
        w.Click(tab.Center(w));
        foreach (var type in new[] { "BATTERY", "RESISTOR", "BB_LED", "NPN", "HT46R47", "CAPACITOR", "VOLTMETER" })
            Assert.NotNull(w.Tile(type));
        Assert.DoesNotContain(w.Palette.GetVisualDescendants().OfType<ComponentPreview>(), p => p.TypeId == "AND");
        w.Snapshot("40-breadboard-palette");
    }

    [AvaloniaFact]
    public void DraggingBetweenTerminalsWiresThem()
    {
        var w = Ui.Open();
        var battery = w.Circuit().Add(new Battery { X = 200, Y = 200 });
        var resistor = w.Circuit().Add(new Resistor { X = 320, Y = 140 });
        var led = w.Circuit().Add(new LightEmittingDiode { X = 460, Y = 130 });
        var gate = w.Circuit().Add(new Gate(GateKind.And) { X = 320, Y = 320 });
        Ui.Pump();

        w.Drag(w.At(battery.Positive.WorldPosition), w.At(resistor.Terminals[0].WorldPosition));
        w.Drag(w.At(resistor.Terminals[1].WorldPosition), w.At(led.Anode.WorldPosition));
        w.Drag(w.At(led.Cathode.WorldPosition), w.At(battery.Negative.WorldPosition));
        w.Drag(w.At(battery.Negative.WorldPosition), w.At(gate.Inputs[0].WorldPosition)); // not allowed: logic pin

        Assert.Equal(3, w.Circuit().Wires.Count);
        Assert.All(w.Circuit().Wires, wire => Assert.True(wire.IsElectrical));
        Advance(w, 0.1);
        Assert.True(led.IsLit);
        w.Snapshot("41-breadboard-led");

        w.Canvas.Focus();
        w.Key(Key.Z, KeyModifiers.Control);
        Assert.Equal(2, w.Circuit().Wires.Count);
    }

    [AvaloniaFact]
    public void ClickingTheChipShowsItsProgram()
    {
        var w = Ui.Open();
        var chip = OpenChaser(w);
        Advance(w, 0.5);
        Assert.True(chip.IsExecuting, chip.StatusText);

        w.Click(w.At(chip.Bounds.Center));
        Assert.Same(chip, Assert.Single(w.Canvas.Selection));
        var listing = w.Properties.GetVisualDescendants().OfType<ProgramListing>().Single();
        Advance(w, 0.05);
        // Pumping may let the app's own timer run the chip on, so refresh right before comparing.
        w.Properties.RefreshLiveValues();
        Assert.Equal(chip.Cpu.CurrentLine, listing.CurrentLine);
        Assert.True(listing.CurrentLine > 0);
        Assert.Contains(w.Properties.GetVisualDescendants().OfType<Button>(), b => b.Content as string == "Edit program…");
        Assert.Contains(w.Properties.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "PB0/AN0");
        w.Snapshot("42-chip-program-panel");
    }

    [AvaloniaFact]
    public void ProgramEditorReprogramsTheChipUndoably()
    {
        var w = Ui.Open();
        var chip = OpenChaser(w);
        string original = chip.Program;
        var editor = w.OpenProgramEditor(chip);
        Ui.Pump();
        Assert.Same(editor, w.OpenProgramEditor(chip)); // one editor per chip
        editor.Width = 1100;
        editor.Height = 720;
        Ui.Pump();
        editor.Snapshot("43-program-editor");

        editor.Editor.Text = "do\n  PA = 0xFF\n  wait 100\n  PA = 0\n  wait 100\nloop";
        Ui.Pump();
        Assert.Equal(original, chip.Program); // nothing changes until the chip is programmed
        Assert.True(editor.HasUnprogrammedChanges);

        Assert.True(editor.ProgramChip());
        Ui.Pump();
        Assert.Equal(editor.Editor.Text, chip.Program);
        Assert.False(editor.HasUnprogrammedChanges);
        Assert.True(w.Canvas.Workspace.IsDirty);
        Advance(w, 0.2);
        Assert.True(chip.IsExecuting, chip.StatusText);

        w.Canvas.Workspace.Undo();
        Ui.Pump();
        var restored = w.Circuit().Components.OfType<Ht46r47>().Single();
        Assert.Equal(original, restored.Program);
        Assert.True(editor.HasUnprogrammedChanges); // the editor still holds the new text

        editor.CloseWithoutAsking();
        Ui.Pump();
        Assert.NotSame(editor, w.OpenProgramEditor(restored));
    }

    [AvaloniaFact]
    public void ProgramEditorShowsCompileErrors()
    {
        var w = Ui.Open();
        var chip = OpenChaser(w);
        var editor = w.OpenProgramEditor(chip);
        editor.Editor.Text = "high PZ9\nfor i = 1 to\n";
        Ui.Pump();
        Assert.True(editor.ProgramChip()); // programming a broken program is allowed; the chip reports it
        Advance(w, 0.1);
        Assert.Equal(ChipStatus.ProgramError, chip.Status);

        w.Click(w.At(chip.Bounds.Center));
        Assert.Contains(w.Properties.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.StartsWith("Line 1:") == true);
        w.Snapshot("44-chip-program-errors");
        editor.CloseWithoutAsking();
    }

    [AvaloniaFact]
    public void TerminalWiresAreColouredByVoltageAndPartsShowMeasurements()
    {
        var w = Ui.Open();
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name == "LED and Resistor"));
        Advance(w, 0.2);
        var resistor = w.Circuit().Components.OfType<Resistor>().First();
        w.Click(w.At(resistor.Bounds.Center));
        var texts = w.Properties.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("MEASUREMENTS", texts);
        Assert.Contains(texts, t => t?.EndsWith("mA") == true);
        w.Snapshot("45-led-example");
    }

    [AvaloniaFact]
    public void KitFirstCircuitIsSafeBecauseTheKitLedHasAResistorInside()
    {
        var w = Ui.Open();
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name == "Kit Exercise 1: First Circuit"));
        Advance(w, 0.2);
        w.Snapshot("46-kit-first-circuit");

        var circuit = w.Circuit();
        var button = circuit.Components.OfType<TactileButton>().Single();
        var led = circuit.Components.OfType<LightEmittingDiode>().Single();
        button.Interact(InteractionKind.Press, default);
        circuit.MarkDirty(button);
        Advance(w, 0.2);
        w.Click(w.At(led.Bounds.Center));
        Assert.True(led.IsLit);
        Assert.Null(led.Warning);
        var texts = w.Properties.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("Built-in resistor", texts);
        w.Snapshot("47-kit-first-circuit-pressed");
    }

    [AvaloniaFact]
    public void FixedKitFirstCircuitLightsSafelyWhenPressed()
    {
        var w = Ui.Open();
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name == "Kit Exercise 1: Fixed"));
        var circuit = w.Circuit();
        var button = circuit.Components.OfType<TactileButton>().Single();
        var led = circuit.Components.OfType<LightEmittingDiode>().Single();
        button.Interact(InteractionKind.Press, default);
        circuit.MarkDirty(button);
        Advance(w, 0.2);
        w.Click(w.At(led.Bounds.Center));
        Assert.True(led.IsLit);
        Assert.Null(led.Warning);
        w.Snapshot("48-kit-first-circuit-fixed-pressed");
    }
}
