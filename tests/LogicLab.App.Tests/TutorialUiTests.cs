using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;

namespace LogicLab.App.Tests;

public class TutorialUiTests
{
    public static TheoryData<int> Lessons => [.. Enumerable.Range(0, ExampleCircuits.All.Count(e => e.Category == ExampleCircuits.Tutorials))];

    private static MainWindow OpenLesson(int index)
    {
        var w = Ui.Open();
        w.OpenExample(ExampleCircuits.All[index]);
        Ui.Pump();
        return w;
    }

    private static void Run(MainWindow w, double seconds)
    {
        for (double t = 0; t < seconds; t += 0.015) w.Canvas.Workspace.Simulator.Run(0.015);
        w.Properties.RefreshLiveValues();
        w.Canvas.InvalidateVisual();
        Ui.Pump();
    }

    [AvaloniaTheory]
    [MemberData(nameof(Lessons))]
    public void LessonsOpen(int index)
    {
        var w = OpenLesson(index);
        Run(w, 0.3);
        Assert.NotEmpty(w.Circuit().Components);
        w.Snapshot($"90-tutorial-{index + 1:00}");
        w.Canvas.Drawing($"91-lesson-{index + 1:00}", 1);
    }

    /// <summary>The second breadboard lesson's exercise: pressing R twice turns the LED round, still in the same two holes.</summary>
    [AvaloniaFact]
    public void PressingRTwiceTurnsTheBackwardsLedRound()
    {
        var w = OpenLesson(ExampleCircuits.All.ToList().FindIndex(e => e.Name.StartsWith("Breadboard Tutorial: 2.", StringComparison.Ordinal)));
        var led = w.Circuit().Components.OfType<LightEmittingDiode>().Single(l => l.Color == "Green");
        Run(w, 0.15);
        Assert.False(led.IsLit);
        w.Click(w.At(led.Bounds.Center));
        Assert.Equal([led], w.Canvas.Selection);
        w.Key(Key.R);
        w.Key(Key.R);
        Run(w, 0.15);
        led = w.Circuit().Components.OfType<LightEmittingDiode>().Single(l => l.Color == "Green");
        Assert.True(led.IsLit);
    }
}
