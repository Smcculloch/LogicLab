using System.Text.Json;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;

namespace LogicLab.App;

/// <summary>
/// The user's own chips ("My Chips"): a folder of ordinary circuit files, each the inside of one chip. Projects carry
/// copies of the chips they use, so they still open without the library.
/// </summary>
public sealed class ChipLibrary
{
    private readonly string folder;
    private readonly Dictionary<Guid, string> files = [];

    public ChipLibrary(string folder)
    {
        this.folder = folder;
        Refresh();
    }

    public static string DefaultFolder => Path.Combine(Path.GetDirectoryName(RecentFiles.DefaultStorePath)!, "chips");

    /// <summary>Every chip in the library, and any chips inside those that have no file of their own.</summary>
    public ChipSet Chips { get; private set; } = ChipSet.Empty;

    /// <summary>The chips that have a file, by name.</summary>
    public IReadOnlyList<ChipDefinition> Items { get; private set; } = [];

    public event EventHandler? Changed;

    /// <summary>The file of a chip, or null if it is not in the library.</summary>
    public string? PathOf(Guid id) => files.GetValueOrDefault(id);

    public bool IsInFolder(string path) => RecentFiles.SamePath(Path.GetDirectoryName(Path.GetFullPath(path)) ?? path, folder);

    /// <summary>Reads the folder again. Files that cannot be read are passed over.</summary>
    public void Refresh()
    {
        files.Clear();
        var documents = new List<CircuitDocument>();
        try
        {
            if (Directory.Exists(folder))
                foreach (var path in Directory.EnumerateFiles(folder, "*" + CircuitSerializer.FileExtension).Order(StringComparer.Ordinal))
                    if (Read(path) is { Chip: { } chip } doc && files.TryAdd(chip.Id, path))
                        documents.Add(doc);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An unreadable folder is an empty library.
        }
        Chips = ChipSet.FromInsides(documents);
        Items = [.. files.Keys.Select(Chips.Find).OfType<ChipDefinition>().OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)];
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static CircuitDocument? Read(string path)
    {
        try
        {
            return CircuitSerializer.FromJson(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Puts a new chip in the library. Throws if the file cannot be written.</summary>
    /// <param name="chips">Where to find the chips inside it.</param>
    public void Add(ChipDefinition chip, ChipSet chips)
    {
        CircuitSerializer.Save(NewPath(chip.Name), chip.ToCircuit(chips));
        Refresh();
    }

    /// <summary>Takes a chip out of the library. Projects that use it keep their copies.</summary>
    public void Delete(Guid id)
    {
        if (PathOf(id) is not { } path) return;
        File.Delete(path);
        Refresh();
    }

    /// <summary>A free file name for a chip, in the library's folder.</summary>
    public string NewPath(string name)
    {
        Directory.CreateDirectory(folder);
        string file = string.Concat(name.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' ? c : '_')).Trim();
        if (file.Length == 0) file = "Chip";
        for (int n = 1; ; n++)
        {
            string path = Path.Combine(folder, (n == 1 ? file : $"{file} {n}") + CircuitSerializer.FileExtension);
            if (!File.Exists(path)) return path;
        }
    }
}
