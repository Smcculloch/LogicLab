using System.Text.Json;
using System.Text.RegularExpressions;

namespace LogicLab.App;

/// <summary>
/// Settings remembered between sessions, as JSON beside the recent files. Like those it is best effort: an unreadable or
/// unwritable store just means the defaults.
/// </summary>
public sealed class Preferences
{
    private sealed record Stored(bool PartsBurnOut = true, string GitHubUser = "", string Author = "",
        string[]? DoneLessons = null, string? LastLesson = null, bool LibraryShown = false, bool SidebarHidden = false, double SidebarWidth = 0, string WriterPort = "");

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

    /// <summary>The port that the EEPROM writer was on the last time, or empty.</summary>
    public string WriterPort
    {
        get => values.WriterPort ?? "";
        set
        {
            values = values with { WriterPort = value };
            Save();
        }
    }

    // ---- The sidebar and the Library ------------------------------------------------------------

    /// <summary>
    /// Whether the reader has ticked this lesson off. Lessons are known by their course and title, whatever their number:
    /// that changes when a lesson is added before them.
    /// </summary>
    public bool IsDone(string lesson) => values.DoneLessons?.Any(l => IsSameLesson(l, lesson)) == true;

    public static bool IsSameLesson(string? a, string? b) => a is not null && b is not null && WithoutNumber(a) == WithoutNumber(b);

    /// <summary>"Gates Tutorial: 7. Choosing" is "Gates Tutorial: Choosing".</summary>
    private static string WithoutNumber(string lesson) => Regex.Replace(lesson, @": \d+\. ", ": ");

    public void SetDone(string lesson, bool done)
    {
        if (IsDone(lesson) == done) return;
        var others = (values.DoneLessons ?? []).Where(l => !IsSameLesson(l, lesson));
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
