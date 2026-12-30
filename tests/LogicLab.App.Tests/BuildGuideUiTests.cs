using Avalonia.Headless.XUnit;
using Avalonia.Input;
using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;

namespace LogicLab.App.Tests;

/// <summary>File > Build Guide, beside the board.</summary>
public class BuildGuideUiTests
{
    [AvaloniaFact]
    public void TheGuideShowsStepsOnTheBoardAndFollowsEdits()
    {
        var w = Ui.Open();
        Assert.False(w.BuildGuideMenu.IsEnabled);
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name.StartsWith("Breadboard Tutorial: 10.", StringComparison.Ordinal)));
        Ui.Pump();
        Assert.True(w.BuildGuideMenu.IsEnabled);
        var guide = w.OpenBuildGuide();
        Ui.Pump();
        Assert.Same(guide, w.OpenBuildGuide());
        guide.Snapshot("136-build-guide");

        // Ticking a step off shows the next one on the board.
        int count = guide.Steps.Count;
        Assert.StartsWith($"{count} steps", guide.Progress);
        guide.Steps[0].Box.IsChecked = true;
        Assert.Equal($"1 of {count} steps done", guide.Progress);
        Assert.IsType<Ic7408>(Assert.Single(w.Canvas.Selection));
        guide.Steps[1].Box.IsChecked = true;
        Assert.Same(guide.Steps[2].Step.Wire, w.Canvas.SelectedWire);
        Assert.NotNull(w.Canvas.SelectedWire);
        w.Snapshot("136-build-guide-board");

        // A wire taken away is a step less, and ticks stay, also when the guide is closed.
        w.Key(Key.Delete);
        guide.Rebuild();
        Assert.Equal($"2 of {count - 1} steps done", guide.Progress);
        guide.Close();
        guide = w.OpenBuildGuide();
        Assert.Equal($"2 of {count - 1} steps done", guide.Progress);

        string page = w.GuidePage(BuildGuide.For(w.Circuit()));
        Assert.Contains("data:image/png;base64,iVBOR", page);
        if (Environment.GetEnvironmentVariable("LOGICLAB_SCREENSHOTS") is { Length: > 0 } folder) File.WriteAllText(Path.Combine(folder, "136-build-guide.html"), page);
        guide.Close();
    }
}
