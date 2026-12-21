namespace LogicLab.Core.Model;

/// <summary>
/// Connects one output pin to one input pin, or two electrical terminals (then <see cref="From"/> and
/// <see cref="To"/> are just the two ends, in the order they were joined).
/// </summary>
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

    public bool IsElectrical => From.Kind == PinKind.Terminal;
}
