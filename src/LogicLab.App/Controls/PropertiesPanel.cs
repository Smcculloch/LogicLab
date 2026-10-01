using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LogicLab.App.Rendering;
using LogicLab.Core.Components;
using LogicLab.Core.Model;

namespace LogicLab.App.Controls;

/// <summary>Right sidebar: editable properties of the selection, or tips when nothing is selected.</summary>
public sealed class PropertiesPanel : UserControl
{
    private readonly StackPanel stack = new() { Spacing = 14, Margin = new Thickness(14, 14, 14, 20) };
    private readonly List<(Pin Pin, Ellipse Dot)> livePins = [];
    private CircuitCanvas? canvas;
    private Workspace watched = null!;
    private Control? firstEditor;
    private bool rebuildQueued;

    public PropertiesPanel()
    {
        Content = new ScrollViewer { Content = stack, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    }

    public void Attach(CircuitCanvas target)
    {
        canvas = target;
        watched = canvas.Workspace;
        watched.Changed += OnWorkspaceChanged;
        canvas.SelectionChanged += (_, _) => QueueRebuild();
        canvas.WorkspaceSwapped += (_, _) =>
        {
            watched.Changed -= OnWorkspaceChanged;
            watched = canvas.Workspace;
            watched.Changed += OnWorkspaceChanged;
            QueueRebuild();
        };
        Rebuild();
    }

    private void OnWorkspaceChanged(object? sender, EventArgs e) => QueueRebuild();

    /// <summary>Moves keyboard focus to the first editor (double-click on a component).</summary>
    public void FocusFirstEditor()
    {
        Rebuild();
        Dispatcher.UIThread.Post(() =>
        {
            firstEditor?.Focus();
            if (firstEditor is TextBox box) box.SelectAll();
        }, DispatcherPriority.Background);
    }

    private void QueueRebuild()
    {
        if (rebuildQueued) return;
        rebuildQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            rebuildQueued = false;
            // Do not tear down an editor the user is typing in.
            if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox focused && focused.IsVisible && stack.IsVisualAncestorOf(focused))
                return;
            Rebuild();
        }, DispatcherPriority.Background);
    }

    private Workspace Workspace => canvas!.Workspace;

    private void Rebuild()
    {
        stack.Children.Clear();
        livePins.Clear();
        firstEditor = null;
        if (canvas is null) return;

        var selection = canvas.Selection;
        if (selection.Count == 1) ShowComponent(selection.First());
        else if (selection.Count > 1) ShowMultiple(selection.Count);
        else if (canvas.SelectedWire is { } wire) ShowWire(wire);
        else ShowWorkspace();
    }

    // ---- Sections -----------------------------------------------------------------------------

    private void ShowComponent(Component c)
    {
        var info = ComponentRegistry.Find(c.TypeId);
        var color = Paint.CategoryColor(info?.Category);
        stack.Children.Add(new StackPanel
        {
            Spacing = 6,
            Children =
            {
                CategoryBadge(info?.Category ?? "", color),
                new TextBlock { Text = info?.DisplayName ?? c.TypeId, FontSize = 20, FontWeight = FontWeight.SemiBold },
                new TextBlock { Text = info?.Description ?? "", TextWrapping = TextWrapping.Wrap, Classes = { "dim" }, FontSize = 12.5 },
            },
        });

        var editors = new StackPanel { Spacing = 12 };
        foreach (var property in c.GetProperties())
        {
            var editor = CreateEditor(c, property);
            firstEditor ??= editor;
            editors.Children.Add(Field(property.DisplayName, editor, property.Hint));
        }
        stack.Children.Add(Card("PROPERTIES", editors));

        var rotate = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*") };
        var left = ActionButton("Rotate ⟲", () => canvas!.RotateSelection(-1));
        var right = ActionButton("Rotate ⟳", () => canvas!.RotateSelection(1));
        Grid.SetColumn(right, 2);
        rotate.Children.Add(left);
        rotate.Children.Add(right);
        var layout = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = $"Position  {c.X:0}, {c.Y:0}     Rotation  {c.Rotation * 90}°", Classes = { "dim" }, FontSize = 12 },
                rotate,
            },
        };
        stack.Children.Add(Card("LAYOUT", layout));

        if (c.Pins.Any())
            stack.Children.Add(Card("PINS", PinList(c)));

        var actions = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*") };
        var dup = ActionButton("Duplicate", () => canvas!.Duplicate());
        var del = ActionButton("Delete", () => canvas!.DeleteSelection());
        Grid.SetColumn(del, 2);
        actions.Children.Add(dup);
        actions.Children.Add(del);
        stack.Children.Add(actions);
    }

    private Control PinList(Component c)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,*") };
        grid.Children.Add(PinColumn("Inputs", c.Inputs));
        var outputs = PinColumn("Outputs", c.Outputs);
        Grid.SetColumn(outputs, 2);
        grid.Children.Add(outputs);
        return grid;
    }

    private Control PinColumn(string title, IReadOnlyList<Pin> pins)
    {
        var panel = new StackPanel { Spacing = 3 };
        panel.Children.Add(new TextBlock { Text = title, Classes = { "dim" }, FontSize = 11, Margin = new Thickness(0, 0, 0, 2) });
        if (pins.Count == 0) panel.Children.Add(new TextBlock { Text = "—", Classes = { "dim" } });
        foreach (var pin in pins)
        {
            string name = pin.Name.StartsWith('~') ? "NOT " + pin.Name[1..] : pin.Name;
            var dot = new Ellipse
            {
                Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center,
                Fill = pin.Value ? Paint.HighBrush : Paint.LowBrush,
            };
            livePins.Add((pin, dot));
            panel.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 7,
                Children = { dot, new TextBlock { Text = name, FontSize = 12, FontFamily = TextCache.MonoFont } },
            });
        }
        return panel;
    }

    /// <summary>Updates the pin indicators to the current signal levels (called periodically).</summary>
    public void RefreshLiveValues()
    {
        foreach (var (pin, dot) in livePins)
        {
            var brush = pin.Value ? Paint.HighBrush : Paint.LowBrush;
            if (!ReferenceEquals(dot.Fill, brush)) dot.Fill = brush;
        }
    }

    private void ShowMultiple(int count)
    {
        stack.Children.Add(new TextBlock { Text = $"{count} parts selected", FontSize = 20, FontWeight = FontWeight.SemiBold });
        var buttons = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                ActionButton("Rotate ⟳", () => canvas!.RotateSelection(1)),
                ActionButton("Duplicate", () => canvas!.Duplicate()),
                ActionButton("Delete", () => canvas!.DeleteSelection()),
            },
        };
        stack.Children.Add(Card("ACTIONS", buttons));
        stack.Children.Add(Card("TIP", Paragraph("Drag any selected part to move them together. Arrow keys nudge, R rotates.")));
    }

    private void ShowWire(Wire wire)
    {
        stack.Children.Add(new TextBlock { Text = "Wire", FontSize = 20, FontWeight = FontWeight.SemiBold });
        var details = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                Paragraph($"From  {Describe(wire.From)}"),
                Paragraph($"To      {Describe(wire.To)}"),
                Paragraph($"Signal  {(wire.Value ? "1 (high)" : "0 (low)")}"),
            },
        };
        stack.Children.Add(Card("CONNECTION", details));
        stack.Children.Add(ActionButton("Delete Wire", () => canvas!.DeleteSelection()));
    }

    private static string Describe(Pin pin)
    {
        var name = ComponentRegistry.Find(pin.Owner.TypeId)?.DisplayName ?? pin.Owner.TypeId;
        if (!string.IsNullOrEmpty(pin.Owner.Label)) name += $" \"{pin.Owner.Label}\"";
        return $"{name} . {pin.Name}";
    }

    private void ShowWorkspace()
    {
        var circuit = Workspace.Circuit;
        stack.Children.Add(new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = Workspace.DisplayName, FontSize = 20, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = $"{circuit.Components.Count} parts · {circuit.Wires.Count} wires", Classes = { "dim" } },
            },
        });

        stack.Children.Add(Card("GETTING STARTED", new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Bullet("Drag gates or chips from the left onto the workspace (or click one, then click the workspace)."),
                Bullet("Drag from any pin to another pin to connect a wire. Wires carry 1 (green) or 0."),
                Bullet("Drag the input end of a wire away to disconnect it."),
                Bullet("Click switches, buttons and DIP switches to operate them."),
                Bullet("Double-click a part to edit its label and settings."),
                Bullet("Try File ▸ Examples for ready-made circuits."),
            },
        }));

        stack.Children.Add(Card("NAVIGATION", new StackPanel
        {
            Spacing = 5,
            Children =
            {
                Shortcut("Scroll", "Wheel / two-finger swipe, Shift+wheel sideways"),
                Shortcut("Pan", "Right / middle drag, Space+drag"),
                Shortcut("Zoom", "Ctrl+wheel or pinch"),
                Shortcut("Fit circuit", "F"),
                Shortcut("Select many", "Drag a box, Ctrl+click"),
                Shortcut("Rotate", "R / Shift+R"),
                Shortcut("Delete", "Del"),
                Shortcut("Run / pause clock", "F5"),
                Shortcut("Step clock", "F10"),
            },
        }));
    }

    // ---- Editors ------------------------------------------------------------------------------

    private void Apply(Component c, string name, string value)
    {
        if (c.GetProperty(name) == value) return;
        Workspace.Edit(() => Workspace.Circuit.SetProperty(c, name, value));
        canvas!.InvalidateVisual();
    }

    private Control CreateEditor(Component c, PropertyDescriptor p)
    {
        string current = c.GetProperty(p.Name);
        switch (p.Kind)
        {
            case PropertyKind.Integer:
            case PropertyKind.Number:
            {
                bool integer = p.Kind == PropertyKind.Integer;
                var box = new NumericUpDown
                {
                    Minimum = (decimal)p.Min,
                    Maximum = (decimal)Math.Min(p.Max, 1_000_000),
                    Increment = 1,
                    FormatString = integer ? "0" : "0.###",
                    Value = decimal.TryParse(current, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : (decimal)p.Min,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                };
                box.ValueChanged += (_, e) =>
                {
                    if (e.NewValue is { } value)
                        Apply(c, p.Name, (integer ? Math.Round(value) : value).ToString(CultureInfo.InvariantCulture));
                };
                return box;
            }

            case PropertyKind.Choice:
            {
                bool colors = ReferenceEquals(p.Choices, LedColors.Names);
                var combo = new ComboBox
                {
                    ItemsSource = p.Choices,
                    SelectedItem = current,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                };
                if (colors)
                {
                    combo.ItemTemplate = new FuncDataTemplate<string>((name, _) => new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 8,
                        Children =
                        {
                            new Ellipse { Width = 11, Height = 11, Fill = new SolidColorBrush(Paint.LedColor(name ?? "")), VerticalAlignment = VerticalAlignment.Center },
                            new TextBlock { Text = name },
                        },
                    });
                }
                combo.SelectionChanged += (_, _) =>
                {
                    if (combo.SelectedItem is string value) Apply(c, p.Name, value);
                };
                return combo;
            }

            default:
            {
                bool multiline = p.Kind == PropertyKind.MultilineText;
                var box = new TextBox
                {
                    Text = current,
                    AcceptsReturn = multiline,
                    TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
                    MinHeight = multiline ? 90 : 0,
                    PlaceholderText = p.Name == Component.LabelProperty.Name ? "e.g. A, Sum, Clock" : null,
                };
                box.LostFocus += (_, _) => Apply(c, p.Name, box.Text ?? "");
                box.KeyDown += (_, e) =>
                {
                    bool commit = e.Key == Key.Enter && (!multiline || e.KeyModifiers.HasFlag(KeyModifiers.Control));
                    if (commit)
                    {
                        Apply(c, p.Name, box.Text ?? "");
                        canvas!.Focus();
                        e.Handled = true;
                    }
                    else if (e.Key == Key.Escape)
                    {
                        box.Text = c.GetProperty(p.Name);
                        canvas!.Focus();
                        e.Handled = true;
                    }
                };
                return box;
            }
        }
    }

    // ---- Building blocks ----------------------------------------------------------------------

    private static Control Field(string label, Control editor, string? hint)
    {
        var panel = new StackPanel { Spacing = 5 };
        panel.Children.Add(new TextBlock { Text = label, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#AEB9CB")) });
        panel.Children.Add(editor);
        if (hint is not null) panel.Children.Add(new TextBlock { Text = hint, FontSize = 11, Classes = { "dim" } });
        return panel;
    }

    private static Control Card(string title, Control body) => new Border
    {
        Classes = { "card" },
        Child = new StackPanel
        {
            Spacing = 10,
            Children = { new TextBlock { Text = title, Classes = { "section" } }, body },
        },
    };

    private static Control CategoryBadge(string category, Color color) => new Border
    {
        Classes = { "pill" },
        HorizontalAlignment = HorizontalAlignment.Left,
        Background = new SolidColorBrush(color, 0.16),
        Child = new TextBlock { Text = category.ToUpperInvariant(), Foreground = new SolidColorBrush(color) },
    };

    private static Button ActionButton(string text, Action action)
    {
        var button = new Button { Content = text, Classes = { "action" } };
        button.Click += (_, _) => action();
        return button;
    }

    private static TextBlock Paragraph(string text) =>
        new() { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12.5 };

    private static Control Bullet(string text) => new Grid
    {
        ColumnDefinitions = new ColumnDefinitions("14,*"),
        Children =
        {
            new Ellipse { Width = 5, Height = 5, Fill = Paint.AccentBrush, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 7, 0, 0) },
            WithColumn(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Foreground = new SolidColorBrush(Color.Parse("#C4CEDD")) }, 1),
        },
    };

    private static Control Shortcut(string action, string keys) => new Grid
    {
        ColumnDefinitions = new ColumnDefinitions("Auto,*"),
        Children =
        {
            new TextBlock { Text = action, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#C4CEDD")) },
            WithColumn(new TextBlock { Text = keys, FontSize = 11.5, Classes = { "dim" }, HorizontalAlignment = HorizontalAlignment.Right, TextAlignment = TextAlignment.Right, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 0, 0, 0) }, 1),
        },
    };

    private static Control WithColumn(Control control, int column)
    {
        Grid.SetColumn(control, column);
        return control;
    }
}
