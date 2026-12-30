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
using LogicLab.Core.Electronics;
using LogicLab.Core.Model;

namespace LogicLab.App.Controls;

/// <summary>Right sidebar: editable properties of the selection, or tips when nothing is selected.</summary>
public sealed class PropertiesPanel : UserControl
{
    private readonly StackPanel stack = new() { Spacing = 14, Margin = new Thickness(14, 14, 14, 20) };
    private readonly List<(Pin Pin, Ellipse Dot)> livePins = [];
    private readonly List<Action> liveUpdates = [];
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

    /// <summary>Raised by the chip's "Edit program…" button.</summary>
    public event EventHandler<ElectricalPart>? EditProgramRequested;

    /// <summary>Raised to fill an EEPROM from a file, and to write one from it.</summary>
    public event EventHandler<SerialTerminal>? TerminalRequested;
    public event EventHandler<Eeprom28C256>? LoadRomRequested, SaveRomRequested, WriteRomRequested;

    /// <summary>Raised by a lesson's or example's "Start again" button.</summary>
    public event EventHandler? StartAgainRequested;

    /// <summary>The user's own chips, to tell whether a newer version exists.</summary>
    public ChipLibrary? Library { get; set; }

    public event EventHandler<CustomChip>? EditChipRequested;
    public event EventHandler<CustomChip>? UpdateChipRequested;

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
        liveUpdates.Clear();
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
        var info = ComponentRegistry.Describe(c);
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

        if (c is ElectricalPart part) stack.Children.Add(WarningCard(part));
        if (c is CustomChip custom) ShowCustomChip(custom);
        if (c is Ht46r47 chip) ShowProgram(chip);
        if (c is Eeprom28C256 rom) ShowRom(rom);
        if (c is W65C02Chip cpu) ShowProcessor(cpu);
        if (c is SerialTerminal terminal) ShowTerminal(terminal);
        if (c is Multimeter multimeter) stack.Children.Add(MeterGuideCard(multimeter));

        var editors = new StackPanel { Spacing = 12 };
        foreach (var property in c.GetProperties())
        {
            if (property.Kind == PropertyKind.Code) continue; // edited in the program editor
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

        if (c is Breadboard board)
        {
            stack.Children.Add(Card("BOARD", ReadingList(board)));
            stack.Children.Add(Card("HOW IT WORKS", new StackPanel
            {
                Spacing = 6,
                Children =
                {
                    Bullet("Under each column, holes A–E are joined by one metal strip, and F–J by another. The gap in the middle keeps them apart, so a chip can straddle it."),
                    Bullet(board.Rows.Any(r => r.IsRail)
                        ? "The long rows along the edges (the rails) are joined end to end: use them for + and −."
                        : "This mini board has no rails: run + and − to a column of their own."),
                    Bullet("Hover a hole to see which holes it is joined to. Drag from a hole to make a jumper wire."),
                    Bullet("Moving the board moves everything plugged into it."),
                },
            }));
        }
        else if (c is DipPart chipPart)
        {
            stack.Children.Add(Card("PINS", ChipPinTable(chipPart)));
            stack.Children.Add(Card("MEASUREMENTS", ReadingList(chipPart)));
        }
        else if (c is ElectricalPart electrical)
        {
            stack.Children.Add(Card("MEASUREMENTS", ReadingList(electrical)));
            stack.Children.Add(Card("TERMINALS", TerminalList(electrical)));
        }
        else if (c.Pins.Any())
        {
            stack.Children.Add(Card("PINS", PinList(c)));
        }

        var actions = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*") };
        var dup = ActionButton("Duplicate", () => canvas!.Duplicate());
        var del = ActionButton("Delete", () => canvas!.DeleteSelection());
        Grid.SetColumn(del, 2);
        actions.Children.Add(dup);
        actions.Children.Add(del);
        stack.Children.Add(actions);
    }

