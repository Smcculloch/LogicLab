using Avalonia.Interactivity;
using LogicLab.Core.Components;
using LogicLab.Core.Logic;
using LogicLab.Core.Model;

namespace LogicLab.App;

/// <summary>Simulation > Truth Table, and File > New from Truth Table.</summary>
public partial class MainWindow
{
    private void OnTruthTable(object? sender, RoutedEventArgs e) => OpenTruthTable();

    private void OnNewFromTable(object? sender, RoutedEventArgs e) => OpenTableEditor(TableEditorWindow.Empty);

    /// <summary>The truth table of the selected gates and chips, or of the whole circuit if none are.</summary>
    internal CircuitTableWindow OpenTruthTable()
    {
        var workspace = Current;
        // Switches and lights alone have no table.
        bool isPart = Canvas.Selection.Any(c => c.Terminals.Count == 0 && c.Inputs.Count > 0 && c.Outputs.Count > 0);
        var window = new CircuitTableWindow(workspace, isPart ? [.. Canvas.Selection] : null);
        active.Accompany(window);
        window.ChangeRequested += (_, table) => OpenTableEditor(table);
        window.SwitchesSet += (_, _) =>
        {
            Canvas.InvalidateVisual();
            Properties.RefreshLiveValues();
        };
        window.Show(this);
        return window;
    }

    internal TableEditorWindow OpenTableEditor(TruthTable start)
    {
        var window = new TableEditorWindow(start);
        window.MakeRequested += (_, circuit) =>
        {
            var workspace = new Workspace();
            // It counts as unsaved work: it is in no file.
            workspace.BringBack(circuit, NextUntitledName(), null, null);
            ShowInTab(workspace, view: null);
            HintText.Text = $"{GateMaker.CountGates(circuit)} gates for {string.Join(", ", circuit.Components.OfType<Led>().Select(l => l.Label))}";
            window.Close();
        };
        window.Show(this);
        return window;
    }
}
