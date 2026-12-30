using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;

namespace LogicLab.App.Tests;

/// <summary>The multimeter with a dial, in the window: the lesson about it as someone goes through it with the mouse.</summary>
public class MultimeterUiTests
{
    private static string Texts(MainWindow w) => string.Join("\n", w.Properties.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));

    private static void Advance(MainWindow w, double seconds)
    {
        for (double t = 0; t < seconds; t += 0.015) w.Canvas.Workspace.Simulator.Run(0.015);
        Ui.Pump();
    }

    private static Point On(MainWindow w, Multimeter meter, MeterDial dial)
    {
        double angle = Multimeter.AngleOf(dial) * Math.PI / 180, radius = Multimeter.DialRadius + 14;
        var at = meter.LocalToWorld(Multimeter.DialCenter.X + radius * Math.Sin(angle), Multimeter.DialCenter.Y - radius * Math.Cos(angle));
        return w.At(at.X, at.Y);
    }

    [AvaloniaFact]
    public void TheLessonWithTheMouse()
    {
        var w = Ui.Open();
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name.StartsWith("Breadboard Tutorial: 4.", StringComparison.Ordinal)));
        Ui.Pump();
        w.Snapshot("150-multimeter-lesson");
        Multimeter Meter() => w.Circuit().Components.OfType<Multimeter>().Single();
        var board = w.Circuit().Components.OfType<Breadboard>().Single();

        w.Click(On(w, Meter(), MeterDial.DcVolts));
        Advance(w, 0.1);
        Assert.Equal(MeterDial.DcVolts, Meter().Dial);
        Assert.Equal("2.500", Meter().Display.Digits);
        w.Properties.RefreshLiveValues();
        Assert.Contains("MEASURING VOLTS", Texts(w));
        Assert.Contains("2.500 V", Texts(w));
        w.Snapshot("151-multimeter-volts");

        // Turned on the meter, the list in the panel follows, and the other way round.
        w.Click(On(w, Meter(), MeterDial.MilliAmps));
        w.Properties.RefreshLiveValues();
        var list = w.Properties.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Items.Contains("V⎓"));
        Assert.Equal("mA", list.SelectedItem);
        Assert.Contains("MEASURING CURRENT", Texts(w));
        list.SelectedItem = "V⎓";
        Assert.Equal(MeterDial.DcVolts, Meter().Dial);
        w.Click(On(w, Meter(), MeterDial.MilliAmps));

        // Both leads to the gap: select the wire, then drag the end that is in the board.
        void Move(Pin lead, string to)
        {
            var wire = lead.Wires.Single();
            var from = (wire.From == lead ? wire.To : wire.From).WorldPosition;
            var hole = board.Hole(to)!.WorldPosition;
            w.Click(w.At(from.X, from.Y));
            w.Drag(w.At(from.X, from.Y), w.At(hole.X, hole.Y));
        }
        Move(Meter().Red, "I21");
        Move(Meter().Common, "I23");
        Advance(w, 0.3);
        Assert.True(w.Circuit().Components.OfType<LightEmittingDiode>().Single().IsLit);
        Assert.Equal("9.24", Meter().Display.Digits);
        w.Snapshot("152-multimeter-current");
        w.Canvas.Drawing("155-multimeter-large", 2);
    }

    [AvaloniaFact]
    public void ABlownFuseIsReplacedFromThePanel()
    {
        var w = Ui.Open();
        var circuit = w.Circuit();
        var battery = circuit.Add(new Battery { X = 0, Y = 0, Voltage = 5 });
        var meter = circuit.Add(new Multimeter { X = 200, Y = 0, Dial = MeterDial.MilliAmps });
        circuit.Connect(battery.Positive, meter.Red);
        circuit.Connect(battery.Negative, meter.Common);
        Advance(w, 0.5);
        Assert.True(meter.IsFuseBlown);
        w.Click(w.At(300, 20));
        w.Properties.RefreshLiveValues();
        Assert.Contains("The fuse has blown", Texts(w));
        w.Snapshot("153-multimeter-fuse");
        circuit.Disconnect(battery.Positive.Wires.Single());
        w.Properties.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Replace fuse").RaiseEvent(new(Button.ClickEvent));
        Assert.False(w.Circuit().Components.OfType<Multimeter>().Single().IsFuseBlown);

        // The beep can be seen.
        meter = w.Circuit().Components.OfType<Multimeter>().Single();
        var wire = w.Circuit().Add(new Resistor { X = 60, Y = 300, Resistance = 1 });
        foreach (var old in meter.Terminals.SelectMany(t => t.Wires).ToList()) w.Circuit().Disconnect(old);
        w.Circuit().Connect(wire.Terminals[0], meter.Red);
        w.Circuit().Connect(wire.Terminals[1], meter.Common);
        w.Click(On(w, meter, MeterDial.Diode));
        w.Click(w.At(meter.X + Multimeter.SelectButton.Center.X, meter.Y + Multimeter.SelectButton.Center.Y));
        Advance(w, 0.05);
        Assert.True(meter.IsBeeping);
        w.Snapshot("154-multimeter-beep");
    }
}
