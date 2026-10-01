using Avalonia.Headless.XUnit;
using Avalonia.Input;
using LogicLab.Core.Components;
using LogicLab.Core.Examples;

namespace LogicLab.App.Tests;

public class WorkspaceUiTests
{
    [AvaloniaFact]
    public void EmptyWorkspaceShowsPaletteAndHint()
    {
        var w = Ui.Open();
        Assert.True(w.EmptyHint.IsVisible);
        Assert.NotNull(w.Tile("AND"));
        w.Snapshot("01-empty");
    }

    [AvaloniaFact]
    public void DraggingATileOntoTheCanvasPlacesIt()
    {
        var w = Ui.Open();
        w.Drag(w.Tile("AND").Center(w), w.At(300, 200));

        var gate = Assert.IsType<Gate>(Assert.Single(w.Circuit().Components));
        Assert.Equal(GateKind.And, gate.Kind);
        Assert.True(gate.Bounds.Contains(new(300, 200)));
        Assert.False(w.EmptyHint.IsVisible);
        Assert.Contains(gate, w.Canvas.Selection);
    }

    [AvaloniaFact]
    public void BuildWireAndOperateACircuitWithTheMouse()
    {
        var w = Ui.Open();

        // Click-to-place: arm from the palette, then click the workspace.
        w.Click(w.Tile("SWITCH").Center(w));
        w.Click(w.At(100, 100));
        w.Click(w.Tile("NOT").Center(w));
        w.Click(w.At(260, 100));
        w.Search("led"); // Outputs are below the fold; search like a user would
        w.Click(w.Tile("LED").Center(w));
        w.Click(w.At(420, 100));

        var parts = w.Circuit().Components;
        Assert.Equal(3, parts.Count);
        var (sw, not, led) = ((ToggleSwitch)parts[0], (Gate)parts[1], (Led)parts[2]);

        w.Drag(w.At(sw.Outputs[0].WorldPosition), w.At(not.Inputs[0].WorldPosition));
        w.Drag(w.At(led.Inputs[0].WorldPosition), w.At(not.Outputs[0].WorldPosition)); // input to output works too
        Assert.Equal(2, w.Circuit().Wires.Count);
        Assert.True(led.IsLit);

        w.Click(w.At(sw.Bounds.Center));
        Assert.True(sw.IsOn);
        Assert.False(led.IsLit);
        w.Snapshot("02-built");

        // Undo the second wire, then redo it.
        w.Canvas.Focus();
        w.Key(Key.Z, KeyModifiers.Control);
        Assert.Single(w.Circuit().Wires);
        w.Key(Key.Y, KeyModifiers.Control);
        Assert.Equal(2, w.Circuit().Wires.Count);
    }

    [AvaloniaFact]
    public void DraggingAWireEndIntoSpaceDisconnectsIt()
    {
        var w = Ui.Open();
        var circuit = w.Circuit();
        w.Canvas.Workspace.Edit(() =>
        {
            var s = circuit.Add(new ToggleSwitch { X = 60, Y = 60 });
            var l = circuit.Add(new Led { X = 260, Y = 60 });
            circuit.Connect(s.Outputs[0], l.Inputs[0]);
        });
        var led = circuit.Components.OfType<Led>().Single();
        w.Drag(w.At(led.Inputs[0].WorldPosition), w.At(200, 250));
        Assert.Empty(circuit.Wires);
    }

    [AvaloniaFact]
    public void RubberBandSelectDeleteAndUndo()
    {
        var w = Ui.Open();
        var circuit = w.Circuit();
        w.Canvas.Workspace.Edit(() =>
        {
            circuit.Add(new Gate(GateKind.Or) { X = 100, Y = 100 });
            circuit.Add(new Gate(GateKind.Xor) { X = 100, Y = 200 });
            circuit.Add(new Led { X = 400, Y = 100 });
        });

        w.Drag(w.At(60, 60), w.At(220, 280));
        Assert.Equal(2, w.Canvas.Selection.Count);

        w.Key(Key.Delete);
        Assert.Single(circuit.Components);

        w.Key(Key.Z, KeyModifiers.Control);
        Assert.Equal(3, w.Circuit().Components.Count);
    }

    [AvaloniaFact]
    public void MovingAComponentSnapsToGrid()
    {
        var w = Ui.Open();
        var gate = w.Circuit().Add(new Gate(GateKind.Nand) { X = 100, Y = 100 });
        w.Drag(w.At(gate.Bounds.Center), w.At(gate.Bounds.Center.X + 83, gate.Bounds.Center.Y + 47));
        Assert.Equal(180, gate.X);
        Assert.Equal(150, gate.Y);
    }

    [AvaloniaFact]
    public void CopyPasteAndRotate()
    {
        var w = Ui.Open();
        var circuit = w.Circuit();
        w.Canvas.Workspace.Edit(() => circuit.Add(new Adder4 { X = 100, Y = 100 }));
        w.Click(w.At(circuit.Components[0].Bounds.Center));
        w.Key(Key.D, KeyModifiers.Control);
        Assert.Equal(2, circuit.Components.Count);
        w.Key(Key.R);
        Assert.Equal(1, circuit.Components[1].Rotation);
    }

    [AvaloniaFact]
    public void EveryExampleLoadsSettlesAndRenders()
    {
        var w = Ui.Open();
        int i = 3;
        foreach (var example in ExampleCircuits.All)
        {
            w.Canvas.Workspace.Load(example.Build(), example.Name);
            w.Canvas.FitToContent();
            Ui.Pump();
            Assert.False(w.Canvas.Workspace.Simulator.IsUnstable, example.Name);
            w.Snapshot($"{i++:00}-example-{example.Name.Replace(' ', '-').Replace("(", "").Replace(")", "")}");
        }
    }

    [AvaloniaFact]
    public void ChipsPaletteRenders()
    {
        var w = Ui.Open();
        var chipsTab = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w.Palette)
            .OfType<Avalonia.Controls.Primitives.ToggleButton>().First(t => (string?)t.Content == "Chips");
        w.Click(chipsTab.Center(w));
        Assert.NotNull(w.Tile("ALU4"));
        w.Snapshot("20-chips-palette");
    }
}
