using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace LogicLab.App;

/// <summary>Small modal message boxes built in code (Avalonia has none built in).</summary>
public static class Dialogs
{
    /// <summary>Shows a message with the given buttons; returns the chosen button text, or null if closed.</summary>
    public static async Task<string?> Ask(Window owner, string title, string message, params string[] buttons)
    {
        string? result = null;
        var dialog = new Window
        {
            Title = title,
            Width = 440,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        for (int i = 0; i < buttons.Length; i++)
        {
            string text = buttons[i];
            var button = new Button { Content = text, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = i == 0, CornerRadius = new CornerRadius(7) };
            if (i == 0) button.Classes.Add("accent");
            if (text is "Cancel") button.IsCancel = true;
            button.Click += (_, _) =>
            {
                result = text;
                dialog.Close();
            };
            row.Children.Add(button);
        }

        dialog.Content = new StackPanel
        {
            Margin = new Thickness(24, 22, 24, 20),
            Spacing = 20,
            Children =
            {
                new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeight.SemiBold },
                new SelectableTextBlock { Text = message, TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = new SolidColorBrush(Color.Parse("#C4CEDD")) },
                row,
            },
        };
        dialog.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) dialog.Close();
        };

        await dialog.ShowDialog(owner);
        return result;
    }

    public static Task Info(Window owner, string title, string message) => Ask(owner, title, message, "OK");
}
