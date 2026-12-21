using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using LogicLab.App.Rendering;
using LogicLab.Core.Electronics;
using LogicLab.Core.Electronics.Programming;

namespace LogicLab.App;

/// <summary>
/// Editor for a microcontroller's program. Compiles as you type; "Program chip" burns the program into the chip
/// on the workspace (an undoable edit), which restarts it from the top, like re-plugging a freshly programmed chip.
/// </summary>
public sealed class ProgramEditorWindow : Window
{
    private readonly Workspace workspace;
    private readonly Guid chipId;
    private readonly TextBox editor;
    private readonly TextBlock compileStatus = new() { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock caretText = new() { FontSize = 12, Classes = { "dim" }, VerticalAlignment = VerticalAlignment.Center };
    private readonly ListBox errorList = new() { MaxHeight = 120, FontSize = 12 };
    private readonly Button programButton;
    private readonly DispatcherTimer compileTimer;
    private bool closingConfirmed;

    public ProgramEditorWindow(Workspace workspace, Ht46r47 chip)
    {
        this.workspace = workspace;
        chipId = chip.Id;

        Title = TitleFor(chip);
        Width = 1040;
        Height = 700;
        MinWidth = 640;
        MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        editor = new TextBox
        {
            Text = chip.Program,
            AcceptsReturn = true,
            AcceptsTab = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = TextCache.MonoFont,
            FontSize = 13.5,
            VerticalContentAlignment = VerticalAlignment.Top,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 8),
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(editor, ScrollBarVisibility.Auto);
        ScrollViewer.SetVerticalScrollBarVisibility(editor, ScrollBarVisibility.Auto);
        editor.TextChanged += (_, _) =>
        {
            compileTimer!.Stop();
            compileTimer.Start();
        };
        editor.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.CaretIndexProperty) UpdateCaret();
        };

        compileTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) =>
        {
            compileTimer!.Stop();
            Recompile();
        });

        programButton = new Button { Content = "Program chip", Classes = { "primary" }, CornerRadius = new CornerRadius(7), Padding = new Thickness(14, 6) };
        ToolTip.SetTip(programButton, "Write this program into the chip (Ctrl+S). The chip restarts from the first line.");
        programButton.Click += (_, _) => ProgramChip();
        var closeButton = new Button { Content = "Close", CornerRadius = new CornerRadius(7), Padding = new Thickness(14, 6) };
        closeButton.Click += (_, _) => Close();

        var examples = new ComboBox
        {
            PlaceholderText = "Load an example program…",
            ItemsSource = ExamplePrograms.All.Select(e => e.Name).ToList(),
            MinWidth = 280,
        };
        examples.SelectionChanged += async (_, _) =>
        {
            if (examples.SelectedIndex < 0) return;
            var example = ExamplePrograms.All[examples.SelectedIndex];
            examples.SelectedIndex = -1;
            if (IsDirty && editor.Text != example.Source)
            {
                var answer = await Dialogs.Ask(this, "Replace the program?",
                    $"Load \"{example.Name}\" into the editor? Your unprogrammed changes will be replaced.", "Replace", "Cancel");
                if (answer != "Replace") return;
            }
            editor.Text = example.Source;
            editor.CaretIndex = 0;
            Recompile();
        };

        var toolbar = new DockPanel { Margin = new Thickness(14, 12, 14, 8) };
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { programButton, closeButton } };
        DockPanel.SetDock(right, Dock.Right);
        toolbar.Children.Add(right);
        toolbar.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 14,
            Children =
            {
                new TextBlock { Text = "HT46R47 program", FontSize = 17, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                examples,
            },
        });

        errorList.SelectionChanged += (_, _) =>
        {
            if (errorList.SelectedItem is ListBoxItem { Tag: CompileError error }) GoTo(error.Line, error.Column);
        };

        var status = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        DockPanel.SetDock(caretText, Dock.Right);
        status.Children.Add(caretText);
        status.Children.Add(compileStatus);

        var left = new DockPanel { Margin = new Thickness(14, 0, 8, 14) };
        DockPanel.SetDock(status, Dock.Bottom);
        DockPanel.SetDock(errorList, Dock.Bottom);
        left.Children.Add(status);
        left.Children.Add(errorList);
        left.Children.Add(editor);

        var reference = new Border
        {
            Classes = { "card" },
            Margin = new Thickness(0, 0, 14, 14),
            Child = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = BuildReference(),
            },
        };

        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("*,330") };
        body.Children.Add(left);
        Grid.SetColumn(reference, 1);
        body.Children.Add(reference);

        var root = new DockPanel();
        DockPanel.SetDock(toolbar, Dock.Top);
        root.Children.Add(toolbar);
        root.Children.Add(body);
        Content = root;

        KeyDown += OnKeyDown;
        Closing += OnClosing;
        Opened += (_, _) =>
        {
            editor.Focus();
            editor.CaretIndex = 0;
        };
        Recompile();
        UpdateCaret();
    }

    internal TextBox Editor => editor;

    /// <summary>The chip being edited, found again by id (undo replaces the circuit's objects).</summary>
    private Ht46r47? Chip => workspace.Circuit.Components.FirstOrDefault(c => c.Id == chipId) as Ht46r47;

    private static string TitleFor(Ht46r47 chip) =>
        string.IsNullOrWhiteSpace(chip.Label) ? "HT46R47 program - LogicLab" : $"HT46R47 \"{chip.Label}\" program - LogicLab";

    /// <summary>The editor's text differs from the program in the chip (which undo can also change).</summary>
    private bool IsDirty => Chip is { } chip && (editor.Text ?? "") != chip.Program;

    private void Recompile()
    {
        var program = ChipProgram.Compile(editor.Text ?? "");
        errorList.Items.Clear();
        foreach (var error in program.Errors)
            errorList.Items.Add(new ListBoxItem { Content = $"Line {error.Line}, col {error.Column}:  {error.Message}", Tag = error, Foreground = Paint.ErrorBrush });
        errorList.IsVisible = program.Errors.Count > 0;
        if (program.IsValid)
        {
            compileStatus.Text = $"✓ Compiles: {program.Code.Count} instructions, {program.Variables.Count(v => !v.StartsWith('('))} variables";
            compileStatus.Foreground = Paint.HighBrush;
        }
        else
        {
            compileStatus.Text = $"✖ {program.Errors.Count} error{(program.Errors.Count == 1 ? "" : "s")}. The chip can still be programmed, but it will not run until they are fixed.";
            compileStatus.Foreground = Paint.ErrorBrush;
        }
    }

    private void UpdateCaret()
    {
        string text = editor.Text ?? "";
        int index = Math.Clamp(editor.CaretIndex, 0, text.Length);
        int line = 1, column = 1;
        for (int i = 0; i < index; i++)
        {
            if (text[i] == '\n')
            {
                line++;
                column = 1;
            }
            else if (text[i] != '\r')
            {
                column++;
            }
        }
        caretText.Text = $"Ln {line}, Col {column}";
    }

    private void GoTo(int line, int column)
    {
        string text = editor.Text ?? "";
        int index = 0;
        for (int l = 1; l < line && index < text.Length; index++)
            if (text[index] == '\n') l++;
        editor.CaretIndex = Math.Min(text.Length, index + Math.Max(0, column - 1));
        editor.Focus();
    }

    /// <summary>Writes the editor's text into the chip as one undoable edit.</summary>
    internal bool ProgramChip()
    {
        if (Chip is not { } chip)
        {
            _ = Dialogs.Info(this, "Chip not found", "This HT46R47 is no longer on the workspace, so there is nothing to program.");
            return false;
        }
        string text = editor.Text ?? "";
        if (chip.Program != text)
            workspace.Edit(() => workspace.Circuit.SetProperty(chip, "Program", text));
        else
            chip.Restart();
        workspace.Circuit.MarkDirty(chip);
        Title = TitleFor(chip);
        return true;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        bool command = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (command && e.Key is Key.S or Key.Enter)
        {
            ProgramChip();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    /// <summary>True when the editor holds text that has not been programmed into the chip.</summary>
    internal bool HasUnprogrammedChanges => IsDirty;

    /// <summary>Asks what to do with unprogrammed changes. Returns false if the user cancels.</summary>
    internal async Task<bool> ConfirmCloseAsync()
    {
        if (!HasUnprogrammedChanges) return true;
        Activate();
        var answer = await Dialogs.Ask(this, "Program the chip?",
            "The editor has changes that are not in the chip yet. Program the chip with them before closing?",
            "Program chip", "Discard changes", "Cancel");
        if (answer == "Cancel" || answer is null) return false;
        return answer != "Program chip" || ProgramChip();
    }

    /// <summary>Closes without asking (the main window has already asked).</summary>
    internal void CloseWithoutAsking()
    {
        closingConfirmed = true;
        Close();
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (closingConfirmed || !HasUnprogrammedChanges) return;
        e.Cancel = true;
        if (await ConfirmCloseAsync()) CloseWithoutAsking();
    }

    // ---- Language reference -----------------------------------------------------------------

    private static Control BuildReference()
    {
        var panel = new StackPanel { Spacing = 6 };
        void Heading(string text) => panel.Children.Add(new TextBlock { Text = text, Classes = { "section" }, Margin = new Thickness(0, 8, 0, 0) });
        void Text(string text) => panel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#C4CEDD")) });
        void Code(string text) => panel.Children.Add(new Border
        {
            Background = Paint.CodeBackground,
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8, 5),
            Child = new TextBlock { Text = text, FontFamily = TextCache.MonoFont, FontSize = 11.5, Foreground = Paint.TextBrush },
        });

        panel.Children.Add(new TextBlock { Text = "ChipBASIC", FontSize = 16, FontWeight = FontWeight.SemiBold });
        Text("A small BASIC for the HT46R47. Each instruction takes 1 µs, like the real chip at 4 MHz. Upper and lower case are the same.");

        Heading("PINS AND PORTS");
        Text("Pins: PA0-PA7, PB0-PB3, PD0. Ports: PA (8 bits), PB (4 bits), PD (1 bit). Every pin starts as an input.");
        Code("high PA0         ' output 1 (VDD)\nlow PA0          ' output 0 (VSS)\ntoggle PA0\nPA = 0b00001111   ' write a whole port\ninput PB1        ' floating input\npullup PB1       ' input with pull-up\nif PB1 = 0 then …  ' read a pin (0/1)\nx = PA            ' read a port");

        Heading("TIME");
        Code("wait 500     ' milliseconds\nwaitus 50    ' microseconds\nt = millis() ' ms since start");

        Heading("ANALOG AND PWM");
        Text("adc(0)-adc(3) measure AN0-AN3 (PB0-PB3): 0 at VSS up to 511 at VDD. pwm sets the duty cycle on PD0.");
        Code("level = adc(0)\npwm 128      ' 50 % (0-255)\npwm 0        ' off");

        Heading("VARIABLES AND MATHS");
        Text("Variables are whole numbers and need no declaring. Operators: + - * / mod (or %), & | ^ ~ << >>, = <> < > <= >=, and or not.");
        Code("const SPEED = 100\ncount = count + 1\ntable steps = 1, 2, 4, 8\nPA = steps(i)\nx = random(10)  ' 0-9\nx = abs(y) : z = min(a, b)");

        Heading("DECISIONS AND LOOPS");
        Code("if x > 5 then\n  …\nelseif x = 0 then\n  …\nelse\n  …\nend if\n\nfor i = 0 to 7 step 1\n  …\nnext\n\nwhile x < 10\n  …\nwend\n\ndo\n  …\nloop until x = 0\n\nbreak   ' leave a loop");

        Heading("SUBROUTINES AND LABELS");
        Text("The chip's stack has six levels, so subroutines can call each other at most six deep.");
        Code("gosub flash\n…\nsub flash\n  high PA0 : wait 50 : low PA0\nend sub\n\nagain:\n  goto again\nhalt   ' stop here\nend    ' end of program");

        Heading("COMMENTS");
        Code("' comment\n// comment\nrem comment");
        return panel;
    }
}
