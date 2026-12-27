using LogicLab.Core.Model;
using LogicLab.Core.Simulation;

namespace LogicLab.Core.Components;

/// <summary>Latching on/off switch; click to toggle.</summary>
public sealed class ToggleSwitch : Component
{
    public ToggleSwitch() : base("SWITCH")
    {
        Width = 60;
        Height = 40;
        AddOutput("Q", 60, 20);
    }

    public bool IsOn { get; set; }
    public override bool IsInteractive => true;

    public override void Evaluate() => Out(0, IsOn);

    public override bool Interact(InteractionKind kind, Point2 local)
    {
        if (kind != InteractionKind.Click) return false;
        IsOn = !IsOn;
        return true;
    }

    public override void SaveState(IDictionary<string, string> state) => state["on"] = Flag(IsOn);
    public override void LoadState(IReadOnlyDictionary<string, string> state) => IsOn = ReadFlag(state, "on");
}

/// <summary>Momentary button: high only while held down.</summary>
public sealed class PushButton : Component
{
    public PushButton() : base("BUTTON")
    {
        Width = 50;
        Height = 40;
        AddOutput("Q", 50, 20);
    }

    public bool IsPressed { get; private set; }
    public override bool IsInteractive => true;

    public override void Evaluate() => Out(0, IsPressed);

    public override bool Interact(InteractionKind kind, Point2 local)
    {
        bool pressed = kind switch
        {
            InteractionKind.Press => true,
            InteractionKind.Release => false,
            _ => IsPressed,
        };
        if (pressed == IsPressed) return false;
        IsPressed = pressed;
        return true;
    }
}

/// <summary>Square-wave generator driven by simulated time.</summary>
public sealed class ClockSource : Component, IClockSource
{
    public const double MaxFrequency = 1000;

    private static readonly PropertyDescriptor FrequencyProperty =
        new("Frequency", "Frequency (Hz)", PropertyKind.Number) { Min = 0.1, Max = MaxFrequency, Hint = "Full cycles per second" };

    private double phase;

    public const string TypeIdentifier = "CLOCK";

    public ClockSource() : base(TypeIdentifier)
    {
        Width = 60;
        Height = 40;
        AddOutput("CLK", 60, 20);
    }

    public double Frequency { get; set; } = 1;
    public bool State { get; private set; }

    public override void Evaluate() => Out(0, State);

    public double UntilToggle => Math.Max(0, 0.5 / Frequency - phase);

    public bool Advance(double seconds)
    {
        double half = 0.5 / Frequency;
        phase += seconds;
        if (phase < half - 1e-12) return false; // the edge is due, give or take a rounding error
        phase = Math.Clamp(phase - half, 0, half);
        State = !State;
        return true;
    }

    public void Toggle()
    {
        phase = 0;
        State = !State;
    }

    public override void Reset()
    {
        phase = 0;
        State = false;
    }

    public override IEnumerable<PropertyDescriptor> GetProperties()
    {
        foreach (var p in base.GetProperties()) yield return p;
        yield return FrequencyProperty;
    }

    public override string GetProperty(string name) =>
        name == FrequencyProperty.Name ? Format(Frequency) : base.GetProperty(name);

    public override void SetProperty(string name, string value)
    {
        if (name == FrequencyProperty.Name) Frequency = ParseDouble(value, Frequency, 0.1, MaxFrequency);
        else base.SetProperty(name, value);
    }

    public override void SaveState(IDictionary<string, string> state) => state["state"] = Flag(State);
    public override void LoadState(IReadOnlyDictionary<string, string> state) => State = ReadFlag(state, "state");
}

/// <summary>Fixed logic level.</summary>
public sealed class Constant : Component
{
    private static readonly PropertyDescriptor ValueProperty =
        new("Value", "Value", PropertyKind.Choice) { Choices = ["1", "0"] };

    public Constant() : base("CONST")
    {
        Width = 40;
        Height = 40;
        AddOutput("Q", 40, 20);
    }

    public bool Value { get; set; } = true;

    public override void Evaluate() => Out(0, Value);

    public override IEnumerable<PropertyDescriptor> GetProperties()
    {
        foreach (var p in base.GetProperties()) yield return p;
        yield return ValueProperty;
    }

    public override string GetProperty(string name) =>
        name == ValueProperty.Name ? (Value ? "1" : "0") : base.GetProperty(name);

    public override void SetProperty(string name, string value)
    {
        if (name == ValueProperty.Name) Value = value != "0";
        else base.SetProperty(name, value);
    }
}

/// <summary>Bank of toggle switches producing a binary number, bit 0 at the top.</summary>
public sealed class DipSwitch : Component
{
    public const int RowHeight = 20;

    private static readonly PropertyDescriptor BitsProperty =
        new("Bits", "Bits", PropertyKind.Integer) { Min = 2, Max = 8 };

    public DipSwitch() : base("DIP")
    {
        Layout(4);
    }

    public int Bits { get; private set; }
    public int Value { get; set; }
    public override bool IsInteractive => true;

    private void Layout(int bits)
    {
        ClearPins();
        Bits = bits;
        Value &= (1 << bits) - 1;
        Width = 70;
        Height = bits * RowHeight + 30;
        for (int i = 0; i < bits; i++)
            AddOutput($"B{i}", Width, RowOffset(i));
    }

    /// <summary>Local Y of the centre of switch row <paramref name="bit"/>.</summary>
    public static double RowOffset(int bit) => 30 + bit * RowHeight;

    public override void Evaluate() => OutBits(0, Bits, Value);

    public override bool Interact(InteractionKind kind, Point2 local)
    {
        if (kind != InteractionKind.Click) return false;
        int bit = (int)Math.Floor((local.Y - (RowOffset(0) - RowHeight / 2.0)) / RowHeight);
        if (bit < 0 || bit >= Bits) return false;
        Value ^= 1 << bit;
        return true;
    }

    public override IEnumerable<PropertyDescriptor> GetProperties()
    {
        foreach (var p in base.GetProperties()) yield return p;
        yield return BitsProperty;
    }

    public override string GetProperty(string name) =>
        name == BitsProperty.Name ? Bits.ToString() : base.GetProperty(name);

    public override void SetProperty(string name, string value)
    {
        if (name == BitsProperty.Name)
        {
            int bits = ParseInt(value, Bits, 2, 8);
            if (bits != Bits) Layout(bits);
        }
        else base.SetProperty(name, value);
    }

    public override void SaveState(IDictionary<string, string> state) => state["value"] = Value.ToString();

    public override void LoadState(IReadOnlyDictionary<string, string> state) =>
        Value = state.TryGetValue("value", out var v) ? ParseInt(v, 0, 0, (1 << Bits) - 1) : 0;
}
