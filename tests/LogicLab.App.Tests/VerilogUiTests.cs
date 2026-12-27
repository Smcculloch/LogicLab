using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using LogicLab.Core.Examples;
using LogicLab.Core.Verilog;

namespace LogicLab.App.Tests;

public class VerilogUiTests
{
    /// <summary>Opens an example, picks the menu command and gives the dialog it shows.</summary>
    private static Window Export(string example, string snapshot)
    {
        var w = Ui.Open();
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name == example));
        Ui.Pump();
        return Export(w, snapshot);
    }

    private static Window Export(MainWindow w, string snapshot)
    {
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
        Assert.Equal(["Save…", "Tiny Tapeout…", "Cancel"], Buttons(dialog));
        dialog.Close();
    }

    [AvaloniaFact]
    public void ALoopOfGatesIsPointedOutBeforeSaving()
    {
        var dialog = Export("Gates Tutorial: 8. Remembering", "121-verilog-loop");
        Assert.Contains("wired in a loop", Text(dialog));
        dialog.Close();
    }

    /// <summary>As its notes say: double-click the processor, and choose File > Export Verilog.</summary>
    [AvaloniaFact]
    public async Task TheTiny6502CanBeSentIn()
    {
        var w = Ui.Open();
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name == "6502 from Gates: Tiny Tapeout"));
        w.EditChip(w.Circuit().Chips.All.Single(c => c.Name == "Tiny 6502"));
        Ui.Pump();
        var summary = Export(w, "123-verilog-tiny-6502");
        Assert.Contains("Module: Tiny_6502", Text(summary));
        summary.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Tiny Tapeout…").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        for (int i = 0; i < 400 && !w.OwnedWindows.OfType<TinyTapeoutDialog>().Any(); i++)
        {
            await Task.Delay(25);
            Ui.Pump();
        }
        var dialog = Assert.Single(w.OwnedWindows.OfType<TinyTapeoutDialog>());
        string text = Text(dialog);
        Assert.Contains("ui[7]   D7", text);
        Assert.Contains("uio[7]   NMI", text);
        Assert.Contains("1x2 tiles", text);
        Assert.False(dialog.CanAccept); // nobody's design yet
        dialog.UserBox.Text = "someone";
        Assert.False(dialog.CanAccept);
        dialog.AuthorBox.Text = "Some One";
        Ui.Pump();
        dialog.Snapshot("124-tiny-tapeout");
        Assert.True(dialog.CanAccept);
        dialog.Close();
        Assert.Null(dialog.Result);
    }

    [Fact]
    public void FilesAreOnlyReplacedKnowingly()
    {
        string folder = Path.Combine(Path.GetTempPath(), "logiclab-tests", $"tiny-{Guid.NewGuid():N}");
        var circuit = ExampleCircuits.All.Single(e => e.Name == "Counter").Build();
        var export = VerilogWriter.Export(circuit, "Counter");
        var project = TinyTapeout.Make(export, circuit.Chips, "someone", "Some One");
        try
        {
            Assert.Empty(MainWindow.Replaced(project, folder));
            MainWindow.Write(project, folder);
            Assert.Equal(project.Files.Values, project.Files.Keys.Select(f => File.ReadAllText(Path.Combine(folder, f))));
            Assert.Empty(MainWindow.Replaced(project, folder)); // the same is not replacing
            File.AppendAllText(Path.Combine(folder, "docs", "info.md"), "My own words.");
            Assert.Equal(["docs/info.md"], MainWindow.Replaced(project, folder));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void TheDesignerIsRemembered()
    {
        string store = Ui.TempStorePath();
        Assert.Equal(("", ""), new Preferences(store).Designer);
        new Preferences(store) { PartsBurnOut = false }.Designer = ("someone", "Some One");
        Assert.Equal(("someone", "Some One"), new Preferences(store).Designer);
        Assert.False(new Preferences(store).PartsBurnOut);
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
