using LogicLab.Core.Model;

namespace LogicLab.Core.Electronics;

/// <summary>
/// Solves the breadboard parts of a circuit with modified nodal analysis, the method behind SPICE:
/// every group of joined terminals is a node, each part stamps conductances and current sources into G·v = i,
/// and Newton-Raphson iterates until the nonlinear parts (LEDs, diodes, transistors) agree with the voltages.
/// Capacitors use backward-Euler companion models, so time can advance in small steps.
/// </summary>
public sealed class ElectricalNetwork
{
    /// <summary>A tiny conductance from every node to ground so nothing is left floating (as in SPICE).</summary>
    private const double Gmin = 1e-12;
    private const int MaxIterations = 80;

    /// <summary>Most rounds of logic chips reacting to a solve before the network gives up and reports a loop.</summary>
    private const int MaxLogicRounds = 64;

    /// <summary>Longest time step; shorter steps follow capacitors and microcontroller timing more closely.</summary>
    public const double MaxStep = 100e-6;

    /// <summary>Most steps per <see cref="Advance"/> call; beyond this steps get longer so the app stays responsive.</summary>
    public const int MaxStepsPerAdvance = 400;

    private readonly Circuit circuit;
    private readonly Dictionary<Pin, int> nodes = [];
    private readonly Stamper stamper;
    private long builtVersion = -1;
    private List<ElectricalPart> parts = [];
    private List<ElectricalPart> logicParts = [];
    private int nodeCount;
    private double[] solution = [];
    private double[] next = [];
    private double[] saved = [];
    private int[] pivots = [];
    private bool nonlinear;

    public ElectricalNetwork(Circuit circuit)
    {
        this.circuit = circuit;
        stamper = new Stamper(nodes);
    }

    public bool HasParts
    {
        get
        {
            Build();
            return parts.Count > 0;
        }
    }

    /// <summary>True when some part depends on time, so the network must be stepped while the simulation runs.</summary>
    public bool IsDynamic { get; private set; }

    /// <summary>The highest battery voltage, used to scale wire colours.</summary>
    public double SupplyVoltage { get; private set; } = 5;

    /// <summary>True when the last solve did not converge (the result shown is the best guess).</summary>
    public bool DidNotConverge { get; private set; }

    public IReadOnlyList<ElectricalPart> Parts => parts;

    /// <summary>Solves with time standing still: capacitors keep their charge, microcontrollers keep their outputs.</summary>
    public void SolveStatic()
    {
        Build();
        if (parts.Count == 0) return;
        Prepare(0);
        DidNotConverge = !Solve();
        Commit(0);
    }

    /// <summary>Advances time by <paramref name="seconds"/>, in steps no longer than <see cref="MaxStep"/>.</summary>
    public void Advance(double seconds)
    {
        Build();
        if (parts.Count == 0 || seconds <= 0) return;
        int steps = Math.Clamp((int)Math.Ceiling(seconds / MaxStep - 1e-9), 1, MaxStepsPerAdvance);
        double dt = seconds / steps;
        for (int i = 0; i < steps; i++)
        {
            foreach (var part in parts)
                if (part.IsDynamic) part.BeginStep(dt);
            DidNotConverge = false;
            Step(dt, 0);
        }
    }

    /// <summary>One time step. If Newton-Raphson fails (typically at a sharp switching edge), retry as two half steps.</summary>
    private void Step(double dt, int depth)
    {
        Array.Copy(solution, saved, nodeCount);
        Prepare(dt);
        bool converged = Solve();
        if (converged || depth >= 4)
        {
            if (!converged) DidNotConverge = true;
            Commit(dt);
            return;
        }
        Array.Copy(saved, solution, nodeCount);
        Step(dt / 2, depth + 1);
        Step(dt / 2, depth + 1);
    }

    /// <summary>Discharges every capacitor and restarts microcontrollers, then solves again.</summary>
    public void Reset()
    {
        Build();
        foreach (var part in parts) part.Reset();
        Array.Clear(solution);
        foreach (var pin in nodes.Keys) pin.Voltage = 0;
        SolveStatic();
    }

