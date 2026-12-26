using System.Globalization;

namespace LogicLab.Core.Model;

public enum InteractionKind { Press, Release, Click }

/// <summary>
/// Base for everything that can be placed on the workspace. Geometry is defined in an unrotated local frame
/// of size <see cref="Width"/> x <see cref="Height"/>; <see cref="X"/>/<see cref="Y"/> is the top-left of the
/// rotated bounding box in world coordinates.
/// </summary>
public abstract class Component
{
    public static readonly PropertyDescriptor LabelProperty = new("Label", "Label", PropertyKind.Text);

    internal readonly List<Pin> inputs = [];
    internal readonly List<Pin> outputs = [];
    private readonly List<Pin> terminals = [];
    private int rotation;

    protected Component(string typeId) => TypeId = typeId;

    /// <summary>Waiting to be evaluated: in the circuit's list of changes, or in the simulator's next wave.</summary>
    internal bool IsDirty, IsQueued;

    public Guid Id { get; set; } = Guid.NewGuid();
    public string TypeId { get; }
    public double X { get; set; }
    public double Y { get; set; }
    public string Label { get; set; } = "";

    /// <summary>Quarter turns clockwise, 0..3.</summary>
    public int Rotation
    {
        get => rotation;
        set => rotation = ((value % 4) + 4) % 4;
    }

    public double Width { get; protected set; }
    public double Height { get; protected set; }
    public double BoundsWidth => rotation % 2 == 0 ? Width : Height;
    public double BoundsHeight => rotation % 2 == 0 ? Height : Width;
    public Rect2 Bounds => new(X, Y, BoundsWidth, BoundsHeight);

    public IReadOnlyList<Pin> Inputs => inputs;
    public IReadOnlyList<Pin> Outputs => outputs;

    /// <summary>Electrical terminals of breadboard parts (see <see cref="PinKind.Terminal"/>).</summary>
    public IReadOnlyList<Pin> Terminals => terminals;

    public IEnumerable<Pin> Pins => inputs.Concat(outputs).Concat(terminals);

    /// <summary>True for components the user operates directly (switches, buttons).</summary>
    public virtual bool IsInteractive => false;

    // ---- Simulation -------------------------------------------------------------------------

    /// <summary>Compute outputs from the current input values using <see cref="Out"/>.</summary>
    public abstract void Evaluate();

    /// <summary>Clear any internal memory (flip-flops, registers, counters).</summary>
    public virtual void Reset() { }

    /// <summary>Handle direct user interaction. Returns true when the component's state changed.</summary>
    public virtual bool Interact(InteractionKind kind, Point2 local) => false;

    internal void ReadInputs()
    {
        foreach (var pin in inputs)
            pin.Value = pin.wires.Count > 0 && pin.wires[0].From.Value;
    }

    protected bool In(int index) => inputs[index].Value;

    protected void Out(int index, bool value) => outputs[index].Next = value;

    /// <summary>Reads <paramref name="count"/> inputs starting at <paramref name="start"/> as a little-endian number.</summary>
    protected int InBits(int start, int count)
    {
        int value = 0;
        for (int i = 0; i < count; i++)
            if (inputs[start + i].Value) value |= 1 << i;
        return value;
    }

    protected void OutBits(int start, int count, int value)
    {
        for (int i = 0; i < count; i++)
            outputs[start + i].Next = ((value >> i) & 1) != 0;
    }

    // ---- Pins -------------------------------------------------------------------------------

    protected Pin AddInput(string name, double x, double y, PinSide side = PinSide.Left, bool isClock = false)
    {
        var pin = new Pin(this, PinKind.Input, inputs.Count, name, x, y, side, isClock);
        inputs.Add(pin);
        return pin;
    }

    protected Pin AddOutput(string name, double x, double y, PinSide side = PinSide.Right)
    {
        var pin = new Pin(this, PinKind.Output, outputs.Count, name, x, y, side, false);
        outputs.Add(pin);
        return pin;
    }

    protected Pin AddTerminal(string name, double x, double y, PinSide side)
    {
        var pin = new Pin(this, PinKind.Terminal, terminals.Count, name, x, y, side, false);
        terminals.Add(pin);
        return pin;
    }

    /// <summary>Moves a pin within the local frame, for parts whose shape changes (a breadboard part's lead spacing).</summary>
    protected static void PlacePin(Pin pin, double x, double y, PinSide side)
    {
        pin.LocalX = x;
        pin.LocalY = y;
        pin.Side = side;
    }

    /// <summary>Removes all pins so a layout can be rebuilt. Only valid while no wires are attached.</summary>
    protected void ClearPins()
    {
        if (Pins.Any(p => p.IsConnected))
            throw new InvalidOperationException("Disconnect wires before rebuilding pins.");
        inputs.Clear();
        outputs.Clear();
        terminals.Clear();
    }

    // ---- Properties & state -----------------------------------------------------------------

    public virtual IEnumerable<PropertyDescriptor> GetProperties()
    {
        yield return LabelProperty;
    }

    public virtual string GetProperty(string name) => name == LabelProperty.Name ? Label : "";

    /// <summary>Sets a property. Use <see cref="Circuit.SetProperty"/> when the component is in a circuit so wires survive pin rebuilds.</summary>
    public virtual void SetProperty(string name, string value)
    {
        if (name == LabelProperty.Name) Label = value;
    }

    /// <summary>Persist internal state (memory contents, toggle positions) beyond editable properties.</summary>
    public virtual void SaveState(IDictionary<string, string> state) { }

    public virtual void LoadState(IReadOnlyDictionary<string, string> state) { }

    protected static int ParseInt(string value, int fallback, int min, int max) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? Math.Clamp(v, min, max) : fallback;

    protected static double ParseDouble(string value, double fallback, double min, double max) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v)
            ? Math.Clamp(v, min, max)
            : fallback;

    protected static string Format(double value) => value.ToString(CultureInfo.InvariantCulture);

    protected static bool ReadFlag(IReadOnlyDictionary<string, string> state, string key) =>
        state.TryGetValue(key, out var v) && v == "1";

    protected static string Flag(bool value) => value ? "1" : "0";

    // ---- Geometry ---------------------------------------------------------------------------

    public Point2 LocalToWorld(double lx, double ly) => rotation switch
    {
        0 => new(X + lx, Y + ly),
        1 => new(X + Height - ly, Y + lx),
        2 => new(X + Width - lx, Y + Height - ly),
        _ => new(X + ly, Y + Width - lx),
    };

    public Point2 WorldToLocal(Point2 world)
    {
        double rx = world.X - X, ry = world.Y - Y;
        return rotation switch
        {
            0 => new(rx, ry),
            1 => new(ry, Height - rx),
            2 => new(Width - rx, Height - ry),
            _ => new(Width - ry, rx),
        };
    }

    public PinSide RotateSide(PinSide side) => (PinSide)(((int)side + rotation) % 4);

    /// <summary>
    /// Whether a point in the local frame is on the part itself, for clicks. The default is the whole bounding box;
    /// thin parts (a resistor lying on a breadboard) narrow it so the holes around them stay clickable.
    /// </summary>
    public virtual bool HitTest(Point2 local) => true;

    /// <summary>Called when the component joins a circuit, or the circuit's style changes.</summary>
    internal virtual void ApplyStyle(CircuitStyle style) { }

    public override string ToString() => string.IsNullOrEmpty(Label) ? TypeId : $"{TypeId} '{Label}'";
}
