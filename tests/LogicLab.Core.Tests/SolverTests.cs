using LogicLab.Core.Electronics;

namespace LogicLab.Core.Tests;

/// <summary>The sparse solver against plain Gaussian elimination, and the network's adaptive time steps.</summary>
public class SolverTests
{
    /// <summary>A random sparse matrix shaped like a circuit's: a few neighbours per node, a busy supply node.</summary>
    private static (double[,] A, double[] B) RandomNetwork(int n, int seed, double asymmetry = 0.3)
    {
        var random = new Random(seed);
        var a = new double[n, n];
        void Conductance(int i, int j, double g)
        {
            a[i, i] += g;
            a[j, j] += g;
            a[i, j] -= g;
            a[j, i] -= g * (1 - asymmetry * random.NextDouble()); // a transistor's gain makes G unsymmetric
        }
        for (int i = 1; i < n; i++)
        {
            Conductance(i, random.Next(i), 1 / (100 + random.NextDouble() * 1e4));
            if (random.NextDouble() < 0.5) Conductance(i, random.Next(n), 1e-3);
            Conductance(i, 0, 1e-4);                  // everything touches the supply node
            a[i, i] += 1e-3 * random.NextDouble();     // and some leak to ground
        }
        a[0, 0] += 1;
        var b = Enumerable.Range(0, n).Select(_ => random.NextDouble() - 0.5).ToArray();
        return (a, b);
    }

    private static double[] Reference(double[,] a, double[] b)
    {
        int n = b.Length;
        var m = (double[,])a.Clone();
        var x = (double[])b.Clone();
        for (int k = 0; k < n; k++)
        {
            int p = Enumerable.Range(k, n - k).MaxBy(r => Math.Abs(m[r, k]));
            for (int c = 0; c < n; c++) (m[k, c], m[p, c]) = (m[p, c], m[k, c]);
            (x[k], x[p]) = (x[p], x[k]);
            for (int r = k + 1; r < n; r++)
            {
                double f = m[r, k] / m[k, k];
                for (int c = k; c < n; c++) m[r, c] -= f * m[k, c];
                x[r] -= f * x[k];
            }
        }
        for (int r = n - 1; r >= 0; r--)
        {
            for (int c = r + 1; c < n; c++) x[r] -= m[r, c] * x[c];
            x[r] /= m[r, r];
        }
        return x;
    }

    private static SparseSolver Load(double[,] a)
    {
        int n = a.GetLength(0);
        var solver = new SparseSolver();
        solver.Reset(n);
        for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
                if (a[r, c] != 0) solver.Add(r, c, a[r, c]);
        return solver;
    }

    private static void AssertClose(double[] expected, double[] actual)
    {
        for (int i = 0; i < expected.Length; i++)
            Assert.True(Math.Abs(expected[i] - actual[i]) <= 1e-9 * (1 + Math.Abs(expected[i])), $"x[{i}] = {actual[i]}, expected {expected[i]}");
    }

    [Theory]
    [InlineData(10, 1)]
    [InlineData(40, 2)]
    [InlineData(150, 3)]
    [InlineData(400, 4)]
    public void SparseSolveMatchesGaussianElimination(int n, int seed)
    {
        var (a, b) = RandomNetwork(n, seed);
        var solver = Load(a);
        var x = new double[n];
        Assert.True(solver.Solve(b, x));
        AssertClose(Reference(a, b), x);
        Assert.Equal(0, solver.DenseFallbacks);
        if (n > 24) Assert.True(solver.FactorEntries < n * n / 4, $"{solver.FactorEntries} entries in the factors: too much fill-in");
    }

