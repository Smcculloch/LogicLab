using LogicLab.Core.Model;

namespace LogicLab.Core.Electronics;

/// <summary>The breadboard sizes on offer, named by their number of holes ("tie points").</summary>
public enum BreadboardSize
{
    /// <summary>170 holes: 17 columns, no power rails.</summary>
    Mini,

    /// <summary>270 holes: 23 columns and a single long rail along each edge (X and Y), as in many starter kits.</summary>
    Starter,

    /// <summary>400 holes: 30 columns and two rails along each edge.</summary>
    Half,

    /// <summary>830 holes: 63 columns and two rails along each edge.</summary>
    Full,
}

/// <summary>A row of holes: one of A–J, or a power rail (W/X along the top, Y/Z along the bottom).</summary>
/// <param name="Polarity">For a rail: +1 for the red (+) line, −1 for the blue (−) line, 0 when unmarked.</param>
public readonly record struct BreadboardRow(string Name, double Y, bool IsRail, int Polarity);

/// <summary>
/// A solderless breadboard. Every hole is a terminal, named like "C23" (row letter, column number). Under each column
/// of five holes (A–E, and F–J across the centre channel) is a metal strip that joins them; each power rail is one
/// long strip. A leg pushed into a hole joins that strip, so parts plugged into the same strip are connected, just as
/// on the real board. The board has no electrical behaviour of its own: <see cref="ElectricalNetwork"/> joins the
/// holes of each strip and plugs in the legs sitting on them.
/// </summary>
public sealed class Breadboard : ElectricalPart
{
    private const double SideMargin = 2 * Pitch;

    private readonly List<BreadboardRow> rows = [];
    private readonly List<List<Pin>> strips = [];
    private readonly Dictionary<Pin, int> stripOf = [];
    private readonly Dictionary<(int Col, int Row), Pin> byGrid = [];
    private readonly HashSet<int> railColumns = [];

    public Breadboard(BreadboardSize size) : base(TypeIdFor(size))
    {
        Size = size;
        Columns = size switch { BreadboardSize.Mini => 17, BreadboardSize.Starter => 23, BreadboardSize.Half => 30, _ => 63 };
        int railsPerSide = size switch { BreadboardSize.Mini => 0, BreadboardSize.Starter => 1, _ => 2 };

        // Rows from top to bottom, a hole (10 units) apart, with a spare row for the column numbers next to A and J.
        double y = railsPerSide == 0 ? 2 * Pitch : Pitch;
        if (railsPerSide == 2)
        {
            rows.Add(new("W", y, true, +1));
            rows.Add(new("X", y += Pitch, true, -1));
            y += 2 * Pitch;
        }
        else if (railsPerSide == 1)
        {
            rows.Add(new("X", y, true, 0));
            y += 2 * Pitch;
        }
        foreach (var name in new[] { "A", "B", "C", "D", "E" })
        {
            rows.Add(new(name, y, false, 0));
            y += Pitch;
        }
        y += 2 * Pitch; // the centre channel: rows E and F are 0.3 inch apart, so a DIP chip can straddle it
        foreach (var name in new[] { "F", "G", "H", "I", "J" })
        {
            rows.Add(new(name, y, false, 0));
            y += Pitch;
        }
        y += Pitch;
        if (railsPerSide == 2)
        {
            rows.Add(new("Y", y, true, -1));
            rows.Add(new("Z", y += Pitch, true, +1));
        }
        else if (railsPerSide == 1)
        {
            rows.Add(new("Y", y, true, 0));
        }
        Height = y + 2 * Pitch;
        Width = SideMargin * 2 + (Columns - 1) * Pitch;

        // Rails have holes in groups of five with a gap between groups, centred along the board.
        int groups = (Columns + 1) / 6;
        int offset = (Columns - (groups * 6 - 1)) / 2;
        for (int c = 1; c <= Columns; c++)
            if (c > offset && c <= offset + groups * 6 && (c - offset - 1) % 6 < 5)
                railColumns.Add(c);

        var topStrips = new Dictionary<int, List<Pin>>();
        var bottomStrips = new Dictionary<int, List<Pin>>();
        for (int r = 0; r < rows.Count; r++)
        {
            var row = rows[r];
            List<Pin>? rail = row.IsRail ? NewStrip() : null;
            for (int c = 1; c <= Columns; c++)
            {
                if (row.IsRail && !railColumns.Contains(c)) continue;
                var pin = AddTerminal($"{row.Name}{c}", ColumnX(c), row.Y, PinSide.Top);
                byGrid[(c, (int)Math.Round(row.Y / Pitch))] = pin;
                var strip = rail ?? (string.CompareOrdinal(row.Name, "E") <= 0
                    ? StripFor(topStrips, c)
                    : StripFor(bottomStrips, c));
                stripOf[pin] = strips.IndexOf(strip);
                strip.Add(pin);
            }
        }

        List<Pin> StripFor(Dictionary<int, List<Pin>> half, int column) =>
            half.TryGetValue(column, out var s) ? s : half[column] = NewStrip();
    }

