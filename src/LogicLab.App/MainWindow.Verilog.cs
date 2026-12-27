using System.Globalization;
using System.Text;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using LogicLab.Core.Model;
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
        string[] buttons = TinyTapeout.ProblemWith(export) is null ? ["Save…", ForTinyTapeout, "Cancel"] : ["Save…", "Cancel"];
        string? choice = await Dialogs.Ask(this, "Export as Verilog", Summary(export), buttons);
        if (choice == ForTinyTapeout) await ExportForTinyTapeout(export, Current.Circuit.Chips);
        if (choice != "Save…") return;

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

    // ---- Tiny Tapeout -----------------------------------------------------------------------

    private const string ForTinyTapeout = "Tiny Tapeout…";

    private async Task ExportForTinyTapeout(VerilogExport export, ChipSet chips)
    {
        var (user, author) = preferences.Designer;
        var draft = await Task.Run(() => TinyTapeout.Make(export, chips, "user", "author"));
        var dialog = new TinyTapeoutDialog(draft, user, author);
        await dialog.ShowDialog(this);
        if (dialog.Result is not { } designer) return;
        preferences.Designer = designer;

        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose the folder of your project for Tiny Tapeout" });
        if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { } folder) return;
        var project = await Task.Run(() => TinyTapeout.Make(export, chips, designer.User, designer.Author));
        if (Replaced(project, folder) is { Count: > 0 } replaced &&
            await Dialogs.Ask(this, "Replace these files?", $"The folder {folder} has them already, with something else in them:\n\n{string.Join('\n', replaced)}", "Replace", "Cancel") != "Replace") return;
        try
        {
            Write(project, folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await Dialogs.Info(this, "Could not write the files", ex.Message);
            return;
        }
        HintText.Text = $"Exported {project.TopModule}";
        await Dialogs.Info(this, "The files are ready",
            $"They are in {folder}.\n\nWhat to do with them:\n\n" +
            "1. On GitHub, make a project of your own from Tiny Tapeout's template for the next chip, such as TinyTapeout/ttihp-verilog-template.\n\n" +
            "2. Put these files in it, in the place of those with the same names, and push them.\n\n" +
            "3. GitHub makes the layout and tests it, which costs nothing. Its report says how full the tiles are. If it does not fit, ask for more in info.yaml.\n\n" +
            "4. When all is green, send it in at app.tinytapeout.com. That is where you pay.");
    }

    /// <summary>The files of the project that are in the folder already, and differ.</summary>
    internal static List<string> Replaced(TinyTapeoutProject project, string folder) =>
        [.. project.Files.Where(f => Path.Combine(folder, f.Key) is var path && File.Exists(path) && File.ReadAllText(path).ReplaceLineEndings("\n") != f.Value).Select(f => f.Key)];

    internal static void Write(TinyTapeoutProject project, string folder)
    {
        foreach (var (name, text) in project.Files)
        {
            string path = Path.Combine(folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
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
