using System.Numerics;

namespace LogicLab.Core.Tests;

/// <summary>An AND of some inputs, each as it is or flipped: the bits of <paramref name="Mask"/> must read as in <paramref name="Value"/>.</summary>
internal readonly record struct Term(int Mask, int Value)
{
    public int Literals => BitOperations.PopCount((uint)Mask);
    public bool Covers(int inputs) => (inputs & Mask) == Value;
}

/// <summary>
/// Turns truth tables into ANDs followed by ORs, with few gates, sharing the ANDs between outputs. This is what the
/// designers of the first processors did by hand, on paper. It looks for a good answer and not the best one, and always
/// finds the same.
/// </summary>
internal static class LogicMinimizer
{
    /// <param name="inputs">The number of inputs, so a table has 2^inputs rows.</param>
    /// <param name="tables">For each output, what it should be for each combination of inputs; null where it does not matter.</param>
    /// <returns>For each output, the terms of which at least one must hold.</returns>
    public static IReadOnlyList<Term>[] Minimize(int inputs, IReadOnlyList<bool?[]> tables)
    {
        int rows = 1 << inputs;
        // The rows where an input is 0, and where it is 1.
        var literal = new RowSet[inputs, 2];
        for (int i = 0; i < inputs; i++)
            for (int v = 0; v < 2; v++)
            {
                int bit = i, value = v;
                literal[i, v] = RowSet.Of(rows, r => (r >> bit & 1) == value);
            }

        RowSet RowsOf(Term t)
        {
            var set = RowSet.Of(rows, _ => true);
            for (int i = 0; i < inputs; i++)
                if ((t.Mask >> i & 1) != 0) set.And(literal[i, t.Value >> i & 1]);
            return set;
        }

        var on = tables.Select(t => RowSet.Of(rows, r => t[r] == true)).ToArray();
        var off = tables.Select(t => RowSet.Of(rows, r => t[r] == false)).ToArray();
        var result = new List<Term>[tables.Count];
        uint seed = 12345;
        var pool = new Dictionary<Term, RowSet>();

        // The first round finds terms for each output; in the next ones, each output prefers terms that others use too.
        for (int round = 0; round < 6; round++)
            for (int f = 0; f < tables.Count; f++)
            {
                var others = result.Where((r, i) => i != f && r is not null).SelectMany(r => r).ToHashSet();
                var left = on[f].Copy();
                var chosen = new List<Term>();
                while (left.First() is var row and >= 0)
                {
                    Term best = default;
                    double bestWorth = -1;
                    void Consider(Term t, RowSet covered)
                    {
                        int gain = covered.CountWith(left);
                        // A term someone else has costs only one more input of an OR gate.
                        double worth = gain / (others.Contains(t) ? 1.0 : 3.0 + t.Literals * 0.3);
                        if (gain > 0 && worth > bestWorth) (best, bestWorth) = (t, worth);
                    }

                    foreach (var (t, covered) in pool)
                        if (!covered.Meets(off[f])) Consider(t, covered);
                    for (int attempt = 0; attempt < 60; attempt++)
                    {
                        // Start from one row exactly and leave out whatever inputs can be left out, in a random order.
                        var t = new Term(rows - 1, row);
                        int[] order = [.. Enumerable.Range(0, inputs)];
                        for (int i = inputs - 1; i > 0; i--)
                        {
                            seed = seed * 1664525 + 1013904223;
                            int j = (int)((seed >> 8) % (uint)(i + 1));
                            (order[i], order[j]) = (order[j], order[i]);
                        }
                        foreach (int i in order)
                        {
                            var wider = new Term(t.Mask & ~(1 << i), t.Value & ~(1 << i));
                            if (!RowsOf(wider).Meets(off[f])) t = wider;
                        }
                        if (!pool.TryGetValue(t, out var covered)) pool[t] = covered = RowsOf(t);
                        Consider(t, covered);
                    }
                    chosen.Add(best);
                    left.Remove(pool[best]);
                }

                // Drop what the later choices made unnecessary.
                foreach (var t in chosen.OrderBy(t => others.Contains(t)).ToList())
                {
                    var rest = on[f].Copy();
                    foreach (var o in chosen)
                        if (o != t) rest.Remove(pool[o]);
                    if (rest.First() < 0) chosen.Remove(t);
                }
                result[f] = chosen;
            }
        return result;
    }

    /// <summary>Some rows of a table, as bits.</summary>
    private sealed class RowSet(ulong[] words)
    {
        public static RowSet Of(int rows, Func<int, bool> contains)
        {
            var words = new ulong[(rows + 63) / 64];
            for (int r = 0; r < rows; r++)
                if (contains(r)) words[r / 64] |= 1ul << r % 64;
            return new RowSet(words);
        }

        private readonly ulong[] words = words;

        public RowSet Copy() => new([.. words]);

        public void And(RowSet other)
        {
            for (int i = 0; i < words.Length; i++) words[i] &= other.words[i];
        }

        public void Remove(RowSet other)
        {
            for (int i = 0; i < words.Length; i++) words[i] &= ~other.words[i];
        }

        public bool Meets(RowSet other)
        {
            for (int i = 0; i < words.Length; i++)
                if ((words[i] & other.words[i]) != 0) return true;
            return false;
        }

        public int CountWith(RowSet other)
        {
            int count = 0;
            for (int i = 0; i < words.Length; i++) count += BitOperations.PopCount(words[i] & other.words[i]);
            return count;
        }

        public int First()
        {
            for (int i = 0; i < words.Length; i++)
                if (words[i] != 0) return 64 * i + BitOperations.TrailingZeroCount(words[i]);
            return -1;
        }
    }
}
