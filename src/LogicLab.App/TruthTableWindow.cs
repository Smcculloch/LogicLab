using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using LogicLab.App.Controls;
using LogicLab.App.Rendering;
using LogicLab.Core.Components;
using LogicLab.Core.Logic;
using LogicLab.Core.Model;

namespace LogicLab.App;

/// <summary>What the two truth table windows share: the table under its names, with a text above and buttons below.</summary>
public abstract class TableWindow : Window
{
    protected TableWindow(bool picksCells)
    {
        Header = new TruthTableView { IsHeader = true };
        Rows = new TruthTableView { PicksCells = picksCells };
        Width = 460;
        Height = 620;
        MinWidth = 340;
        MinHeight = 260;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
        ScreenFit.Keep(this);
    }

    internal TruthTableView Header { get; }
    internal TruthTableView Rows { get; }

    protected TextBlock Status { get; } = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Foreground = Paint.TextBrush };

    protected void Lay(Control top, Control bottom)
    {
        var rows = new ScrollViewer { Content = Rows, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
        // The names go sideways with the rows below them.
        var names = new ScrollViewer { Content = Header, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
        rows.ScrollChanged += (_, _) =>
        {
            names.Offset = new Vector(rows.Offset.X, 0);
            Rows.InvalidateVisual(); // only what is in sight is drawn
        };
        DockPanel.SetDock(names, Dock.Top);
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        top.Margin = new Thickness(18, 14, 18, 10);
        bottom.Margin = new Thickness(18, 10, 18, 14);
        var card = new Border { Classes = { "card" }, Margin = new Thickness(18, 0), Padding = new Thickness(6), Child = new DockPanel { Children = { names, rows } } };
        Content = new DockPanel { Children = { top, bottom, card } };
    }

    protected void ShowTable(TruthTable? table) => Header.Table = Rows.Table = table;

    protected static Button Action(string text, Action click, bool primary = false)
    {
        var button = new Button { Content = text, CornerRadius = new CornerRadius(7), Padding = new Thickness(14, 6) };
        if (primary) button.Classes.Add("primary");
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>The table for a spreadsheet or a report.</summary>
    protected async void CopyTable()
    {
        if (Rows.Table is { } table && Clipboard is { } clipboard) await clipboard.SetTextAsync(table.ToText());
    }
}

/// <summary>
/// The truth table of a circuit or of some parts in it. The row that the circuit is in is lit up, a click on a row sets the switches, and it
/// follows edits.
/// </summary>
public sealed class CircuitTableWindow : TableWindow
{
    private readonly Workspace workspace;
    private readonly HashSet<Guid>? parts;
    private readonly DispatcherTimer rebuild, follow;
    private readonly Button change, copy;
    private CircuitTable? result;
    private int version;

    /// <param name="parts">The selected parts it is about; null for the whole circuit.</param>
    public CircuitTableWindow(Workspace workspace, IReadOnlyCollection<Component>? parts) : base(picksCells: false)
    {
        this.workspace = workspace;
        this.parts = parts?.Select(p => p.Id).ToHashSet();
        string what = parts is null ? workspace.DisplayName
            : parts.Count > 1 ? $"{parts.Count} selected parts"
            : parts.First() is var only && only.Label.Trim() is { Length: > 0 } label ? label : ComponentRegistry.Describe(parts.First())?.DisplayName ?? "selected part";
        Title = $"Truth table: {what} - LogicLab";
        change = Action("Change it…", () => ChangeRequested?.Invoke(this, result!.Table));
        ToolTip.SetTip(change, "Fill the table in another way, and get the gates that do it in a new tab");
        copy = Action("Copy", CopyTable);
        ToolTip.SetTip(copy, "Copy the table as text, to paste into a spreadsheet");
        Lay(Status, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { change, copy } });

        rebuild = new DispatcherTimer(TimeSpan.FromMilliseconds(300), DispatcherPriority.Background, (_, _) => _ = RebuildAsync());
        rebuild.Stop();
        follow = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) => Follow());
        follow.Start();
        workspace.Changed += OnChanged;
        Closed += (_, _) =>
        {
            rebuild.Stop();
            follow.Stop();
            workspace.Changed -= OnChanged;
        };
        Status.Text = "Trying every combination…";
        change.IsEnabled = copy.IsEnabled = false;
        Ready = RebuildAsync();
    }

    public event EventHandler<TruthTable>? ChangeRequested;

    /// <summary>Raised when a click has set the switches.</summary>
    public event EventHandler? SwitchesSet;

    /// <summary>Done when the table is there, for tests.</summary>
    internal Task Ready { get; private set; }

    internal string Text => Status.Text ?? "";

    private void OnChanged(object? sender, EventArgs e)
    {
        rebuild.Stop();
        rebuild.Start();
    }

    internal Task Refresh() => Ready = RebuildAsync();

    private async Task RebuildAsync()
    {
        rebuild.Stop();
        int mine = ++version;
        var circuit = workspace.Circuit;
        List<Component>? chosen = parts is null ? null : [.. circuit.Components.Where(c => parts.Contains(c.Id))];
        var (table, problem) = await Task.Run(CircuitTable.Prepare(circuit, chosen));
        if (mine != version) return; // edited in the meantime
        result = table;
        ShowTable(table?.Table);
        change.IsEnabled = table is not null && table.Table.Inputs.Count <= GateMaker.MaxInputs && table.Table.Outputs.Count <= GateMaker.MaxOutputs;
        copy.IsEnabled = table is not null;
        Rows.Clicked = table is { CanSet: true } ? SetSwitches : null;
        Status.Text = problem ?? (table!.CanSet ? "The lit row is how the switches are now. Click a row to set them." : "The lit row is how the circuit is now.");
        Follow();
    }

    private void SetSwitches(int row, int? output)
    {
        result!.Set(workspace.Circuit, row);
        workspace.Simulator.Propagate();
        Follow();
        SwitchesSet?.Invoke(this, EventArgs.Empty);
    }

    internal void Follow() => Rows.CurrentRow = result?.CurrentRow(workspace.Circuit);
}

