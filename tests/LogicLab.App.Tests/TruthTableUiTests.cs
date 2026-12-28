using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using LogicLab.Core.Components;
using LogicLab.Core.Examples;

namespace LogicLab.App.Tests;

/// <summary>Truth tables: of the circuit on the screen, and circuits from a table.</summary>
public class TruthTableUiTests
{
    private static void ClickCell(TableWindow window, int row, int output)
    {
        var at = window.Rows.TranslatePoint(window.Rows.CellCenter(row, output), window)!.Value;
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Ui.Pump();
    }

    [AvaloniaFact]
    public async Task TheTableFollowsTheCircuitAndSetsItsSwitches()
    {
        var w = Ui.Open();
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name == "Full Adder"));
        Ui.Pump();
        var window = w.OpenTruthTable();
        await window.Ready;
        Ui.Pump();
        Assert.Equal(8, window.Rows.Table!.RowCount);
        Assert.Equal(0, window.Rows.CurrentRow);
        Assert.Contains("Click a row", window.Text);

        ClickCell(window, 5, 0);
        Assert.Equal(5, window.Rows.CurrentRow);
        Assert.Equal([true, false, true], w.Circuit().Components.OfType<ToggleSwitch>().OrderBy(s => s.Y).Select(s => s.IsOn));
        window.Snapshot("137-truth-table");

        // Without its lights there is no table, and undo brings it back.
        w.Canvas.Select(w.Circuit().Components.OfType<Led>().ToList());
        w.Key(Key.Delete);
        await window.Refresh();
        Assert.Null(window.Rows.Table);
        Assert.Contains("Wire an LED", window.Text);
        w.Key(Key.Z, KeyModifiers.Control);
        await window.Refresh();
        Assert.Equal(8, window.Rows.Table!.RowCount);

        // One gate on its own, driven by other gates.
        w.Canvas.Select([w.Circuit().Components.OfType<Gate>().Single(g => g.Kind == GateKind.Or)]);
        var one = w.OpenTruthTable();
        await one.Ready;
        Assert.Equal(4, one.Rows.Table!.RowCount);
        Assert.Null(one.Rows.Clicked);
        one.Close();

        // The windows go when the tab does.
        Assert.True(window.IsVisible);
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name == "Half Adder"));
        w.ActiveDocument.CloseCompanions();
        w.Documents[0].CloseCompanions();
        Assert.False(window.IsVisible);
    }

    [AvaloniaFact]
    public void ATableYouFillInBecomesACircuit()
    {
        var w = Ui.Open();
        var window = w.OpenTableEditor(TableEditorWindow.Empty);
        Ui.Pump();
        Assert.Contains("Q = always 0", window.Formulas);
        ClickCell(window, 3, 0);
        Assert.Contains("Q = A AND B\n1 gate", window.Formulas);
        ClickCell(window, 3, 0);
        Assert.Null(window.Table[3, 0]);
        ClickCell(window, 3, 0);
        Assert.False(window.Table[3, 0]);

        window.InputNames.Text = "S A B";
        window.OutputNames.Text = "Y Odd";
        Ui.Pump();
        foreach (int row in new[] { 2, 3, 5, 7 }) window.Turn(row, 0);
        foreach (int row in new[] { 1, 2, 4, 7 }) window.Turn(row, 1);
        Assert.Contains("Y = (NOT S AND A) OR (S AND B)", window.Formulas);
        Assert.Contains("Odd = S XOR A XOR B", window.Formulas);
        Ui.Pump();
        window.Snapshot("138-table-editor");

        // A renamed input keeps its column; a name twice, or none, cannot be made.
        window.InputNames.Text = "S A S";
        Ui.Pump();
        Assert.False(window.CanMake);
        window.InputNames.Text = "S A C";
        Ui.Pump();
        Assert.True(window.CanMake);
        Assert.Contains("(S AND C)", window.Formulas);

        window.MakeCircuit();
        Ui.Pump();
        Assert.False(window.IsVisible);
        Assert.Equal(5, w.Circuit().Components.OfType<Gate>().Count());
        Assert.Equal(["S", "A", "C"], w.Circuit().Components.OfType<ToggleSwitch>().Select(s => s.Label));
        Assert.True(w.Canvas.Workspace.IsDirty);
        w.Snapshot("139-gates-from-table");
    }
}
