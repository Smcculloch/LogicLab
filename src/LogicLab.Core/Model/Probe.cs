using LogicLab.Core.Components;
using LogicLab.Core.Electronics;

namespace LogicLab.Core.Model;

/// <summary>
/// An oscilloscope probe on a pin. It says which pin by number, like a wire in a file, so it stays when an edit rebuilds the
/// part's pins.
/// </summary>
public sealed class Probe
{
    /// <summary>How many a circuit can have.</summary>
    public const int Max = 8;

    internal Probe(Pin pin, int channel)
    {
        (Part, Kind, Index, Name, Channel) = (pin.Owner, pin.Kind, pin.Index, pin.Name, channel);
    }

    public Component Part { get; }
    public PinKind Kind { get; }
    public int Index { get; internal set; }

    /// <summary>The pin's name when the probe was put on it: a user-made chip that changes keeps its probes by name.</summary>
    internal string Name { get; }

    /// <summary>Which channel of the oscilloscope it is, from 0: its number and colour, for as long as it is there.</summary>
    public int Channel { get; }

    internal IReadOnlyList<Pin> Pins => Kind switch
    {
        PinKind.Input => Part.Inputs,
        PinKind.Output => Part.Outputs,
        _ => Part.Terminals,
    };

    /// <summary>The pin, or null if the part no longer has it.</summary>
    public Pin? Pin => Index < Pins.Count ? Pins[Index] : null;

    public bool IsElectrical => Kind == PinKind.Terminal;

    /// <summary>
    /// What a pin is, for people: "Counter Q0", or for a hole in a breadboard the leg that is in its strip, a chip's if there
    /// is one, since that says more than "C23".
    /// </summary>
    public static string Describe(Circuit circuit, Pin pin)
    {
        if (pin.Owner is not Breadboard board) return NameOf(pin.Owner, pin.Name);
        if (board.Rows.FirstOrDefault(r => r.IsRail && r.Y == pin.LocalY) is { IsRail: true } rail) return rail.Polarity > 0 ? "+ rail" : "− rail";

        var strip = board.StripOf(pin);
        string? found = null;
        foreach (var part in circuit.Components.OfType<ElectricalPart>().Where(p => p.PlugsIn && p.Bounds.Inflate(1).Intersects(board.Bounds)))
        {
            foreach (var leg in part.Legs)
            {
                if (board.HoleAt(part.LocalToWorld(leg.Local.X, leg.Local.Y)) is not { } hole || !strip.Contains(hole)) continue;
                if (part is DipPart) return NameOf(part, leg.Name);
                found ??= NameOf(part, leg.Name);
            }
        }
        return found ?? $"Hole {pin.Name}";
    }

    private static string NameOf(Component part, string pin)
    {
        string name = part.Label.Length > 0 ? part.Label : ComponentRegistry.Describe(part)?.DisplayName ?? part.TypeId;
        // The only pin of a switch or an LED needs no name.
        return part.Pins.Count() == 1 ? name : $"{name} {(pin.StartsWith('~') ? "NOT " + pin[1..] : pin)}";
    }
}
