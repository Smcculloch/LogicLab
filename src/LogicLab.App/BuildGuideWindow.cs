using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using LogicLab.App.Rendering;
using LogicLab.Core.Electronics;
using LogicLab.Core.Model;

namespace LogicLab.App;

/// <summary>
/// The build guide of a breadboard project, beside the board: what to buy, which wires to cut and what to do, step by step. A step is
/// ticked off when it is done, and a click on it shows the part or wire on the board. It follows edits to the circuit.
/// </summary>
public sealed class BuildGuideWindow : Window
{
    private readonly Document document;
    private readonly StackPanel list = new() { Spacing = 14, Margin = new Thickness(18, 4, 18, 20) };
    private readonly TextBlock progress = new() { FontSize = 12.5, Classes = { "dim" }, VerticalAlignment = VerticalAlignment.Center };
    private readonly DispatcherTimer rebuild;
    private readonly List<(BuildStep Step, CheckBox Box)> steps = [];
    private BuildGuide guide;

    public BuildGuideWindow(Document document)
    {
        this.document = document;
        guide = BuildGuide.For(document.Workspace.Circuit);
        Title = $"Build guide: {document.Workspace.DisplayName} - LogicLab";
        Width = 470;
        Height = 780;
        MinWidth = 340;
        MinHeight = 300;
        ShowInTaskbar = false;

        var save = new Button { Content = "Save to print…", Classes = { "primary" }, CornerRadius = new CornerRadius(7), Padding = new Thickness(14, 6) };
        ToolTip.SetTip(save, "Save the guide with a picture of the board as a web page, to print or to read on a phone");
        save.Click += (_, _) => SaveRequested?.Invoke(this, guide);
        DockPanel.SetDock(save, Dock.Right);
        var top = new DockPanel { Margin = new Thickness(18, 14, 18, 10), Children = { save, progress } };
        DockPanel.SetDock(top, Dock.Top);
        Content = new DockPanel
        {
            Children = { top, new ScrollViewer { Content = list, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } },
        };

        // An edit may be one of many, such as the steps of a nudge.
        rebuild = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, (_, _) => Rebuild());
        rebuild.Stop();
        document.Workspace.Changed += OnChanged;
        Closed += (_, _) =>
        {
            rebuild.Stop();
            document.Workspace.Changed -= OnChanged;
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
        ScreenFit.Keep(this);
        Show(guide);
    }

    /// <summary>Raised to show what a step is about on the board.</summary>
    public event EventHandler<BuildStep>? StepChosen;

    public event EventHandler<BuildGuide>? SaveRequested;

    internal IReadOnlyList<(BuildStep Step, CheckBox Box)> Steps => steps;
    internal string Progress => progress.Text ?? "";

    private void OnChanged(object? sender, EventArgs e)
    {
        rebuild.Stop();
        rebuild.Start();
    }

    internal void Rebuild()
    {
        rebuild.Stop();
        guide = BuildGuide.For(document.Workspace.Circuit);
        Show(guide);
    }

    private void Show(BuildGuide shown)
    {
        steps.Clear();
        list.Children.Clear();
        if (shown.Problems.Count > 0)
            list.Children.Add(Section("First, on the screen", "", shown.Problems.Select(p => (Control)Text(p, Paint.ErrorBrush))));
        list.Children.Add(Section("Parts", "", shown.Shopping.Select(i => Item(i.Count, i.Name, i.Note))));
        if (shown.Wires.Count > 0)
            list.Children.Add(Section("Wires to cut", "The lengths include 8 mm at each end to go into the holes.",
                shown.Wires.Select(w => Item(w.Count, $"{w.Color}, {BuildGuide.Length(w)}", null))));
        foreach (var stage in shown.Stages)
            list.Children.Add(Section(stage.Title, stage.Introduction, stage.Steps.Select(StepRow)));
        if (shown.Advice.Count > 0)
            list.Children.Add(Section("Good to know", "", shown.Advice.Select(a => (Control)Text(a, Paint.TextBrush))));
        ShowProgress();
    }

    private static Border Section(string title, string introduction, IEnumerable<Control> rows)
    {
        var body = new StackPanel { Spacing = 6, Children = { new TextBlock { Text = title.ToUpperInvariant(), Classes = { "section" } } } };
        if (introduction.Length > 0) body.Children.Add(new TextBlock { Text = introduction, Classes = { "dim" }, FontSize = 12, TextWrapping = TextWrapping.Wrap });
        body.Children.AddRange(rows);
        return new Border { Classes = { "card" }, Child = body };
    }

    private static TextBlock Text(string text, IBrush brush) => new() { Text = text, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Foreground = brush };

    private static Grid Item(int count, string name, string? note)
    {
        var number = new TextBlock { Text = $"{count} ×", FontSize = 12.5, Classes = { "dim" } };
        var text = new StackPanel { Children = { Text(name, Paint.TextBrush) } };
        if (note is not null) text.Children.Add(new TextBlock { Text = note, FontSize = 11.5, Classes = { "dim" }, TextWrapping = TextWrapping.Wrap });
        Grid.SetColumn(text, 1);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("38,*"), Children = { number, text } };
    }

    private Control StepRow(BuildStep step)
    {
        var text = new StackPanel { Children = { Text(step.Text, Paint.TextBrush) } };
        if (step.Note is not null) text.Children.Add(new TextBlock { Text = step.Note, FontSize = 11.5, Classes = { "dim" }, TextWrapping = TextWrapping.Wrap });
        var row = new Border { Child = text, Background = Brushes.Transparent, Padding = new Thickness(4, 4, 0, 4) };
        if (step.Part is not null || step.Wire is not null)
        {
            row.Cursor = new Cursor(StandardCursorType.Hand);
            row.PointerPressed += (_, _) => StepChosen?.Invoke(this, step);
        }
        var box = new CheckBox { IsChecked = document.BuiltSteps.Contains(step.Key), VerticalAlignment = VerticalAlignment.Top, MinWidth = 30 };
        void Dim() => text.Opacity = box.IsChecked == true ? 0.5 : 1;
        Dim();
        box.IsCheckedChanged += (_, _) =>
        {
            Dim();
            if (box.IsChecked == true) document.BuiltSteps.Add(step.Key);
            else document.BuiltSteps.Remove(step.Key);
            ShowProgress();
            // On to the next.
            if (box.IsChecked == true && steps.Select(s => s.Step).FirstOrDefault(s => !document.BuiltSteps.Contains(s.Key)) is { } next)
                StepChosen?.Invoke(this, next);
        };
        steps.Add((step, box));
        Grid.SetColumn(row, 1);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { box, row } };
    }

    private void ShowProgress()
    {
        int done = steps.Count(s => document.BuiltSteps.Contains(s.Step.Key));
        progress.Text = done == 0 ? $"{steps.Count} steps. Click one to see it on the board." : done == steps.Count ? "All done!" : $"{done} of {steps.Count} steps done";
    }
}
