namespace LogicLab.Core.Electronics;

/// <summary>
/// Solves the network's equations G·v = i. On a real board most nodes touch only a few others (a resistor, a chip pin,
/// an LED), so G is almost all zeros; this works only on the entries that are not, as SPICE does.
/// <para>
/// The work splits in two. <see cref="Analyse"/> runs when the set of entries changes (a new topology, a switch closing
/// for the first time): it picks an elimination order that creates little fill-in (minimum degree) and works out where
/// every nonzero of the factors will be. Each Newton iteration then only redoes the numbers: parts stamp straight into
/// their entries, and the factorisation runs over the precomputed pattern.
/// </para>
/// <para>
/// Pivots stay on the diagonal, which suits nodal analysis: every conductance adds to its nodes' diagonal at least as
/// much as it takes off the row elsewhere. A transistor's gain can break that, so a pivot that comes out too small
/// sends that solve to dense Gaussian elimination with partial pivoting instead, which always copes.
/// </para>
/// </summary>
internal sealed class SparseSolver
{
    /// <summary>Up to this many nodes, entries are found through an n×n table; beyond it, through a dictionary.</summary>
    private const int TableLimit = 1024;

    /// <summary>Networks this small are solved densely: the bookkeeping of the sparse method costs more than it saves.</summary>
    private const int DenseLimit = 24;

    /// <summary>A pivot smaller than this fraction of its row's largest entry is not trusted.</summary>
    private const double PivotTolerance = 1e-9;

    private int n;

    // ---- The matrix as stamped: one value per entry ("slot"), in the order entries first appeared.
    private int[] slotTable = [];
    private readonly Dictionary<long, int> slotDictionary = [];
    private (int Row, int Column)[] entries = [];
    private double[] values = [];
    private int slotCount;
    private bool analysed;

    // ---- The factors L and U, stored together by row in elimination order: for row i, the columns of L (before i),
    // then the diagonal of U, then the columns of U (after i), each part sorted.
    private int[] order = [];       // order[i] = the node eliminated i-th
    private int[] rowStart = [];
    private int[] columns = [];
    private int[] diagonal = [];
    private double[] factors = [];
    private int[] slotPosition = []; // slot → index into factors
    private double[] work = [];
    private double[] dense = [];
    private double[] denseRhs = [];
    private double[] denseScale = [];

    /// <summary>Number of factorisations that fell back to dense elimination (for tests and profiling).</summary>
    internal int DenseFallbacks { get; private set; }

    /// <summary>Number of times the pattern was analysed (for tests and profiling).</summary>
    internal int Analyses { get; private set; }

    /// <summary>Entries in the factors, fill-in included.</summary>
    internal int FactorEntries => factors.Length;

    /// <summary>Starts again with <paramref name="size"/> nodes and no entries.</summary>
    public void Reset(int size)
    {
        n = size;
        slotCount = 0;
        slotDictionary.Clear();
        slotTable = n <= TableLimit ? new int[n * n] : [];
        Array.Fill(slotTable, -1);
        analysed = false;
        for (int i = 0; i < n; i++) Slot(i, i); // every node has a diagonal (Gmin at least)
    }

    /// <summary>Sets every entry to zero, keeping the pattern.</summary>
    public void Clear() => Array.Clear(values, 0, slotCount);

    /// <summary>Adds <paramref name="value"/> to the entry at (<paramref name="row"/>, <paramref name="column"/>).</summary>
    public void Add(int row, int column, double value)
    {
        int slot = Slot(row, column); // first: a new entry may grow the arrays
        values[slot] += value;
    }

    private int Slot(int row, int column)
    {
        if (n <= TableLimit)
        {
            ref int slot = ref slotTable[row * n + column];
            if (slot < 0) slot = NewSlot(row, column);
            return slot;
        }
        long key = (long)row * n + column;
        if (!slotDictionary.TryGetValue(key, out int found)) slotDictionary[key] = found = NewSlot(row, column);
        return found;
    }

