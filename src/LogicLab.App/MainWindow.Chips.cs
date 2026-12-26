using Avalonia.Controls;
using Avalonia.Interactivity;
using LogicLab.Core.Components;
using LogicLab.Core.Model;

namespace LogicLab.App;

/// <summary>The user's own chips: making, editing and updating them.</summary>
public partial class MainWindow
{
    private readonly ChipLibrary chipLibrary;

    internal ChipLibrary Chips => chipLibrary;

    private void AttachChips()
    {
        Palette.Library = Properties.Library = chipLibrary;
        Palette.MakeChipRequested += (_, _) => _ = MakeChipAsync();
        Palette.EditChipRequested += (_, chip) => EditChip(chip);
        Palette.DeleteChipRequested += (_, chip) => _ = DeleteChipAsync(chip);
        Properties.EditChipRequested += (_, chip) => EditChip(chip.Definition);
        Properties.UpdateChipRequested += (_, chip) => UpdateChip(chip);
        Canvas.Notice += (_, text) => HintText.Text = text;
        Canvas.ChipCommands = chip =>
        {
            var commands = new List<(string, Action)> { ("Edit Chip", () => EditChip(chip.Definition)) };
            if (IsOutdated(chip)) commands.Add(("Update to Latest Version", () => UpdateChip(chip)));
            return commands;
        };
    }

    private async void OnMakeChip(object? sender, RoutedEventArgs e) => await MakeChipAsync();

    /// <summary>
    /// Makes a chip of the circuit in the active tab, or of the parts selected in it if there are several, and puts it in
    /// the library. The tab itself does not change.
    /// </summary>
    internal async Task MakeChipAsync()
    {
        var circuit = Current.Circuit;
        var parts = Canvas.Selection.Count > 1 ? Canvas.Selection.ToList() : null;
        if (ChipDefinition.ProblemWith(circuit, parts) is { } problem)
        {
            await Dialogs.Info(this, parts is null ? "This circuit cannot be a chip yet" : "These parts cannot be a chip yet", problem);
            return;
        }
        string name = parts is not null ? "My Chip"
            : circuit.Chip?.Name ?? (Current.FilePath is { } path ? Path.GetFileNameWithoutExtension(path) : "My Chip");
        string description = parts is null ? circuit.Chip?.Description ?? "" : "";
        var draft = ChipDefinition.FromCircuit(circuit, new ChipIdentity(Guid.NewGuid(), name, description), parts);
        var dialog = new MakeChipDialog(draft, parts?.Count);
        await dialog.ShowDialog(this);
        if (dialog.Result is not { } identity) return;
        try
        {
            chipLibrary.Add(ChipDefinition.FromCircuit(circuit, identity, parts), circuit.Chips);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await Dialogs.Info(this, "Could not save the chip", ex.Message);
            return;
        }
        Palette.SelectGroup(PaletteGroup.Chips);
        HintText.Text = $"{identity.Name} is in the Chips tab, under My Chips. Press Ctrl+N for a new circuit to use it in.";
    }

    /// <summary>
    /// Shows the inside of a chip in a tab. Saving that tab changes the chip. A chip that came with a project and is not
    /// in the library joins it only when it is saved.
    /// </summary>
    internal void EditChip(ChipDefinition chip)
    {
        if (documents.FirstOrDefault(d => d.Workspace.Circuit.Chip?.Id == chip.Id) is { } open)
        {
            Activate(open);
        }
        else if (chipLibrary.PathOf(chip.Id) is { } path)
        {
            OpenFile(path, remember: false);
        }
        else
        {
            var workspace = new Workspace();
            workspace.Load(chip.ToCircuit(Current.Circuit.Chips), chip.Name);
            ShowInTab(workspace, view: null);
        }
        if (Current.Circuit.Chip?.Id == chip.Id)
            HintText.Text = $"This is the inside of {chip.Name}. Save it (Ctrl+S) to change the chip wherever it is used.";
    }

    private bool IsOutdated(CustomChip chip) =>
        chipLibrary.PathOf(chip.Definition.Id) is not null && chipLibrary.Chips.Find(chip.Definition.Id) is not null
        && !Current.Circuit.Chips.HasSame(chip.Definition.Id, chipLibrary.Chips);

    private void UpdateChip(CustomChip chip)
    {
        string? problem = Update(Current, chip.Definition.Id);
        Canvas.InvalidateVisual();
        HintText.Text = problem ?? $"Updated {chip.Definition.Name}.";
    }

    private string? Update(Workspace workspace, Guid id)
    {
        string? problem = null;
        workspace.Edit(() => problem = workspace.Circuit.UseChips(chipLibrary.Chips.WithInner([id])));
        return problem;
    }

    /// <summary>After a tab with the inside of a chip is saved: brings the library and the open projects up to date.</summary>
    private async Task ChipSavedAsync(Workspace saved, ChipIdentity chip)
    {
        chipLibrary.Refresh();
        if (ChipDefinition.ProblemWith(saved.Circuit) is { } problem)
        {
            await Dialogs.Info(this, "Saved, but it is not a working chip yet", problem);
            return;
        }
        int updated = 0;
        foreach (var doc in documents.Where(d => d.Workspace != saved && d.Workspace.Circuit.Chips.Find(chip.Id) is not null).ToList())
            if (Update(doc.Workspace, chip.Id) is null) updated++;
        HintText.Text = updated == 0 ? $"Saved the chip {chip.Name}." : $"Saved the chip {chip.Name}, and updated it in {updated} open {(updated == 1 ? "tab" : "tabs")}.";
    }

    internal async Task DeleteChipAsync(ChipDefinition chip)
    {
        var answer = await Dialogs.Ask(this, $"Delete {chip.Name}?",
            "This deletes the chip from My Chips for good. Circuits that already use it keep their own copy and still work.", "Delete", "Cancel");
        if (answer != "Delete") return;
        try
        {
            chipLibrary.Delete(chip.Id);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await Dialogs.Info(this, "Could not delete the chip", ex.Message);
        }
    }
}
