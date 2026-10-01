namespace LogicLab.Core.Model;

/// <summary>Connects one output pin to one input pin.</summary>
public sealed class Wire
{
    internal Wire(Pin from, Pin to)
    {
        From = from;
        To = to;
    }

    public Pin From { get; }
    public Pin To { get; }
    public bool Value => From.Value;
}
