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
/// Editor for a programmable chip's program: the HT46R47's ChipBASIC or the EEPROM's 6502 assembly (see
/// <see cref="ChipLanguage"/>). Compiles as you type; "Program chip" burns the program into the chip on the workspace
/// (an undoable edit).
/// </summary>
public sealed class ProgramEditorWindow : Window
{
    private readonly Workspace workspace;
    private readonly Guid chipId;
    private readonly ChipLanguage language;
    private readonly TextBox editor;
    private readonly TextBlock compileStatus = new() { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock caretText = new() { FontSize = 12, Classes = { "dim" }, VerticalAlignment = VerticalAlignment.Center };
    private readonly ListBox errorList = new() { MaxHeight = 120, FontSize = 12 };
    private readonly Button programButton;
    private readonly DispatcherTimer compileTimer;
    private bool closingConfirmed;

    public ProgramEditorWindow(Workspace workspace, ElectricalPart chip)
    {
        this.workspace = workspace;
        chipId = chip.Id;
        language = ChipLanguage.For(chip) ?? throw new ArgumentException($"{chip.TypeId} has no program", nameof(chip));

        Title = TitleFor(chip);
        Width = 1040;
        Height = 700;
        MinWidth = 640;
        MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        editor = new TextBox
        {
            Text = chip.GetProperty("Program"),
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
        ToolTip.SetTip(programButton, language.ProgramHint);
        programButton.Click += (_, _) => ProgramChip();
        var closeButton = new Button { Content = "Close", CornerRadius = new CornerRadius(7), Padding = new Thickness(14, 6) };
        closeButton.Click += (_, _) => Close();

        var examples = new ComboBox
        {
            PlaceholderText = "Load an example program…",
            ItemsSource = language.Examples.Select(e => e.Name).ToList(),
            MinWidth = 280,
        };
        examples.SelectionChanged += async (_, _) =>
        {
            if (examples.SelectedIndex < 0) return;
            var example = language.Examples[examples.SelectedIndex];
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
                new TextBlock { Text = $"{language.ChipName} program", FontSize = 17, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                examples,
            },
        });

        errorList.SelectionChanged += (_, _) =>
        {
            if (errorList.SelectedItem is ListBoxItem { Tag: ProgramError error }) GoTo(error.Line, error.Column);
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
                Content = language.BuildReference(),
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
        ScreenFit.Keep(this);
        Recompile();
        UpdateCaret();
    }

    internal TextBox Editor => editor;

    /// <summary>The chip being edited, found again by id (undo replaces the circuit's objects).</summary>
    private ElectricalPart? Chip => workspace.Circuit.Components.FirstOrDefault(c => c.Id == chipId) as ElectricalPart;

    private string TitleFor(ElectricalPart chip) =>
        string.IsNullOrWhiteSpace(chip.Label) ? $"{language.ChipName} program - LogicLab" : $"{language.ChipName} \"{chip.Label}\" program - LogicLab";

    /// <summary>The editor's text differs from the program in the chip (which undo can also change).</summary>
    private bool IsDirty => Chip is { } chip && (editor.Text ?? "") != chip.GetProperty("Program");

    private void Recompile()
    {
        var check = language.Check(editor.Text ?? "");
        errorList.Items.Clear();
        foreach (var error in check.Errors)
            errorList.Items.Add(new ListBoxItem { Content = $"Line {error.Line}, col {error.Column}:  {error.Message}", Tag = error, Foreground = Paint.ErrorBrush });
        errorList.IsVisible = check.Errors.Count > 0;
        if (check.Errors.Count == 0)
        {
            compileStatus.Text = $"✓ {check.Summary}";
            compileStatus.Foreground = Paint.HighBrush;
        }
        else
        {
            compileStatus.Text = $"✖ {check.Errors.Count} error{(check.Errors.Count == 1 ? "" : "s")}. {language.ErrorConsequence}";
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
            _ = Dialogs.Info(this, "Chip not found", $"This {language.ChipName} is no longer on the workspace, so there is nothing to program.");
            return false;
        }
        string text = editor.Text ?? "";
        if (chip.GetProperty("Program") != text)
            workspace.Edit(() => workspace.Circuit.SetProperty(chip, "Program", text));
        else
            language.Reprogrammed(chip);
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
}
