using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using LogicLab.Core.Components;
using LogicLab.Core.Electronics;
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

    private static void PressText(MainWindow w, string text) =>
        Press(w, w.Library.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == text && b.IsEffectivelyVisible));

    /// <summary>From a lesson's notes to the list.</summary>
    private static void Back(MainWindow w) => Press(w, "entry", "All lessons and examples");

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
        Assert.Equal(8, Names(w, "entry").Count);
        Assert.Contains("NEW HERE? START WITH THIS", Texts(w));
        Assert.Equal(["1. Silicon"], Names(w, "action"));
        Assert.Contains("1. How a Transistor Works", Texts(w));
        Assert.Contains("5. Build a 6502 Computer", Texts(w));

        Press(w, "shelf", "How a Transistor Works");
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
        Press(w, "shelf", "Logic Gates");
        Press(w, "entry", "1. On and off");
        Assert.Equal("Gates Tutorial: 1. On and off", w.Canvas.Workspace.DisplayName);
        w.Snapshot("122-library-lesson");

        // Its notes are in the sidebar, with the answer kept back.
        Assert.Contains("Everything a computer does is made of signals that are either on or off. In this lesson you make some, and carry them along wires.", Texts(w));
        Assert.DoesNotContain(Texts(w), t => t.StartsWith("One wire, from My switch"));
        PressText(w, "Show the answer");
        Assert.Contains(Texts(w), t => t.StartsWith("One wire, from My switch"));

        PressText(w, "Mark as done");
        PressText(w, "✓  Done");
        PressText(w, "Mark as done");
        w.Snapshot("122-library-lesson-done");
        Back(w);
        Assert.Contains("1/14", Texts(w));
        Assert.Contains("NEXT LESSON", Texts(w));
        w.Snapshot("123-library-done");
        Press(w, "action", "2. AND, OR, NOT");
        Assert.Equal("Gates Tutorial: 2. AND, OR, NOT", w.Canvas.Workspace.DisplayName);
        Assert.Single(w.Documents); // the first lesson was not changed, so it made way
        Press(w, "action", "Next lesson");
        Assert.Contains("3. NAND, NOR, XOR", Texts(w));
        Press(w, "action", "Next lesson");
        Assert.Equal("Gates Tutorial: 4. From words to gates", w.Canvas.Workspace.DisplayName);
        Back(w);
        PressText(w, "Read the notes");
        Assert.Contains("4. From words to gates", Texts(w));

        // Next time the Library is still there, and says where to go on.
        var again = Ui.Open(preferences: new Preferences(store));
        Assert.True(again.Library.IsEffectivelyVisible);
        Assert.Contains("CONTINUE", Texts(again));
        Assert.Equal(["4. From words to gates"], Names(again, "action"));
        Press(again, "tick", "1. On and off: done");
        Assert.Contains("0/14", Texts(again));
        Assert.False(new Preferences(store).IsDone("Gates Tutorial: 1. On and off"));
    }

    /// <summary>Check my work: what is wrong and where to look, then what is right, and the lesson is ticked off.</summary>
    [AvaloniaFact]
    public void CheckingAnExerciseSaysWhatIsWrongAndTicksItOff()
    {
        var w = Open();
        Press(w, "shelf", "Breadboard");
        Press(w, "entry", "1. How a breadboard works");
        Check(w);
        w.Snapshot("132-check-not-yet");
        Assert.Contains("Not yet", Texts(w));
        Assert.Contains("FIX 1: the yellow light is still dark.", Texts(w));
        Assert.False(w.Canvas.Workspace.IsDirty);

        // A hint shows its part, even if that is out of sight.
        w.Canvas.ScrollBy(5000, 0);
        Press(w, "entry", "The yellow light has a leg in A17, and nothing else is in that strip.");
        var yellow = w.Circuit().Components.OfType<LightEmittingDiode>().Single(l => l.Color == "Yellow");
        Assert.Equal([yellow], w.Canvas.Selection);
        Assert.True(new Rect(w.Canvas.Bounds.Size).Contains(w.Canvas.WorldToScreen(yellow.Bounds.Center)));

        var board = w.Circuit().Components.OfType<Breadboard>().Single();
        w.Canvas.Workspace.Edit(() =>
        {
            w.Circuit().Connect(board.Hole("C14")!, board.Hole("C17")!);
            w.Circuit().Connect(board.Hole("E23")!, board.Hole("F23")!);
        });
        Ui.Pump();
        Check(w);
        w.Snapshot("132-check-solved");
        Assert.Contains("✓  That's right!", Texts(w));
        Assert.Contains("Both lights are on.", Texts(w));
        Assert.Contains("✓  Done", Texts(w));

        // The next lesson starts without the last one's result.
        Press(w, "action", "Next lesson");
        Assert.DoesNotContain("✓  That's right!", Texts(w));
        Assert.Contains("Check my work", Texts(w));
    }

    /// <summary>Someone who goes on to another lesson meanwhile does not get the answer to the last one there.</summary>
    [AvaloniaFact]
    public void ACheckThatComesTooLateIsNotShown()
    {
        var w = Open();
        w.Library.ShowResult(ExampleCircuits.All[0], new ExerciseResult(false, "Too late.", []));
        Press(w, "shelf", "Logic Gates");
        Press(w, "entry", "1. On and off");
        w.Library.ShowResult(ExampleCircuits.All[0], new ExerciseResult(false, "Too late.", []));
        Ui.Pump();
        Assert.DoesNotContain("Too late.", Texts(w));
    }

    private static void Check(MainWindow w)
    {
        PressText(w, "Check my work");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (Texts(w).Contains("Checking…"))
        {
            Assert.True(watch.Elapsed.TotalSeconds < 60, "The check never ends.");
            Thread.Sleep(10);
            Ui.Pump();
        }
    }

    [AvaloniaFact]
    public void ChangedAndOpenExamplesKeepTheirTabs()
    {
        var w = Open();
        Press(w, "shelf", "Logic Gates");
        void Lesson(string name, KeyModifiers modifiers = KeyModifiers.None)
        {
            Press(w, "entry", name, modifiers);
            Back(w);
        }
        Lesson("1. On and off");
        w.Canvas.Workspace.Edit(() => w.Circuit().Add(new Led()));
        Ui.Pump();
        int parts = w.Circuit().Components.Count;

        Lesson("2. AND, OR, NOT");
        Assert.Equal(2, w.Documents.Count);
        Lesson("3. NAND, NOR, XOR");
        Assert.Equal(["Gates Tutorial: 1. On and off", "Gates Tutorial: 3. NAND, NOR, XOR"], w.Documents.Select(d => d.Workspace.DisplayName));

        // Clicking one that is open goes to it, changes and all.
        Lesson("1. On and off");
        Assert.Equal(2, w.Documents.Count);
        Assert.Equal(parts, w.Circuit().Components.Count);
        Assert.True(w.Canvas.Workspace.IsDirty);

        // Ctrl+click always opens a new tab.
        Lesson("3. NAND, NOR, XOR");
        Lesson("4. From words to gates", KeyModifiers.Control);
        Assert.Equal(3, w.Documents.Count);
    }

    [AvaloniaFact]
    public void TheNotesFollowTheTab()
    {
        var w = Open();
        Press(w, "shelf", "Logic Gates");
        Press(w, "entry", "8. Inside a decoder and a mux");
        w.Snapshot("128-library-notes");
        Assert.Contains("8. Inside a decoder and a mux", Texts(w));
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name == "Half Adder"));
        Ui.Pump();
        Assert.Equal(ExampleCircuits.Shelves.Count, Names(w, "shelf").Count); // an example has no notes there: the list is back
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name.StartsWith("6502 Tutorial: 4.", StringComparison.Ordinal)));
        Ui.Pump();
        Assert.Contains("4. Your first program", Texts(w));
        w.Snapshot("129-library-notes-6502");
        // The last lesson of a course leads to the next course, and the very last one nowhere.
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name.StartsWith("Gates Tutorial: 14.", StringComparison.Ordinal)));
        Ui.Pump();
        Assert.Contains("Next course: Breadboard", Texts(w));
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name.StartsWith("6502 Tutorial: 10.", StringComparison.Ordinal)));
        Ui.Pump();
        Assert.DoesNotContain("Next lesson", Names(w, "action"));
    }

    [AvaloniaFact]
    public void TicksSurviveANewLessonBeforeThem()
    {
        // As saved when Remembering was lesson 8.
        var preferences = new Preferences(Ui.TempStorePath()) { LastLesson = "Gates Tutorial: 8. Remembering" };
        preferences.SetDone("Gates Tutorial: 8. Remembering", true);
        var w = Open(preferences);
        Assert.Contains("9. Remembering: done", Names(w, "tick"));
        Assert.Equal(["10. Clocks and flip-flops"], Names(w, "action"));
        Press(w, "tick", "9. Remembering: done");
        Assert.False(preferences.IsDone("Gates Tutorial: 8. Remembering"));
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
