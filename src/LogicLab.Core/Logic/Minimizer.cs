using System.Numerics;

namespace LogicLab.Core.Logic;

/// <summary>Some inputs that have to be as said: <paramref name="Mask"/> has a bit for each of them, and <paramref name="Value"/> how.</summary>
internal readonly record struct Term(int Mask, int Value)
{
    public int Literals => BitOperations.PopCount((uint)Mask);
    public bool Covers(int row) => (row & Mask) == Value;
}

/// <summary>
/// The fewest terms that together say when an output is 1 (Quine and McCluskey's method, which is a Karnaugh map done by a machine).
/// </summary>
internal static class Minimizer
{
    private const int MaxTries = 3_000;

    /// <param name="on">Rows where the output is 1.</param>
    /// <param name="free">Rows where it does not matter.</param>
    public static IReadOnlyList<Term> Minimize(int inputs, IReadOnlyCollection<int> on, IReadOnlyCollection<int> free)
    {
        if (on.Count == 0) return [];
        // Two terms that differ in one input only are one term without it. What cannot be joined any more is prime.
        int all = (1 << inputs) - 1;
        var primes = new List<Term>();
        var current = on.Concat(free).Distinct().Select(row => new Term(all, row)).ToHashSet();
        while (current.Count > 0)
        {
            var joined = new HashSet<Term>();
            var next = new HashSet<Term>();
            foreach (var term in current)
                for (int bit = 1; bit <= all; bit <<= 1)
                {
                    if ((term.Mask & bit) == 0 || !current.Contains(term with { Value = term.Value ^ bit })) continue;
                    joined.Add(term);
                    next.Add(new Term(term.Mask & ~bit, term.Value & ~bit));
                }
            primes.AddRange(current.Where(t => !joined.Contains(t)));
            current = next;
        }
        primes = [.. primes.Where(p => on.Any(p.Covers)).OrderBy(p => p.Literals).ThenByDescending(p => p.Mask).ThenBy(p => p.Value)];

        // Then the cheapest choice that covers every row: take the row with the fewest ways to cover it, and try each. A table has at
        // most 64 rows, so a set of them is one number.
        int[] rows = [.. on];
        ulong[] covers = [.. primes.Select(p => rows.Aggregate(0UL, (set, row) => p.Covers(row) ? set | 1UL << row : set))];
        int[] costs = [.. primes.Select(p => 10 + p.Literals)];
        int widest = covers.Max(BitOperations.PopCount), cheapest = costs.Min();
        int[]? best = null;
        int bestCost = int.MaxValue, tries = 0;
        var chosen = new Stack<int>();
        void Search(ulong left, int cost)
        {
            if (left == 0)
            {
                if (cost >= bestCost) return;
                best = [.. chosen];
                bestCost = cost;
                return;
            }
            // However good the rest, each term covers only so many rows.
            int atLeast = (BitOperations.PopCount(left) + widest - 1) / widest * cheapest;
            if (best is not null && (cost + atLeast >= bestCost || tries++ > MaxTries)) return;
            ulong pick = 0;
            int fewest = int.MaxValue;
            for (ulong rest = left; rest != 0; rest &= rest - 1)
            {
                ulong row = rest & ~(rest - 1);
                int ways = 0;
                foreach (ulong c in covers)
                    if ((c & row) != 0) ways++;
                if (ways < fewest) (fewest, pick) = (ways, row);
            }
            foreach (int i in Enumerable.Range(0, covers.Length).Where(i => (covers[i] & pick) != 0).OrderByDescending(i => BitOperations.PopCount(covers[i] & left)).ThenBy(i => costs[i]).ToList())
            {
                chosen.Push(i);
                Search(left & ~covers[i], cost + costs[i]);
                chosen.Pop();
            }
        }
        Search(rows.Aggregate(0UL, (set, row) => set | 1UL << row), 0);
        return [.. best!.Select(i => primes[i]).OrderByDescending(t => Highest(t, inputs)).ThenByDescending(t => t.Value)];

        // Terms with the first inputs come first.
        static int Highest(Term t, int inputs) => t.Mask >> (inputs - 1) != 0 ? t.Mask | t.Value & 1 << (inputs - 1) : t.Mask;
    }
}
