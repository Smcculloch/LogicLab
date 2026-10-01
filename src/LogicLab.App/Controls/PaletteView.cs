using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using LogicLab.App.Rendering;
using LogicLab.Core.Components;

namespace LogicLab.App.Controls;

/// <summary>
/// Left sidebar with the Gates and Chips menus. Click a tile to arm placement, or drag it onto the workspace.
/// </summary>
public sealed class PaletteView : UserControl
{
    private readonly StackPanel sections = new() { Spacing = 16, Margin = new Thickness(10, 6, 10, 18) };
    private readonly TextBox search;
    private readonly ToggleButton gatesTab, chipsTab;
    private PaletteGroup group = PaletteGroup.Gates;

    private string? pressedType;
    private Point pressPoint;
    private bool dragging;

    public PaletteView()
    {
        gatesTab = Tab("Gates", PaletteGroup.Gates);
        chipsTab = Tab("Chips", PaletteGroup.Chips);
        var tabs = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        tabs.Children.Add(gatesTab);
        Grid.SetColumn(chipsTab, 1);
        tabs.Children.Add(chipsTab);

        search = new TextBox
        {
            PlaceholderText = "Search parts…",
            CornerRadius = new CornerRadius(8),
            InnerLeftContent = new PathIcon
            {
                Data = (Geometry)Application.Current!.FindResource("IconSearch")!,
                Width = 13,
                Height = 13,
                Margin = new Thickness(10, 0, 2, 0),
                Foreground = new SolidColorBrush(Color.Parse("#6F7E96")),
            },
        };
        search.TextChanged += (_, _) => Rebuild();

        var header = new StackPanel
        {
            Spacing = 10,
            Margin = new Thickness(12, 12, 12, 6),
            Children =
            {
                new Border { Classes = { "segment" }, Child = tabs },
                search,
            },
        };

        var scroller = new ScrollViewer
        {
            Content = sections,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        var root = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        root.Children.Add(scroller);
        Content = root;

        gatesTab.IsChecked = true;
        Rebuild();
    }

    /// <summary>The workspace that receives placed components.</summary>
    public CircuitCanvas? Canvas { get; set; }

    /// <summary>Raised with a hint for the status bar.</summary>
    public event EventHandler<string>? Hint;

    private ToggleButton Tab(string text, PaletteGroup target)
    {
        var tab = new ToggleButton { Content = text, Classes = { "segment" } };
        tab.Click += (_, _) =>
        {
            group = target;
            gatesTab.IsChecked = target == PaletteGroup.Gates;
            chipsTab.IsChecked = target == PaletteGroup.Chips;
            Rebuild();
        };
        return tab;
    }

    private void Rebuild()
    {
        sections.Children.Clear();
        string query = search.Text?.Trim() ?? "";
        bool searching = query.Length > 0;

        var matches = ComponentRegistry.All.Where(i => searching
            ? i.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
              || i.Description.Contains(query, StringComparison.OrdinalIgnoreCase)
              || i.Category.Contains(query, StringComparison.OrdinalIgnoreCase)
            : i.Group == group);

        foreach (var category in matches.GroupBy(i => (i.Group, i.Category)))
        {
            var color = Paint.CategoryColor(category.Key.Category);
            var title = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Margin = new Thickness(4, 0, 0, 6),
                Children =
                {
                    new Ellipse { Width = 7, Height = 7, Fill = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Center },
                    new TextBlock
                    {
                        Classes = { "section" },
                        Text = (searching ? $"{category.Key.Group} · {category.Key.Category}" : category.Key.Category).ToUpperInvariant(),
                    },
                },
            };
            var grid = new UniformGrid { Columns = 2 };
            foreach (var info in category) grid.Children.Add(Tile(info));
            sections.Children.Add(new StackPanel { Children = { title, grid } });
        }

        if (sections.Children.Count == 0)
            sections.Children.Add(new TextBlock { Text = "No parts match your search.", Classes = { "dim" }, Margin = new Thickness(6) });
    }

    private Border Tile(ComponentInfo info)
    {
        var tile = new Border
        {
            Classes = { "tile" },
            Child = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    new ComponentPreview { TypeId = info.TypeId, Height = 54 },
                    new TextBlock { Text = info.DisplayName },
                },
            },
        };
        ToolTip.SetTip(tile, new StackPanel
        {
            MaxWidth = 260,
            Spacing = 3,
            Children =
            {
                new TextBlock { Text = info.DisplayName, FontWeight = FontWeight.Bold },
                new TextBlock { Text = info.Description, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = "Click, then click the workspace — or drag it there.", Classes = { "dim" }, FontSize = 11, TextWrapping = TextWrapping.Wrap },
            },
        });
        ToolTip.SetShowDelay(tile, 500);

        tile.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed) return;
            pressedType = info.TypeId;
            pressPoint = e.GetPosition(this);
            dragging = false;
            e.Pointer.Capture(tile);
            e.Handled = true;
        };
        tile.PointerMoved += (_, e) =>
        {
            if (pressedType is null || Canvas is null) return;
            var p = e.GetPosition(this);
            if (!dragging && Math.Abs(p.X - pressPoint.X) + Math.Abs(p.Y - pressPoint.Y) > 6)
            {
                dragging = true;
                Canvas.BeginPlacement(pressedType);
                Hint?.Invoke(this, $"Drop the {info.DisplayName} on the workspace.");
            }
            if (dragging) Canvas.DragPlacement(e.GetPosition(Canvas));
        };
        tile.PointerReleased += (_, e) =>
        {
            if (pressedType is null || Canvas is null) return;
            string type = pressedType;
            bool wasDragging = dragging;
            pressedType = null;
            dragging = false;
            e.Pointer.Capture(null);
            if (wasDragging)
            {
                Canvas.DropPlacement(e.GetPosition(Canvas));
                Hint?.Invoke(this, "");
            }
            else
            {
                Canvas.BeginPlacement(type);
                Hint?.Invoke(this, $"Click on the workspace to place the {info.DisplayName}. Shift+click to place several, Esc to cancel.");
            }
        };
        tile.PointerCaptureLost += (_, _) =>
        {
            if (dragging) Canvas?.CancelPlacement();
            pressedType = null;
            dragging = false;
        };
        return tile;
    }
}
