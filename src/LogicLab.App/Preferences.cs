using System.Text.Json;

namespace LogicLab.App;

/// <summary>
/// Settings remembered between sessions, as JSON beside the recent files. Like those it is best effort: an unreadable or
/// unwritable store just means the defaults.
/// </summary>
public sealed class Preferences
{
    private sealed record Stored(bool PartsBurnOut = true, string GitHubUser = "", string Author = "");

    private readonly string storePath;
    private Stored values = new();

    public Preferences(string storePath)
    {
        this.storePath = storePath;
        try
        {
            if (File.Exists(storePath)) values = JsonSerializer.Deserialize<Stored>(File.ReadAllText(storePath)) ?? values;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Carry on with the defaults.
        }
    }

    public static string DefaultStorePath => Path.Combine(Path.GetDirectoryName(RecentFiles.DefaultStorePath)!, "preferences.json");

    /// <summary>Whether parts given far too much current break, or only warn.</summary>
    public bool PartsBurnOut
    {
        get => values.PartsBurnOut;
        set
        {
            values = values with { PartsBurnOut = value };
            Save();
        }
    }

    /// <summary>Whose designs are sent to Tiny Tapeout: the name on GitHub, and the author's. Empty until they are asked for.</summary>
    public (string User, string Author) Designer
    {
        get => (values.GitHubUser ?? "", values.Author ?? "");
        set
        {
            values = values with { GitHubUser = value.User, Author = value.Author };
            Save();
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(storePath)!);
            File.WriteAllText(storePath, JsonSerializer.Serialize(values));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The setting still holds for this session.
        }
    }
}
