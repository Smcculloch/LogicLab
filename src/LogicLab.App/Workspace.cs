using LogicLab.Core.Editing;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;
using LogicLab.Core.Simulation;

namespace LogicLab.App;

/// <summary>The open document: circuit, simulator, undo history and file identity.</summary>
public sealed class Workspace
{
    private string? pendingSnapshot;
    private string? untitledName;

    /// <param name="untitledName">Name shown until the circuit is saved, e.g. "Untitled 2".</param>
    public Workspace(string? untitledName = null)
    {
        this.untitledName = untitledName;
        Attach(new Circuit());
    }

    /// <summary>A new breadboard project, with a half-size breadboard to build on.</summary>
    public static Workspace NewBreadboardProject(string? untitledName = null)
    {
        var circuit = new Circuit { Style = CircuitStyle.Breadboard };
        circuit.Add(new LogicLab.Core.Electronics.Breadboard(LogicLab.Core.Electronics.BreadboardSize.Half));
        var workspace = new Workspace(untitledName);
        workspace.Attach(circuit);
        return workspace;
    }

    public Circuit Circuit { get; private set; } = null!;
    public Simulator Simulator { get; private set; } = null!;
    public UndoHistory History { get; } = new();
    public string? FilePath { get; private set; }
    public bool IsDirty { get; private set; }

    public string DisplayName => FilePath is null ? untitledName ?? "Untitled" : Path.GetFileName(FilePath);

    /// <summary>Raised after any edit, undo/redo, or load.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised when <see cref="Circuit"/> is replaced by a different instance.</summary>
    public event EventHandler? CircuitReplaced;

    public string Snapshot() => CircuitSerializer.ToJson(CircuitSerializer.ToDocument(Circuit));

    /// <summary>Remember the state before an edit. Nested calls keep the earliest snapshot.</summary>
    public void BeginEdit() => pendingSnapshot ??= Snapshot();

    /// <summary>Finish an edit started with <see cref="BeginEdit"/>, recording it for undo.</summary>
    public void CommitEdit()
    {
        if (pendingSnapshot is null) return;
        var before = pendingSnapshot;
        pendingSnapshot = null;
        if (before == Snapshot()) return; // nothing actually changed
        History.Push(before);
        IsDirty = true;
        Simulator.Propagate();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void CancelEdit() => pendingSnapshot = null;

    public void Edit(Action action)
    {
        BeginEdit();
        action();
        CommitEdit();
    }

    public bool Undo() => Restore(History.Undo(Snapshot()));

    public bool Redo() => Restore(History.Redo(Snapshot()));

    private bool Restore(string? snapshot)
    {
        if (snapshot is null) return false;
        pendingSnapshot = null;
        Attach(CircuitSerializer.Load(CircuitSerializer.FromJson(snapshot)).Circuit);
        IsDirty = true;
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public void New()
    {
        Attach(new Circuit());
        FilePath = null;
        untitledName = null;
        IsDirty = false;
        History.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public LoadResult Open(string path)
    {
        var result = CircuitSerializer.Open(path);
        Attach(result.Circuit);
        FilePath = path;
        IsDirty = false;
        History.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
        return result;
    }

    /// <summary>Loads a circuit that has no file behind it (an example).</summary>
    public void Load(Circuit circuit, string? name = null)
    {
        Attach(circuit);
        FilePath = null;
        untitledName = name;
        IsDirty = false;
        History.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Save(string path, ViewDto view)
    {
        CircuitSerializer.Save(path, Circuit, view);
        FilePath = path;
        IsDirty = false;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Attach(Circuit circuit)
    {
        Circuit = circuit;
        Simulator = new Simulator(circuit);
        Simulator.Settle();
        CircuitReplaced?.Invoke(this, EventArgs.Empty);
    }
}
