using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using LogicLab.App.Rendering;
using LogicLab.Core.Components;
using LogicLab.Core.Model;

namespace LogicLab.App.Controls;

/// <summary>
/// Left sidebar with the Gates, Chips and Breadboard menus. Click a tile to arm placement, or drag it onto the workspace.
/// </summary>
public sealed class PaletteView : UserControl
{
    private readonly StackPanel sections = new() { Spacing = 16, Margin = new Thickness(10, 6, 10, 18) };
    private readonly TextBox search;
    private readonly ToggleButton gatesTab, chipsTab, breadboardTab;
    private readonly Border tabStrip;
    private PaletteGroup group = PaletteGroup.Gates;
    private CircuitStyle style;

    private ComponentInfo? pressed;
    private ChipLibrary? library;
    private Circuit? circuit;
    private string shownChips = "";
    private Point pressPoint;
    private bool dragging;

    public PaletteView()
    {
        gatesTab = Tab("Gates", PaletteGroup.Gates);
        chipsTab = Tab("Chips", PaletteGroup.Chips);
        breadboardTab = Tab("Breadboard", PaletteGroup.Breadboard);
        var tabs = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,1.6*") };
        tabs.Children.Add(gatesTab);
        Grid.SetColumn(chipsTab, 1);
        tabs.Children.Add(chipsTab);
        Grid.SetColumn(breadboardTab, 2);
        tabs.Children.Add(breadboardTab);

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
                (tabStrip = new Border { Classes = { "segment" }, Child = tabs }),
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

    // ---- User-made chips --------------------------------------------------------------------

    /// <summary>The user's chips, shown first in the Chips menu.</summary>
    public ChipLibrary? Library
    {
        get => library;
        set
        {
            library = value;
            if (library is not null) library.Changed += (_, _) => Rebuild();
            Rebuild();
        }
    }

    /// <summary>Raised to make a chip of the current circuit.</summary>
    public event EventHandler? MakeChipRequested;

    public event EventHandler<ChipDefinition>? EditChipRequested;
    public event EventHandler<ChipDefinition>? DeleteChipRequested;

    /// <summary>Also shows the chips that came with a circuit, which need not be in the library.</summary>
    public void ShowChipsOf(Circuit shown)
    {
        circuit = shown;
        // Called after every edit: rebuild only when it would look different.
        if (FingerprintOfChips() != shownChips) Rebuild();
    }

    private string FingerprintOfChips() => string.Join(' ', circuit?.Chips.All.Select(c => c.Fingerprint) ?? []);

    private IEnumerable<(ComponentInfo Info, ChipDefinition Chip)> MyChips()
    {
        foreach (var chip in library?.Items ?? []) yield return (CustomChip.Describe(library!.Chips, chip), chip);
        foreach (var chip in circuit?.Chips.All.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase) ?? Enumerable.Empty<ChipDefinition>())
            if (library?.PathOf(chip.Id) is null) yield return (CustomChip.Describe(circuit!.Chips, chip), chip);
    }

