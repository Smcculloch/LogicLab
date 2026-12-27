using System.Text.Json;

namespace LogicLab.App;

/// <summary>
/// Settings remembered between sessions, as JSON beside the recent files. Like those it is best effort: an unreadable or
/// unwritable store just means the defaults.
/// </summary>
public sealed class Preferences
{
    private sealed record Stored(bool PartsBurnOut = true, string GitHubUser = "", string Author = "",
        string[]? DoneLessons = null, string? LastLesson = null, bool LibraryShown = false, bool SidebarHidden = false, double SidebarWidth = 0);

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

    // ---- The sidebar and the Library ------------------------------------------------------------

    /// <summary>Whether the reader has ticked this lesson off. Lessons are known by their full name.</summary>
    public bool IsDone(string lesson) => values.DoneLessons?.Contains(lesson) == true;

    public void SetDone(string lesson, bool done)
    {
        if (IsDone(lesson) == done) return;
        var others = (values.DoneLessons ?? []).Where(l => l != lesson);
        values = values with { DoneLessons = done ? [.. others, lesson] : [.. others] };
        Save();
    }

    /// <summary>The full name of the lesson opened last, to go on from there.</summary>
    public string? LastLesson
    {
        get => values.LastLesson;
        set
        {
            values = values with { LastLesson = value };
            Save();
        }
    }

    /// <summary>How the sidebar was left: which page it shows, whether it is hidden, and its width (0: the usual one).</summary>
    public (bool LibraryShown, bool Hidden, double Width) Sidebar
    {
        get => (values.LibraryShown, values.SidebarHidden, values.SidebarWidth);
        set
        {
            if (value == Sidebar) return;
            values = values with { LibraryShown = value.LibraryShown, SidebarHidden = value.Hidden, SidebarWidth = value.Width };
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
