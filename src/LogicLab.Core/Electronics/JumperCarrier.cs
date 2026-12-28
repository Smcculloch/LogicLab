using LogicLab.Core.Model;

namespace LogicLab.Core.Electronics;

/// <summary>Where a jumper wire goes when the parts it belongs to are moved.</summary>
public sealed record CarriedJumper(Wire Wire, Pin From, Pin To, IReadOnlyList<Point2> Bends);

/// <summary>
/// Takes the jumpers of parts along when they move to other holes, as anyone would who moves a chip on a real breadboard. Made before
/// the move, it remembers which wire ends belong to which leg: those in the strip of a leg, unless a part that stays has a leg there
/// too, or it is a rail. After the move each goes into the leg's new strip.
/// </summary>
public sealed class JumperCarrier
{
    /// <summary>A wire's end in the strip of a leg.</summary>
    private sealed record End(ElectricalPart Part, int Leg, Point2 LegWas, Pin Hole);

    private sealed class Carried(Wire wire)
    {
        public Wire Wire { get; set; } = wire;
        public End? From, To;
        public IReadOnlyList<Point2> Bends { get; } = wire.Bends;
    }

    private readonly Circuit circuit;
    private readonly List<Carried> jumpers = [];

    /// <param name="moving">Everything that is about to move. The wires of a breadboard that moves go with it by themselves.</param>
    public JumperCarrier(Circuit circuit, IReadOnlyCollection<Component> moving)
    {
        this.circuit = circuit;
        var stay = new HashSet<IReadOnlyList<Pin>>();
        var go = new Dictionary<IReadOnlyList<Pin>, (ElectricalPart Part, int Leg, Point2 At)>();
        foreach (var part in circuit.Components.OfType<ElectricalPart>().Where(p => p.PlugsIn))
        {
            bool moves = moving.Contains(part);
            for (int i = 0; i < part.Legs.Count; i++)
            {
                var at = LegAt(part, i);
                if (Breadboard.FindHole(circuit, at) is not { Owner: Breadboard board } hole || moving.Contains(board) || board.IsRail(hole)) continue;
                if (moves) go.TryAdd(board.StripOf(hole), (part, i, at));
                else stay.Add(board.StripOf(hole));
            }
        }
        if (go.Count == 0) return;
        End? EndIn(Pin hole) => hole.Owner is Breadboard board && board.StripOf(hole) is var strip && !stay.Contains(strip) && go.TryGetValue(strip, out var leg)
            ? new End(leg.Part, leg.Leg, leg.At, hole) : null;
        foreach (var wire in circuit.Wires)
            if ((EndIn(wire.From), EndIn(wire.To)) is var (from, to) && (from ?? to) is not null)
                jumpers.Add(new Carried(wire) { From = from, To = to });
    }

    private static Point2 LegAt(ElectricalPart part, int leg)
    {
        var local = part.Legs[leg].Local;
        return part.LocalToWorld(local.X, local.Y);
    }

    /// <summary>
    /// The wires that go somewhere else now that the parts are where they are. A leg that is in no hole, or in a strip without
    /// room, leaves its wires where they were.
    /// </summary>
    public IReadOnlyList<CarriedJumper> Plan()
    {
        if (jumpers.Count == 0) return [];
        var parts = circuit.Components.OfType<ElectricalPart>().Where(p => p.PlugsIn).ToList();
        var legs = parts.SelectMany(p => Enumerable.Range(0, p.Legs.Count).Select(i => Key(LegAt(p, i)))).ToHashSet();
        var ours = jumpers.Select(j => j.Wire).ToHashSet();
        var taken = circuit.Wires.Where(w => w.IsElectrical && !ours.Contains(w)).SelectMany(w => new[] { w.From, w.To }).ToHashSet();
        // The ends that stay come first: they were there before.
        foreach (var jumper in jumpers)
        {
            if (jumper.From is null) taken.Add(jumper.Wire.From);
            if (jumper.To is null) taken.Add(jumper.Wire.To);
        }

        var plan = new List<CarriedJumper>();
        foreach (var jumper in jumpers)
        {
            Pin from = Target(jumper.From) ?? jumper.Wire.From, to = Target(jumper.To) ?? jumper.Wire.To;
            if (from == to || from == jumper.Wire.From && to == jumper.Wire.To) continue;
            plan.Add(new CarriedJumper(jumper.Wire, from, to, Bends(jumper, from, to)));
        }
        return plan;

        Pin? Target(End? end)
        {
            if (end is null) return null;
            var leg = LegAt(end.Part, end.Leg);
            var ideal = end.Hole.WorldPosition + (leg - end.LegWas);
            var chosen = end.Hole;
            if (Breadboard.FindHole(circuit, leg) is { Owner: Breadboard board } hole && !board.IsRail(hole))
            {
                var strip = board.StripOf(hole);
                bool same = strip.Contains(end.Hole);
                if (same) ideal = end.Hole.WorldPosition; // joined all the same, so it need not move unless a leg wants its hole
                chosen = strip.Where(h => !legs.Contains(Key(h.WorldPosition)))
                    .MinBy(h => (h.WorldPosition - ideal).Length + (taken.Contains(h) ? 1000 : 0) + (IsCovered(h) && !(same && h == end.Hole) ? 100 : 0)) ?? end.Hole;
            }
            taken.Add(chosen);
            return chosen;
        }

        bool IsCovered(Pin hole) => parts.Any(p => p.Body.Inflate(-1).Contains(p.WorldToLocal(hole.WorldPosition)));
    }

    /// <summary>Bends keep their place, unless the whole wire has moved.</summary>
    private static IReadOnlyList<Point2> Bends(Carried jumper, Pin from, Pin to)
    {
        if (jumper.Bends.Count == 0 || jumper.From is not { } a || jumper.To is not { } b) return jumper.Bends;
        Point2 one = from.WorldPosition - a.Hole.WorldPosition, other = to.WorldPosition - b.Hole.WorldPosition;
        return (one - other).Length < 1 ? [.. jumper.Bends.Select(p => p + one)] : jumper.Bends;
    }

    /// <summary>Moves the wires. It can be done again after the next step of the same move.</summary>
    public void Apply()
    {
        foreach (var (wire, from, to, bends) in Plan())
        {
            // In the way of a wire that joins the same two holes already: they would become one.
            if (from.Wires.Any(w => w != wire && (w.From == to || w.To == to))) continue;
            var jumper = jumpers.First(j => j.Wire == wire);
            circuit.Disconnect(wire);
            var moved = circuit.Connect(from, to);
            moved.Color = wire.Color;
            moved.Bends = bends;
            jumper.Wire = moved;
        }
    }

    private static (long, long) Key(Point2 p) => ((long)Math.Round(p.X), (long)Math.Round(p.Y));
}
