namespace LogicLab.Core.Editing;

/// <summary>Snapshot-based undo/redo. Snapshots are opaque strings (serialized circuits).</summary>
public sealed class UndoHistory(int capacity = 200)
{
    private readonly List<string> undo = [];
    private readonly List<string> redo = [];

    public bool CanUndo => undo.Count > 0;
    public bool CanRedo => redo.Count > 0;

    /// <summary>Record the state as it was before a change.</summary>
    public void Push(string snapshot)
    {
        if (undo.Count > 0 && undo[^1] == snapshot) return;
        undo.Add(snapshot);
        if (undo.Count > capacity) undo.RemoveAt(0);
        redo.Clear();
    }

    public string? Undo(string current) => Move(undo, redo, current);

    public string? Redo(string current) => Move(redo, undo, current);

    public void Clear()
    {
        undo.Clear();
        redo.Clear();
    }

    private static string? Move(List<string> from, List<string> to, string current)
    {
        if (from.Count == 0) return null;
        var snapshot = from[^1];
        from.RemoveAt(from.Count - 1);
        to.Add(current);
        return snapshot;
    }
}
