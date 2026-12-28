using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using LogicLab.App.Rendering;
using LogicLab.Core.Examples;

namespace LogicLab.App.Controls;

/// <summary>
/// The notes of the lesson being followed, in the sidebar: readable whatever the circuit's zoom, with the answer kept
/// back until it is asked for, and the way to the next lesson at the end.
/// </summary>
public sealed class LessonView : UserControl
{
    private readonly StackPanel text = new() { Spacing = 12, Margin = new Thickness(14, 4, 14, 20) };
    private readonly StackPanel verdict = new() { Spacing = 8, IsVisible = false };
    private readonly Button check = new() { Classes = { "action", "primary" }, Content = CheckText };
    private readonly StackPanel checking = new() { Spacing = 10 };
    private readonly StackPanel actions = new() { Spacing = 8, Margin = new Thickness(0, 6, 0, 0) };
    private readonly ScrollViewer scroller;
    private Example? lesson;

    private const string CheckText = "Check my work";

    public LessonView()
    {
        var back = new Button
        {
            Classes = { "entry" }, Margin = new Thickness(8, 8, 8, 2), HorizontalAlignment = HorizontalAlignment.Left,
            Content = new TextBlock { Text = "‹  All lessons and examples", Classes = { "dim" } },
        };
        AutomationProperties.SetName(back, "All lessons and examples");
        back.Click += (_, _) => BackRequested?.Invoke(this, EventArgs.Empty);
        checking.Children.AddRange([check, verdict]);
        ToolTip.SetTip(check, "Tries your circuit out, on a copy, and says what is not right yet.");
        check.Click += (_, _) => CheckRequested?.Invoke(this, EventArgs.Empty);
        DockPanel.SetDock(back, Dock.Top);
        scroller = new ScrollViewer { Content = text, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Content = new DockPanel { Children = { back, scroller } };
    }

    public event EventHandler? BackRequested;

    /// <summary>Raised when the reader ticks the lesson off, or takes the tick away.</summary>
    public event EventHandler<bool>? DoneChanged;

    /// <summary>Raised to have the exercise checked. The answer comes back through <see cref="ShowResult"/>.</summary>
    public event EventHandler? CheckRequested;

    /// <summary>Raised to see the part that a hint is about, by its id.</summary>
    public event EventHandler<Guid>? PartRequested;

    /// <summary>Raised to go on to another lesson, in a tab of its own if asked.</summary>
    public event EventHandler<Example>? LessonRequested;

    public void Show(Example shown, string course, bool isDone, Example? following, string followingCourse)
    {
        if (lesson != shown)
        {
            lesson = shown;
            Write(ExampleCircuits.NotesOf(shown), course);
            scroller.Offset = default;
            IsChecking = false;
            verdict.IsVisible = false;
        }

        actions.Children.Clear();
        var done = new Button { Classes = { "action" }, Content = isDone ? "✓  Done" : "Mark as done" };
        ToolTip.SetTip(done, isDone ? "Click to take the tick away." : "Tick this lesson off in the list.");
        done.Click += (_, _) => DoneChanged?.Invoke(this, !isDone);
        actions.Children.Add(done);
        if (following is null) return;
        var next = new Button
        {
            Classes = { "action" },
            Content = new TextBlock
            {
                Text = followingCourse == course ? $"Next: {following.ShortName}" : $"Next course: {followingCourse}",
                TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
            },
        };
        next.Classes.Set("primary", isDone);
        AutomationProperties.SetName(next, "Next lesson");
        next.Click += (_, _) => LessonRequested?.Invoke(this, following);
        actions.Children.Add(next);
    }

    /// <summary>While a check is under way, which can take a few seconds.</summary>
    public bool IsChecking
    {
        get => !check.IsEnabled;
        set
        {
            check.IsEnabled = !value;
            check.Content = value ? "Checking…" : CheckText;
        }
    }

    public void ShowResult(ExerciseResult result)
    {
        IsChecking = false;
        verdict.Children.Clear();
        verdict.IsVisible = true;
        var mark = new TextBlock
        {
            Text = result.IsSolved ? "✓  That's right!" : "Not yet", FontWeight = FontWeight.SemiBold,
            Foreground = result.IsSolved ? Paint.HighBrush : Paint.AccentBrush,
        };
        AutomationProperties.SetLiveSetting(mark, AutomationLiveSetting.Polite);
        verdict.Children.Add(mark);
        verdict.Children.Add(Paragraph(result.Message));
        if (result.Hints.Count > 0) verdict.Children.Add(new TextBlock { Text = "Worth a look:", Classes = { "dim" } });
        foreach (var hint in result.Hints)
        {
            if (hint.Part is not { } part)
            {
                verdict.Children.Add(Paragraph("• " + hint.Text));
                continue;
            }
            var show = new Button
            {
                Classes = { "entry" }, HorizontalAlignment = HorizontalAlignment.Stretch,
                Content = new TextBlock { Text = "• " + hint.Text, FontSize = 13, LineHeight = 19, TextWrapping = TextWrapping.Wrap },
            };
            ToolTip.SetTip(show, "Click to see the part.");
            AutomationProperties.SetName(show, hint.Text);
            show.Click += (_, _) => PartRequested?.Invoke(this, part);
            verdict.Children.Add(show);
        }
        Dispatcher.UIThread.Post(verdict.BringIntoView, DispatcherPriority.Loaded); // once it has been laid out
    }

    private void Write(LessonNotes notes, string course)
    {
        text.Children.Clear();
        text.Children.Add(new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = course.ToUpperInvariant(), Classes = { "section" } },
                new TextBlock { Text = lesson!.ShortName, FontSize = 18, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
            },
        });
        text.Children.Add(Paragraph(notes.Goal));
        foreach (var step in notes.Steps)
        {
            var body = Step(step);
            text.Children.Add(step.StartsWith("YOUR TURN", StringComparison.Ordinal) ? new Border { Classes = { "exercise" }, Child = body } : body);
        }
        text.Children.Add(checking);
        text.Children.Add(Answer(notes.Answer));
        text.Children.Add(actions);
    }

    /// <summary>A step's paragraphs. Indented lines are code, and keep their shape.</summary>
    private static StackPanel Step(string step)
    {
        var body = new StackPanel { Spacing = 8 };
        foreach (var paragraph in step.Split("\n\n"))
        {
            var lines = paragraph.Split('\n');
            for (int from = 0, to; from < lines.Length; from = to)
            {
                bool code = lines[from].StartsWith(' ');
                for (to = from + 1; to < lines.Length && lines[to].StartsWith(' ') == code; to++) { }
                var block = Paragraph(string.Join('\n', lines[from..to]));
                if (code)
                {
                    block.FontFamily = TextCache.MonoFont;
                    block.FontSize = 12;
                    block.TextWrapping = TextWrapping.NoWrap;
                    body.Children.Add(new Border
                    {
                        Classes = { "code" },
                        Child = new ScrollViewer { Content = block, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled },
                    });
                }
                else body.Children.Add(block);
            }
        }
        return body;
    }

    private static StackPanel Answer(string answer)
    {
        var solution = Paragraph(answer);
        solution.IsVisible = false;
        var show = new Button { Classes = { "action" }, Content = "Show the answer" };
        ToolTip.SetTip(show, "Try it yourself first!");
        show.Click += (_, _) =>
        {
            solution.IsVisible = !solution.IsVisible;
            show.Content = solution.IsVisible ? "Hide the answer" : "Show the answer";
        };
        return new StackPanel { Spacing = 8, Children = { show, solution } };
    }

    /// <summary>Text that can be selected, to copy a piece of a program.</summary>
    private static SelectableTextBlock Paragraph(string text) =>
        new() { Text = text, FontSize = 13, LineHeight = 19, TextWrapping = TextWrapping.Wrap, Cursor = new Cursor(StandardCursorType.Ibeam) };
}
