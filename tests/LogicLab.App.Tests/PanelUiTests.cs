using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using LogicLab.Core.Components;

namespace LogicLab.App.Tests;

public class PanelUiTests
{
    [AvaloniaFact]
    public void PropertiesPanelEditsInputCountAndLabel()
    {
        var w = Ui.Open();
        var gate = w.Circuit().Add(new Gate(GateKind.And) { X = 200, Y = 200 });
        w.Click(w.At(gate.Bounds.Center));

        var inputs = w.Properties.GetVisualDescendants().OfType<NumericUpDown>().Single();
        inputs.Value = 5;
        Ui.Pump();
        Assert.Equal(5, gate.InputCount);
        Assert.Equal(5, gate.Inputs.Count);

        var label = w.Properties.GetVisualDescendants().OfType<TextBox>().First();
        label.Text = "Majority";
        label.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        Ui.Pump();
        Assert.Equal("Majority", gate.Label);
        w.Snapshot("21-properties");

        w.Canvas.Focus();
        w.Key(Key.Z, KeyModifiers.Control);
        var restored = Assert.IsType<Gate>(Assert.Single(w.Circuit().Components));
        Assert.Equal("", restored.Label);
        Assert.Equal(5, restored.InputCount);
    }

    [AvaloniaFact]
    public void RightDragPans()
    {
        var w = Ui.Open();
        var before = w.Canvas.WorldToScreen(new(0, 0));
        w.Drag(w.At(100, 100), w.At(200, 160), MouseButton.Right);
        var after = w.Canvas.WorldToScreen(new(0, 0));
        Assert.Equal(before.X + 100, after.X, 3);
        Assert.Equal(before.Y + 60, after.Y, 3);
    }

    [AvaloniaFact]
    public void WheelAndTouchpadScrollWhileCtrlWheelZooms()
    {
        var w = Ui.Open();
        var pointer = w.At(300, 300);
        Point Origin() => w.Canvas.WorldToScreen(new(0, 0));
        var start = Origin();

        w.MouseWheel(pointer, new Vector(0, -1)); // wheel down one notch: content moves up
        Ui.Pump();
        Assert.Equal(start.Y - CircuitCanvasStep, Origin().Y, 3);
        Assert.Equal(1, w.Canvas.Zoom, 3);

        w.MouseWheel(pointer, new Vector(-0.5, 0)); // half-notch horizontal touchpad swipe
        Ui.Pump();
        Assert.Equal(start.X - CircuitCanvasStep / 2, Origin().X, 3);

        w.MouseWheel(pointer, new Vector(0, 1), RawInputModifiers.Shift); // Shift+wheel scrolls sideways
        Ui.Pump();
        Assert.Equal(start.X + CircuitCanvasStep / 2, Origin().X, 3);
        Assert.Equal(start.Y - CircuitCanvasStep, Origin().Y, 3);

        var anchor = w.At(300, 300);
        w.MouseWheel(anchor, new Vector(0, 1), RawInputModifiers.Control); // Ctrl+wheel (and Windows pinch) zooms
        Ui.Pump();
        Assert.True(w.Canvas.Zoom > 1.1);
        Assert.Equal(anchor.X, w.At(300, 300).X, 3); // around the pointer

        var beforeArrow = Origin();
        w.Canvas.Focus();
        w.Key(Key.Right); // nothing selected: arrow keys scroll
        Assert.True(Origin().X < beforeArrow.X);
    }

    private const double CircuitCanvasStep = Controls.CircuitCanvas.WheelScrollStep;

