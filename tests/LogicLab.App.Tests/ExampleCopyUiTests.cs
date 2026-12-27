using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using LogicLab.Core.Components;
using LogicLab.Core.Examples;

namespace LogicLab.App.Tests;

/// <summary>Lessons and examples are there to play with: they can always be put back, and are never overwritten.</summary>
public class ExampleCopyUiTests
{
    private static MainWindow OpenExample(string start)
    {
        var w = Ui.Open();
        w.OpenExample(ExampleCircuits.All.First(e => e.Name.StartsWith(start, StringComparison.Ordinal)));
        Ui.Pump();
        return w;
    }

    private static void DeleteEverything(MainWindow w)
    {
        w.Key(Key.A, KeyModifiers.Control);
        w.Key(Key.Delete);
        Assert.Empty(w.Circuit().Components);
    }

    private static Button PanelButton(MainWindow w, string text) =>
        w.Properties.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == text);

    private static List<string> Texts(Visual root) => [.. root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")];

    [AvaloniaTheory]
    [InlineData("Gates Tutorial: 5.", "lesson")]
    [InlineData("Breadboard Tutorial: 2.", "lesson")]
    [InlineData("Counter", "example")]
    public void StartAgainPutsItBackAndUndoBringsTheChangesBack(string name, string what)
    {
        var w = OpenExample(name);
        int parts = w.Circuit().Components.Count, wires = w.Circuit().Wires.Count;
        Assert.True(w.StartAgainMenu.IsEnabled);
        Assert.Contains(what, (string)w.StartAgainMenu.Header!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Texts(w.Properties), t => t.Contains($"the original {what} is always in the Library"));
        w.Snapshot($"110-start-again-{what}");

        DeleteEverything(w);
        var again = PanelButton(w, "Start again");
        w.Click(again.TranslatePoint(new Point(again.Bounds.Width / 2, again.Bounds.Height / 2), w)!.Value);
        Assert.Equal((parts, wires), (w.Circuit().Components.Count, w.Circuit().Wires.Count));
        Assert.False(w.Canvas.Workspace.IsDirty);

        w.Key(Key.Z, KeyModifiers.Control);
        Assert.Empty(w.Circuit().Components);
        Assert.True(w.Canvas.Workspace.IsDirty);
        Assert.True(w.StartAgainMenu.IsEnabled);
    }

    [AvaloniaTheory]
    [InlineData("Gates Tutorial: 1.", "Gates Tutorial 1 - On and off (my copy)")]
    [InlineData("Ben Eater: D Latch", "Ben Eater - D Latch (my copy)")]
    [InlineData("Counter", "Counter (my copy)")]
    public void SavingSuggestsACopy(string name, string file)
    {
        var options = OpenExample(name).SaveOptions();
        Assert.Equal(("Save your own copy", file), (options.Title, options.SuggestedFileName));
    }

    [AvaloniaFact]
    public void EveryExampleHasANameAFileCanHave()
    {
        foreach (var example in ExampleCircuits.All)
        {
            var workspace = new Workspace();
            workspace.Load(example);
            Assert.Equal(-1, workspace.SuggestedName.IndexOfAny(['\\', '/', ':', '*', '?', '"', '<', '>', '|']));
            Assert.Equal(workspace.SuggestedName, workspace.SuggestedName.Trim(' ', '.'));
        }
        var other = new Workspace("What: is 1/2?");
        Assert.Equal("What - is 1-2-", other.SuggestedName);
    }

    [AvaloniaFact]
    public void ASavedCopyIsAnOrdinaryFile()
    {
        var w = OpenExample("Counter");
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.logic");
        try
        {
            w.Canvas.Workspace.Save(path, w.Canvas.GetView());
            Ui.Pump();
            Assert.Null(w.Canvas.Workspace.Example);
            Assert.False(w.StartAgainMenu.IsEnabled);
            Assert.DoesNotContain(Texts(w.Properties), t => t.Contains("always in the Library"));
            Assert.Equal("Save circuit", w.SaveOptions().Title);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [AvaloniaTheory]
    [InlineData(true, "Keep a copy of your changes?", "Save a Copy…")]
    [InlineData(false, "Save changes?", "Save")]
    public async Task ClosingAsksWhatItMeans(bool example, string title, string save)
    {
        var w = example ? OpenExample("Gates Tutorial: 5.") : Ui.Open();
        if (example) DeleteEverything(w);
        else w.Canvas.Workspace.Edit(() => w.Circuit().Add(new Led()));
        var closing = w.CloseDocumentAsync(w.ActiveDocument);
        Ui.Pump();
        var dialog = w.OwnedWindows.Single();
        Assert.Equal(title, dialog.Title);
        Assert.Equal([save, "Don't Save", "Cancel"], dialog.GetVisualDescendants().OfType<Button>().Select(b => b.Content as string));
        if (example)
        {
            Assert.Contains(dialog.GetVisualDescendants().OfType<SelectableTextBlock>(), t => t.Text!.Contains("The lesson itself always stays as it was"));
            Ui.Snapshot(dialog, "111-keep-a-copy");
        }
        dialog.Close();
        Assert.False(await closing); // closing the question cancels
    }

    /// <summary>The same parts come back, so a program editor that is open still has its chip.</summary>
    [AvaloniaTheory]
    [InlineData("HT46R47 Light Chaser")]
    [InlineData("8-Bit Processor: Multiply")]
    public void StartAgainBringsBackTheSameParts(string name)
    {
        var w = OpenExample(name);
        var workspace = w.Canvas.Workspace;
        string before = workspace.Snapshot();
        for (int i = 0; i < 40; i++) workspace.Simulator.Run(0.015);
        workspace.Edit(() => w.Circuit().Remove(w.Circuit().Components[^1]));
        Assert.NotEqual(before, workspace.Snapshot());
        workspace.StartAgain();
        Assert.Equal(before, workspace.Snapshot());
    }

    [AvaloniaFact]
    public void ANewProjectCannotStartAgain()
    {
        var w = Ui.Open();
        Assert.False(w.StartAgainMenu.IsEnabled);
        w.Canvas.Workspace.StartAgain();
        Assert.Empty(w.Circuit().Components);
    }
}
