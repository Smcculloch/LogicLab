using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using LogicLab.App.Rendering;
using LogicLab.Core.Electronics;

namespace LogicLab.App;

/// <summary>
/// The screen and keyboard of a serial terminal, to type to the computer on the board. It finds its terminal again by
/// id, since undo replaces the circuit's objects.
/// </summary>
public sealed class TerminalWindow : Window
{
    private readonly Workspace workspace;
    private readonly Guid id;
    private readonly TextBlock text = new() { FontFamily = TextCache.MonoFont, FontSize = 14, LineHeight = 19, Foreground = Paint.TerminalText };
    private readonly TextBlock status = new() { FontSize = 12, Classes = { "dim" }, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly ScrollViewer scroll;
    private readonly Border screen;
    private (SerialTerminal? Terminal, int Revision, bool Focused) shown = (null, -1, false);

    public TerminalWindow(Workspace workspace, SerialTerminal terminal)
    {
        this.workspace = workspace;
        id = terminal.Id;
        Title = string.IsNullOrWhiteSpace(terminal.Label) ? "Serial terminal" : terminal.Label;
        Width = 470;
        Height = 430;
        MinWidth = 300;
        MinHeight = 200;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        scroll = new ScrollViewer { Content = text, Padding = new Thickness(14, 10), HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        screen = new Border { Background = Paint.CodeBackground, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Margin = new Thickness(14, 14, 14, 0), Child = scroll, Focusable = true, Cursor = new Cursor(StandardCursorType.Ibeam) };
        screen.PointerPressed += (_, _) => screen.Focus();
        screen.GotFocus += (_, _) => Refresh();
        screen.LostFocus += (_, _) => Refresh();
        screen.TextInput += (_, e) =>
        {
            if (string.IsNullOrEmpty(e.Text)) return;
            Type(e.Text);
            e.Handled = true;
        };
        screen.KeyDown += OnScreenKeyDown;

        var clear = Action("Clear", () => Terminal?.ClearScreen(), "Empty the screen");
        var paste = Action("Paste", Paste, "Type what is on the clipboard (Ctrl+V)");
        var bottom = new DockPanel { Margin = new Thickness(14, 10, 14, 12) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { paste, clear } };
        DockPanel.SetDock(buttons, Dock.Right);
        bottom.Children.Add(buttons);
        bottom.Children.Add(status);
        DockPanel.SetDock(bottom, Dock.Bottom);
        Content = new DockPanel { Children = { bottom, screen } };

        Opened += (_, _) => screen.Focus();
        ScreenFit.Keep(this);
        Refresh();
    }

    internal SerialTerminal? Terminal => workspace.Circuit.Components.OfType<SerialTerminal>().FirstOrDefault(t => t.Id == id);

    internal string ShownText => text.Text ?? "";
    internal string StatusText => status.Text ?? "";

    /// <summary>Whether the simulation is running: if not, nothing can be sent.</summary>
    internal bool IsRunning { get; set; } = true;

    private Button Action(string label, Action click, string tip)
    {
        var button = new Button { Content = label, CornerRadius = new CornerRadius(7), Padding = new Thickness(12, 5), Focusable = false };
        ToolTip.SetTip(button, tip);
        button.Click += (_, _) =>
        {
            click();
            Refresh();
        };
        return button;
    }

    internal void Type(string typed)
    {
        Terminal?.Type(typed);
        scroll.ScrollToEnd();
        Refresh();
    }

    private async void Paste()
    {
        if (Clipboard is { } clipboard && await clipboard.TryGetTextAsync() is { } pasted) Type(pasted);
    }

    private void OnScreenKeyDown(object? sender, KeyEventArgs e)
    {
        bool ctrl = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0 && !e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        string? typed = e.Key switch
        {
            Key.Enter => "\r",
            Key.Back => "\b",
            Key.Tab when !ctrl => "\t",
            Key.Escape => "\u001B",
            Key.Delete => "\u007F",
            >= Key.A and <= Key.Z when ctrl && e.Key != Key.V => ((char)(e.Key - Key.A + 1)).ToString(), // Ctrl+C is 3, as on every terminal
            _ => null,
        };
        if (ctrl && e.Key == Key.V) Paste();
        else if (typed is not null) Type(typed);
        else return;
        e.Handled = true;
    }

    /// <summary>Shows what has changed since the last time. Called while the simulation runs.</summary>
    internal void Refresh()
    {
        if (Terminal is not { } terminal)
        {
            status.Text = "The terminal is no longer in the circuit.";
            return;
        }
        string now = !IsRunning ? "Paused: press Run in the main window"
            : terminal.Warning ?? (terminal.Waiting > 0 ? $"{terminal.Baud} baud · {terminal.Waiting} characters waiting to go out" : $"{terminal.Baud} baud · click the screen and type");
        if (status.Text != now) status.Text = now;
        ToolTip.SetTip(status, terminal.Warning);

        if (shown == (terminal, terminal.Revision, screen.IsFocused)) return;
        shown = (terminal, terminal.Revision, screen.IsFocused);
        bool atEnd = scroll.Offset.Y >= scroll.Extent.Height - scroll.Viewport.Height - 4;
        text.Text = string.Join('\n', terminal.Lines.SkipLast(1).Append(WithCursor(terminal.Lines[^1], terminal.CursorColumn)));
        screen.BorderBrush = screen.IsFocused ? Paint.AccentBrush : Brushes.Transparent;
        if (atEnd) scroll.ScrollToEnd();
    }

    internal static string WithCursor(string line, int column)
    {
        line = line.PadRight(column + 1);
        return line[column] == ' ' ? line[..column] + '█' + line[(column + 1)..] : line;
    }
}