/// <summary>A truth table to fill in, and the gates that do what it says.</summary>
public sealed class TableEditorWindow : TableWindow
{
    private const string Examples = "Names with spaces between them. ";

    private readonly TextBlock formulas = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Foreground = Paint.TextBrush };
    private readonly Button make;
    private TruthTable table;

    public TableEditorWindow(TruthTable start) : base(picksCells: true)
    {
        table = start;
        Title = "Gates from a truth table - LogicLab";
        Height = 700;
        InputNames = new TextBox { Text = string.Join(" ", start.Inputs.Select(Word)) };
        OutputNames = new TextBox { Text = string.Join(" ", start.Outputs.Select(Word)) };
        table = start.Inputs.Count > 0 ? Renamed(start) : start;
        InputNames.TextChanged += (_, _) => OnNames();
        OutputNames.TextChanged += (_, _) => OnNames();
        OnlyNand = new CheckBox { Content = "Only NAND gates", FontSize = 12.5 };
        ToolTip.SetTip(OnlyNand, "Everything can be made of NAND gates alone. It takes a few more of them.");
        OnlyNand.IsCheckedChanged += (_, _) => ShowGates();
        make = Action("Make the circuit", MakeCircuit, primary: true);

        var names = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,*"), RowDefinitions = new RowDefinitions("Auto,Auto") };
        void Put(Control c, int row, int column)
        {
            Grid.SetRow(c, row);
            Grid.SetColumn(c, column);
            names.Children.Add(c);
        }
        Put(new TextBlock { Text = $"Inputs (up to {GateMaker.MaxInputs})", Classes = { "dim" }, FontSize = 12, Margin = new Thickness(0, 0, 0, 4) }, 0, 0);
        Put(new TextBlock { Text = $"Outputs (up to {GateMaker.MaxOutputs})", Classes = { "dim" }, FontSize = 12, Margin = new Thickness(0, 0, 0, 4) }, 0, 2);
        Put(InputNames, 1, 0);
        Put(OutputNames, 1, 2);
        var top = new StackPanel { Spacing = 10, Children = { names, Status } };
        var bottom = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new ScrollViewer { Content = formulas, MaxHeight = 110, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Children = { make, OnlyNand } },
            },
        };
        Lay(top, bottom);
        Rows.Clicked = (row, output) => Turn(row, output!.Value);
        OnNames();
    }

    /// <summary>Raised with the circuit to show.</summary>
    public event EventHandler<Circuit>? MakeRequested;

    internal TextBox InputNames { get; }
    internal TextBox OutputNames { get; }
    internal CheckBox OnlyNand { get; }
    internal bool CanMake => make.IsEnabled;
    internal string Formulas => formulas.Text ?? "";
    internal TruthTable Table => table;

    /// <summary>An empty table to begin with.</summary>
    public static TruthTable Empty => new(["A", "B"], ["Q"]);

    /// <summary>A name as one word, since spaces separate them.</summary>
    private static string Word(string name) => string.Join("_", name.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries));

    private static TruthTable Renamed(TruthTable from)
    {
        var renamed = new TruthTable([.. from.Inputs.Select(Word)], [.. from.Outputs.Select(Word)]);
        for (int row = 0; row < from.RowCount; row++)
            for (int o = 0; o < from.Outputs.Count; o++) renamed[row, o] = from[row, o];
        return renamed;
    }

    private void OnNames()
    {
        static string[] Split(TextBox box) => (box.Text ?? "").Split([' ', ',', ';'], StringSplitOptions.RemoveEmptyEntries);
        string[] inputs = Split(InputNames), outputs = Split(OutputNames);
        string? problem = inputs.Length == 0 ? "Name at least one input."
            : outputs.Length == 0 ? "Name at least one output."
            : inputs.Length > GateMaker.MaxInputs ? $"{GateMaker.MaxInputs} inputs is the most."
            : outputs.Length > GateMaker.MaxOutputs ? $"{GateMaker.MaxOutputs} outputs is the most."
            : inputs.Concat(outputs).GroupBy(n => n).FirstOrDefault(g => g.Count() > 1) is { } twice ? $"There are two called {twice.Key}." : null;
        make.IsEnabled = problem is null;
        Status.Text = problem ?? $"{Examples}Click an output to turn it from 0 to 1, and to X where it does not matter: that can save gates.";
        Status.Foreground = problem is null ? Paint.TextBrush : Paint.ErrorBrush;
        if (problem is not null) return; // half a name is being typed: keep what is filled in
        if (!inputs.SequenceEqual(table.Inputs) || !outputs.SequenceEqual(table.Outputs))
        {
            // The same number of names: one is being changed, not taken away.
            table = inputs.Length == table.Inputs.Count && outputs.Length == table.Outputs.Count ? Same(table, inputs, outputs) : table.With(inputs, outputs);
        }
        ShowTable(table);
        ShowGates();
    }

    private static TruthTable Same(TruthTable from, string[] inputs, string[] outputs)
    {
        var table = new TruthTable(inputs, outputs);
        for (int row = 0; row < from.RowCount; row++)
            for (int o = 0; o < outputs.Length; o++) table[row, o] = from[row, o];
        return table;
    }

    internal void MakeCircuit() => MakeRequested?.Invoke(this, GateMaker.Make(table, OnlyNand.IsChecked == true));

    internal void Turn(int row, int output)
    {
        table[row, output] = table[row, output] switch { false => true, true => null, _ => false };
        Rows.InvalidateVisual();
        ShowGates();
    }

    private void ShowGates()
    {
        int count = GateMaker.CountGates(GateMaker.Make(table, OnlyNand.IsChecked == true));
        formulas.Text = string.Join("\n", table.Outputs.Select((name, o) => $"{name} = {GateMaker.Formula(table, o)}")) + $"\n{count switch { 0 => "No gates needed", 1 => "1 gate", _ => $"{count} gates" }}";
    }
}
