using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using LogicLab.Core.Components;
using LogicLab.Core.Examples;

namespace LogicLab.App.Tests;

public class TabsUiTests
{
    private static Example ExampleNamed(string name) => ExampleCircuits.All.Single(e => e.Name == name);

    private static List<Border> TabBorders(MainWindow w) =>
        w.Tabs.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("doctab")).ToList();

    private static string SaveExample(string name)
    {
        var ws = new Workspace();
        ws.Load(ExampleNamed(name).Build(), name);
        var path = Path.Combine(Path.GetTempPath(), "logiclab-tests", $"{name.Replace(' ', '-')}-{Guid.NewGuid():N}.logic");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        ws.Save(path, new());
        return path;
    }

    [AvaloniaFact]
    public void TabStripOnlyAppearsWithTwoOrMoreDocuments()
    {
        var w = Ui.Open();
        Assert.False(w.Tabs.IsVisible);

        w.OpenExample(ExampleNamed("Half Adder")); // replaces the untouched blank document
        Assert.Single(w.Documents);
        Assert.False(w.Tabs.IsVisible);

        w.OpenExample(ExampleNamed("2-bit Adder"));
        Ui.Pump();
        Assert.Equal(2, w.Documents.Count);
        Assert.True(w.Tabs.IsVisible);
        Assert.Equal(2, TabBorders(w).Count);
        Assert.Equal("2-bit Adder", w.Canvas.Workspace.DisplayName);
        w.Snapshot("22-tabs");

        w.Click(TabBorders(w)[0].Center(w));
        Assert.Same(w.Documents[0], w.ActiveDocument);
        Assert.Equal("Half Adder", w.Canvas.Workspace.DisplayName);

        w.Key(Key.W, KeyModifiers.Control);
        Assert.Single(w.Documents);
        Assert.False(w.Tabs.IsVisible);
        Assert.Equal("2-bit Adder", w.Canvas.Workspace.DisplayName);
    }

    [AvaloniaFact]
    public void EachTabKeepsItsOwnCircuitUndoAndView()
    {
        var w = Ui.Open();
        w.Canvas.Workspace.Edit(() => w.Circuit().Add(new Gate(GateKind.And) { X = 100, Y = 100 }));
        w.Canvas.ZoomBy(2);
        var first = w.ActiveDocument;

        w.Key(Key.N, KeyModifiers.Control);
        Assert.Equal(2, w.Documents.Count);
        Assert.Equal("Untitled 2", w.Canvas.Workspace.DisplayName);
        Assert.Empty(w.Circuit().Components);
        Assert.False(w.Canvas.Workspace.History.CanUndo);

        w.Canvas.Focus();
        w.Key(Key.Tab, KeyModifiers.Control); // back to the first tab
        Assert.Same(first, w.ActiveDocument);
        Assert.Single(w.Circuit().Components);
        Assert.Equal(2, w.Canvas.Zoom, 3);

        w.Key(Key.Z, KeyModifiers.Control);
        Assert.Empty(w.Circuit().Components);
    }

    [AvaloniaFact]
    public void OpeningAnOpenFileSwitchesToItsTab()
    {
        var path = SaveExample("Majority Vote");
        var w = Ui.Open();
        w.OpenFile(path);
        w.OpenExample(ExampleNamed("2-to-4 Decoder"));
        Assert.Equal(2, w.Documents.Count);

        w.OpenFile(path);
        Assert.Equal(2, w.Documents.Count);
        Assert.Equal(Path.GetFileName(path), w.Canvas.Workspace.DisplayName);
    }

    [AvaloniaFact]
    public async Task OpenedAndSavedFilesAppearInOpenRecent()
    {
        var recent = new RecentFiles(Ui.TempStorePath());
        var a = SaveExample("Half Adder");
        var b = SaveExample("Full Adder");
        var w = Ui.Open(recent);
        Assert.Equal("No recent files", ((MenuItem)w.RecentMenu.ItemsSource!.Cast<object>().Single()).Header);

        w.OpenFile(a);
        w.OpenFile(b);
        Assert.Equal([b, a], recent.Paths);
        var headers = w.RecentMenu.ItemsSource!.OfType<MenuItem>().Select(i => i.Header as string).ToList();
        Assert.Contains(headers, h => h!.Contains(Path.GetFileName(b)));
        Assert.Contains(headers, h => h == "_Clear Recent Files");

        // A recent file that has since been deleted drops off the list when clicked.
        Assert.True(await w.CloseDocumentAsync(w.Documents.Single(d => d.Workspace.FilePath == a)));
        File.Delete(a);
        w.OpenFile(a);
        Assert.Equal([b], recent.Paths);
        foreach (var dialog in w.OwnedWindows.ToList()) dialog.Close(); // the "could not open" message
    }
}
