using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;

namespace LogicLab.App.Tests;

public class BurnOutUiTests
{
    private static void Run(MainWindow w, double seconds)
    {
        for (double t = 0; t < seconds - 1e-9; t += 0.015) w.Canvas.Workspace.Simulator.Run(0.015);
        w.Properties.RefreshLiveValues();
        w.Canvas.InvalidateVisual();
        Ui.Pump();
    }

    private static LightEmittingDiode Red(MainWindow w) => w.Circuit().Components.OfType<LightEmittingDiode>().Single(l => l.Color == "Red");

    /// <summary>The second breadboard lesson, its red LED's resistor swapped for one that is far too small.</summary>
    private static MainWindow OpenOverloaded()
    {
        var w = Ui.Open();
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name.StartsWith("Breadboard Tutorial: 2.", StringComparison.Ordinal)));
        Ui.Pump();
        SetResistor(w, "47");
        return w;
    }

    private static void SetResistor(MainWindow w, string ohms) => w.Canvas.Workspace.Edit(() =>
    {
        var circuit = w.Circuit();
        circuit.SetProperty(circuit.Components.OfType<Resistor>().Single(r => r.Label == "R1"), "Resistance", ohms);
    });

    private static void CloseUp(MainWindow w, Point2 center, double zoom = 6)
    {
        var size = w.Canvas.Bounds.Size;
        w.Canvas.SetView(new() { Zoom = zoom, PanX = size.Width / 2 - center.X * zoom, PanY = size.Height / 2 - center.Y * zoom });
        Ui.Pump();
    }

    [AvaloniaFact]
    public void AnOverloadedLedBurnsOutAndCanBeReplacedFromThePanel()
    {
        var w = OpenOverloaded();
        CloseUp(w, Red(w).Bounds.Center);
        Run(w, 1.2);
        Assert.False(Red(w).IsBurnt);
        w.Snapshot("91-led-overheating");
        while (!Red(w).IsBurnt) Run(w, 0.015);
        Run(w, 0.045);
        w.Snapshot("91-led-pop");
        Run(w, 0.75);
        w.Snapshot("91-led-smoke");
        w.Click(w.At(Red(w).Bounds.Center));
        Run(w, 3);
        w.Snapshot("91-led-burnt");

        // The panel is built anew after an edit, and the button with it.
        Button Replace() => w.Properties.GetVisualDescendants().OfType<Button>().Single(b => (b.Content as string) == "Replace LED");
        Assert.True(Replace().IsEffectivelyVisible);
        SetResistor(w, "330");
        Ui.Pump();
        w.Click(Replace().TranslatePoint(new(20, 10), w)!.Value);
        Run(w, 0.15);
        Assert.False(Red(w).IsBurnt);
        Assert.True(Red(w).IsLit);
        Assert.False(Replace().IsEffectivelyVisible);
        Assert.True(w.Canvas.Workspace.History.CanUndo);
    }

    [AvaloniaFact]
    public void UndoingTheMistakeAlsoBringsTheLedBack()
    {
        var w = OpenOverloaded();
        Run(w, 3);
        Assert.True(Red(w).IsBurnt);
        w.Canvas.Workspace.Undo();
        Run(w, 0.15);
        Assert.False(Red(w).IsBurnt);
        Assert.True(Red(w).IsLit);
    }

    [AvaloniaFact]
    public void BurningOutCanBeTurnedOffAndStaysOff()
    {
        var store = Ui.TempStorePath();
        var w = Ui.Open(preferences: new Preferences(store));
        var menu = w.GetVisualDescendants().OfType<MenuItem>().Single(m => (string?)m.Header == "_Simulation")
            .Items.OfType<MenuItem>().Single(m => (string?)m.Header == "_Parts Can Burn Out");
        Assert.True(menu.IsChecked);
        menu.IsChecked = false;
        menu.RaiseEvent(new(MenuItem.ClickEvent));
        Assert.False(w.Canvas.Workspace.Simulator.Electrical.PartsBurnOut);
        Assert.False(new Preferences(store).PartsBurnOut);

        var again = Ui.Open(preferences: new Preferences(store));
        Assert.False(again.GetVisualDescendants().OfType<MenuItem>().Single(m => (string?)m.Header == "_Simulation")
            .Items.OfType<MenuItem>().Single(m => (string?)m.Header == "_Parts Can Burn Out").IsChecked);
    }

    [AvaloniaFact]
    public void SchematicLedsBurnOutToo()
    {
        var w = Ui.Open();
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name == "LED and Resistor"));
        Ui.Pump();
        var circuit = w.Circuit();
        circuit.SetProperty(circuit.Components.OfType<Resistor>().First(), "Resistance", "10");
        var led = circuit.Components.OfType<LightEmittingDiode>().First();
        CloseUp(w, led.Bounds.Center, 4);
        while (!led.IsBurnt) Run(w, 0.015);
        Run(w, 0.6);
        w.Snapshot("91-led-schematic");
    }
}
