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

    /// <summary>Insulation colour of a breadboard jumper wire (see <see cref="JumperColors"/>); null for the default.</summary>
    public string? Color { get; set; }

    /// <summary>
    /// Where a breadboard jumper is bent, in world coordinates, in order from <see cref="From"/> to <see cref="To"/>.
    /// Empty for a straight wire. Bends are only drawn; they never change what is connected.
    /// </summary>
    public IReadOnlyList<Point2> Bends { get; set; } = [];
}

/// <summary>Colours of jumper wire, as in a breadboard wire kit.</summary>
public static class JumperColors
{
    public const string Default = "Blue";

    public static readonly IReadOnlyList<string> Names = ["Red", "Black", "Blue", "Green", "Yellow", "Orange", "White", "Purple"];

    /// <summary>
    /// The colour a new jumper gets: red from a battery's + or a meter's V socket, black from − or COM, as
    /// electronics convention has it; blue otherwise.
    /// </summary>
    public static string For(Pin a, Pin b) => Lead(a) ?? Lead(b) ?? Default;

    private static string? Lead(Pin pin) => pin.Owner switch
    {
        Electronics.Battery battery => pin == battery.Positive ? "Red" : "Black",
        Electronics.Voltmeter => pin.Index == 0 ? "Red" : "Black",
        Electronics.Multimeter meter => pin == meter.Common ? "Black" : "Red",
        _ => null,
    };
}