    // ---- Topology ---------------------------------------------------------------------------

    /// <summary>
    /// True when parts have moved on or off breadboard holes since the network was built. Moving a part is not a
    /// circuit edit, but on a breadboard it changes what is connected, just as pulling a real part out does.
    /// </summary>
    public bool PlacementChanged() => PlacementKey() != builtPlacement;

    private long builtPlacement;

    /// <summary>A fingerprint of where every part sits, when the circuit has a breadboard (0 when it has none).</summary>
    private long PlacementKey()
    {
        if (!circuit.Components.Any(c => c is Breadboard)) return 0;
        var hash = new HashCode();
        foreach (var c in circuit.Components)
            if (c is ElectricalPart part && (part.PlugsIn || part is Breadboard))
                hash.Add((part.X, part.Y, part.Rotation, part.Width, part.Height));
        return (uint)hash.ToHashCode() | 1L << 40; // never 0, which means "no breadboard"
    }

    private void Build()
    {
        long placement = PlacementKey();
        if (builtVersion == circuit.TopologyVersion && builtPlacement == placement) return;
        builtVersion = circuit.TopologyVersion;
        builtPlacement = placement;

        parts = circuit.Components.OfType<ElectricalPart>().ToList();
        logicParts = parts.Where(p => p.HasLogic).ToList();
        IsDynamic = parts.Any(p => p.IsDynamic);
        nonlinear = parts.Any(p => p is DiodeBase or Transistor);
        nodes.Clear();

        // Union-find: terminals joined by wires form one node.
        var terminals = parts.SelectMany(p => p.Terminals).ToList();
        var index = new Dictionary<Pin, int>();
        for (int i = 0; i < terminals.Count; i++) index[terminals[i]] = i;
        var parent = Enumerable.Range(0, terminals.Count).ToArray();
        int Find(int x)
        {
            while (parent[x] != x) x = parent[x] = parent[parent[x]];
            return x;
        }
        void Union(int a, int b) => parent[Find(a)] = Find(b);

        foreach (var wire in circuit.Wires)
            if (wire.IsElectrical && index.TryGetValue(wire.From, out var a) && index.TryGetValue(wire.To, out var b))
                Union(a, b);

        // All +V rail symbols are one node, and so are all ground symbols.
        foreach (var group in new[] { parts.OfType<SupplyRail>().ToList<ElectricalPart>(), parts.OfType<Ground>().ToList<ElectricalPart>() })
            for (int i = 1; i < group.Count; i++)
                Union(index[group[i].Terminals[0]], index[group[0].Terminals[0]]);

        PlugIntoBreadboards(Union, index);

        // A terminal is joined when its node holds another part's terminal, by wire or through a board's strip.
        var partTerminals = new Dictionary<int, int>();
        foreach (var t in terminals)
            if (t.Owner is not Breadboard)
                partTerminals[Find(index[t])] = partTerminals.GetValueOrDefault(Find(index[t])) + 1;
        foreach (var t in terminals)
            t.IsJoined = t.Owner is not Breadboard && partTerminals[Find(index[t])] > 1;

        // Islands: nodes connected through parts. Each island needs one reference node at 0 V.
        var island = (int[])parent.Clone();
        int FindIsland(int x)
        {
            while (island[x] != x) x = island[x] = island[island[x]];
            return x;
        }
        foreach (var part in parts)
        {
            if (part is Breadboard) continue; // a board's strips are not joined to each other
            for (int t = 1; t < part.Terminals.Count; t++)
                island[FindIsland(Find(index[part.Terminals[t]]))] = FindIsland(Find(index[part.Terminals[0]]));
        }

        var grounded = new HashSet<int>();
        foreach (var g in parts.OfType<Ground>()) grounded.Add(Find(index[g.Terminals[0]]));
        var islandHasGround = grounded.Select(FindIsland).ToHashSet();

        // An island without a ground symbol is measured from its battery's negative terminal (or the chip's VSS),
        // which is what a multimeter's black probe would be touching.
        foreach (var candidate in ReferenceCandidates())
        {
            int set = Find(index[candidate]);
            if (islandHasGround.Add(FindIsland(set))) grounded.Add(set);
        }
        foreach (var t in terminals)
        {
            int set = Find(index[t]);
            if (islandHasGround.Add(FindIsland(set))) grounded.Add(set);
        }

        var nodeOfSet = new Dictionary<int, int>();
        foreach (var t in terminals)
        {
            int set = Find(index[t]);
            if (grounded.Contains(set))
            {
                nodes[t] = -1;
                continue;
            }
            if (!nodeOfSet.TryGetValue(set, out var n)) nodeOfSet[set] = n = nodeOfSet.Count;
            nodes[t] = n;
        }

        nodeCount = nodeOfSet.Count;
        solution = new double[nodeCount];
        next = new double[nodeCount];
        saved = new double[nodeCount];
        pivots = new int[nodeCount];
        stamper.Resize(nodeCount);
        // Warm start from the voltages of the previous topology.
        foreach (var (pin, n) in nodes)
            if (n >= 0) solution[n] = pin.Voltage;
    }

