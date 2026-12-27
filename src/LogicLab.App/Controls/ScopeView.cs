using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using LogicLab.App.Rendering;
using LogicLab.Core.Electronics;
using LogicLab.Core.Model;
using LogicLab.Core.Simulation;

namespace LogicLab.App.Controls;

/// <summary>
/// The oscilloscope's screen. Every channel has a lane of its own, so signals never cover one another: its name and what it
/// measures on the left, and its trace on the right.
/// </summary>
public sealed class ScopeView : Control
{
    public const int Divisions = 10;
    private const double LabelWidth = 210, RightMargin = 14, AxisHeight = 20, TopMargin = 6, LanePadding = 9;

    /// <summary>With a trigger, how far into the screen the signal rises.</summary>
    private const double TriggerAt = 0.1;

    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Paint.GridMajor), 1);
    private static readonly IPen LanePen = new Pen(new SolidColorBrush(Paint.GridDot), 1);
    private static readonly IPen CursorPen = new Pen(Paint.TextDimBrush, 1);

    private readonly Dictionary<Probe, (string Name, string Value, string Rate)> labels = [];
    private Workspace workspace = new();
    private Point? pointer;
    private Point dragFrom;
    private double dragStart;
    private bool dragging;

    public ScopeView()
    {
        ClipToBounds = true;
        Focusable = false;
    }

    public ScopeSettings Settings { get; private set; } = new();

    /// <summary>Raised when the user zooms or scrolls in time.</summary>
    public event EventHandler? SettingsChanged;

    public event EventHandler<Probe>? ProbeClicked;
    public event EventHandler<Probe>? RemoveRequested;

    public void Show(Workspace shown, ScopeSettings settings)
    {
        (workspace, Settings) = (shown, settings);
        RefreshLabels();
    }

    private IReadOnlyList<Probe> Probes => workspace.Circuit.Probes;
    private Simulator Simulator => workspace.Simulator;
    private Rect Plot => new(LabelWidth, TopMargin, Math.Max(1, Bounds.Width - LabelWidth - RightMargin), Math.Max(1, Bounds.Height - TopMargin - AxisHeight));

    /// <summary>The stretch of time on the screen, and the instant its axis counts from.</summary>
    internal (double From, double To, double Zero) Window()
    {
        double length = Settings.SecondsPerDivision * Divisions, now = Simulator.Time;
        if (Settings.End is { } end) return (end - length, end, 0);
        if (Probes.FirstOrDefault(p => p.Channel == Settings.Trigger) is { } trigger
            && Simulator.TraceOf(trigger).LastRise(now - 3 * length, now - length * (1 - TriggerAt)) is { } rise)
            return (rise - length * TriggerAt, rise + length * (1 - TriggerAt), rise);
        return (now - length, now, now);
    }

    // ---- Labels -----------------------------------------------------------------------------

    /// <summary>Works out what the labels say. A few times a second will do: numbers that change faster cannot be read.</summary>
    public void RefreshLabels()
    {
        labels.Clear();
        var (from, to, _) = Window();
        foreach (var probe in Probes)
        {
            if (probe.Pin is not { } pin) continue;
            string value = probe.IsElectrical ? Units.Format(pin.Voltage, "V") : pin.Value ? "1" : "0", rate = "";
            if (Simulator.TraceOf(probe).Measure(from, to) is { } m)
            {
                if (m.Frequency is { } hertz) rate = $"{Units.Format(hertz, "Hz")}, {m.Duty!.Value * 100:0}% high";
                else if (probe.IsElectrical && m.Max - m.Min > 0.05) rate = $"{Units.Format(m.Min, "V")} to {Units.Format(m.Max, "V")}";
            }
            labels[probe] = (Probe.Describe(workspace.Circuit, pin), value, rate);
        }
        InvalidateVisual();
    }

    internal (string Name, string Value, string Rate) LabelOf(Probe probe) => labels[probe];

    // ---- Drawing ----------------------------------------------------------------------------

    internal Rect Lane(int index) => new(0, Plot.Top + index * Plot.Height / Probes.Count, Bounds.Width, Plot.Height / Probes.Count);

    internal Rect RemoveButton(int index) => new(LabelWidth - 28, Lane(index).Center.Y - 9, 18, 18);

    public override void Render(DrawingContext ctx)
    {
        ctx.FillRectangle(Paint.BackgroundBrush, new Rect(Bounds.Size));
        var plot = Plot;
        if (Probes.Count == 0)
        {
            TextCache.Draw(ctx, "Nothing to show yet", new Point(Bounds.Width / 2, Bounds.Height / 2 - 14), 15, Paint.TextBrush, weight: FontWeight.SemiBold);
            TextCache.Draw(ctx, "Press Add Probe, then click a pin, a hole or a wire. Or right-click one and choose Probe.", new Point(Bounds.Width / 2, Bounds.Height / 2 + 10), 12, Paint.TextDimBrush);
            return;
        }

        var (from, to, zero) = Window();
        for (int i = 0; i <= Divisions; i++)
        {
            double x = Math.Round(plot.X + plot.Width * i / Divisions) + 0.5;
            ctx.DrawLine(GridPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
            if (i % 2 == 0) TextCache.Draw(ctx, AxisLabel(from + (to - from) * i / Divisions - zero), new Point(x, plot.Bottom + 11), 10.5, Paint.TextDimBrush, i == Divisions ? TextAlign.Right : TextAlign.Center);
        }

        for (int i = 0; i < Probes.Count; i++)
        {
            var lane = Lane(i);
            if (i > 0) ctx.DrawLine(LanePen, new Point(0, Math.Round(lane.Top) + 0.5), new Point(plot.Right, Math.Round(lane.Top) + 0.5));
            DrawLabel(ctx, Probes[i], i);
            DrawTrace(ctx, Probes[i], new Rect(plot.X, lane.Y, plot.Width, lane.Height), from, to);
        }
        DrawCursor(ctx, plot, from, to, zero);
    }

    private string AxisLabel(double time) =>
        Settings.End is null && Settings.Trigger is null && Math.Abs(time) < 1e-9 ? "now" : FormatTime(time);

    /// <summary>A time in the unit that suits the scale, so the labels of one axis all have the same.</summary>
    private string FormatTime(double time)
    {
        bool milliseconds = Settings.SecondsPerDivision < 0.1;
        double value = Math.Round(time * (milliseconds ? 1000 : 1), 4);
        return FormattableString.Invariant($"{(value == 0 ? 0 : value):0.###} {(milliseconds ? "ms" : "s")}").Replace('-', '−');
    }

    private void DrawLabel(DrawingContext ctx, Probe probe, int index)
    {
        var lane = Lane(index);
        double y = lane.Center.Y;
        var badge = new Rect(10, y - 9, 18, 18);
        ctx.DrawRectangle(Paint.ChannelBrush(probe.Channel), null, badge, 5, 5);
        TextCache.Draw(ctx, $"{probe.Channel + 1}", badge.Center, 11, Paint.BackgroundBrush, weight: FontWeight.Bold);

        var (name, value, rate) = labels.GetValueOrDefault(probe, ("", "", ""));
        using (ctx.PushClip(new Rect(0, lane.Top, LabelWidth - 32, lane.Height)))
        {
            // Not enough room for two lines: the name alone, and the value beside the trace's end is on the cursor.
            bool both = lane.Height >= 32;
            TextCache.Draw(ctx, name, new Point(36, both ? y - 7 : y), 12, Paint.TextBrush, TextAlign.Left, FontWeight.Medium);
            if (both) TextCache.Draw(ctx, rate.Length > 0 ? rate : value, new Point(36, y + 9), 11, Paint.TextDimBrush, TextAlign.Left);
        }

        var remove = RemoveButton(index);
        bool hover = pointer is { } p && remove.Contains(p);
        TextCache.Draw(ctx, "×", remove.Center, 14, hover ? Paint.TextBrush : Paint.TextDimBrush);
    }

    /// <summary>The voltages at the bottom and top of a lane: round numbers, always with 0 V between them.</summary>
    internal static (double Low, double High) Scale(double min, double max)
    {
        static double Round(double v)
        {
            foreach (double nice in new[] { 1.0, 2, 5, 10, 20, 50 })
                if (v <= nice * 1.03) return nice;
            return v;
        }
        return (min < -0.05 ? -Round(-min) : 0, Round(Math.Max(0, max)));
    }

    private void DrawTrace(DrawingContext ctx, Probe probe, Rect lane, double from, double to)
    {
        var trace = Simulator.TraceOf(probe);
        var line = trace.Line(from, to, (int)lane.Width);
        if (line.Count == 0) return;
        var (low, high) = probe.IsElectrical ? Scale(line.Min(p => p.Value), line.Max(p => p.Value)) : (0, 1);
        double top = lane.Top + LanePadding, bottom = lane.Bottom - LanePadding;
        Point At(double time, double value) => new(
            lane.X + (time - from) / (to - from) * lane.Width,
            bottom - (value - low) / (high - low) * (bottom - top));

        if (probe.IsElectrical && lane.Height >= 40)
        {
            TextCache.Draw(ctx, $"{high:0.#} V", new Point(lane.X + 4, top), 9.5, Paint.TextDimBrush, TextAlign.Left);
            TextCache.Draw(ctx, $"{low:0.#} V".Replace('-', '−'), new Point(lane.X + 4, bottom), 9.5, Paint.TextDimBrush, TextAlign.Left);
        }

        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(At(line[0].Time, line[0].Value), false);
            foreach (var (time, value) in line.Skip(1)) g.LineTo(At(time, value));
            g.EndFigure(false);
        }
        using (ctx.PushClip(lane)) ctx.DrawGeometry(null, Paint.ChannelPen(probe.Channel), geometry);
    }

    /// <summary>A line under the pointer, with the time there and every channel's value.</summary>
    private void DrawCursor(DrawingContext ctx, Rect plot, double from, double to, double zero)
    {
        if (dragging || pointer is not { } p || !plot.Contains(p)) return;
        double time = from + (p.X - plot.X) / plot.Width * (to - from);
        ctx.DrawLine(CursorPen, new Point(p.X, plot.Top), new Point(p.X, plot.Bottom));
        Tag(FormatTime(time - zero), plot.Bottom + 10);
        for (int i = 0; i < Probes.Count; i++)
            if (Simulator.TraceOf(Probes[i]).At(time) is { } value)
                Tag(Probes[i].IsElectrical ? Units.Format(value, "V") : value >= 0.5 ? "1" : "0", Lane(i).Center.Y);

        void Tag(string text, double y)
        {
            var ft = TextCache.Get(text, 11, Paint.TextBrush, FontWeight.Medium);
            double x = p.X + 8 + ft.Width + 12 > plot.Right ? p.X - 8 - ft.Width - 12 : p.X + 8;
            var box = new Rect(x, y - ft.Height / 2 - 2, ft.Width + 12, ft.Height + 4);
            ctx.DrawRectangle(Paint.TooltipFill, Paint.TooltipPen, box, 4, 4);
            ctx.DrawText(ft, new Point(box.X + 6, box.Y + 2));
        }
    }

    // ---- Pointer ----------------------------------------------------------------------------

    private void Changed()
    {
        SettingsChanged?.Invoke(this, EventArgs.Empty);
        RefreshLabels();
    }

    /// <summary>Shows the stretch ending at a time, or follows the present again once that is reached.</summary>
    private void ScrollTo(double end) =>
        Settings.End = end >= Simulator.Time ? null : Math.Max(end, Math.Min(Simulator.Time, Settings.SecondsPerDivision * Divisions));

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || Probes.Count == 0) return;
        var p = e.GetPosition(this);
        e.Handled = true;
        for (int i = 0; i < Probes.Count; i++)
        {
            if (p.X >= LabelWidth || !Lane(i).Contains(p)) continue;
            if (RemoveButton(i).Contains(p)) RemoveRequested?.Invoke(this, Probes[i]);
            else ProbeClicked?.Invoke(this, Probes[i]);
            return;
        }
        if (!Plot.Contains(p)) return;
        dragging = true;
        dragFrom = p;
        dragStart = Window().To;
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        pointer = p;
        if (dragging && Math.Abs(p.X - dragFrom.X) > 3)
        {
            ScrollTo(dragStart - (p.X - dragFrom.X) / Plot.Width * Settings.SecondsPerDivision * Divisions);
            Changed();
        }
        Cursor = p.X < LabelWidth && Probes.Count > 0 ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        dragging = false;
        e.Pointer.Capture(null);
        InvalidateVisual();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        dragging = false;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        pointer = null;
        InvalidateVisual();
    }

    /// <summary>The wheel changes the time scale; while looking back, around the pointer.</summary>
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        e.Handled = true;
        int step = Math.Sign(e.Delta.Y);
        int index = Array.IndexOf(ScopeSettings.TimeScales, Settings.SecondsPerDivision) - step;
        if (step == 0 || index < 0 || index >= ScopeSettings.TimeScales.Length) return;
        double before = Settings.SecondsPerDivision, after = ScopeSettings.TimeScales[index];
        double right = 1 - Math.Clamp((e.GetPosition(this).X - Plot.X) / Plot.Width, 0, 1);
        Settings.SecondsPerDivision = after;
        if (Settings.End is { } end) ScrollTo(end + (after - before) * Divisions * right);
        Changed();
    }
}
