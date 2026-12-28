using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using LogicLab.Core.Examples;

namespace LogicLab.App.Controls;

/// <summary>
/// The sidebar's second page: every course and example, on shelves that open and close. It stays where it is while
/// circuits are opened from it, remembers which lessons are done, and says which one comes next. While a lesson is open it can show its notes instead.
/// </summary>
public sealed class LibraryView : UserControl
{
    private readonly TextBox search;
    private readonly Border next = new();
    private readonly StackPanel list = new() { Spacing = 2, Margin = new Thickness(8, 4, 10, 18) };
    private readonly HashSet<string> openShelves = [];
    private readonly DockPanel shelves;
    private readonly LessonView notes = new() { IsVisible = false };
    private bool reading;
    private Preferences? preferences;
    private Example? shown;
    private Control? shownRow;

    public LibraryView()
    {
        search = new TextBox
        {
            PlaceholderText = "Search the Library…",
            CornerRadius = new CornerRadius(8),
            InnerLeftContent = new PathIcon
            {
                Data = Icon("IconSearch"), Width = 13, Height = 13, Margin = new Thickness(10, 0, 2, 0), Foreground = Brush("TextDimBrush"),
            },
        };
        search.TextChanged += (_, _) => Rebuild();
        search.KeyDown += OnSearchKeyDown;

        var header = new StackPanel { Spacing = 10, Margin = new Thickness(12, 12, 12, 6), Children = { search, next } };
        DockPanel.SetDock(header, Dock.Top);
        shelves = new DockPanel
        {
            Children =
            {
                header,
                new ScrollViewer { Content = list, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled },
            },
        };
        Content = new Panel { Children = { shelves, notes } };
        notes.BackRequested += (_, _) => Read(false);
        notes.DoneChanged += (_, done) => SetDone(shown!, done);
        notes.CheckRequested += (_, _) => CheckRequested?.Invoke(this, shown!);
        notes.PartRequested += (_, part) => PartRequested?.Invoke(this, part);
        notes.LessonRequested += (_, lesson) => Request(lesson, newTab: false);
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && IsVisible) RevealShown();
        };
    }

    /// <summary>Raised to open a lesson or example, in a tab of its own if asked.</summary>
    public event EventHandler<(Example Example, bool NewTab)>? ExampleRequested;

    /// <summary>Raised to have a lesson's exercise checked. The window answers with <see cref="ShowResult"/>.</summary>
    public event EventHandler<Example>? CheckRequested;

    /// <summary>Raised to see the part that a hint is about, by its id.</summary>
    public event EventHandler<Guid>? PartRequested;

    /// <summary>Raised when the user is done with the search box (Esc), to go back to the circuit.</summary>
    public event EventHandler? Left;

    public void Attach(Preferences store)
    {
        preferences = store;
        // The course being followed is open from the start; for someone new that is the first one.
        if (ExampleCircuits.NextLesson(LastLesson, IsDone) is { } lesson) openShelves.Add(ShelfOf(lesson).Title);
        Rebuild();
    }

    /// <summary>Marks the example in the active tab, if it is one, and opens its shelf.</summary>
    public void Show(Example? example)
    {
        if (example == shown) return; // called after every edit
        shown = example;
        if (example is not null) openShelves.Add(ShelfOf(example).Title);
        Rebuild();
        RevealShown();
    }

    public void ShowChecking() => notes.IsChecking = true;

    /// <summary>Says what came of a check, unless the reader has gone on to something else, and ticks off a lesson that is solved.</summary>
    public void ShowResult(Example lesson, ExerciseResult result)
    {
        if (result.IsSolved && !IsDone(lesson)) SetDone(lesson, true);
        if (lesson == shown) notes.ShowResult(result);
    }

    public void FocusSearch()
    {
        Read(false);
        // The page may have become visible only just now, and cannot take the focus before it is laid out.
        Dispatcher.UIThread.Post(() =>
        {
            search.Focus();
            search.SelectAll();
        }, DispatcherPriority.Loaded);
    }

    private void RevealShown()
    {
        if (IsVisible) Dispatcher.UIThread.Post(() => shownRow?.BringIntoView(), DispatcherPriority.Loaded);
    }

    /// <summary>Turns to the notes of the lesson being shown, or back to the list.</summary>
    private void Read(bool on)
    {
        if (reading == on) return;
        reading = on;
        Rebuild();
        RevealShown();
    }

    /// <summary>Opening a lesson also opens its notes. The window then calls <see cref="Show"/>, unless it was the one shown already.</summary>
    private void Request(Example example, bool newTab)
    {
        reading = example.IsLesson;
        ExampleRequested?.Invoke(this, (example, newTab));
        Rebuild();
    }

    private void ShowNotes()
    {
        bool visible = reading && shown is { IsLesson: true };
        notes.IsVisible = visible;
        shelves.IsVisible = !visible;
        if (!visible) return;
        var following = ExampleCircuits.All.SkipWhile(e => e != shown).Skip(1).FirstOrDefault(e => e.IsLesson);
        notes.Show(shown!, ShelfOf(shown!).Title, IsDone(shown!), following, following is null ? "" : ShelfOf(following).Title);
    }

    // ---- Progress ---------------------------------------------------------------------------

    private Example? LastLesson => ExampleCircuits.All.FirstOrDefault(e => e.IsLesson && Preferences.IsSameLesson(e.Name, preferences?.LastLesson));

    private bool IsDone(Example lesson) => preferences?.IsDone(lesson.Name) == true;

    private void SetDone(Example lesson, bool done)
    {
        preferences?.SetDone(lesson.Name, done);
        Rebuild();
    }

    private static Shelf ShelfOf(Example example) => ExampleCircuits.Shelves.First(s => s.Examples.Contains(example));

    // ---- Search -----------------------------------------------------------------------------

    private string[] Words => (search.Text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Whether every word is somewhere in the name, the description or the shelf.</summary>
    private static bool Matches(string[] words, Shelf shelf, ShelfPart part, Example example)
    {
        string text = $"{example.Name}\n{example.Description}\n{shelf.Title}\n{part.Heading}";
        return words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            search.Text = "";
            Left?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && Words is { Length: > 0 } words)
        {
            var first = ExampleCircuits.Shelves.SelectMany(s => s.Parts.SelectMany(p => p.Examples.Where(x => Matches(words, s, p, x)))).FirstOrDefault();
            if (first is not null) Request(first, e.KeyModifiers.HasFlag(KeyModifiers.Control));
            e.Handled = true;
        }
    }

    // ---- The list ---------------------------------------------------------------------------

    private void Rebuild()
    {
        var words = Words;
        bool searching = words.Length > 0;
        shownRow = null;
        ShowNotes();
        ShowNext(searching);
        list.Children.Clear();

        bool? courses = null;
        foreach (var (index, shelf) in ExampleCircuits.Shelves.Index())
        {
            var parts = shelf.Parts
                .Select(p => p with { Examples = [.. p.Examples.Where(e => !searching || Matches(words, shelf, p, e))] })
                .Where(p => p.Examples.Count > 0).ToList();
            if (parts.Count == 0) continue;

            if (courses != shelf.IsCourse)
            {
                courses = shelf.IsCourse;
                list.Children.Add(new TextBlock
                {
                    Classes = { "section" }, Text = shelf.IsCourse ? "COURSES" : "EXAMPLES",
                    Margin = new Thickness(6, list.Children.Count == 0 ? 6 : 18, 0, 4),
                });
            }
            bool open = searching || openShelves.Contains(shelf.Title);
            // The courses come first, and are numbered in the order to take them.
            list.Children.Add(ShelfTitle(shelf, shelf.IsCourse ? $"{index + 1}. {shelf.Title}" : shelf.Title, open, searching ? parts.Sum(p => p.Examples.Count) : null));
            if (!open) continue;

            foreach (var part in parts)
            {
                if (part.Heading is not null)
                    list.Children.Add(new TextBlock { Text = part.Heading, Classes = { "dim" }, FontSize = 11.5, Margin = new Thickness(27, 5, 0, 1) });
                foreach (var example in part.Examples) list.Children.Add(Row(example, searching));
            }
        }
        if (list.Children.Count == 0)
            list.Children.Add(new TextBlock { Text = "Nothing matches your search.", Classes = { "dim" }, Margin = new Thickness(6) });
    }

    /// <summary>The card above the list: the lesson to start or go on with, unless it is the one being shown.</summary>
    private void ShowNext(bool searching)
    {
        var last = LastLesson;
        var lesson = ExampleCircuits.NextLesson(last, IsDone);
        next.IsVisible = !searching && lesson is not null && lesson != shown;
        if (!next.IsVisible) return;

        var text = new StackPanel
        {
            Spacing = 3,
            Children =
            {
                new TextBlock { Classes = { "section" }, Text = last is null ? "NEW HERE? START WITH THIS" : lesson == last ? "CONTINUE" : "NEXT LESSON" },
                new TextBlock { Text = lesson!.ShortName, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = ShelfOf(lesson).Title, Classes = { "dim" }, FontSize = 11.5 },
            },
        };
        var button = OpenButton(lesson, text);
        button.Classes.Set("entry", false);
        button.Classes.Add("action");
        button.HorizontalContentAlignment = HorizontalAlignment.Left;
        button.Padding = new Thickness(12, 9);
        next.Child = button;
    }

    private Button ShelfTitle(Shelf shelf, string text, bool open, int? found)
    {
        int total = shelf.Examples.Count(), done = shelf.Examples.Count(IsDone);
        var count = new TextBlock
        {
            Text = found is not null ? $"{found}" : shelf.IsCourse ? $"{done}/{total}" : $"{total}",
            FontSize = 11.5, FontWeight = FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brush(shelf.IsCourse && done == total ? "HighBrush" : "TextDimBrush"),
        };
        var chevron = new PathIcon
        {
            Data = Icon(open ? "IconOpenShelf" : "IconClosedShelf"), Width = 9, Height = 9, Margin = new Thickness(0, 0, 9, 0), Foreground = Brush("TextDimBrush"),
        };
        DockPanel.SetDock(chevron, Dock.Left);
        DockPanel.SetDock(count, Dock.Right);
        var title = new Button
        {
            Classes = { "shelf" },
            Content = new DockPanel
            {
                Children = { chevron, count, new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap } },
            },
        };
        AutomationProperties.SetName(title, shelf.Title);
        title.Click += (_, _) =>
        {
            if (found is not null) return; // while searching, everything found is shown
            if (!openShelves.Remove(shelf.Title)) openShelves.Add(shelf.Title);
            Rebuild();
        };
        return title;
    }

    private Border Row(Example example, bool searching)
    {
        bool isShown = example == shown;
        var text = new StackPanel
        {
            Spacing = 1,
            Children =
            {
                new TextBlock { Text = example.ShortName, TextWrapping = TextWrapping.Wrap },
                new TextBlock
                {
                    Text = example.Description, Classes = { "dim" }, FontSize = 11.5, TextWrapping = TextWrapping.Wrap,
                    TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = isShown ? 0 : searching ? 2 : 1,
                },
            },
        };
        var button = OpenButton(example, text);
        var body = new StackPanel { Children = { button } };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("26,*"), Children = { body } };
        Grid.SetColumn(body, 1);

        if (example.IsLesson)
        {
            row.Children.Add(Tick(example));
            if (isShown)
            {
                var read = new Button { Content = "Read the notes", FontSize = 12, Margin = new Thickness(7, 3, 7, 8), CornerRadius = new CornerRadius(7) };
                read.Click += (_, _) => Read(true);
                body.Children.Add(read);
            }
        }
        var frame = new Border { Classes = { "entry" }, Child = row };
        if (isShown)
        {
            frame.Classes.Add("open");
            shownRow = frame;
        }
        return frame;
    }

    private Button Tick(Example lesson)
    {
        bool done = IsDone(lesson);
        var circle = new Border();
        if (done) circle.Child = new PathIcon { Data = Icon("IconTick"), Width = 10, Height = 10, Foreground = Brush("WindowBrush") };
        var tick = new Button { Classes = { "tick" }, Content = circle };
        tick.Classes.Set("done", done);
        ToolTip.SetTip(tick, done ? "Done. Click to take the tick away." : "Mark as done");
        AutomationProperties.SetName(tick, done ? $"{lesson.ShortName}: done" : $"Mark {lesson.ShortName} as done");
        tick.Click += (_, _) => SetDone(lesson, !done);
        return tick;
    }

    private Button OpenButton(Example example, Control content)
    {
        var button = new Button { Classes = { "entry" }, Content = content };
        AutomationProperties.SetName(button, example.ShortName);
        ToolTip.SetTip(button, new StackPanel
        {
            MaxWidth = 280,
            Spacing = 3,
            Children =
            {
                new TextBlock { Text = example.Description, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = "Ctrl+click opens it in a new tab.", Classes = { "dim" }, FontSize = 11 },
            },
        });
        ToolTip.SetShowDelay(button, 700);
        // A click does not say which keys were held, but the press before it does.
        bool newTab = false;
        button.AddHandler(PointerPressedEvent, (_, e) => newTab = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0, RoutingStrategies.Tunnel);
        button.Click += (_, _) =>
        {
            bool inNewTab = newTab;
            newTab = false;
            Request(example, inNewTab);
        };
        return button;
    }

    private static IBrush Brush(string key) => (IBrush)Application.Current!.FindResource(key)!;

    private static Geometry Icon(string key) => (Geometry)Application.Current!.FindResource(key)!;
}