    /// <summary>
    /// Joins the holes of each breadboard strip, and each leg sitting on a hole to that hole. Warns about two legs in
    /// one hole and parts only partly plugged in.
    /// </summary>
    private void PlugIntoBreadboards(Action<int, int> union, Dictionary<Pin, int> index)
    {
        foreach (var part in parts) part.PlugWarning = null;
        var boards = parts.OfType<Breadboard>().ToList();
        if (boards.Count == 0) return;

        var holes = new Dictionary<(long, long), Pin>();
        foreach (var board in boards)
        {
            foreach (var strip in board.Strips)
                for (int i = 1; i < strip.Count; i++)
                    union(index[strip[i]], index[strip[0]]);
            foreach (var hole in board.Terminals)
                holes[Key(hole.WorldPosition)] = hole; // a board placed on top of another wins
        }

        var occupant = new Dictionary<Pin, ElectricalPart>();
        foreach (var part in parts)
        {
            if (!part.PlugsIn) continue;
            var legs = part.Legs;
            var loose = new List<string>();
            int plugged = 0;
            foreach (var leg in legs)
            {
                if (!holes.TryGetValue(Key(part.LocalToWorld(leg.Local.X, leg.Local.Y)), out var hole))
                {
                    loose.Add(leg.Name);
                    continue;
                }
                plugged++;
                if (occupant.TryGetValue(hole, out var other))
                {
                    string clash = $"Two legs in hole {hole.Name}: only one fits. Move one of them to another hole in the same strip.";
                    part.PlugWarning ??= clash;
                    other.PlugWarning ??= clash;
                }
                occupant[hole] = part;
                if (leg.Terminal is { } terminal) union(index[terminal], index[hole]);
            }
            if (plugged > 0 && loose.Count > 0)
                part.PlugWarning ??= $"Only partly plugged in: leg {string.Join(", ", loose.Distinct())} is not in a hole, so it touches nothing.";
        }

        static (long, long) Key(Point2 p) => ((long)Math.Round(p.X), (long)Math.Round(p.Y));
    }

    private IEnumerable<Pin> ReferenceCandidates()
    {
        foreach (var battery in parts.OfType<Battery>()) yield return battery.Negative;
        foreach (var chip in parts.OfType<DipPart>()) yield return chip.Ground;
    }

    // ---- Solving ----------------------------------------------------------------------------

    private void Prepare(double dt)
    {
        SupplyVoltage = parts.OfType<Battery>().Select(b => b.Voltage).DefaultIfEmpty(5).Max();
        stamper.Dt = dt;
    }

