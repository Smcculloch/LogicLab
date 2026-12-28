using System.Globalization;
using Avalonia.Headless.XUnit;
using LogicLab.Core.Electronics;
using LogicLab.Core.Model;

namespace LogicLab.App.Tests;

public class InsideViewUiTests
{
    /// <summary>Every material, and the diode and both transistors in each state, drawn while a current flows.</summary>
    [AvaloniaFact]
    public void TheInsideOfEveryPartIsDrawn()
    {
        var w = Ui.Open();
        var circuit = w.Circuit();
        T At<T>(T part, double x, double y, string label = "") where T : Component
        {
            (part.X, part.Y, part.Label) = (x, y, label);
            return circuit.Add(part);
        }
        var battery = At(new Battery { Voltage = 5 }, -200, 200);
        void Loop(Pin plus, Pin minus, double x, double y)
        {
            var resistor = At(new Resistor { Resistance = 1000 }, x, y);
            circuit.Connect(battery.Positive, resistor.Terminals[0]);
            circuit.Connect(resistor.Terminals[1], plus);
            circuit.Connect(minus, battery.Negative);
        }

        string[] materials = [MaterialSample.Copper, MaterialSample.Glass, MaterialSample.Silicon, MaterialSample.NType, MaterialSample.PType];
        for (int i = 0; i < materials.Length; i++)
        {
            var sample = At(new MaterialSample { Material = materials[i] }, i * 230, 0, materials[i]);
            Loop(sample.Terminals[0], sample.Terminals[1], i * 230, -60);
        }
        for (int i = 0; i < 3; i++)
        {
            var diode = At(new Diode { ShowsInside = true }, i * 280, 180, new[] { "Forward", "Backwards", "Nothing" }[i]);
            if (i < 2) Loop(i == 0 ? diode.Anode : diode.Cathode, i == 0 ? diode.Cathode : diode.Anode, i * 280, 140);
        }
        foreach (bool p in new[] { false, true })
            for (int i = 0; i < 4; i++)
            {
                double volts = new[] { 0, 1.4, 2.4, 5 }[i];
                var m = At(new Mosfet(p) { ShowsInside = true }, i * 290, p ? 600 : 380, string.Create(CultureInfo.InvariantCulture, $"{(p ? "P" : "N")} at {volts} V"));
                Loop(p ? m.Source : m.Drain, p ? m.Drain : m.Source, i * 290, p ? 570 : 350);
                var gate = At(new Battery { Voltage = Math.Max(volts, 0.1) }, -400 - 80 * i, p ? 600 : 380);
                circuit.Connect(p ? gate.Negative : gate.Positive, m.Gate);
                circuit.Connect(p ? gate.Positive : gate.Negative, m.Source);
            }

        for (double t = 0; t < 1.5; t += 0.015) w.Canvas.Workspace.Simulator.Run(0.015);
        w.Canvas.FitToContent();
        Ui.Pump();
        w.Canvas.Drawing("130-inside");
        Assert.All(circuit.Components.OfType<Mosfet>(), m => Assert.Equal(m.Label.EndsWith("2.4 V") || m.Label.EndsWith("5 V"), m.IsOn));
    }
}
