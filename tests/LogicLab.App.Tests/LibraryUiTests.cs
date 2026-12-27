using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using LogicLab.Core.Components;
using LogicLab.Core.Examples;

namespace LogicLab.App.Tests;

/// <summary>The Library in the sidebar: courses and examples, one click away.</summary>
public class LibraryUiTests
{
    private static MainWindow Open(Preferences? preferences = null)
    {
        var w = Ui.Open(preferences: preferences);
        w.Click(w.LibraryPage.Center(w));
        Assert.True(w.Library.IsEffectivelyVisible);
        Assert.False(w.Palette.IsEffectivelyVisible);
        return w;
    }

    private static List<string> Texts(MainWindow w) =>
        [.. w.Library.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "")];

    private static List<Button> Buttons(MainWindow w, string kind) =>
        [.. w.Library.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains(kind) && b.IsEffectivelyVisible)];

    private static List<string?> Names(MainWindow w, string kind) => [.. Buttons(w, kind).Select(AutomationProperties.GetName)];

    /// <summary>Scrolls to a button, as a user would, and clicks it.</summary>
    private static void Press(MainWindow w, Button button, KeyModifiers modifiers = KeyModifiers.None)
    {
        button.BringIntoView();
        Ui.Pump();
        w.Click(button.Center(w), modifiers);
    }

    private static void Press(MainWindow w, string kind, string name, KeyModifiers modifiers = KeyModifiers.None) =>
        Press(w, Buttons(w, kind).Single(b => AutomationProperties.GetName(b) == name), modifiers);

    private static void Find(MainWindow w, string text)
    {
        w.Library.GetVisualDescendants().OfType<TextBox>().Single().Text = text;
        Ui.Pump();
    }

    [AvaloniaFact]
    public void ShelvesOpenAndCloseAndAClickOpensAnExample()
    {
        var w = Open();
        w.Snapshot("120-library");
        Assert.Equal(ExampleCircuits.Shelves.Select(s => s.Title), Names(w, "shelf"));
        // Someone new sees the first course, and where to start.
        Assert.Equal(12, Names(w, "entry").Count);
        Assert.Contains("NEW HERE? START WITH THIS", Texts(w));

        Press(w, "shelf", "Logic Gates");
        Assert.Empty(Names(w, "entry"));
        Press(w, "shelf", "Ben Eater's Builds");
        Assert.Equal(12, Names(w, "entry").Count);
        Assert.Contains("Ben Eater's 8-Bit Computer", Texts(w));

        Press(w, "entry", "SR Latch");
        Assert.Equal("Ben Eater: SR Latch", w.Canvas.Workspace.DisplayName);
        Assert.True(w.Library.IsEffectivelyVisible);
        Assert.True(w.Canvas.IsFocused);
        Assert.Equal(12, Names(w, "entry").Count);
        w.Snapshot("121-library-example");
    }

    [AvaloniaFact]
    public void GoingThroughACourseTicksLessonsOffAndRemembersThem()
    {
        string store = Ui.TempStorePath();
        var w = Open(new Preferences(store));
        Press(w, "action", "1. On and off");
        Assert.Equal("Gates Tutorial: 1. On and off", w.Canvas.Workspace.DisplayName);
        Assert.Empty(Names(w, "action")); // nothing to continue with: it is open
        w.Snapshot("122-library-lesson");

        Press(w, w.Library.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Mark as done"));
        Assert.Contains("1/12", Texts(w));
        Assert.Contains("NEXT LESSON", Texts(w));
        w.Snapshot("123-library-done");
        Press(w, "action", "2. AND, OR, NOT");
        Assert.Equal("Gates Tutorial: 2. AND, OR, NOT", w.Canvas.Workspace.DisplayName);
        Assert.Single(w.Documents); // the first lesson was not changed, so it made way

        // Next time the Library is still there, and says where to go on.
        var again = Ui.Open(preferences: new Preferences(store));
        Assert.True(again.Library.IsEffectivelyVisible);
        Assert.Contains("CONTINUE", Texts(again));
        Assert.Equal(["2. AND, OR, NOT"], Names(again, "action"));
        Press(again, "tick", "1. On and off: done");
        Assert.Contains("0/12", Texts(again));
        Assert.False(new Preferences(store).IsDone("Gates Tutorial: 1. On and off"));
    }

    [AvaloniaFact]
    public void ChangedAndOpenExamplesKeepTheirTabs()
    {
        var w = Open();
        Press(w, "entry", "1. On and off");
        w.Canvas.Workspace.Edit(() => w.Circuit().Add(new Led()));
        Ui.Pump();
        int parts = w.Circuit().Components.Count;

        Press(w, "entry", "2. AND, OR, NOT");
        Assert.Equal(2, w.Documents.Count);
        Press(w, "entry", "3. NAND, NOR, XOR");
        Assert.Equal(["Gates Tutorial: 1. On and off", "Gates Tutorial: 3. NAND, NOR, XOR"], w.Documents.Select(d => d.Workspace.DisplayName));

        // Clicking one that is open goes to it, changes and all.
        Press(w, "entry", "1. On and off");
        Assert.Equal(2, w.Documents.Count);
        Assert.Equal(parts, w.Circuit().Components.Count);
        Assert.True(w.Canvas.Workspace.IsDirty);

        // Ctrl+click always opens a new tab.
        Press(w, "entry", "3. NAND, NOR, XOR");
        Press(w, "entry", "4. From words to gates", KeyModifiers.Control);
        Assert.Equal(3, w.Documents.Count);
    }

    [AvaloniaFact]
    public void AChipBeingProgrammedKeepsItsTab()
    {
        var w = Open();
        Find(w, "light chaser");
        Press(w, "entry", "HT46R47 Light Chaser");
        var editor = w.OpenProgramEditor(w.Circuit().Components.OfType<LogicLab.Core.Electronics.Ht46r47>().Single());
        Find(w, "transistor switch");
        Press(w, "entry", "Transistor Switch");
        Assert.Equal(2, w.Documents.Count);
        editor.CloseWithoutAsking();
    }

    [AvaloniaFact]
    public void SearchFindsNamesAndDescriptions()
    {
        var w = Open();
        w.Key(Key.L, KeyModifiers.Control);
        w.KeyTextInput("latch");
        Ui.Pump();
        w.Snapshot("124-library-search");
        var found = Names(w, "entry");
        Assert.Contains("SR Latch", found);
        Assert.Contains("D Latch", found);
        Assert.Contains("SR Latch (NOR gates)", found);
        Assert.Contains("D Flip-Flop", found); // only its description says so
        Assert.DoesNotContain("Half Adder", found);

        // Every word counts, wherever it is.
        Find(w, "eater latch enable");
        Assert.Equal(["D Latch"], Names(w, "entry"));
        w.Key(Key.Enter);
        Assert.Equal("Ben Eater: D Latch", w.Canvas.Workspace.DisplayName);

        Find(w, "no such thing");
        Assert.Contains("Nothing matches your search.", Texts(w));
        w.Key(Key.L, KeyModifiers.Control);
        w.Key(Key.Escape);
        Assert.Equal(ExampleCircuits.Shelves.Count, Names(w, "shelf").Count);
        Assert.True(w.Canvas.IsFocused);
    }

    [AvaloniaFact]
    public void TheSidebarHidesAndIsMadeWider()
    {
        string store = Ui.TempStorePath();
        var w = Open(new Preferences(store));
        double canvas = w.Canvas.Bounds.Width, sidebar = w.Sidebar.Bounds.Width;

        var edge = w.SidebarSplitter.Center(w);
        w.Drag(edge, edge + new Point(120, 0));
        Assert.Equal(sidebar + 120, w.Sidebar.Bounds.Width, 3.0);
        Assert.Equal(canvas - 120, w.Canvas.Bounds.Width, 3.0);
        w.Snapshot("125-library-wide");

        w.Key(Key.B, KeyModifiers.Control);
        Assert.False(w.Sidebar.IsVisible);
        Assert.False(w.SidebarMenu.IsChecked);
        Assert.Equal(canvas + sidebar + w.SidebarSplitter.Width, w.Canvas.Bounds.Width, 1.0);
        w.Snapshot("126-no-sidebar");

        // It stays that way until it is wanted; Ctrl+L always brings the Library up.
        var again = Ui.Open(preferences: new Preferences(store));
        Assert.False(again.Sidebar.IsVisible);
        again.Key(Key.L, KeyModifiers.Control);
        Assert.True(again.Library.IsEffectivelyVisible);
        Assert.Equal(sidebar + 120, again.Sidebar.Bounds.Width, 3.0);
        again.KeyTextInput("dice");
        Ui.Pump();
        Assert.Contains("6502 from Gates: Dice", Names(again, "entry"));

        again.Click(again.PartsPage.Center(again));
        Assert.True(again.Palette.IsEffectivelyVisible);
        again.Snapshot("127-parts");
    }
}
