using Avalonia.Headless.XUnit;
using LogicLab.Core.Components;
using LogicLab.Core.Examples;

namespace LogicLab.App.Tests;

/// <summary>The processor made of gates, in the window.</summary>
public class ProcessorUiTests
{
    [AvaloniaTheory]
    [InlineData("Fibonacci", 3)]
    [InlineData("Multiply", 20)]
    [InlineData("Prime Numbers", 0.3)]
    public void RunsInTheWindow(string program, double seconds)
    {
        var w = Ui.Open();
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name == $"8-Bit Processor: {program}"));
        Ui.Pump();
        for (double t = 0; t < seconds; t += 0.015) w.Canvas.Workspace.Simulator.Run(0.015);
        w.Canvas.InvalidateVisual();
        Ui.Pump();
        w.Snapshot($"100-processor-{program.ToLowerInvariant().Replace(' ', '-')}");
        Assert.False(w.Canvas.Workspace.Simulator.IsUnstable);
    }

    [AvaloniaFact]
    public void EveryChipInItOpens()
    {
        var w = Ui.Open();
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name == "8-Bit Processor: Fibonacci"));
        var project = w.ActiveDocument;
        var chips = project.Workspace.Circuit.Chips.All.ToList();
        Assert.Equal(13, chips.Count);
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