    /// <summary>
    /// Solves, then lets the logic chips react: each reads its inputs from the new voltages, and if any output changed
    /// the circuit is solved again, until nothing changes. A button press thus ripples through a chain of gates within
    /// one step, and nothing is committed (capacitor charge) until the chips have settled. Every chip reacts to the same
    /// solve, like the logic simulator's waves; past halfway, one output changes per round to break a race. A loop that
    /// still has not settled after <see cref="MaxLogicRounds"/> marks the chips involved as <see cref="ElectricalPart.Unsettled"/>.
    /// Returns false if a solve did not converge.
    /// </summary>
    private bool Solve()
    {
        bool converged = Iterate();
        if (logicParts.Count == 0) return converged;
        var racing = new HashSet<ElectricalPart>();
        for (int round = 0; round < MaxLogicRounds; round++)
        {
            Publish();
            bool late = round >= MaxLogicRounds / 2, changed = false;
            foreach (var part in logicParts)
            {
                if (!part.UpdateLogic(late)) continue;
                changed = true;
                if (!late) continue;
                racing.Add(part);
                break;
            }
            if (!changed)
            {
                foreach (var part in logicParts) part.Unsettled = false;
                return converged;
            }
            converged = Iterate() && converged;
        }
        foreach (var part in logicParts) part.Unsettled = racing.Contains(part);
        return converged;
    }

    /// <summary>Newton-Raphson from the current solution. Returns false if it did not converge.</summary>
    private bool Iterate()
    {
        stamper.Guess = solution;
        if (nodeCount == 0) return true;
        for (int iteration = 0; iteration < MaxIterations; iteration++)
        {
            stamper.Clear();
            foreach (var part in parts) part.Stamp(stamper);
            for (int i = 0; i < nodeCount; i++) stamper.G[i, i] += Gmin;
            if (!LuSolve(stamper.G, stamper.I, next)) return false;

            double change = 0;
            for (int i = 0; i < nodeCount; i++)
                change = Math.Max(change, Math.Abs(next[i] - solution[i]) / (1 + Math.Abs(next[i])));
            (solution, next) = (next, solution);
            stamper.Guess = solution;
            if (!nonlinear || (!stamper.Limited && change < 1e-7)) return true;
        }
        return false;
    }

    /// <summary>Publishes the solution to the terminals and lets each part read its currents and commit its state.</summary>
    private void Commit(double dt)
    {
        Publish();
        foreach (var part in parts) part.Accept(dt);
    }

    /// <summary>Copies the solution to the terminals' voltages.</summary>
    private void Publish()
    {
        foreach (var (pin, n) in nodes) pin.Voltage = n >= 0 ? solution[n] : 0;
    }

    /// <summary>Gaussian elimination with partial pivoting; solves a·x = b in place. False if singular.</summary>
    private bool LuSolve(double[,] a, double[] b, double[] x)
    {
        int n = nodeCount;
        for (int i = 0; i < n; i++) pivots[i] = i;
        for (int k = 0; k < n; k++)
        {
            int best = k;
            double max = Math.Abs(a[k, k]);
            for (int r = k + 1; r < n; r++)
            {
                double v = Math.Abs(a[r, k]);
                if (v > max)
                {
                    max = v;
                    best = r;
                }
            }
            if (max < 1e-30) return false;
            if (best != k)
            {
                for (int c = 0; c < n; c++) (a[k, c], a[best, c]) = (a[best, c], a[k, c]);
                (b[k], b[best]) = (b[best], b[k]);
            }
            double pivot = a[k, k];
            for (int r = k + 1; r < n; r++)
            {
                double f = a[r, k] / pivot;
                if (f == 0) continue;
                for (int c = k; c < n; c++) a[r, c] -= f * a[k, c];
                b[r] -= f * b[k];
            }
        }
        for (int r = n - 1; r >= 0; r--)
        {
            double sum = b[r];
            for (int c = r + 1; c < n; c++) sum -= a[r, c] * x[c];
            x[r] = sum / a[r, r];
            if (!double.IsFinite(x[r])) return false;
        }
        return true;
    }
}