    [AvaloniaFact]
    public void ScrollBarsAppearWhenNeededAndScrollTheView()
    {
        const Controls.CircuitCanvas.ScrollAxis vertical = Controls.CircuitCanvas.ScrollAxis.Vertical;
        const Controls.CircuitCanvas.ScrollAxis horizontal = Controls.CircuitCanvas.ScrollAxis.Horizontal;
        var w = Ui.Open();
        Assert.Null(w.Canvas.GetScrollThumb(vertical)); // empty workspace: nothing to scroll

        w.OpenExample(Core.Examples.ExampleCircuits.All.Single(e => e.Name == "4-bit Ripple-Carry Adder"));
        w.Canvas.ZoomBy(3);
        Ui.Pump();
        var thumb = w.Canvas.GetScrollThumb(vertical) ?? throw new Xunit.Sdk.XunitException("no vertical scroll bar");
        Assert.NotNull(w.Canvas.GetScrollThumb(horizontal));
        w.Snapshot("23-scrollbars");

        Point Origin() => w.Canvas.WorldToScreen(new(0, 0));
        var start = Origin();
        var grab = w.Canvas.TranslatePoint(thumb.Center, w)!.Value;
        w.Drag(grab, new Point(grab.X, grab.Y + 80)); // drag the thumb down: content moves up
        Assert.True(Origin().Y < start.Y - 50);
        Assert.Equal(start.X, Origin().X, 3);

        var hThumb = w.Canvas.GetScrollThumb(horizontal)!.Value;
        var beforeX = Origin().X;
        var hGrab = w.Canvas.TranslatePoint(hThumb.Center, w)!.Value;
        w.Drag(hGrab, new Point(hGrab.X + 80, hGrab.Y));
        Assert.True(Origin().X < beforeX - 50);

        // Clicking the empty track jumps there: the very end of the track shows the end of the circuit.
        var track = w.Canvas.TranslatePoint(new Point(w.Canvas.Bounds.Width - 6, w.Canvas.Bounds.Height - 20), w)!.Value;
        w.Click(track);
        var end = w.Canvas.GetScrollThumb(vertical)!.Value;
        Assert.True(end.Bottom > w.Canvas.Bounds.Height - 25);

        Assert.False(w.Canvas.Workspace.IsDirty);
        Assert.Empty(w.Canvas.Selection);
    }

    [AvaloniaFact]
    public void SaveAndReopenThroughTheWindow()
    {
        var w = Ui.Open();
        var ws = w.Canvas.Workspace;
        ws.Load(Core.Examples.ExampleCircuits.All.First(e => e.Name == "Counter").Build(), "Counter");
        ws.Simulator.StepClock();
        ws.Simulator.StepClock();
        ws.Simulator.StepClock();
        var path = Path.Combine(Path.GetTempPath(), $"logiclab-{Guid.NewGuid():N}.logic");
        try
        {
            ws.Save(path, w.Canvas.GetView());
            Assert.False(ws.IsDirty);
            Assert.Equal(Path.GetFileName(path), ws.DisplayName);

            w.Canvas.Workspace.New();
            Assert.Empty(w.Circuit().Components);

            w.OpenFile(path);
            var counter = w.Circuit().Components.OfType<Counter4>().Single();
            Assert.Equal(3, counter.Value);
            Assert.Equal(7, w.Circuit().Components.Count);
            Assert.StartsWith(Path.GetFileName(path), w.Title);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [AvaloniaFact]
    public void DroppingAWireBackOnItsPinIsNotAnEdit()
    {
        var w = Ui.Open();
        var circuit = w.Circuit();
        w.Canvas.Workspace.Edit(() =>
        {
            var s = circuit.Add(new Core.Components.ToggleSwitch { X = 60, Y = 60 });
            var l = circuit.Add(new Led { X = 260, Y = 60 });
            circuit.Connect(s.Outputs[0], l.Inputs[0]);
        });
        w.Canvas.Workspace.History.Clear();
        var led = circuit.Components.OfType<Led>().Single();
        var pin = w.At(led.Inputs[0].WorldPosition);

        // Pick the wire end up and put it straight back.
        w.MouseMove(pin);
        w.MouseDown(pin, MouseButton.Left);
        w.MouseMove(new Point(pin.X - 40, pin.Y + 30));
        w.MouseMove(pin);
        w.MouseUp(pin, MouseButton.Left);
        Ui.Pump();

        Assert.Single(circuit.Wires);
        Assert.False(w.Canvas.Workspace.History.CanUndo);
    }
}
