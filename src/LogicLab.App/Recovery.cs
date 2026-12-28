using System.Text.Json;
using LogicLab.Core.Serialization;

namespace LogicLab.App;

/// <summary>A circuit that was not saved when LogicLab stopped.</summary>
/// <param name="Name">What its tab was called.</param>
/// <param name="FilePath">The file it was opened from, which is still as it was last saved.</param>
/// <param name="Example">The name of the lesson or example it was, if any.</param>
public sealed record RecoveredCircuit(string Name, string? FilePath, string? Example, CircuitDocument Circuit);

/// <summary>
/// Copies of unsaved circuits, for when LogicLab or the computer stops without warning. Each running LogicLab has a folder of its own
/// with a lock file that it keeps open. A folder whose lock is free was left behind by one that never got to close.
/// Best effort, like the other settings: a copy that cannot be made must not get in the way of the work itself.
/// </summary>
public sealed class Recovery(string root) : IDisposable
{
    private const string LockName = "session.lock", CopyExtension = ".json";

    private readonly Dictionary<Document, (string Path, int Revision)> kept = [];
    private readonly List<(string Folder, FileStream Lock)> left = [];
    private (string Folder, FileStream Lock)? own;
    private int count;

    public static string DefaultFolder => Path.Combine(Path.GetDirectoryName(RecentFiles.DefaultStorePath)!, "recovery");

    // ---- Keeping copies -------------------------------------------------------------------------

    /// <summary>Writes a copy of each circuit that has unsaved changes, if it changed since the last copy, and removes those no longer needed.</summary>
    public void Keep(IReadOnlyList<Document> documents, Func<Document, ViewDto?> view)
    {
        try
        {
            foreach (var (document, copy) in kept.Where(k => !k.Key.Workspace.IsDirty || !documents.Contains(k.Key)).ToList())
            {
                File.Delete(copy.Path);
                kept.Remove(document);
            }
            foreach (var document in documents.Where(d => d.Workspace.IsDirty))
            {
                bool isKept = kept.TryGetValue(document, out var copy);
                if (isKept && copy.Revision == document.Revision) continue;
                string path = isKept ? copy.Path : Path.Combine(OwnFolder(), $"{++count}{CopyExtension}");
                var workspace = document.Workspace;
                var circuit = new RecoveredCircuit(workspace.DisplayName, workspace.FilePath, workspace.Example?.Name,
                    CircuitSerializer.ToDocument(workspace.Circuit, view: view(document)));
                // Written beside it first: if this is the moment the computer stops, the copy before is still whole.
                File.WriteAllText(path + ".new", JsonSerializer.Serialize(circuit));
                File.Move(path + ".new", path, overwrite: true);
                kept[document] = (path, document.Revision);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Another try in a few seconds.
        }
    }

    private string OwnFolder()
    {
        if (own is { } session) return session.Folder;
        string folder = Path.Combine(root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        own = (folder, Take(folder));
        return folder;
    }

    private static FileStream Take(string folder) => new(Path.Combine(folder, LockName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

    // ---- Bringing them back ---------------------------------------------------------------------

    /// <summary>
    /// What was left behind. Until <see cref="Leave"/> or <see cref="DeleteLeft"/> it is reserved, so that a second LogicLab
    /// does not offer the same.
    /// </summary>
    public IReadOnlyList<RecoveredCircuit> FindLeft()
    {
        var found = new List<RecoveredCircuit>();
        try
        {
            if (!Directory.Exists(root)) return found;
            foreach (var folder in new DirectoryInfo(root).GetDirectories().OrderBy(d => d.LastWriteTimeUtc).Select(d => d.FullName))
            {
                if (own?.Folder == folder) continue;
                try
                {
                    left.Add((folder, Take(folder)));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    continue; // that LogicLab is still running
                }
                foreach (var file in Directory.GetFiles(folder, "*" + CopyExtension).OrderBy(f => f.Length).ThenBy(f => f, StringComparer.Ordinal))
                    if (Read(file) is { } circuit)
                        found.Add(circuit);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // What has been found so far will do.
        }
        if (found.Count == 0) DeleteLeft();
        return found;
    }

    private static RecoveredCircuit? Read(string file)
    {
        try
        {
            return JsonSerializer.Deserialize<RecoveredCircuit>(File.ReadAllText(file)) is { Name: not null, Circuit: not null } circuit ? circuit : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Leaves what was found for the next time.</summary>
    public void Leave()
    {
        foreach (var (_, taken) in left) taken.Dispose();
        left.Clear();
    }

    public void DeleteLeft()
    {
        foreach (var (folder, taken) in left) Delete(folder, taken);
        left.Clear();
    }

    /// <summary>LogicLab closes as it should: everything is saved, or was not wanted.</summary>
    public void Dispose()
    {
        Leave();
        if (own is { } session) Delete(session.Folder, session.Lock);
        own = null;
        kept.Clear();
    }

    private static void Delete(string folder, FileStream taken)
    {
        taken.Dispose();
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // It is offered again next time.
        }
    }
}
