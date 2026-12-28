using Avalonia.Threading;
using LogicLab.Core.Examples;
using LogicLab.Core.Serialization;

namespace LogicLab.App;

/// <summary>Unsaved work survives a crash: see <see cref="Recovery"/>.</summary>
public partial class MainWindow
{
    private static readonly TimeSpan CopyEvery = TimeSpan.FromSeconds(10);

    private void AttachRecovery()
    {
        var copies = new DispatcherTimer(CopyEvery, DispatcherPriority.Background, (_, _) => KeepCopies());
        copies.Start();
        Closed += (_, _) =>
        {
            copies.Stop();
            recovery.Dispose();
        };
    }

    /// <summary>Costs nothing while nothing has been edited.</summary>
    internal void KeepCopies() => recovery.Keep(documents, d => d == active ? Canvas.GetView() : d.View);

    private async Task OfferUnsavedWork()
    {
        var found = recovery.FindLeft();
        if (found.Count == 0) return;
        const string bringBack = "Bring back", delete = "Delete";
        string list = string.Join('\n', found.Select(f => $"• {f.Name}{(f.FilePath is { } path ? $", from {Path.GetDirectoryName(path)}" : "")}"));
        var answer = await Dialogs.Ask(this, "Bring back unsaved work?",
            $"LogicLab stopped before {(found.Count == 1 ? "this was" : "these were")} saved:\n\n{list}\n\nYour files stay as they are until you save.",
            bringBack, "Not now", delete);
        if (answer == bringBack)
        {
            foreach (var circuit in found) BringBack(circuit);
            KeepCopies(); // before the old ones go
        }
        if (answer is bringBack or delete) recovery.DeleteLeft();
        else recovery.Leave();
    }

    private void BringBack(RecoveredCircuit saved)
    {
        LoadResult result;
        try
        {
            result = CircuitSerializer.Load(saved.Circuit);
        }
        catch (Exception ex)
        {
            _ = Dialogs.Info(this, "Could not bring back", $"{saved.Name}\n\n{ex.Message}");
            return;
        }
        var workspace = new Workspace();
        workspace.BringBack(result.Circuit, saved.Name, saved.FilePath, saved.Example is { } name ? ExampleCircuits.All.FirstOrDefault(e => Preferences.IsSameLesson(e.Name, name)) : null);
        ShowInTab(workspace, result.View);
        HintText.Text = $"Brought back {saved.Name}. It is not saved yet.";
    }
}
