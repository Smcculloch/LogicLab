using System.Globalization;
using Avalonia.Headless.XUnit;
using LogicLab.App.Controls;
using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;

namespace LogicLab.App.Tests;

/// <summary>
/// Takes the pictures in the README. After a change to how the window looks, run this class with LOGICLAB_SCREENSHOTS
/// set and copy the readme-*.png files to docs. Without it there is nothing to do.
/// </summary>
public class ReadmePictures
{
    private static MainWindow? Open(string example, bool library)
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LOGICLAB_SCREENSHOTS"))) return null;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture; // as in the app
        var w = Ui.Open();
        if (library) w.Click(w.LibraryPage.Center(w));
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name.StartsWith(example, StringComparison.Ordinal)));
        Ui.Pump();
        return w;
    }

    private static void Run(MainWindow w, double seconds)
    {
        for (double t = 0; t < seconds; t += 0.015) w.Canvas.Workspace.Simulator.Run(0.015);
    }

    private static void Take(MainWindow w, string name)
    {
        w.Properties.RefreshLiveValues();
        w.Canvas.InvalidateVisual();
        w.Snapshot(name);
    }

    private static void LookAt(MainWindow w, Point2 centre, double zoom)
    {
        var size = w.Canvas.Bounds.Size;
        w.Canvas.SetView(new() { Zoom = zoom, PanX = size.Width / 2 - centre.X * zoom, PanY = size.Height / 2 - centre.Y * zoom });
        Ui.Pump();
    }

    [AvaloniaFact]
    public void Breadboard()
    {
        if (Open("Breadboard Tutorial: 10.", library: true) is not { } w) return;
        Run(w, 1.5);
        var light = w.Circuit().Components.OfType<LightEmittingDiode>().Single();
        for (int i = 0; i < 100 && !light.IsLit; i++) Run(w, 0.015); // it blinks
        Run(w, 0.1);
        Take(w, "readme-breadboard");
    }

    [AvaloniaFact]
    public void Computer()
    {
        if (Open("6502 Computer: Hello, World", library: false) is not { } w) return;
        var lcd = w.Circuit().Components.OfType<Lcd1602>().Single();
        for (int i = 0; i < 100 && lcd.Line(0).TrimEnd() != "Hello, world!"; i++) Run(w, 0.3);
        Take(w, "readme-6502");
    }

    [AvaloniaFact]
    public void Transistor()
    {
        if (Open("Transistor Tutorial: 4.", library: true) is not { } w) return;
        foreach (var control in w.Circuit().Components.OfType<TwoWaySwitch>().Where(s => s.Label == "Switch"))
        {
            control.IsUp = true;
            w.Circuit().MarkDirty(control);
        }
        var knob = w.Circuit().Components.OfType<Potentiometer>().Single();
        w.Circuit().SetProperty(knob, "Position", "30");
        Run(w, 2.5);
        LookAt(w, new Point2(knob.Bounds.Center.X - 32, knob.Bounds.Center.Y - 130), 0.93);
        Take(w, "readme-transistor");
    }
}
