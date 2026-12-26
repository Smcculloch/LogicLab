using LogicLab.Core.Model;

namespace LogicLab.Core.Components;

public enum GateKind { Buffer, Not, And, Or, Nand, Nor, Xor, Xnor }

/// <summary>Basic logic gate with a configurable number of inputs (2-8, or 1 for BUFFER/NOT).</summary>
public sealed class Gate : Component
{
    public const int MaxInputs = 8;

    private static readonly PropertyDescriptor InputsProperty =
        new("Inputs", "Inputs", PropertyKind.Integer) { Min = 2, Max = MaxInputs };

    public Gate(GateKind kind) : base(TypeIdFor(kind))
    {
        Kind = kind;
        InputCount = IsUnary ? 1 : 2;
        Layout();
    }

    public GateKind Kind { get; }
    public int InputCount { get; private set; }
    public bool IsUnary => Kind is GateKind.Buffer or GateKind.Not;
    public bool IsInverted => Kind is GateKind.Not or GateKind.Nand or GateKind.Nor or GateKind.Xnor;

    public static string TypeIdFor(GateKind kind) => kind.ToString().ToUpperInvariant();

    private void Layout()
    {
        ClearPins();
        Width = IsUnary ? 60 : 80;
        Height = Math.Max(2, InputCount) * 20;
        if (IsUnary)
        {
            AddInput("A", 0, Height / 2);
        }
        else
        {
            for (int i = 0; i < InputCount; i++)
                AddInput(((char)('A' + i)).ToString(), 0, 10 + 20 * i);
        }
        AddOutput("Y", Width, Height / 2);
    }

    public override void Evaluate()
    {
        bool result;
        switch (Kind)
        {
            case GateKind.Buffer:
            case GateKind.Not:
                result = In(0);
                break;
            case GateKind.And:
            case GateKind.Nand:
                result = true;
                foreach (var pin in inputs) result &= pin.Value;
                break;
            case GateKind.Or:
            case GateKind.Nor:
                result = false;
                foreach (var pin in inputs) result |= pin.Value;
                break;
            default: // XOR / XNOR: odd parity
                result = false;
                foreach (var pin in inputs) result ^= pin.Value;
                break;
        }
        Out(0, result ^ IsInverted);
    }

    public override IEnumerable<PropertyDescriptor> GetProperties()
    {
        foreach (var p in base.GetProperties()) yield return p;
        if (!IsUnary) yield return InputsProperty;
    }

    public override string GetProperty(string name) =>
        name == InputsProperty.Name ? InputCount.ToString() : base.GetProperty(name);

    public override void SetProperty(string name, string value)
    {
        if (name == InputsProperty.Name && !IsUnary)
        {
            int count = ParseInt(value, InputCount, 2, MaxInputs);
            if (count == InputCount) return;
            InputCount = count;
            Layout();
            return;
        }
        base.SetProperty(name, value);
    }
}
