using System.Text.Json;

namespace LogicLab.App;

/// <summary>
/// Most-recently-used circuit files, newest first, persisted as JSON in the user's settings folder
/// (%APPDATA%\LogicLab on Windows, ~/.config/LogicLab on Linux). Persistence is best effort: an
/// unreadable or unwritable store never stops the app.
/// </summary>
public sealed class RecentFiles
{
    public const int Capacity = 10;

    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private readonly string storePath;
    private readonly List<string> paths = [];

    public RecentFiles(string storePath)
    {
        this.storePath = storePath;
        Load();
    }

    public static string DefaultStorePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LogicLab", "recent-files.json");

    public IReadOnlyList<string> Paths => paths;

    public event EventHandler? Changed;

    public static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), PathComparison);

    /// <summary>Moves <paramref name="path"/> to the top of the list.</summary>
    public void Add(string path)
    {
        var full = Path.GetFullPath(path);
        paths.RemoveAll(p => SamePath(p, full));
        paths.Insert(0, full);
        if (paths.Count > Capacity) paths.RemoveRange(Capacity, paths.Count - Capacity);
        Save();
    }

    public void Remove(string path)
    {
        if (paths.RemoveAll(p => SamePath(p, path)) > 0) Save();
    }

    public void Clear()
    {
        paths.Clear();
        Save();
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(storePath)) return;
            var stored = JsonSerializer.Deserialize<string[]>(File.ReadAllText(storePath)) ?? [];
            paths.AddRange(stored.Where(p => !string.IsNullOrWhiteSpace(p)).Take(Capacity));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // A corrupt or locked store just means an empty list.
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(storePath)!);
            File.WriteAllText(storePath, JsonSerializer.Serialize(paths));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not being able to remember recent files is not worth interrupting the user for.
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
