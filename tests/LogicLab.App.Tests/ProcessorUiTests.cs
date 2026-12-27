using Avalonia;
using Avalonia.Headless.XUnit;
using LogicLab.Core.Components;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;

namespace LogicLab.App.Tests;

/// <summary>The processor made of gates, in the window.</summary>
public class ProcessorUiTests
{
    [AvaloniaTheory]
    [InlineData("8-Bit Processor: Fibonacci", 3)]
    [InlineData("8-Bit Processor: Multiply", 20)]
    [InlineData("8-Bit Processor: Prime Numbers", 0.3)]
    [InlineData("6502 from Gates: Fibonacci", 10)]
    [InlineData("6502 from Gates: Prime Numbers", 0.3)]
    [InlineData("6502 from Gates: Dice", 0.3)]
    [InlineData("6502 from Gates: Tiny Tapeout", 2)]
    public void RunsInTheWindow(string example, double seconds)
    {
        var w = Ui.Open();
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name == example));
        Ui.Pump();
        for (double t = 0; t < seconds; t += 0.015) w.Canvas.Workspace.Simulator.Run(0.015);
        w.Canvas.InvalidateVisual();
        Ui.Pump();
        var view = new Rect(w.Canvas.Bounds.Size);
        Assert.All(w.Circuit().Components, c => // it all fits
        {
            Assert.True(view.Contains(w.Canvas.WorldToScreen(new Point2(c.Bounds.X, c.Bounds.Y))));
            Assert.True(view.Contains(w.Canvas.WorldToScreen(new Point2(c.Bounds.Right, c.Bounds.Bottom))));
        });
        w.Snapshot($"100-{example.ToLowerInvariant().Replace(": ", "-").Replace(' ', '-')}");
        Assert.False(w.Canvas.Workspace.Simulator.IsUnstable);
    }

    [AvaloniaTheory]
    [InlineData("8-Bit Processor: Fibonacci", 13)]
    [InlineData("6502 from Gates: Prime Numbers", 31)]
    [InlineData("6502 from Gates: Tiny Tapeout", 33)]
    public void EveryChipInItOpens(string example, int count)
    {
        var w = Ui.Open();
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name == example));
        var project = w.ActiveDocument;
        var chips = project.Workspace.Circuit.Chips.All.ToList();
        Assert.Equal(count, chips.Count);
        foreach (var chip in chips)
        {
            w.EditChip(chip);
            Ui.Pump();
            Assert.Equal(chip.Id, w.Circuit().Chip!.Id);
            w.Snapshot($"101-inside-{chip.Name.ToLowerInvariant().Replace(' ', '-')}");
            Assert.True(w.CloseDocumentAsync(w.ActiveDocument).Result); // unchanged, so nothing is asked
            Assert.Equal(project, w.ActiveDocument);
        }
    }
}