    private void ShowCustomChip(CustomChip chip)
    {
        var id = chip.Definition.Id;
        var circuit = Workspace.Circuit;
        long parts = circuit.Chips.CountParts(id);
        var card = new StackPanel { Spacing = 8, Children = { Paragraph($"Made of {parts:N0} {(parts == 1 ? "part" : "parts")}.") } };
        if (Library?.PathOf(id) is not null && Library.Chips.Find(id) is not null && !circuit.Chips.HasSame(id, Library.Chips))
        {
            card.Children.Add(Paragraph("My Chips has another version of this chip. This circuit still uses its own copy."));
            card.Children.Add(ActionButton("Update to Latest Version", () => UpdateChipRequested?.Invoke(this, chip)));
        }
        card.Children.Add(ActionButton("Edit Chip…", () => EditChipRequested?.Invoke(this, chip)));
        stack.Children.Add(Card("INSIDE", card));
    }

    /// <summary>For a tab that shows the inside of a chip: the chip's name, description and pins.</summary>
    private void ShowInsideOf(ChipIdentity chip)
    {
        var card = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Paragraph("This circuit is the inside of a chip. Saving it (Ctrl+S) changes the chip in every open circuit that uses it."),
                Field("Name", IdentityEditor(chip.Name, 24, text => text.Length > 0, (now, text) => now with { Name = text }), null),
                Field("Description", IdentityEditor(chip.Description, 300, _ => true, (now, text) => now with { Description = text }), null),
            },
        };
        if (ChipDefinition.ProblemWith(Workspace.Circuit) is { } problem)
        {
            card.Children.Add(Paragraph(problem));
        }
        else
        {
            var made = ChipDefinition.FromCircuit(Workspace.Circuit, chip);
            card.Children.Add(Paragraph($"Inputs: {string.Join(", ", made.InputNames.DefaultIfEmpty("none"))}\nOutputs: {string.Join(", ", made.OutputNames)}"));
        }
        stack.Children.Add(Card("CHIP", card));
    }

    private TextBox IdentityEditor(string current, int maxLength, Func<string, bool> accept, Func<ChipIdentity, string, ChipIdentity> change)
    {
        var box = new TextBox { Text = current, MaxLength = maxLength, TextWrapping = TextWrapping.Wrap };
        var workspace = Workspace;
        void Commit()
        {
            string text = box.Text?.Trim() ?? "";
            if (workspace.Circuit.Chip is not { } now) return;
            if (!accept(text)) box.Text = current;
            else if (change(now, text) is var next && next != now) workspace.Edit(() => workspace.Circuit.Chip = next);
        }
        box.LostFocus += (_, _) => Commit();
        box.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Escape)) return;
            if (e.Key == Key.Escape) box.Text = current;
            else Commit();
            canvas!.Focus();
            e.Handled = true;
        };
        return box;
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

    /// <summary>Updates the pin indicators, measurements and chip state to the current values (called periodically).</summary>
    public void RefreshLiveValues()
    {
        foreach (var (pin, dot) in livePins)
        {
            var brush = pin.Value ? Paint.HighBrush : Paint.LowBrush;
            if (!ReferenceEquals(dot.Fill, brush)) dot.Fill = brush;
        }
        foreach (var update in liveUpdates) update();
    }

    // ---- Breadboard parts ---------------------------------------------------------------------

    private double Supply => Workspace.Simulator.Electrical.SupplyVoltage;

    /// <summary>Shown only while the part reports a problem (too much current, reversed supply…).</summary>
    private Control WarningCard(ElectricalPart part)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Foreground = Paint.WarningBrush };
        var card = new Border
        {
            Classes = { "card" },
            BorderBrush = Paint.WarningBrush,
            BorderThickness = new Thickness(1),
            Child = new StackPanel
            {
                Spacing = 6,
                Children = { new TextBlock { Text = "⚠ WARNING", Classes = { "section" }, Foreground = Paint.WarningBrush }, text },
            },
        };
        Button? replace = null;
        if (part is LightEmittingDiode)
        {
            replace = ActionButton("Replace LED", () => canvas!.ReplaceBurntLeds());
            ((StackPanel)card.Child).Children.Add(replace);
        }
        else if (part is Multimeter)
        {
            replace = ActionButton("Replace fuse", () => canvas!.ReplaceFuses());
            ((StackPanel)card.Child).Children.Add(replace);
        }
        void Update()
        {
            if (replace is not null) replace.IsVisible = part is LightEmittingDiode { IsBurnt: true } or Multimeter { IsFuseBlown: true };
            card.IsVisible = part.Warning is not null;
            if (text.Text != part.Warning) text.Text = part.Warning;
        }
        Update();
        liveUpdates.Add(Update);
        return card;
    }

    /// <summary>How to measure with the dial where it is now, in numbered steps.</summary>
    private Control MeterGuideCard(Multimeter meter)
    {
        var title = new TextBlock { Classes = { "section" } };
        var steps = new StackPanel { Spacing = 6 };
        (MeterDial, bool)? shown = null;
        void Update()
        {
            if (shown == (meter.Dial, meter.IsSecond)) return;
            shown = (meter.Dial, meter.IsSecond);
            title.Text = meter.Dial switch
            {
                MeterDial.Off => "THE LEADS",
                MeterDial.DcVolts or MeterDial.AcVolts => "MEASURING VOLTS",
                MeterDial.Ohms => "MEASURING OHMS",
                MeterDial.Diode => meter.IsSecond ? "THE BEEPER" : "TESTING A DIODE",
                MeterDial.Gain => "TRANSISTORS",
                _ => "MEASURING CURRENT",
            };
            steps.Children.Clear();
            foreach (var (text, i) in meter.Guide.Select((t, i) => (t, i)))
            {
                var number = new TextBlock { Text = $"{i + 1}.", Width = 18, FontSize = 12.5, Classes = { "dim" } };
                DockPanel.SetDock(number, Dock.Left);
                steps.Children.Add(new DockPanel { Children = { number, new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12.5 } } });
            }
        }
        Update();
        liveUpdates.Add(Update);
        return new Border { Classes = { "card" }, Child = new StackPanel { Spacing = 8, Children = { title, steps } } };
    }

    private Control ReadingList(ElectricalPart part)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var values = new List<TextBlock>();
        foreach (var reading in part.Readings)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            int row = grid.RowDefinitions.Count - 1;
            var name = new TextBlock { Text = reading.Name, FontSize = 12, Classes = { "dim" }, Margin = new Thickness(0, 2) };
            var value = new TextBlock { Text = reading.Value, FontSize = 12, FontFamily = TextCache.MonoFont, Margin = new Thickness(10, 2, 0, 2), HorizontalAlignment = HorizontalAlignment.Right };
            Grid.SetRow(name, row);
            Grid.SetRow(value, row);
            Grid.SetColumn(value, 1);
            grid.Children.Add(name);
            grid.Children.Add(value);
            values.Add(value);
        }
        liveUpdates.Add(() =>
        {
            int i = 0;
            foreach (var reading in part.Readings)
            {
                if (i >= values.Count) break;
                if (values[i].Text != reading.Value) values[i].Text = reading.Value;
                i++;
            }
        });
        return grid;
    }

    private Control TerminalList(ElectricalPart part)
    {
        var panel = new StackPanel { Spacing = 3 };
        foreach (var pin in part.Terminals)
        {
            var dot = new Ellipse { Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center };
            var volts = new TextBlock { FontSize = 12, FontFamily = TextCache.MonoFont, HorizontalAlignment = HorizontalAlignment.Right };
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("14,*,Auto") };
            row.Children.Add(dot);
            var name = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children = { new TextBlock { Text = pin.Name, FontSize = 12, FontFamily = TextCache.MonoFont } },
            };
            bool plugged = false;
            if (part is { IsPhysical: true, PlugsIn: true })
            {
                // Which hole the leg is in: what you need to build it on a real board.
                var hole = Breadboard.FindHole(Workspace.Circuit, pin.WorldPosition);
                plugged = hole is not null;
                name.Children.Add(new TextBlock
                {
                    Text = hole is null ? "  not in a hole" : $"  in {hole.Name}",
                    FontSize = 12,
                    FontFamily = TextCache.MonoFont,
                    Foreground = hole is null ? Paint.WarningBrush : Paint.AccentBrush,
                });
            }
            row.Children.Add(WithColumn(name, 1));
            row.Children.Add(WithColumn(volts, 2));
            panel.Children.Add(row);
            void Update()
            {
                dot.Fill = Paint.VoltageBrush(pin.Voltage, Supply);
                volts.Text = pin.IsConnected || plugged ? Units.Format(pin.Voltage, "V") : "not connected";
            }
            Update();
            liveUpdates.Add(Update);
        }
        return panel;
    }

    /// <summary>The chip's program: what it is doing, the source with the running line, and the editor button.</summary>
    private void ShowProgram(Ht46r47 chip)
    {
        var status = new TextBlock { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.Medium };
        var listing = new ProgramListing { Source = chip.Program, ErrorLines = chip.Compiled.Errors.Select(e => e.Line) };
        var scroller = new ScrollViewer
        {
            Content = listing,
            MaxHeight = 300,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        var body = new StackPanel { Spacing = 10 };
        body.Children.Add(status);
        body.Children.Add(new Border
        {
            Child = scroller,
            CornerRadius = new CornerRadius(6),
            ClipToBounds = true,
            BorderBrush = Paint.TooltipPen.Brush,
            BorderThickness = new Thickness(1),
        });

        if (!chip.Compiled.IsValid)
        {
            var errors = new StackPanel { Spacing = 3 };
            foreach (var error in chip.Compiled.Errors.Take(4))
                errors.Children.Add(new TextBlock { Text = $"Line {error.Line}: {error.Message}", FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Foreground = Paint.ErrorBrush });
            if (chip.Compiled.Errors.Count > 4)
                errors.Children.Add(new TextBlock { Text = $"…and {chip.Compiled.Errors.Count - 4} more.", FontSize = 11.5, Classes = { "dim" } });
            body.Children.Add(errors);
        }
        else
        {
            body.Children.Add(new TextBlock
            {
                Text = $"{chip.Compiled.Code.Count} instructions · {chip.Compiled.Variables.Count(v => !v.StartsWith('('))} variables",
                FontSize = 11, Classes = { "dim" },
            });
        }

        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,Auto") };
        var edit = ActionButton("Edit program…", () => EditProgramRequested?.Invoke(this, chip));
        edit.Classes.Add("primary");
        var restart = ActionButton("Restart", () =>
        {
            chip.Restart();
            Workspace.Circuit.MarkDirty(chip);
            canvas!.InvalidateVisual();
        });
        ToolTip.SetTip(restart, "Start the program again from the top, like pulling RES low.");
        buttons.Children.Add(edit);
        buttons.Children.Add(WithColumn(restart, 2));
        body.Children.Add(buttons);
        firstEditor ??= edit;

        void Update()
        {
            string text = chip.StatusText;
            if (status.Text != text) status.Text = text;
            status.Foreground = chip.Status switch
            {
                ChipStatus.Running or ChipStatus.Waiting => Paint.HighBrush,
                ChipStatus.Error or ChipStatus.ProgramError => Paint.ErrorBrush,
                ChipStatus.Reset => Paint.WarningBrush,
                _ => Paint.TextDimBrush,
            };
            listing.CurrentLine = chip.IsExecuting ? chip.Cpu.CurrentLine : 0;
        }
        Update();
        liveUpdates.Add(Update);
        stack.Children.Add(Card("PROGRAM", body));

        var variables = new TextBlock { FontSize = 12, FontFamily = TextCache.MonoFont, TextWrapping = TextWrapping.Wrap };
        var variablesCard = Card("VARIABLES", variables);
        void UpdateVariables()
        {
            var list = chip.Cpu.Variables.ToList();
            variablesCard.IsVisible = list.Count > 0;
            int width = list.Count == 0 ? 0 : list.Max(v => v.Name.Length);
            string text = string.Join("\n", list.Select(v => $"{v.Name.PadRight(width)} = {v.Value}"));
            if (variables.Text != text) variables.Text = text;
        }
        UpdateVariables();
        liveUpdates.Add(UpdateVariables);
        stack.Children.Add(variablesCard);
    }

    /// <summary>The EEPROM's program: whether it assembled, the source with the line the 6502 is on, and the editor button.</summary>
    private void ShowRom(Eeprom28C256 rom)
    {
        var program = rom.Assembled;
        var body = new StackPanel { Spacing = 10 };
        var listing = new ProgramListing { IsAssembly = true, Source = rom.Program, ErrorLines = program.Errors.Select(e => e.Line) };
        body.Children.Add(new Border
        {
            Child = new ScrollViewer
            {
                Content = listing,
                MaxHeight = 300,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            },
            CornerRadius = new CornerRadius(6),
            ClipToBounds = true,
            BorderBrush = Paint.TooltipPen.Brush,
            BorderThickness = new Thickness(1),
        });
        if (program.IsValid)
        {
            int reset = rom.Contents[0x7FFC] | rom.Contents[0x7FFD] << 8;
            body.Children.Add(new TextBlock { Text = $"{program.ByteCount} bytes · starts at ${reset:X4}", FontSize = 11, Classes = { "dim" } });
        }
        else
        {
            var errors = new StackPanel { Spacing = 3 };
            foreach (var error in program.Errors.Take(4))
                errors.Children.Add(new TextBlock { Text = $"Line {error.Line}: {error.Message}", FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Foreground = Paint.ErrorBrush });
            if (program.Errors.Count > 4)
                errors.Children.Add(new TextBlock { Text = $"…and {program.Errors.Count - 4} more.", FontSize = 11.5, Classes = { "dim" } });
            body.Children.Add(errors);
        }
        var edit = ActionButton("Edit program…", () => EditProgramRequested?.Invoke(this, rom));
        edit.Classes.Add("primary");
        body.Children.Add(edit);
        var load = ActionButton("Load file…", () => LoadRomRequested?.Invoke(this, rom));
        ToolTip.SetTip(load, "Fill the chip from a binary image (.bin), Intel HEX (.hex) or 6502 assembly (.s)");
        var save = ActionButton("Save file…", () => SaveRomRequested?.Invoke(this, rom));
        ToolTip.SetTip(save, "Write what is in the chip to a file, as a chip programmer needs it (.bin or .hex), or the program (.s)");
        Grid.SetColumn(save, 2);
        body.Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*"), Children = { load, save } });
        var chip = ActionButton("Write a real chip…", () => WriteRomRequested?.Invoke(this, rom));
        ToolTip.SetTip(chip, "Put the program into a real 28C256 with an Arduino, or read one");
        body.Children.Add(chip);
        firstEditor ??= edit;

        // Follow the processor: the line whose bytes it fetched last.
        void Update()
        {
            var cpu = Workspace.Circuit.Components.OfType<W65C02Chip>().FirstOrDefault(c => c.IsPowered);
            listing.CurrentLine = cpu?.CurrentInstruction is { } now && program.LineAt(now.Address) is int line ? line : 0;
        }
        Update();
        liveUpdates.Add(Update);
        stack.Children.Add(Card("PROGRAM", body));
    }

    private void ShowTerminal(SerialTerminal terminal)
    {
        var open = ActionButton("Type on it…", () => TerminalRequested?.Invoke(this, terminal));
        open.Classes.Add("primary");
        firstEditor ??= open;
        stack.Children.Add(Card("KEYBOARD", new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = "Opens its screen in a window, where you can type. A double-click on the terminal does too.", FontSize = 11.5, Classes = { "dim" }, TextWrapping = TextWrapping.Wrap },
                open,
            },
        }));
    }

    /// <summary>The 6502's registers, the instruction it is running, and its last bus cycles (a bus monitor).</summary>
    private void ShowProcessor(W65C02Chip chip)
    {
        var status = new TextBlock { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.Medium };
        var registers = new TextBlock { FontSize = 12, FontFamily = TextCache.MonoFont };
        stack.Children.Add(Card("PROCESSOR", new StackPanel { Spacing = 8, Children = { status, registers } }));

        var monitor = new TextBlock { FontSize = 11.5, FontFamily = TextCache.MonoFont };
        stack.Children.Add(Card("BUS MONITOR", new StackPanel
        {
            Spacing = 6,
            Children =
            {
                new TextBlock { Text = "The last clock cycles, newest at the bottom: address, read or write, data. ▸ marks an instruction fetch.", FontSize = 11, Classes = { "dim" }, TextWrapping = TextWrapping.Wrap },
                monitor,
            },
        }));

        void Update()
        {
            var cpu = chip.Cpu;
            string text = !chip.IsPowered ? "No power"
                : cpu.ResetLine ? "Held in reset (RESB is low)"
                : cpu.IsStopped ? "Stopped (STP): only a reset starts it again"
                : cpu.IsWaiting ? "Waiting for an interrupt (WAI)"
                : chip.CurrentInstruction is { } now ? $"${now.Address:X4}  {now.Text}"
                : "Starting";
            if (status.Text != text) status.Text = text;
            status.Foreground = chip.IsPowered && !cpu.ResetLine && !cpu.IsStopped ? Paint.HighBrush : Paint.TextDimBrush;

            string flags = string.Concat("NV1BDIZC".Select((f, i) => (cpu.P >> (7 - i) & 1) != 0 ? f : '·'));
            string regs = $"A  ${cpu.A:X2}   X  ${cpu.X:X2}   Y  ${cpu.Y:X2}\nSP ${cpu.S:X2}   PC ${cpu.PC:X4}\nP  {flags}";
            if (registers.Text != regs) registers.Text = regs;

            var lines = chip.History.TakeLast(16).Select(r =>
                $"{(r.Sync ? '▸' : ' ')} ${r.Address:X4}  {(r.IsRead ? 'r' : 'W')}  ${r.Data:X2}  {Convert.ToString(r.Data, 2).PadLeft(8, '0')}");
            string log = string.Join("\n", lines);
            if (log.Length == 0) log = "(no clock cycles yet)";
            if (monitor.Text != log) monitor.Text = log;
        }
        Update();
        liveUpdates.Add(Update);
    }

    private Control ChipPinTable(DipPart chip)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("20,58,*,Auto") };
        var rows = new List<(Ellipse Dot, TextBlock Function, TextBlock Volts)>();
        foreach (var state in chip.PinStates)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            int row = grid.RowDefinitions.Count - 1;
            var number = new TextBlock { Text = state.Number.ToString(), FontSize = 11, Classes = { "dim" }, FontFamily = TextCache.MonoFont, Margin = new Thickness(0, 1.5) };
            var dot = new Ellipse { Width = 6, Height = 6, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            var name = new TextBlock { Text = state.Name, FontSize = 11, FontFamily = TextCache.MonoFont, Margin = new Thickness(10, 1.5, 4, 1.5) };
            var function = new TextBlock { FontSize = 11, Classes = { "dim" }, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1.5) };
            var volts = new TextBlock { FontSize = 11, FontFamily = TextCache.MonoFont, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(6, 1.5, 0, 1.5) };
            var nameCell = new Panel { Children = { dot, name } };
            foreach (var (cell, column) in new (Control, int)[] { (number, 0), (nameCell, 1), (function, 2), (volts, 3) })
            {
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, column);
                grid.Children.Add(cell);
            }
            rows.Add((dot, function, volts));
        }
        void Update()
        {
            int i = 0;
            foreach (var state in chip.PinStates)
            {
                var (dot, function, volts) = rows[i++];
                dot.Fill = Paint.VoltageBrush(state.Voltage, Supply);
                if (function.Text != state.Function)
                {
                    function.Text = state.Function;
                    ToolTip.SetTip(function, state.Function);
                }
                string v = $"{state.Voltage:0.00} V";
                if (volts.Text != v) volts.Text = v;
            }
        }
        Update();
        liveUpdates.Add(Update);
        return grid;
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
                Paragraph(wire.IsElectrical
                    ? $"Voltage  {Units.Format(wire.From.Voltage, "V")}"
                    : $"Signal  {(wire.Value ? "1 (high)" : "0 (low)")}"),
            },
        };
        stack.Children.Add(Card("CONNECTION", details));
        if (wire.IsElectrical && Workspace.Circuit.Style == CircuitStyle.Breadboard)
        {
            var swatches = new WrapPanel();
            foreach (var name in JumperColors.Names)
            {
                bool current = (wire.Color ?? JumperColors.Default) == name;
                var swatch = new Button
                {
                    Width = 26,
                    Height = 26,
                    Margin = new Thickness(0, 0, 6, 6),
                    Padding = new Thickness(0),
                    CornerRadius = new CornerRadius(13),
                    Background = new SolidColorBrush(Paint.JumperColor(name)),
                    BorderBrush = current ? Paint.AccentBrush : Brushes.Transparent,
                    BorderThickness = new Thickness(current ? 2.5 : 0),
                };
                ToolTip.SetTip(swatch, name);
                swatch.Click += (_, _) => canvas!.SetWireColor(wire, name); // the edit rebuilds this panel
                swatches.Children.Add(swatch);
            }
            stack.Children.Add(Card("COLOUR", swatches));
            var shape = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    Paragraph(wire.Bends.Count switch
                    {
                        0 => "Straight. Drag an end to another hole to move it. Drag the wire itself to bend it, e.g. to route it around parts or along the board's edge.",
                        1 => "Bent once. Drag an end to another hole, drag a bend to move it, drag the wire to add another, double-click a bend to remove it.",
                        var n => $"Bent {n} times. Drag an end to another hole, drag a bend to move it, drag the wire to add another, double-click a bend to remove it.",
                    }),
                },
            };
            if (wire.Bends.Count > 0) shape.Children.Add(ActionButton("Straighten", () => canvas!.StraightenWire(wire)));
            stack.Children.Add(Card("SHAPE", shape));
        }
        stack.Children.Add(ActionButton("Delete Wire", () => canvas!.DeleteSelection()));
    }

    private static string Describe(Pin pin)
    {
        var name = ComponentRegistry.Describe(pin.Owner)?.DisplayName ?? pin.Owner.TypeId;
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

        if (circuit.Chip is { } chip) ShowInsideOf(chip);

        if (Workspace.Example is { } example)
        {
            string what = example.IsLesson ? "lesson" : "example";
            stack.Children.Add(Card(what.ToUpperInvariant(), new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    Paragraph($"Play around freely: the original {what} is always in the Library, and nothing you do here changes it. Saving makes a copy of your own."),
                    ActionButton("Start again", () => StartAgainRequested?.Invoke(this, EventArgs.Empty)),
                },
            }));
        }

        if (circuit.Style == CircuitStyle.Breadboard)
            stack.Children.Add(Card("BREADBOARD PROJECT", new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    Bullet("New to this? The Library on the left has a course that starts with your first LED."),
                    Bullet("Parts are drawn at real size: one hole is 0.1 inch. Lay it out here, then copy it hole for hole onto a real breadboard."),
                    Bullet("Drag parts from the left onto the board. A leg in a hole is connected to every hole in the same strip; hover a hole to see its strip."),
                    Bullet("Drag from a hole to another hole to add a jumper wire. Click a wire to select it: then drag an end to another hole, change its colour, or press Del. Drag the wire itself to bend it."),
                    Bullet("Move a part and its wires go along. Hold Alt to move the part alone."),
                    Bullet("The battery holder and multimeter sit beside the board: wire their leads into holes."),
                    Bullet("Select a part to see which holes its legs are in. Resistors and diodes have a lead spacing setting."),
                    Bullet("Drag a breadboard from Breadboards to add another one, or a bigger one."),
                },
            }));
        else stack.Children.Add(Card("GETTING STARTED", new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Bullet("New to this? The Library on the left has five courses, from how a transistor works to a computer of your own."),
                Bullet("Drag gates or chips from the left onto the workspace (or click one, then click the workspace)."),
                Bullet("Drag from any pin to another pin to connect a wire. Wires carry 1 (green) or 0."),
                Bullet("Drag the input end of a wire away to disconnect it."),
                Bullet("Click switches, buttons and DIP switches to operate them."),
                Bullet("Double-click a part to edit its label and settings. Double-click an HT46R47 to edit its program, or a serial terminal to type on it."),
                Bullet("Make your own chips: build a circuit with switches and LEDs, then File ▸ Make Chip. Double-click a chip to see inside it."),
                Bullet("The Breadboard tab has real electronics: batteries, resistors, LEDs, transistors and a programmable HT46R47 microcontroller. Wires there are coloured by voltage."),
                Bullet("Look in the Library for ready-made circuits, or try File ▸ New Breadboard Project to lay parts out on real breadboards."),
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
                Shortcut("Oscilloscope", "F8, right-click a pin to probe it"),
                Shortcut("Library", "Ctrl+L"),
                Shortcut("Show / hide the sidebar", "Ctrl+B"),
                Shortcut("New breadboard project", "Ctrl+Shift+N"),
                Shortcut("Make a chip", "Ctrl+M"),
                Shortcut("Truth table", "Ctrl+T"),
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
                // A dial can be turned on the part itself too.
                if (c is Multimeter)
                    liveUpdates.Add(() =>
                    {
                        if (!combo.IsDropDownOpen && combo.SelectedItem as string != c.GetProperty(p.Name)) combo.SelectedItem = c.GetProperty(p.Name);
                    });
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
        if (hint is not null) panel.Children.Add(new TextBlock { Text = hint, FontSize = 11, Classes = { "dim" }, TextWrapping = TextWrapping.Wrap });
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
