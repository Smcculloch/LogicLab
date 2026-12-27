using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using LogicLab.App.Rendering;
using LogicLab.Core.Verilog;

namespace LogicLab.App;

/// <summary>Shows which signal goes on which pin of Tiny Tapeout's chip, and asks whose design it is.</summary>
public sealed class TinyTapeoutDialog : Window
{
    private readonly Button choose;

    /// <param name="project">The project as it would be, for its pins and size.</param>
    public TinyTapeoutDialog(TinyTapeoutProject project, string user, string author)
    {
        Title = "Tiny Tapeout";
        Width = 520;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        UserBox = new TextBox { Text = user, MaxLength = 39, PlaceholderText = "It goes into the name of the module" };
        AuthorBox = new TextBox { Text = author, MaxLength = 80, PlaceholderText = "As it should be in their list of projects" };
        choose = new Button { Content = "Choose Folder…", MinWidth = 90, IsDefault = true, Classes = { "accent" }, CornerRadius = new CornerRadius(7), HorizontalContentAlignment = HorizontalAlignment.Center };
        var cancel = new Button { Content = "Cancel", MinWidth = 90, IsCancel = true, CornerRadius = new CornerRadius(7), HorizontalContentAlignment = HorizontalAlignment.Center };
        choose.Click += (_, _) => Accept();
        cancel.Click += (_, _) => Close();
        UserBox.TextChanged += (_, _) => Check();
        AuthorBox.TextChanged += (_, _) => Check();

        var pins = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*"), ColumnSpacing = 12 };
        (string Title, string Group)[] groups = [("Inputs", "ui"), ("Outputs", "uo"), ("Either", "uio")];
        for (int g = 0; g < groups.Length; g++)
        {
            var column = new StackPanel { Spacing = 2, Children = { new TextBlock { Text = groups[g].Title, Classes = { "dim" }, FontSize = 12, Margin = new Thickness(0, 0, 0, 4) } } };
            for (int i = 0; i < 8; i++)
            {
                string pin = $"{groups[g].Group}[{i}]", signal = project.Pins.FirstOrDefault(p => p.Pin == pin).Signal ?? "–";
                column.Children.Add(new TextBlock { Text = $"{pin}   {signal}", FontSize = 12, FontFamily = TextCache.MonoFont, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Paint.TextBrush });
            }
            Grid.SetColumn(column, g);
            pins.Children.Add(column);
        }

        var content = new StackPanel
        {
            Margin = new Thickness(24, 22, 24, 20),
            Spacing = 14,
            Children =
            {
                new TextBlock { Text = "Tiny Tapeout", FontSize = 17, FontWeight = FontWeight.SemiBold },
                Text("Tiny Tapeout puts many small designs together on one chip and has it made. Every design has the same pins, besides a clock and a reset. This is where yours go:"),
                new Border { Classes = { "card" }, Child = pins },
                Text($"Room to ask for: about {project.Tiles} tiles. They tell you exactly when the layout is made."),
            },
        };
        foreach (string note in project.Notes) content.Children.Add(Text($"Note: {note}"));
        content.Children.Add(new StackPanel { Spacing = 4, Children = { new TextBlock { Text = "Your user name on GitHub", Classes = { "dim" }, FontSize = 12 }, UserBox } });
        content.Children.Add(new StackPanel { Spacing = 4, Children = { new TextBlock { Text = "Author", Classes = { "dim" }, FontSize = 12 }, AuthorBox } });
        content.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { choose, cancel } });
        Content = content;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
        Opened += (_, _) => UserBox.Focus();
        Check();
    }

    private static TextBlock Text(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = Paint.TextBrush };

    internal TextBox UserBox { get; }
    internal TextBox AuthorBox { get; }

    /// <summary>Whose design it is, set when the user went on rather than cancelling.</summary>
    public (string User, string Author)? Result { get; private set; }

    internal bool CanAccept => choose.IsEnabled;

    internal void Accept()
    {
        if (!CanAccept) return;
        Result = (UserBox.Text!.Trim(), AuthorBox.Text!.Trim());
        Close();
    }

    private void Check() => choose.IsEnabled = !string.IsNullOrWhiteSpace(UserBox.Text) && !string.IsNullOrWhiteSpace(AuthorBox.Text);
}
