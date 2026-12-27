using LogicLab.Core.Serialization;

namespace LogicLab.App;

/// <summary>One open project (a tab): its workspace plus the view to restore when it is shown again.</summary>
public sealed class Document(Workspace workspace)
{
    public Workspace Workspace { get; } = workspace;

    /// <summary>Pan and zoom saved when the user switches away from this tab.</summary>
    public ViewDto? View { get; set; }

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
