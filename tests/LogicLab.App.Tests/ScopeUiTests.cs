using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using LogicLab.App.Controls;
using LogicLab.Core.Components;
using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using Xunit;

namespace LogicLab.App.Tests;

/// <summary>The oscilloscope under the workspace.</summary>
public class ScopeUiTests
{
    private static MainWindow Open(string example)
    {
        var w = Ui.Open();
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name == example));
        Ui.Pump();
        return w;
    }

    private static void Run(MainWindow w, double seconds)
    {
        for (double t = 0; t < seconds - 1e-9; t += 0.015) w.Canvas.Workspace.Simulator.Run(0.015);
        w.Scope.View.RefreshLabels();
        Ui.Pump();
    }

    private static Point InScope(MainWindow w, double x, double y) => w.Scope.View.TranslatePoint(new Point(x, y), w)!.Value;

    [AvaloniaTheory]
    [InlineData("Counter on the Oscilloscope", "84-scope-counter")]
    [InlineData("Chip: 555 on the Oscilloscope", "85-scope-555")]
    public void AnExampleWithProbesOpensWithItsOscilloscope(string example, string snapshot)
    {
        var w = Open(example);
        Assert.True(w.Scope.IsVisible);
        var canvas = new Rect(w.Canvas.Bounds.Size);
        Assert.All(w.Circuit().Components, c => Assert.True(canvas.Contains(w.Canvas.WorldToScreen(c.Bounds.Center)), $"{c} is out of sight"));
        Assert.All(w.Circuit().Components.OfType<Note>(), n => Assert.True(canvas.Contains(w.Canvas.WorldToScreen(new Point2(n.Bounds.Right, n.Bounds.Bottom)))));
        Run(w, 5);
        w.MouseMove(InScope(w, 700, 60));
        w.Snapshot(snapshot);
        var labels = w.Circuit().Probes.Select(w.Scope.View.LabelOf).ToList();
        if (example.StartsWith("Counter")) Assert.Equal(("Clock", "4 Hz, 50% high"), (labels[0].Name, labels[0].Rate));
        else Assert.StartsWith("1.5", labels[1].Rate);
        w.Close();
    }

    [AvaloniaFact]
    public void AddProbeWaitsForAClickAndUndoTakesItOff()
    {
        var w = Ui.Open();
        var clock = w.Circuit().Add(new ClockSource { X = 100, Y = 100, Label = "Tick" });
        w.Canvas.Workspace.Simulator.Settle();
        Assert.False(w.Scope.IsVisible);
        w.Key(Key.F8);
        Assert.True(w.Scope.IsVisible);
        w.Snapshot("86-scope-empty");

        w.Click(w.Scope.ProbeButton.Center(w));
        Assert.True(w.Canvas.IsProbing);
        w.Click(w.At(400, 300));                   // nothing there: it goes on waiting
        Assert.True(w.Canvas.IsProbing);
        w.Click(w.At(clock.Outputs[0].WorldPosition));
        Assert.False(w.Canvas.IsProbing);
        Assert.Same(clock.Outputs[0], Assert.Single(w.Circuit().Probes).Pin);
        Assert.Empty(w.Circuit().Wires);

        w.Key(Key.Z, KeyModifiers.Control);
        Assert.Empty(w.Circuit().Probes);
        w.Key(Key.Y, KeyModifiers.Control);
        Assert.Equal("Tick", w.Scope.View.LabelOf(Assert.Single(w.Circuit().Probes)).Name);

        w.Click(w.Scope.ProbeButton.Center(w));
        w.Canvas.Focus();
        w.Key(Key.Escape);
        Assert.False(w.Canvas.IsProbing);
        w.Key(Key.F8);
        Assert.False(w.Scope.IsVisible);
        Assert.Single(w.Circuit().Probes);
        w.Close();
    }

    [AvaloniaFact]
    public void WhatAProbeGoesOnDependsOnWhatIsThere()
    {
        var w = Open("Chip: 555 on the Oscilloscope");
        var circuit = w.Circuit();
        var board = circuit.Components.OfType<Breadboard>().Single();
        var timer = circuit.Components.OfType<Timer555>().Single();
        Assert.Same(board.Hole("F16"), w.Canvas.ProbeTarget(timer.PinNumber(3).WorldPosition));
        Assert.Same(board.Hole("A1"), w.Canvas.ProbeTarget(board.Hole("A1")!.WorldPosition));
        Assert.Null(w.Canvas.ProbeTarget(new Point2(-500, -500)));
        var resistor = circuit.Components.OfType<Resistor>().First();
        var body = resistor.LocalToWorld(resistor.Width / 2, resistor.Height / 2);
        Assert.Null(w.Canvas.ProbeTarget(body));   // between its legs there is nothing to measure

        w.OpenExample(ExampleCircuits.All.Single(e => e.Name == "Counter on the Oscilloscope"));
        var clock = w.Circuit().Components.OfType<ClockSource>().Single();
        Assert.Same(clock.Outputs[0], w.Canvas.ProbeTarget(new Point2(clock.X + 25, clock.Y + 20)));
        w.Close();
    }

    [AvaloniaFact]
    public void DraggingLooksBackAndTheWheelChangesTheScale()
    {
        var w = Open("Counter on the Oscilloscope");
        Run(w, 6);
        var view = w.Scope.View;
        double now = w.Canvas.Workspace.Simulator.Time;
        Assert.Equal((now - 2, now), (view.Window().From, view.Window().To));

        w.Drag(InScope(w, 400, 60), InScope(w, 600, 60));
        double end = view.Settings.End!.Value;
        Assert.InRange(end, 4.2, 5.7);
        Assert.True(w.Scope.LiveButton.IsVisible);
        Run(w, 1);
        Assert.Equal(end, view.Window().To);       // it stays there while time goes on
        w.Drag(InScope(w, 300, 60), InScope(w, 900, 60));
        w.Drag(InScope(w, 300, 60), InScope(w, 900, 60));
        w.Drag(InScope(w, 300, 60), InScope(w, 900, 60));
        w.Drag(InScope(w, 300, 60), InScope(w, 900, 60));
        w.Drag(InScope(w, 300, 60), InScope(w, 900, 60));
        Assert.Equal(0, view.Window().From, 1e-9); // and no further back than the beginning
        w.Click(w.Scope.LiveButton.Center(w));
        Assert.Null(view.Settings.End);

        w.MouseMove(InScope(w, 500, 60));
        w.MouseWheel(InScope(w, 500, 60), new Vector(0, 1));
        Ui.Pump();
        Assert.Equal(0.1, view.Settings.SecondsPerDivision);
        Assert.Equal(6, w.Scope.TimeBox.SelectedIndex);
        w.Scope.TimeBox.SelectedIndex = 9;
        Assert.Equal(1, view.Settings.SecondsPerDivision);
        w.Close();
    }

    [AvaloniaFact]
    public void ATriggerHoldsTheSameEdgeInTheSamePlace()
    {
        var w = Open("Counter on the Oscilloscope");
        Run(w, 5);
        w.Scope.TriggerBox.SelectedIndex = 5;
        Assert.Equal(4, w.Scope.View.Settings.Trigger);
        var q3 = w.Canvas.Workspace.Simulator.TraceOf(w.Circuit().Probes[4]);
        for (int i = 0; i < 12; i++)
        {
            Run(w, 0.37);
            var (from, to, zero) = w.Scope.View.Window();
            Assert.Equal((0.0, 1.0), (q3.At(zero - 0.01)!.Value, q3.At(zero + 0.01)!.Value));
            Assert.Equal(from + 0.2, zero, 1e-9);
            Assert.True(to <= w.Canvas.Workspace.Simulator.Time + 1e-9);
        }
        w.Close();
    }

    [AvaloniaFact]
    public void TheCrossTakesAProbeOffAndItsNameSelectsThePart()
    {
        var w = Open("Counter on the Oscilloscope");
        w.Click(InScope(w, 60, w.Scope.View.Lane(1).Center.Y));
        Assert.IsType<Counter4>(Assert.Single(w.Canvas.Selection));
        var second = w.Circuit().Probes[1];
        var cross = w.Scope.View.RemoveButton(1).Center;
        w.Click(InScope(w, cross.X, cross.Y));
        Assert.DoesNotContain(second, w.Circuit().Probes);
        Assert.Equal([0, 2, 3, 4], w.Circuit().Probes.Select(p => p.Channel)); // the others keep their colours
        w.Close();
    }

    [AvaloniaFact]
    public void ItsSettingsAreSavedWithTheFile()
    {
        var path = Path.Combine(Path.GetTempPath(), "logiclab-tests", $"{Guid.NewGuid():N}.logic");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var w = Open("Counter on the Oscilloscope");
        w.Scope.TriggerBox.SelectedIndex = 1;
        w.Scope.TimeBox.SelectedIndex = 4;
        var view = w.Canvas.GetView();
        view.Scope = w.ActiveDocument.Scope.ToSave();
        w.Canvas.Workspace.Save(path, view);
        w.Close();

        var again = Ui.Open();
        Assert.False(again.Scope.IsVisible);
        again.OpenFile(path);
        Ui.Pump();
        Assert.True(again.Scope.IsVisible);
        Assert.Equal((0.02, 0), (again.Scope.View.Settings.SecondsPerDivision, again.Scope.View.Settings.Trigger));
        Assert.Equal(5, again.Circuit().Probes.Count);
        again.Close();
        File.Delete(path);
    }

    [Theory]
    [InlineData(0, 5.05, 0, 5)]
    [InlineData(1.67, 3.33, 0, 5)]
    [InlineData(0, 0.7, 0, 1)]
    [InlineData(-3, 9, -5, 10)]
    [InlineData(0, 0, 0, 1)]
    public void ALaneHasARoundScale(double min, double max, double low, double high) => Assert.Equal((low, high), ScopeView.Scale(min, max));
}
