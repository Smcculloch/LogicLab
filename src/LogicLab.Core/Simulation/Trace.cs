namespace LogicLab.Core.Simulation;

/// <summary>What an oscilloscope can say about a stretch of a <see cref="Trace"/>.</summary>
/// <param name="Frequency">In hertz, or null when the signal does not repeat within the stretch.</param>
/// <param name="Duty">The part of each cycle it is high, 0 to 1; null like the frequency.</param>
public readonly record struct TraceMeasurement(double Min, double Max, double? Frequency, double? Duty);

/// <summary>
/// The history of one signal. Only changes are stored, so a quiet signal costs nothing; between two points the signal is a
/// straight line, and after the last one it stays as it is until <see cref="End"/>. When full, the oldest points go.
/// </summary>
public sealed class Trace
{
    public const int Capacity = 1 << 17;

    /// <summary>Changes smaller than this, in volts, wait until they add up to it.</summary>
    private const double Tolerance = 0.002;

    private (double Time, double Value)[] points = new (double, double)[256];
    private int start, count;
    private double latest;

    public int Count => count;

    /// <summary>The time of the oldest point remembered.</summary>
    public double Begin => count == 0 ? 0 : this[0].Time;

    /// <summary>The time up to which the signal is known.</summary>
    public double End { get; private set; }

    public (double Time, double Value) this[int index] => points[(start + index) & (points.Length - 1)];

    /// <summary>Records the signal's value at a time. As an <paramref name="edge"/> it changes at once, not gradually.</summary>
    internal void Add(double time, double value, bool edge)
    {
        if (count == 0)
        {
            Append(time, value);
            End = time;
            return;
        }
        time = Math.Max(time, End);
        if (Math.Abs(value - this[count - 1].Value) > Tolerance)
        {
            double before = edge ? time : End; // up to when it still had its old value
            if (before > this[count - 1].Time) Append(before, latest);
            Append(time, value);
        }
        else latest = value;
        End = time;
    }

    private void Append(double time, double value)
    {
        latest = value;
        // Several changes at one moment, as when a switch is flipped while time stands still: the first and last will do.
        if (count >= 2 && this[count - 1].Time == time && this[count - 2].Time == time)
        {
            points[(start + count - 1) & (points.Length - 1)] = (time, value);
            return;
        }
        if (count == points.Length)
        {
            if (count < Capacity)
            {
                var larger = new (double, double)[count * 2];
                for (int i = 0; i < count; i++) larger[i] = this[i];
                (points, start) = (larger, 0);
            }
            else
            {
                start = (start + 1) & (points.Length - 1);
                count--;
            }
        }
        points[(start + count++) & (points.Length - 1)] = (time, value);
    }

    /// <summary>The value at a time, or null where nothing was recorded.</summary>
    public double? At(double time)
    {
        if (count == 0 || time < Begin || time > End) return null;
        int i = LastAt(time);
        var (t0, v0) = this[i];
        if (i == count - 1) return v0;
        var (t1, v1) = this[i + 1];
        return v0 + (v1 - v0) * (time - t0) / (t1 - t0);
    }

    /// <summary>The last point at or before a time, or -1.</summary>
    private int LastAt(double time)
    {
        int low = 0, high = count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (this[middle].Time <= time) low = middle + 1;
            else high = middle;
        }
        return low - 1;
    }

    /// <summary>
    /// The line to draw from one time to another, cut off at both ends. Where there are more points than
    /// <paramref name="columns"/> can show, each column keeps its first, lowest, highest and last, so no spike is lost.
    /// </summary>
    public List<(double Time, double Value)> Line(double from, double to, int columns)
    {
        var line = new List<(double, double)>();
        from = Math.Max(from, Begin);
        to = Math.Min(to, End);
        if (count == 0 || to < from) return line;

        line.Add((from, At(from)!.Value));
        int first = LastAt(from) + 1, last = LastAt(to);
        if (last - first < columns * 4)
        {
            for (int i = first; i <= last; i++) line.Add(this[i]);
        }
        else
        {
            double width = (to - from) / columns;
            for (int i = first; i <= last;)
            {
                int column = (int)((this[i].Time - from) / width);
                int entry = i, low = i, high = i;
                for (; i <= last && (int)((this[i].Time - from) / width) == column; i++)
                {
                    if (this[i].Value < this[low].Value) low = i;
                    if (this[i].Value > this[high].Value) high = i;
                }
                int previous = -1;
                foreach (int keep in new[] { entry, Math.Min(low, high), Math.Max(low, high), i - 1 })
                {
                    if (keep != previous) line.Add(this[keep]);
                    previous = keep;
                }
            }
        }
        line.Add((to, At(to)!.Value));
        return line;
    }

    public TraceMeasurement? Measure(double from, double to)
    {
        from = Math.Max(from, Begin);
        to = Math.Min(to, End);
        if (count == 0 || to < from) return null;
        var (min, max) = Range(from, to);
        if (max - min < 0.05) return new(min, max, null, null);

        double? firstRise = null, lastRise = null, fell = null;
        double high = 0, highBefore = 0;
        int rises = 0;
        foreach (var (time, rising) in Crossings(from, to, min, max))
        {
            if (!rising)
            {
                if (lastRise is { } up) high += time - up;
                fell = time;
                continue;
            }
            firstRise ??= time;
            lastRise = time;
            highBefore = high; // of the complete cycles so far
            rises++;
        }
        if (rises < 2 || fell is null || lastRise!.Value - firstRise!.Value is var span && span <= 0) return new(min, max, null, null);
        return new(min, max, (rises - 1) / span, highBefore / span);
    }

    /// <summary>The last time before <paramref name="before"/> that the signal rose through the middle of its range, looking back as far as <paramref name="from"/>.</summary>
    public double? LastRise(double from, double before)
    {
        from = Math.Max(from, Begin);
        if (count == 0 || before < from) return null;
        var (min, max) = Range(from, before);
        if (max - min < 0.05) return null;
        double? last = null;
        foreach (var (time, rising) in Crossings(from, before, min, max))
            if (rising) last = time;
        return last;
    }

    private (double Min, double Max) Range(double from, double to)
    {
        double a = At(from)!.Value, b = At(Math.Min(to, End))!.Value;
        double min = Math.Min(a, b), max = Math.Max(a, b);
        for (int i = LastAt(from) + 1; i < count && this[i].Time <= to; i++)
        {
            min = Math.Min(min, this[i].Value);
            max = Math.Max(max, this[i].Value);
        }
        return (min, max);
    }

    /// <summary>
    /// When the signal passes the middle of its range. It has to come within a quarter of the range of the other end before
    /// the next crossing counts, so a ripple around the middle does not.
    /// </summary>
    private IEnumerable<(double Time, bool Rising)> Crossings(double from, double to, double min, double max)
    {
        double middle = (min + max) / 2, quarter = (max - min) / 4;
        bool? isHigh = null;
        double crossed = from;
        var (t0, v0) = (from, At(from)!.Value);
        for (int i = LastAt(from); i < count; i++)
        {
            var (t1, v1) = i < 0 || this[i].Time <= from ? (t0, v0) : this[i];
            if (t1 > to) break;
            if (v0 < middle != v1 < middle) crossed = v1 == v0 ? t1 : t0 + (t1 - t0) * (middle - v0) / (v1 - v0);
            if (v1 >= max - quarter && isHigh != true || v1 <= min + quarter && isHigh != false)
            {
                bool rising = v1 >= middle;
                if (isHigh is not null) yield return (crossed, rising);
                isHigh = rising;
            }
            (t0, v0) = (t1, v1);
        }
    }
}