    private int NewSlot(int row, int column)
    {
        if (slotCount == values.Length)
        {
            int size = Math.Max(16, values.Length * 2);
            Array.Resize(ref values, size);
            Array.Resize(ref entries, size);
        }
        entries[slotCount] = (row, column);
        values[slotCount] = 0;
        analysed = false;
        return slotCount++;
    }

    /// <summary>Solves the matrix against <paramref name="rhs"/> into <paramref name="x"/>. False if it is singular.</summary>
    public bool Solve(double[] rhs, double[] x)
    {
        if (n == 0) return true;
        if (n <= DenseLimit) return DenseSolve(rhs, x);
        if (!analysed) Analyse();
        if (Factor())
        {
            Substitute(rhs, x);
            bool finite = true;
            for (int i = 0; i < n; i++) finite &= double.IsFinite(x[i]);
            if (finite) return true;
        }
        DenseFallbacks++;
        return DenseSolve(rhs, x);
    }

    // ---- Analysis ---------------------------------------------------------------------------

    /// <summary>
    /// Chooses the elimination order and lays out the factors. Minimum degree: always eliminate the node with the fewest
    /// neighbours left, since eliminating a node joins all its neighbours to each other (that is the fill-in). Supply
    /// rails, which touch nearly everything, therefore go last.
    /// </summary>
    private void Analyse()
    {
        Analyses++;
        var neighbours = new HashSet<int>[n];
        for (int i = 0; i < n; i++) neighbours[i] = [];
        for (int s = 0; s < slotCount; s++)
        {
            var (r, c) = entries[s];
            if (r == c) continue;
            neighbours[r].Add(c);
            neighbours[c].Add(r);
        }

        order = new int[n];
        var position = new int[n];
        var later = new int[n][]; // for each node, its neighbours when it was eliminated: all eliminated after it
        var done = new bool[n];
        for (int step = 0; step < n; step++)
        {
            int best = -1;
            for (int v = 0; v < n; v++)
                if (!done[v] && (best < 0 || neighbours[v].Count < neighbours[best].Count))
                    best = v;
            done[best] = true;
            order[step] = best;
            position[best] = step;
            var around = neighbours[best].ToArray();
            later[best] = around;
            foreach (int a in around)
            {
                neighbours[a].Remove(best);
                foreach (int b in around)
                    if (a != b) neighbours[a].Add(b);
            }
            neighbours[best].Clear();
        }

        // Row i (in elimination order) holds L entries for the earlier nodes it is joined to and U entries for the later.
        var lower = new List<int>[n];
        var upper = new List<int>[n];
        for (int i = 0; i < n; i++)
        {
            lower[i] = [];
            upper[i] = [];
        }
        for (int v = 0; v < n; v++)
            foreach (int w in later[v])
            {
                upper[position[v]].Add(position[w]);
                lower[position[w]].Add(position[v]);
            }

        rowStart = new int[n + 1];
        diagonal = new int[n];
        int count = 0;
        for (int i = 0; i < n; i++) count += lower[i].Count + 1 + upper[i].Count;
        columns = new int[count];
        factors = new double[count];
        int at = 0;
        for (int i = 0; i < n; i++)
        {
            rowStart[i] = at;
            lower[i].Sort();
            upper[i].Sort();
            foreach (int c in lower[i]) columns[at++] = c;
            diagonal[i] = at;
            columns[at++] = i;
            foreach (int c in upper[i]) columns[at++] = c;
        }
        rowStart[n] = at;

        slotPosition = new int[slotCount];
        for (int s = 0; s < slotCount; s++)
        {
            var (r, c) = entries[s];
            int row = position[r], column = position[c];
            slotPosition[s] = Array.BinarySearch(columns, rowStart[row], rowStart[row + 1] - rowStart[row], column);
        }
        work = new double[n];
        analysed = true;
    }

    // ---- Numbers ----------------------------------------------------------------------------