    [Fact]
    public void NewNumbersReuseTheAnalysisAndNewEntriesRedoIt()
    {
        var (a, b) = RandomNetwork(60, 5);
        var solver = Load(a);
        var x = new double[60];
        Assert.True(solver.Solve(b, x));
        Assert.Equal(1, solver.Analyses);

        // Same entries, new values (the next Newton iteration): no new analysis.
        solver.Clear();
        for (int r = 0; r < 60; r++)
            for (int c = 0; c < 60; c++)
                if (a[r, c] != 0) solver.Add(r, c, a[r, c] *= 1.5);
        Assert.True(solver.Solve(b, x));
        AssertClose(Reference(a, b), x);
        Assert.Equal(1, solver.Analyses);

        // A switch closes between two nodes that were never joined: the pattern grows and is analysed again.
        int i = 0, j = 59;
        while (a[i, j] != 0) i++;
        a[i, i] += 2; a[j, j] += 2; a[i, j] -= 2; a[j, i] -= 2;
        solver.Add(i, i, 2); solver.Add(j, j, 2); solver.Add(i, j, -2); solver.Add(j, i, -2);
        Assert.True(solver.Solve(b, x));
        AssertClose(Reference(a, b), x);
        Assert.Equal(2, solver.Analyses);
    }

    [Fact]
    public void AZeroPivotFallsBackToPartialPivoting()
    {
        // A permutation-like block: diagonal entries of zero, which the sparse method cannot pivot on.
        int n = 40;
        var (a, b) = RandomNetwork(n, 6);
        for (int k = 30; k < 34; k += 2)
        {
            a[k, k] = 0;
            a[k, k + 1] = 1;
            a[k + 1, k] = 1;
        }
        var solver = Load(a);
        var x = new double[n];
        Assert.True(solver.Solve(b, x));
        AssertClose(Reference(a, b), x);
        Assert.True(solver.DenseFallbacks > 0);
    }

    [Fact]
    public void BigNetworksFindTheirEntriesWithoutATable()
    {
        // Past 1024 nodes the n×n lookup table would be too big; entries go through a dictionary instead.
        int n = 1100;
        var solver = new SparseSolver();
        solver.Reset(n);
        var b = new double[n];
        for (int i = 0; i < n; i++)
        {
            solver.Add(i, i, 2.001);
            if (i > 0) solver.Add(i, i - 1, -1);
            if (i < n - 1) solver.Add(i, i + 1, -1);
            b[i] = i == 0 ? 1 : 0;
        }
        var x = new double[n];
        Assert.True(solver.Solve(b, x));
        // Check the residual of a few rows.
        for (int i = 1; i < n - 1; i += 97)
            Assert.True(Math.Abs(2.001 * x[i] - x[i - 1] - x[i + 1] - b[i]) < 1e-12);
    }

    // ---- Adaptive time steps ----------------------------------------------------------------

    [Fact]
    public void LongStepsStillFollowACapacitorCharging()
    {
        // 10 kΩ into 100 µF: τ = 1 s, so after 1 s the capacitor is at 1 − 1/e of the supply.
        var b = new Breadboard();
        var battery = b.Battery(5);
        var r = b.Resistor(10e3);
        var c = b.Add(new Capacitor { Capacitance = 100e-6 });
        b.Wire(battery.Positive, r.Terminals[0]);
        b.Wire(r.Terminals[1], c.Terminals[0]);
        b.Wire(c.Terminals[1], battery.Negative);
        b.Solve();
        long before = b.Sim.Electrical.StepsTaken;
        b.Run(1);
        double v = c.Terminals[0].Voltage - c.Terminals[1].Voltage;
        double expected = battery.Voltage * (1 - Math.Exp(-1)) * (1 - 1e-3); // the battery's internal resistance
        Assert.InRange(v, expected * 0.99, expected * 1.01);
        Assert.True(b.Sim.Electrical.StepsTaken - before < 1000, $"{b.Sim.Electrical.StepsTaken - before} steps: they should lengthen while it charges slowly");
    }

    [Fact]
    public void TransistorCircuitsKeepShortSteps()
    {
        var b = new Breadboard();
        var battery = b.Battery(5);
        var q = b.Add(new Transistor(false));
        var rb = b.Resistor(47e3);
        var c = b.Add(new Capacitor { Capacitance = 100e-6 });
        b.Wire(battery.Positive, rb.Terminals[0]);
        b.Wire(rb.Terminals[1], q.Base);
        b.Wire(q.Base, c.Terminals[0]);
        b.Wire(c.Terminals[1], battery.Negative);
        b.Wire(q.Emitter, battery.Negative);
        b.Wire(q.Collector, battery.Positive);
        b.Solve();
        long before = b.Sim.Electrical.StepsTaken;
        b.Run(0.3);
        Assert.Equal(3000, b.Sim.Electrical.StepsTaken - before);
    }
}