    private void AddMyChips(string query)
    {
        bool searching = query.Length > 0;
        var chips = MyChips().Where(c => !searching || Matches(c.Info, query)).ToList();
        if (searching && chips.Count == 0) return;

        var section = new StackPanel { Children = { SectionTitle(ComponentRegistry.CategoryMyChips, Paint.CategoryColor(ComponentRegistry.CategoryMyChips)) } };
        if (chips.Count > 0)
        {
            var grid = new UniformGrid { Columns = 2 };
            foreach (var (info, chip) in chips) grid.Children.Add(ChipTile(info, chip));
            section.Children.Add(grid);
        }
        else
        {
            section.Children.Add(new TextBlock
            {
                Text = "Build a circuit, then turn it into a chip of your own to use in others.",
                Classes = { "dim" }, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 4, 0),
            });
        }
        if (!searching)
        {
            var make = new Button
            {
                Content = "Make Chip…", FontSize = 12, Margin = new Thickness(4, 8, 4, 0), CornerRadius = new CornerRadius(7),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
            };
            ToolTip.SetTip(make, "Turn the circuit on the workspace into a chip.");
            make.Click += (_, _) => MakeChipRequested?.Invoke(this, EventArgs.Empty);
            section.Children.Add(make);
        }
        sections.Children.Add(section);
    }

    private Border ChipTile(ComponentInfo info, ChipDefinition chip)
    {
        var tile = Tile(info, new ComponentPreview { Style = style, Chip = chip, Height = 54 });
        var edit = new MenuItem { Header = "Edit Chip" };
        edit.Click += (_, _) => EditChipRequested?.Invoke(this, chip);
        var items = new List<MenuItem> { edit };
        if (library?.PathOf(chip.Id) is not null)
        {
            var delete = new MenuItem { Header = "Delete from My Chips…" };
            delete.Click += (_, _) => DeleteChipRequested?.Invoke(this, chip);
            items.Add(delete);
        }
        tile.ContextMenu = new ContextMenu { ItemsSource = items };
        return tile;
    }

    private static bool Matches(ComponentInfo i, string query) =>
        i.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
        || i.Description.Contains(query, StringComparison.OrdinalIgnoreCase)
        || i.Category.Contains(query, StringComparison.OrdinalIgnoreCase);

    private static StackPanel SectionTitle(string text, Color color) => new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 8,
        Margin = new Thickness(4, 0, 0, 6),
        Children =
        {
            new Ellipse { Width = 7, Height = 7, Fill = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Center },
            new TextBlock { Classes = { "section" }, Text = text.ToUpperInvariant() },
        },
    };

    private ToggleButton Tab(string text, PaletteGroup target)
    {
        var tab = new ToggleButton { Content = text, Classes = { "segment" } };
        tab.Click += (_, _) => SelectGroup(target);
        return tab;
    }

    /// <summary>
    /// The kind of project being edited. A breadboard project takes only breadboard parts, shown as the real thing,
    /// so the Gates and Chips menus are hidden there.
    /// </summary>
    public CircuitStyle Style
    {
        get => style;
        set
        {
            if (style == value) return;
            style = value;
            tabStrip.IsVisible = style == CircuitStyle.Schematic;
            Rebuild();
        }
    }

    /// <summary>Shows one of the sidebar menus.</summary>
    public void SelectGroup(PaletteGroup target)
    {
        group = target;
        gatesTab.IsChecked = target == PaletteGroup.Gates;
        chipsTab.IsChecked = target == PaletteGroup.Chips;
        breadboardTab.IsChecked = target == PaletteGroup.Breadboard;
        Rebuild();
    }

    private void Rebuild()
    {
        sections.Children.Clear();
        string query = search.Text?.Trim() ?? "";
        bool searching = query.Length > 0;

        bool breadboard = style == CircuitStyle.Breadboard;
        var shown = breadboard ? PaletteGroup.Breadboard : group;
        var matches = ComponentRegistry.All.Where(i => i.IsAvailableIn(style) && (!breadboard || i.Group == PaletteGroup.Breadboard)
            && (searching ? Matches(i, query) : i.Group == shown));

        shownChips = FingerprintOfChips();
        if (!breadboard && (searching || shown == PaletteGroup.Chips)) AddMyChips(query);

        foreach (var category in matches.GroupBy(i => (i.Group, i.Category)))
        {
            var color = Paint.CategoryColor(category.Key.Category);
            var title = SectionTitle(searching && !breadboard ? $"{category.Key.Group} · {category.Key.Category}" : category.Key.Category, color);
            var grid = new UniformGrid { Columns = 2 };
            foreach (var info in category) grid.Children.Add(Tile(info, new ComponentPreview { Style = style, TypeId = info.TypeId, Height = 54 }));
            sections.Children.Add(new StackPanel { Children = { title, grid } });
        }

        if (sections.Children.Count == 0)
            sections.Children.Add(new TextBlock { Text = "No parts match your search.", Classes = { "dim" }, Margin = new Thickness(6) });
    }

    private Border Tile(ComponentInfo info, ComponentPreview preview)
    {
        var tile = new Border
        {
            Classes = { "tile" },
            Child = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    preview,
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
            pressed = info;
            pressPoint = e.GetPosition(this);
            dragging = false;
            e.Pointer.Capture(tile);
            e.Handled = true;
        };
        tile.PointerMoved += (_, e) =>
        {
            if (pressed is null || Canvas is null) return;
            var p = e.GetPosition(this);
            if (!dragging && Math.Abs(p.X - pressPoint.X) + Math.Abs(p.Y - pressPoint.Y) > 6)
            {
                dragging = true;
                Canvas.BeginPlacement(pressed);
                if (Canvas.IsPlacing) Hint?.Invoke(this, $"Drop the {info.DisplayName} on the workspace.");
            }
            if (dragging) Canvas.DragPlacement(e.GetPosition(Canvas));
        };
        tile.PointerReleased += (_, e) =>
        {
            if (pressed is null || Canvas is null) return;
            bool wasDragging = dragging;
            pressed = null;
            dragging = false;
            e.Pointer.Capture(null);
            if (wasDragging)
            {
                if (!Canvas.IsPlacing) return; // refused: the canvas has said why
                Hint?.Invoke(this, "");
                Canvas.DropPlacement(e.GetPosition(Canvas));
            }
            else
            {
                Canvas.BeginPlacement(info);
                if (Canvas.IsPlacing) Hint?.Invoke(this, $"Click on the workspace to place the {info.DisplayName}. Shift+click to place several, Esc to cancel.");
            }
        };
        tile.PointerCaptureLost += (_, _) =>
        {
            if (dragging) Canvas?.CancelPlacement();
            pressed = null;
            dragging = false;
        };
        return tile;
    }
}