    /// <summary>
    /// LU factorisation over the analysed pattern, row by row: each row subtracts multiples of the earlier rows it is
    /// joined to. Every column touched is already in the row's pattern, because analysis added the fill-in.
    /// </summary>
    private bool Factor()
    {
        Array.Clear(factors);
        for (int s = 0; s < slotCount; s++) factors[slotPosition[s]] += values[s];

        for (int i = 0; i < n; i++)
        {
            int start = rowStart[i], end = rowStart[i + 1], d = diagonal[i];
            double largest = 0;
            for (int p = start; p < end; p++)
            {
                work[columns[p]] = factors[p];
                largest = Math.Max(largest, Math.Abs(factors[p]));
            }
            for (int p = start; p < d; p++)
            {
                int k = columns[p];
                double f = work[k] / factors[diagonal[k]];
                work[k] = f;
                if (f == 0) continue;
                for (int q = diagonal[k] + 1, stop = rowStart[k + 1]; q < stop; q++)
                    work[columns[q]] -= f * factors[q];
            }
            for (int p = start; p < end; p++) factors[p] = work[columns[p]];
            if (!(Math.Abs(factors[d]) > PivotTolerance * largest)) return false;
        }
        return true;
    }

    /// <summary>Forward and back substitution with the factors, in elimination order.</summary>
    private void Substitute(double[] rhs, double[] x)
    {
        for (int i = 0; i < n; i++)
        {
            double sum = rhs[order[i]];
            for (int p = rowStart[i], d = diagonal[i]; p < d; p++) sum -= factors[p] * work[columns[p]];
            work[i] = sum;
        }
        for (int i = n - 1; i >= 0; i--)
        {
            double sum = work[i];
            int d = diagonal[i];
            for (int p = d + 1, end = rowStart[i + 1]; p < end; p++) sum -= factors[p] * work[columns[p]];
            work[i] = sum / factors[d];
        }
        for (int i = 0; i < n; i++) x[order[i]] = work[i];
    }

    /// <summary>
    /// Gaussian elimination with partial pivoting on a dense copy. It copes with any pivot, and for a small network
    /// (up to <see cref="DenseLimit"/> nodes) it is also the faster way. Pivots are compared in proportion to the largest
    /// entry of their row. A loose transistor gate needs that: only the tiny Gmin is in its own equation, but its column also
    /// has the transistor's gain, and with that as the pivot its voltage would be rounding noise, different every time.
    /// </summary>
    private bool DenseSolve(double[] rhs, double[] x)
    {
        if (dense.Length != n * n)
        {
            dense = new double[n * n];
            denseRhs = new double[n];
            denseScale = new double[n];
        }
        var a = dense;
        var b = denseRhs;
        Array.Clear(a);
        for (int s = 0; s < slotCount; s++) a[entries[s].Row * n + entries[s].Column] += values[s];
        Array.Copy(rhs, b, n);
        var scale = denseScale;
        for (int r = 0; r < n; r++)
        {
            double largest = 0;
            for (int c = 0; c < n; c++) largest = Math.Max(largest, Math.Abs(a[r * n + c]));
            if (!(largest > 0)) return false;
            scale[r] = 1 / largest;
        }
        for (int k = 0; k < n; k++)
        {
            int best = k;
            double max = Math.Abs(a[k * n + k]) * scale[k];
            for (int r = k + 1; r < n; r++)
            {
                double v = Math.Abs(a[r * n + k]) * scale[r];
                if (v > max)
                {
                    max = v;
                    best = r;
                }
            }
            if (Math.Abs(a[best * n + k]) < 1e-30) return false;
            if (best != k)
            {
                for (int c = 0; c < n; c++) (a[k * n + c], a[best * n + c]) = (a[best * n + c], a[k * n + c]);
                (b[k], b[best]) = (b[best], b[k]);
                (scale[k], scale[best]) = (scale[best], scale[k]);
            }
            double pivot = a[k * n + k];
            for (int r = k + 1; r < n; r++)
            {
                double f = a[r * n + k] / pivot;
                if (f == 0) continue;
                for (int c = k + 1; c < n; c++) a[r * n + c] -= f * a[k * n + c];
                b[r] -= f * b[k];
            }
        }
        for (int r = n - 1; r >= 0; r--)
        {
            double sum = b[r];
            for (int c = r + 1; c < n; c++) sum -= a[r * n + c] * x[c];
            x[r] = sum / a[r * n + r];
            if (!double.IsFinite(x[r])) return false;
        }
        return true;
    }
}
