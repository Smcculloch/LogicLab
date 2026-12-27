using System.Globalization;
using System.Text;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using LogicLab.Core.Verilog;

namespace LogicLab.App;

/// <summary>Writing the circuit as Verilog, for an FPGA or a chip of your own.</summary>
public partial class MainWindow
{
    private static readonly FilePickerFileType VerilogFileType = new("Verilog") { Patterns = ["*.v"] };

    private async void OnExportVerilog(object? sender, RoutedEventArgs e)
    {
        if (VerilogWriter.ProblemWith(Current.Circuit) is { } problem)
        {
            await Dialogs.Info(this, "Cannot export this as Verilog", problem);
            return;
        }
        var export = VerilogWriter.Export(Current.Circuit, Current.DisplayName);
        // What may go wrong is said before there is a file, not after.
        if (await Dialogs.Ask(this, "Export as Verilog", Summary(export), "Save…", "Cancel") != "Save…") return;

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export Verilog",
            SuggestedFileName = Current.SuggestedName,
            DefaultExtension = "v",
            FileTypeChoices = [VerilogFileType],
            ShowOverwritePrompt = true,
        });
        if (file is null) return;
        try
        {
            await using var stream = await file.OpenWriteAsync();
            await stream.WriteAsync(Encoding.UTF8.GetBytes(export.Text));
            HintText.Text = $"Exported {file.Name}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await Dialogs.Info(this, "Could not write the file", ex.Message);
        }
    }

    private static string Summary(VerilogExport export)
    {
        static string Count(long n, string thing) => $"{n.ToString("N0", CultureInfo.InvariantCulture)} {thing}{(n == 1 ? "" : "s")}";
        static string List(IReadOnlyList<string> pins) => pins.Count <= 12 ? string.Join(", ", pins) : $"{string.Join(", ", pins.Take(11))} and {pins.Count - 11} more";

        var text = new StringBuilder("Verilog is the language that FPGAs and chip factories take. Switches, buttons and clocks become input pins, and LEDs and displays output pins.\n\n");
        text.Append($"Module: {export.TopModule}\n");
        if (export.Inputs.Count > 0) text.Append($"Inputs: {List(export.Inputs)}\n");
        text.Append($"Outputs: {List(export.Outputs)}\n");
        text.Append($"Size: {Count(export.Gates, "gate")} and {Count(export.FlipFlops, "flip-flop")}");
        if (export.ReadyMade > 0) text.Append($", and what is in {Count(export.ReadyMade, "ready-made chip")}");
        if (export.Inputs.Contains("rst_n")) text.Append("\n\nrst_n is new: keep it low for a moment when the power comes on, so that all flip-flops start as they do here.");
        foreach (string warning in export.Warnings) text.Append("\n\nNote: ").Append(warning);
        return text.ToString();
    }
}
