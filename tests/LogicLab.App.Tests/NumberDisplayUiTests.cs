using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using LogicLab.Core.Components;
using LogicLab.Core.Model;

namespace LogicLab.App.Tests;

public class NumberDisplayUiTests
{
    /// <summary>All four sides in decimal, hexadecimal and binary, and upside down, showing the same number.</summary>
    [AvaloniaFact]
    public void ShowsTheSameNumberWhateverSideTheInputsAreOn()
    {
        var w = Ui.Open();
        var circuit = new Circuit();
        string[] bases = [.. NumberDisplay.Bases, NumberDisplay.Decimal];
        for (int row = 0; row < bases.Length; row++)
            for (int side = 0; side < 4; side++)
            {
                double x = 420 * side, y = 260 * row;
                var dip = circuit.Add(new DipSwitch { X = x, Y = y, Value = 13 });
                var display = circuit.Add(new NumberDisplay { X = x + 140, Y = y + 20, Label = $"{(PinSide)side}" });
                display.SetProperty("InputSide", ((PinSide)side).ToString());
                display.SetProperty("Base", bases[row]);
                if (row == 3) display.Rotation = 2;
                for (int i = 0; i < 4; i++) circuit.Connect(dip.Outputs[i], display.Inputs[i]);
            }
        w.Canvas.Workspace.Load(circuit, "Displays");
        w.Canvas.SetView(null);
        Ui.Pump();
        w.Snapshot("120-number-display-sides");
        Assert.All(circuit.Components.OfType<NumberDisplay>(), d =>
        {
            Assert.Equal(13, d.RawValue);
            Assert.Equal((d.InputSide, d.Rotation) is (PinSide.Top, 0) or (PinSide.Bottom, 2), Rendering.ComponentRenderer.LabelGoesBelow(d));
        });
    }

    [AvaloniaFact]
    public void TheSettingMovesTheInputsAndUndoes()
    {
        var w = Ui.Open();
        var display = w.Circuit().Add(new NumberDisplay { X = 100, Y = 100 });
        w.Click(w.At(display.Bounds.Center));
        Assert.Equal([display], w.Canvas.Selection);
        var choice = w.Properties.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Items.Contains("Bottom"));
        Assert.Equal("Left", choice.SelectedItem);
        choice.SelectedItem = "Bottom";
        Ui.Pump();
        Assert.Equal(PinSide.Bottom, display.InputSide);
        Assert.True(w.Canvas.Workspace.Undo());
        Assert.Equal(PinSide.Left, w.Circuit().Components.OfType<NumberDisplay>().Single().InputSide);
    }
}
