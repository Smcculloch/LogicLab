using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using LogicLab.App.Rendering;

namespace LogicLab.App.Controls;

/// <summary>Row of document tabs above the workspace. The window only shows it when two or more projects are open.</summary>
public sealed class DocumentTabStrip : UserControl
{
    private readonly StackPanel strip = new() { Orientation = Orientation.Horizontal, Spacing = 2 };

    public DocumentTabStrip()
    {
        Content = new Border
        {
            Classes = { "tabstrip" },
            Child = new ScrollViewer
            {
                Content = strip,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            },
        };
    }

    public event EventHandler<Document>? TabSelected;
    public event EventHandler<Document>? TabCloseRequested;

    /// <summary>Rebuilds the tabs; cheap enough to call on every change since only a handful are ever open.</summary>
    public void Show(IReadOnlyList<Document> documents, Document active)
    {
        strip.Children.Clear();
        foreach (var doc in documents) strip.Children.Add(Tab(doc, doc == active));
    }

    private Border Tab(Document doc, bool isActive)
    {
        var ws = doc.Workspace;
        var close = new Button { Content = "×", Classes = { "tabclose" } };
        ToolTip.SetTip(close, "Close (Ctrl+W)");
        close.Click += (_, e) =>
        {
            TabCloseRequested?.Invoke(this, doc);
            e.Handled = true;
        };

        var tab = new Border
        {
            Classes = { "doctab" },
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children =
                {
                    new TextBlock
                    {
                        Text = ws.DisplayName,
                        MaxWidth = 200,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                    new Ellipse
                    {
                        Width = 7,
                        Height = 7,
                        Fill = Paint.AccentBrush,
                        IsVisible = ws.IsDirty,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                    close,
                },
            },
        };
        if (isActive) tab.Classes.Add("active");
        ToolTip.SetTip(tab, ws.FilePath ?? $"{ws.DisplayName} (not saved yet)");

        // The close button marks its own press as handled, so this only sees presses on the tab itself.
        tab.PointerPressed += (_, e) =>
        {
            var props = e.GetCurrentPoint(tab).Properties;
            if (props.IsMiddleButtonPressed) TabCloseRequested?.Invoke(this, doc);
            else if (props.IsLeftButtonPressed) TabSelected?.Invoke(this, doc);
            e.Handled = true;
        };
        return tab;
    }
}