    private List<Pin> NewStrip()
    {
        var strip = new List<Pin>();
        strips.Add(strip);
        return strip;
    }

    public static string TypeIdFor(BreadboardSize size) => size switch
    {
        BreadboardSize.Mini => "BREADBOARD_170",
        BreadboardSize.Starter => "BREADBOARD_270",
        BreadboardSize.Half => "BREADBOARD_400",
        _ => "BREADBOARD_830",
    };

    public BreadboardSize Size { get; }
    public int Columns { get; }
    public IReadOnlyList<BreadboardRow> Rows => rows;

    /// <summary>Groups of holes joined underneath: one per half-column of five, and one per rail.</summary>
    public IReadOnlyList<IReadOnlyList<Pin>> Strips => strips;

    /// <summary>Whether a rail has a hole in this column (rails leave a gap after every five holes).</summary>
    public bool RailHasColumn(int column) => railColumns.Contains(column);

    public double ColumnX(int column) => SideMargin + (column - 1) * Pitch;

    /// <summary>The holes joined to <paramref name="hole"/> (including itself).</summary>
    public IReadOnlyList<Pin> StripOf(Pin hole) => stripOf.TryGetValue(hole, out var i) ? strips[i] : [];

    /// <summary>Whether a hole is in one of the long rows that carry the power.</summary>
    public bool IsRail(Pin hole) => rows.Any(r => r.IsRail && r.Y == hole.LocalY);

    /// <summary>The hole named like "C23", or null.</summary>
    public Pin? Hole(string name) => Terminals.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The hole at a point in the board's local frame, or null between holes.</summary>
    public Pin? HoleAtLocal(Point2 local)
    {
        double cx = (local.X - SideMargin) / Pitch + 1, ry = local.Y / Pitch;
        int c = (int)Math.Round(cx), r = (int)Math.Round(ry);
        if (Math.Abs(cx - c) > 0.01 || Math.Abs(ry - r) > 0.01) return null;
        return byGrid.GetValueOrDefault((c, r));
    }

    /// <summary>The hole at a world position, or null.</summary>
    public Pin? HoleAt(Point2 world) => HoleAtLocal(WorldToLocal(world));

    /// <summary>The topmost breadboard hole at a world position in <paramref name="circuit"/>, or null.</summary>
    public static Pin? FindHole(Circuit circuit, Point2 world)
    {
        for (int i = circuit.Components.Count - 1; i >= 0; i--)
            if (circuit.Components[i] is Breadboard board && board.Bounds.Contains(world) && board.HoleAt(world) is { } hole)
                return hole;
        return null;
    }

    /// <summary>Boards keep their own shape in either style, and are always drawn as the real thing.</summary>
    internal override void ApplyStyle(CircuitStyle style) { }

    public override bool PlugsIn => false;

    internal override void Stamp(Stamper s) { }

    public override IEnumerable<Reading> Readings =>
    [
        new("Holes", Terminals.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        new("Columns", Columns.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        new("Power rails", rows.Count(r => r.IsRail) switch { 0 => "none", 2 => "one each side", _ => "two each side" }),
    ];
}
