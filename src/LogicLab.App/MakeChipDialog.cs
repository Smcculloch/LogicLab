using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using LogicLab.App.Rendering;
using LogicLab.Core.Components;
using LogicLab.Core.Model;

namespace LogicLab.App;

/// <summary>Asks for the name of a new chip and shows what it will look like.</summary>
public sealed class MakeChipDialog : Window
{
    private readonly ChipDefinition draft;
    private readonly ChipPicture picture = new() { Height = 230 };
    private readonly Button make;

    /// <param name="draft">The chip as it would be made, with the name and description to start from.</param>
    /// <param name="selected">How many parts it is made of, when that is a selection and not the whole circuit.</param>
    public MakeChipDialog(ChipDefinition draft, int? selected = null)
    {
        this.draft = draft;
        Title = "Make Chip";
        Width = 460;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        NameBox = new TextBox { Text = draft.Name, MaxLength = 24, PlaceholderText = "e.g. Half Adder" };
        DescriptionBox = new TextBox { Text = draft.Description, PlaceholderText = "What it does (optional)", TextWrapping = TextWrapping.Wrap };
        make = new Button { Content = "Make Chip", MinWidth = 90, IsDefault = true, Classes = { "accent" }, CornerRadius = new CornerRadius(7), HorizontalContentAlignment = HorizontalAlignment.Center };
        var cancel = new Button { Content = "Cancel", MinWidth = 90, IsCancel = true, CornerRadius = new CornerRadius(7), HorizontalContentAlignment = HorizontalAlignment.Center };
        make.Click += (_, _) => Accept();
        cancel.Click += (_, _) => Close();
        NameBox.TextChanged += (_, _) => ShowName();

        Content = new StackPanel
        {
            Margin = new Thickness(24, 22, 24, 20),
            Spacing = 14,
            Children =
            {
                new TextBlock { Text = "Make Chip", FontSize = 17, FontWeight = FontWeight.SemiBold },
                new TextBlock
                {
                    Text = $"Turns {(selected is { } count ? $"the {count} selected parts" : "this circuit")} into a chip you can use in others. Switches, buttons and clocks become its inputs, LEDs and " +
                           "displays its outputs, in order from the top. Their labels are the names of the pins. Your circuit stays as it is.",
                    TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = Paint.TextBrush,
                },
                new Border { Classes = { "card" }, Child = picture },
                new StackPanel { Spacing = 4, Children = { new TextBlock { Text = "Name", Classes = { "dim" }, FontSize = 12 }, NameBox } },
                new StackPanel { Spacing = 4, Children = { new TextBlock { Text = "Description", Classes = { "dim" }, FontSize = 12 }, DescriptionBox } },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { make, cancel } },
            },
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
        Opened += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
        ShowName();
    }

    internal TextBox NameBox { get; }
    internal TextBox DescriptionBox { get; }

    /// <summary>Set when the user made the chip rather than cancelling.</summary>
    public ChipIdentity? Result { get; private set; }

    internal void Accept()
    {
        if (!make.IsEnabled) return;
        Result = new ChipIdentity(draft.Id, NameBox.Text!.Trim(), DescriptionBox.Text?.Trim() ?? "");
        Close();
    }

    private void ShowName()
    {
        string name = NameBox.Text?.Trim() ?? "";
        make.IsEnabled = name.Length > 0;
        picture.Show(name.Length > 0 ? name : "Chip", draft);
    }

    /// <summary>Draws the outside of a chip, scaled to fit.</summary>
    private sealed class ChipPicture : Control
    {
        private Outline? outline;

        public void Show(string name, ChipDefinition chip)
        {
            outline = new Outline(name, chip);
            InvalidateVisual();
        }

        public override void Render(DrawingContext ctx)
        {
            if (outline is null) return;
            double scale = Math.Min(1.3, Math.Min((Bounds.Width - 10) / outline.Width, (Bounds.Height - 10) / outline.Height));
            var transform = Matrix.CreateTranslation(-outline.Width / 2, -outline.Height / 2)
                            * Matrix.CreateScale(scale, scale)
                            * Matrix.CreateTranslation(Bounds.Width / 2, Bounds.Height / 2);
            using (ctx.PushTransform(transform))
                ComponentRenderer.Draw(ctx, outline, new RenderSettings(ShowGateNames: false, ShowPinLabels: true));
        }

        /// <summary>The shape of the chip with nothing inside.</summary>
        private sealed class Outline(string name, ChipDefinition chip)
            : Chip(CustomChip.TypeIdentifier, name, [.. chip.InputNames], [.. chip.OutputNames])
        {
            public override void Evaluate() { }
        }
    }
}
