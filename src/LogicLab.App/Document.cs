using Avalonia.Controls;
using LogicLab.Core.Serialization;

namespace LogicLab.App;

/// <summary>One open project (a tab): its workspace plus the view to restore when it is shown again.</summary>
public sealed class Document
{
    public Document(Workspace workspace)
    {
        Workspace = workspace;
        workspace.Changed += (_, _) => Revision++;
    }

    public Workspace Workspace { get; }

    /// <summary>Counts the edits.</summary>
    public int Revision { get; private set; }

    /// <summary>Pan and zoom saved when the user switches away from this tab.</summary>
    public ViewDto? View { get; set; }

    /// <summary>Windows about this project, such as its build guide, which close with it.</summary>
    internal List<Window> Companions { get; } = [];

    internal void Accompany(Window window)
    {
        Companions.Add(window);
        window.Closed += (_, _) => Companions.Remove(window);
    }

    internal void CloseCompanions()
    {
        foreach (var window in Companions.ToList()) window.Close();
    }

    /// <summary>The steps of the build guide that have been ticked off.</summary>
    internal HashSet<string> BuiltSteps { get; } = [];

    /// <summary>How the oscilloscope is set for this project.</summary>
    public ScopeSettings Scope { get; set; } = new();

    /// <summary>An empty, untouched, unsaved document that can be replaced instead of opening a new tab.</summary>
    public bool IsPristine =>
        Workspace.FilePath is null && !Workspace.IsDirty && Workspace.Circuit.Components.Count == 0
        && !Workspace.History.CanUndo && !Workspace.History.CanRedo;

    /// <summary>An example nobody has changed: nothing is lost when the next one takes its place.</summary>
    public bool IsUnchangedExample =>
        Workspace.Example is not null && !Workspace.IsDirty && !Workspace.History.CanUndo && !Workspace.History.CanRedo;
}
