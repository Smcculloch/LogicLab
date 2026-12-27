using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using LogicLab.Core.Examples;

namespace LogicLab.App.Tests;

public class VerilogUiTests
{
    /// <summary>Opens an example, picks the menu command and gives the dialog it shows.</summary>
    private static Window Export(string example, string snapshot)
    {
        var w = Ui.Open();
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name == example));
        Ui.Pump();
        w.ExportVerilogMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Ui.Pump();
        var dialog = Assert.Single(w.OwnedWindows);
        dialog.Snapshot(snapshot);
        return dialog;
    }

    private static string Text(Window dialog) => string.Join('\n', dialog.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));

    private static List<string?> Buttons(Window dialog) => [.. dialog.GetVisualDescendants().OfType<Button>().Select(b => b.Content as string)];

    [AvaloniaFact]
    public void TheSummarySaysWhatTheModuleIsLike()
    {
        var dialog = Export("8-Bit Processor: Fibonacci", "120-verilog");
        string text = Text(dialog);
        Assert.Contains("Module: n8_Bit_Processor_Fibonacci", text);
        Assert.Contains("Inputs: rst_n, Clock, Reset", text);
        Assert.Contains("Outputs: [7:0] Fibonacci", text);
        Assert.Contains("341 gates and 34 flip-flops, and what is in 2 ready-made chips", text);
        Assert.Contains("2,048 bits of RAM", text);
        Assert.Equal(["Save…", "Cancel"], Buttons(dialog));
        dialog.Close();
    }

    [AvaloniaFact]
    public void ALoopOfGatesIsPointedOutBeforeSaving()
    {
        var dialog = Export("Gates Tutorial: 8. Remembering", "121-verilog-loop");
        Assert.Contains("wired in a loop", Text(dialog));
        dialog.Close();
    }

    [AvaloniaFact]
    public void ABreadboardIsRefusedWithAReason()
    {
        var dialog = Export("LED and Resistor", "122-verilog-breadboard");
        Assert.Contains("Breadboard parts work with voltages", Text(dialog));
        Assert.Equal(["OK"], Buttons(dialog));
        dialog.Close();
    }
}
