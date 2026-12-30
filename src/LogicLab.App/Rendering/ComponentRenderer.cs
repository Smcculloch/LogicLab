using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using LogicLab.Core.Components;
using LogicLab.Core.Electronics;
using LogicLab.Core.Model;

namespace LogicLab.App.Rendering;

/// <param name="SupplyVoltage">The voltage drawn in full green on breadboard wires and terminals.</param>
public sealed record RenderSettings(bool ShowGateNames = true, bool ShowPinLabels = true, double SupplyVoltage = 5);

/// <summary>Draws components in their local frame. Shared by the workspace canvas and palette previews.</summary>
public static class ComponentRenderer
{
    private const double GateInputStart = 14;
    private const double BubbleRadius = 4.5;
    private const double ChipLeg = 10;

    private static readonly Dictionary<(GateKind, int), StreamGeometry> GateBodies = [];
    private static readonly Dictionary<Rect, StreamGeometry[]> SegmentCache = [];
    private static readonly Dictionary<Color, IBrush> SolidCache = [];
    private static readonly Dictionary<(Color, int), object> DerivedCache = [];

    private static readonly IBrush TrackOn = Paint.Vertical("#3BF59C", "#1FB56D");
    private static readonly IBrush TrackOff = Paint.Vertical("#0A0E14", "#141B26");
    private static readonly IPen TrackGlow = new ImmutablePen(new ImmutableSolidColorBrush(Paint.High, 0.3), 4);
    private static readonly IBrush KnobFill = Paint.Radial(Color.Parse("#FFFFFF"), Color.Parse("#AEB9C9"));
    private static readonly IBrush ButtonHalo = Paint.Radial(Color.FromArgb(140, 255, 91, 107), Colors.Transparent);
    private static readonly IBrush ButtonLit = Paint.Radial(Color.Parse("#FF8A95"), Color.Parse("#D22A3C"));
    private static readonly IBrush ButtonIdle = Paint.Radial(Color.Parse("#D24656"), Color.Parse("#7E1827"));
    private static readonly IBrush ButtonWell = new ImmutableSolidColorBrush(Color.Parse("#0C1017"));
    private static readonly IBrush Highlight = new ImmutableSolidColorBrush(Color.FromArgb(70, 255, 255, 255));
    private static readonly IPen ClockHighPen = new ImmutablePen(Paint.HighBrush, 1.8, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private static readonly IPen ClockLowPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#7FA0C8")), 1.8, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

    public static Matrix LocalTransform(Component c) => c.Rotation switch
    {
        1 => new Matrix(0, 1, -1, 0, c.X + c.Height, c.Y),
        2 => new Matrix(-1, 0, 0, -1, c.X + c.Width, c.Y + c.Height),
        3 => new Matrix(0, -1, 1, 0, c.X, c.Y + c.Width),
        _ => Matrix.CreateTranslation(c.X, c.Y),
    };

    public static void Draw(DrawingContext ctx, Component c, RenderSettings settings)
    {
        using (ctx.PushTransform(LocalTransform(c)))
        {
            bool flip = c.Rotation == 2;
            switch (c)
            {
                case Gate g: DrawGate(ctx, g, settings); break;
                case ToggleSwitch s: DrawSwitch(ctx, s); break;
                case PushButton b: DrawButton(ctx, b); break;
                case ClockSource k: DrawClock(ctx, k, flip); break;
                case Constant k: DrawConstant(ctx, k, flip); break;
                case DipSwitch d: DrawDip(ctx, d, flip); break;
                case Led l: DrawLed(ctx, l); break;
                case NumberDisplay n: DrawNumberDisplay(ctx, n, flip); break;
                case SevenSegmentDisplay s: DrawSevenSegment(ctx, s, settings); break;
                case Note n: DrawNote(ctx, n, flip); break;
                case Chip chip: DrawChip(ctx, chip, settings, flip); break;
                case Breadboard board: PhysicalRenderer.DrawBoard(ctx, board, flip); break;
                case ElectricalPart { IsPhysical: true } part: PhysicalRenderer.DrawPart(ctx, part, settings, flip); break;
                case ElectricalPart part: PartRenderer.Draw(ctx, part, settings, flip); break;
            }
            DrawPins(ctx, c);
            // Parts on a breadboard show their legs instead; off-board ones (the battery) keep their wire ends.
            if (c.Terminals.Count > 0 && c is not Breadboard && c is not ElectricalPart { IsPhysical: true, PlugsIn: true })
                PartRenderer.DrawTerminals(ctx, c, settings);
        }

        if (!string.IsNullOrWhiteSpace(c.Label) && c is ElectricalPart { IsPhysical: true, PlugsIn: true })
        {
            // A small dark tag above the part, readable on the cream board. A knob's tag also says how far it is turned.
            string text = c is Potentiometer pot ? $"{c.Label} {pot.Position}%" : c.Label;
            var size = TextCache.Get(text, 6.5, Paint.TextBrush, FontWeight.SemiBold);
            var center = new Point(c.Bounds.Center.X, c.Bounds.Y - 5);
            ctx.DrawRectangle(Paint.BackgroundBrush, null, new Rect(center.X - size.Width / 2 - 3, center.Y - 4.5, size.Width + 6, 9), 2.5, 2.5);
            TextCache.Draw(ctx, text, center, 6.5, Paint.TextBrush, weight: FontWeight.SemiBold);
        }
        else if (!string.IsNullOrWhiteSpace(c.Label) && c is not Note)
        {
            var b = c.Bounds;
            // A breadboard part with a lead coming out of its top gets its label at the side, clear of the wire.
            if (c is ElectricalPart && !LabelGoesBelow(c) && c.Terminals.Any(t => t.WorldSide == PinSide.Top))
                TextCache.Draw(ctx, c.Label, new Point(b.Right + 6, b.Center.Y), 11.5, Paint.TextBrush, TextAlign.Left, FontWeight.SemiBold);
            else
                TextCache.Draw(ctx, c.Label, new Point(b.Center.X, LabelGoesBelow(c) ? b.Bottom + 14 : b.Y - 16), 11.5, Paint.TextBrush, weight: FontWeight.SemiBold);
        }
    }

    // ---- Pins ---------------------------------------------------------------------------------

    private static void DrawPins(DrawingContext ctx, Component c)
    {
        foreach (var pin in c.Pins)
        {
            if (pin.IsTerminal) continue;
            var p = new Point(pin.LocalX, pin.LocalY);
            double stub = StubLength(c, pin);
            if (stub > 0)
            {
                var dir = pin.Side.Outward();
                var end = new Point(p.X - dir.X * stub, p.Y - dir.Y * stub);
                ctx.DrawLine(pin.Value ? Paint.StubHighPen : Paint.StubLowPen, p, end);
            }
            ctx.DrawEllipse(pin.Value ? Paint.HighBrush : Paint.PinLowFill, pin.Value ? Paint.PinHighPen : Paint.PinLowPen, p, 3.2, 3.2);
        }
    }

    /// <summary>With its inputs along the top, a display's wires would run through a label there, and so would the wire to the gate of a transistor's picture.</summary>
    internal static bool LabelGoesBelow(Component c) => c is Mosfet { ShowsInside: true }
        || c is NumberDisplay { Inputs: [var first, ..] } && first.WorldSide == PinSide.Top;

    private static double StubLength(Component c, Pin pin) => c switch
    {
        Gate g when pin.Kind == PinKind.Input => GateInputStubEnd(g, pin.LocalY),
        Gate g => g.Width - GateBodyEnd(g),
        ToggleSwitch or ClockSource => 14,
        PushButton => 12,
        Constant => 12,
        DipSwitch => 14,
        Led => 13,
        SevenSegmentDisplay or NumberDisplay => 10,
        Chip => ChipLeg,
        _ => 0,
    };

    // ---- Gates --------------------------------------------------------------------------------

    private static (double X0, double X1) GateBodySpan(Gate g)
    {
        if (g.IsUnary) return (12, g.IsInverted ? 42 : 48);
        double x0 = GateInputStart + (g.Kind is GateKind.Xor or GateKind.Xnor ? 6 : 0);
        return (x0, g.IsInverted ? 58 : 66);
    }

    private static double GateBodyEnd(Gate g)
    {
        var (_, x1) = GateBodySpan(g);
        return g.IsInverted ? x1 + 2 * BubbleRadius : x1;
    }

    private static double OrBackDepth(Gate g) => 10;

    /// <summary>Distance from the pin to where the input stub meets the gate body (the curved back of OR/XOR).</summary>
    private static double GateInputStubEnd(Gate g, double y)
    {
        if (g.IsUnary) return 12;
        if (g.Kind is GateKind.And or GateKind.Nand) return GateInputStart;
        const double m = 2;
        double t = Math.Clamp((y - m) / (g.Height - 2 * m), 0, 1);
        return GateInputStart + 4 * OrBackDepth(g) * t * (1 - t);
    }

    private static StreamGeometry GateBody(Gate g)
    {
        var key = (g.Kind, g.InputCount);
        if (GateBodies.TryGetValue(key, out var cached)) return cached;

        const double m = 2;
        double h = g.Height;
        var (x0, x1) = GateBodySpan(g);
        double w = x1 - x0;
        var geo = new StreamGeometry();
        using (var sc = geo.Open())
        {
            switch (g.Kind)
            {
                case GateKind.Buffer or GateKind.Not:
                    sc.BeginFigure(new Point(x0, h / 2 - 16), true);
                    sc.LineTo(new Point(x1, h / 2));
                    sc.LineTo(new Point(x0, h / 2 + 16));
                    break;
                case GateKind.And or GateKind.Nand:
                    double ry = (h - 2 * m) / 2;
                    double rx = Math.Min(ry, w * 0.62);
                    double xa = x1 - rx;
                    sc.BeginFigure(new Point(x0, m), true);
                    sc.LineTo(new Point(xa, m));
                    sc.ArcTo(new Point(x1, h / 2), new Size(rx, ry), 0, false, SweepDirection.Clockwise);
                    sc.ArcTo(new Point(xa, h - m), new Size(rx, ry), 0, false, SweepDirection.Clockwise);
                    sc.LineTo(new Point(x0, h - m));
                    break;
                default: // OR family
                    double d = OrBackDepth(g);
                    sc.BeginFigure(new Point(x0, m), true);
                    sc.CubicBezierTo(new Point(x0 + 0.55 * w, m), new Point(x1 - 0.18 * w, h * 0.22), new Point(x1, h / 2));
                    sc.CubicBezierTo(new Point(x1 - 0.18 * w, h * 0.78), new Point(x0 + 0.55 * w, h - m), new Point(x0, h - m));
                    sc.QuadraticBezierTo(new Point(x0 + 2 * d, h / 2), new Point(x0, m));
                    break;
            }
            sc.EndFigure(true);
        }
        GateBodies[key] = geo;
        return geo;
    }

    private static void DrawGate(DrawingContext ctx, Gate g, RenderSettings settings)
    {
        var (x0, x1) = GateBodySpan(g);
        double h = g.Height;

        ctx.DrawGeometry(Paint.GateFill, Paint.OutlinePen, GateBody(g));

        if (g.Kind is GateKind.Xor or GateKind.Xnor)
        {
            var back = new StreamGeometry();
            using (var sc = back.Open())
            {
                sc.BeginFigure(new Point(GateInputStart, 2), false);
                sc.QuadraticBezierTo(new Point(GateInputStart + 2 * OrBackDepth(g), h / 2), new Point(GateInputStart, h - 2));
                sc.EndFigure(false);
            }
            ctx.DrawGeometry(null, Paint.OutlinePen, back);
        }

        if (g.IsInverted)
        {
            bool high = g.Outputs[0].Value;
            ctx.DrawEllipse(high ? Paint.HighBrush : Paint.GateFill, Paint.OutlinePen, new Point(x1 + BubbleRadius, h / 2), BubbleRadius, BubbleRadius);
        }

        if (settings.ShowGateNames && !g.IsUnary)
        {
            // OR-family bodies have a curved back that bulges into the middle, so centre their text further right.
            double cx = g.Kind is GateKind.And or GateKind.Nand ? (x0 + x1) / 2 - 2 : (x0 + x1) / 2 + 4;
            string name = g.Kind.ToString().ToUpperInvariant();
            TextCache.Draw(ctx, name, new Point(cx, h / 2), name.Length > 3 ? 7.5 : 8.5, Paint.TextDimBrush,
                weight: FontWeight.SemiBold, flip: g.Rotation == 2);
        }
    }

    // ---- Inputs -------------------------------------------------------------------------------

    private static void DrawPlate(DrawingContext ctx, Rect rect) =>
        ctx.DrawRectangle(Paint.PlateFill, Paint.ThinOutlinePen, rect, 6, 6, Paint.ComponentShadow);

    private static void DrawSwitch(DrawingContext ctx, ToggleSwitch s)
    {
        DrawPlate(ctx, new Rect(2, 4, 44, 32));
        var track = new Rect(9, 13, 30, 14);
        ctx.DrawRectangle(s.IsOn ? TrackOn : TrackOff, Paint.ThinOutlinePen, track, 7, 7);
        if (s.IsOn)
            ctx.DrawRectangle(null, TrackGlow, track.Inflate(1.5), 8.5, 8.5);
        var knob = new Point(s.IsOn ? 32 : 16, 20);
        ctx.DrawEllipse(KnobFill, Paint.ThinOutlinePen, knob, 5.5, 5.5);
    }

    private static void DrawButton(DrawingContext ctx, PushButton b)
    {
        DrawPlate(ctx, new Rect(2, 2, 36, 36));
        var center = new Point(20, b.IsPressed ? 21 : 20);
        if (b.IsPressed)
        {
            ctx.DrawEllipse(ButtonHalo, null, center, 19, 19);
            ctx.DrawEllipse(ButtonLit, Paint.ThinOutlinePen, center, 11, 11);
        }
        else
        {
            ctx.DrawEllipse(ButtonWell, null, new Point(20, 21.5), 12, 12);
            ctx.DrawEllipse(ButtonIdle, Paint.ThinOutlinePen, center, 11.5, 11.5);
            ctx.DrawEllipse(Highlight, null, new Point(16.5, 16), 4, 2.5);
        }
    }

    private static StreamGeometry? clockWave;

    /// <summary>Drops cached geometry; it belongs to the current rendering platform instance.</summary>
    public static void ResetCaches()
    {
        GateBodies.Clear();
        SegmentCache.Clear();
        clockWave = null;
        TextCache.Clear();
    }

    private static StreamGeometry BuildClockWave()
    {
        double[] xs = [8, 14, 14, 22, 22, 30, 30, 38, 38, 41];
        double[] ys = [23, 23, 11, 11, 23, 23, 11, 11, 23, 23];
        var wave = new StreamGeometry();
        using var sc = wave.Open();
        sc.BeginFigure(new Point(xs[0], ys[0]), false);
        for (int i = 1; i < xs.Length; i++) sc.LineTo(new Point(xs[i], ys[i]));
        sc.EndFigure(false);
        return wave;
    }

    private static void DrawClock(DrawingContext ctx, ClockSource k, bool flip)
    {
        DrawPlate(ctx, new Rect(2, 2, 44, 36));
        ctx.DrawGeometry(null, k.State ? ClockHighPen : ClockLowPen, clockWave ??= BuildClockWave());
        string freq = k.Frequency >= 1 ? $"{k.Frequency:0.##} Hz" : $"{k.Frequency:0.###} Hz";
        TextCache.Draw(ctx, freq, new Point(24, 31), 7.5, Paint.TextDimBrush, flip: flip);
    }

    private static void DrawConstant(DrawingContext ctx, Constant k, bool flip)
    {
        DrawPlate(ctx, new Rect(4, 7, 24, 26));
        TextCache.Draw(ctx, k.Value ? "1" : "0", new Point(16, 20), 15, k.Value ? Paint.HighBrush : Paint.TextDimBrush,
            weight: FontWeight.Bold, mono: true, flip: flip);
    }

    private static void DrawDip(DrawingContext ctx, DipSwitch d, bool flip)
    {
        DrawPlate(ctx, new Rect(2, 2, 54, d.Height - 4));
        string hex = d.Value.ToString(d.Bits > 4 ? "X2" : "X1");
        TextCache.Draw(ctx, $"0x{hex}", new Point(29, 13), 10, Paint.AccentBrush, weight: FontWeight.SemiBold, mono: true, flip: flip);
        for (int i = 0; i < d.Bits; i++)
        {
            double y = DipSwitch.RowOffset(i);
            bool on = ((d.Value >> i) & 1) != 0;
            var track = new Rect(9, y - 6, 24, 12);
            ctx.DrawRectangle(on ? TrackOn : TrackOff, Paint.ThinOutlinePen, track, 6, 6);
            ctx.DrawEllipse(KnobFill, null, new Point(on ? 27 : 15, y), 4.3, 4.3);
            TextCache.Draw(ctx, i.ToString(), new Point(45, y), 8.5, Paint.TextDimBrush, mono: true, flip: flip);
        }
    }

    // ---- Outputs ------------------------------------------------------------------------------

    private static void DrawLed(DrawingContext ctx, Led l)
    {
        var color = Paint.LedColor(l.Color);
        var center = new Point(26, 20);
        if (l.IsLit)
        {
            ctx.DrawEllipse(Derived(color, 0, c => Paint.Radial(Paint.WithAlpha(c, 0.6), Paint.WithAlpha(c, 0))), null, center, 21, 21);
            ctx.DrawEllipse(Derived(color, 1, c => Paint.Radial(Paint.Mix(c, Colors.White, 0.65), c)), Paint.ThinOutlinePen, center, 11, 11);
        }
        else
        {
            ctx.DrawEllipse(Derived(color, 2, c => Paint.Radial(Paint.Mix(c, Colors.Black, 0.62), Paint.Mix(c, Colors.Black, 0.85))), Paint.ThinOutlinePen, center, 11, 11);
        }
        ctx.DrawEllipse(Solid(Color.FromArgb(l.IsLit ? (byte)140 : (byte)50, 255, 255, 255)), null, new Point(22.5, 16), 3.5, 2.2);
    }

    private static void DrawDisplayPanel(DrawingContext ctx, Component c) =>
        ctx.DrawRectangle(Paint.DisplayFill, Paint.ThinOutlinePen, new Rect(10, 0, c.Width - 10, c.Height), 6, 6, Paint.ComponentShadow);

    private static void DrawNumberDisplay(DrawingContext ctx, NumberDisplay n, bool flip)
    {
        var panel = n.Panel;
        ctx.DrawRectangle(Paint.DisplayFill, Paint.ThinOutlinePen, new Rect(panel.X, panel.Y, panel.Width, panel.Height), 6, 6, Paint.ComponentShadow);
        var color = Paint.LedColor(n.Color);
        string badge = n.Base switch
        {
            NumberDisplay.Hexadecimal => "HEX",
            NumberDisplay.Binary => "BIN",
            _ => n.Signed ? "DEC ±" : "DEC",
        };
        // Out of the way of the pin numbers.
        double badgeY = n.InputSide == PinSide.Top ? panel.Bottom - 10 : 11;
        TextCache.Draw(ctx, badge, new Point(panel.Right - 8, badgeY), 8, Paint.TextDimBrush, TextAlign.Right, FontWeight.SemiBold, flip: flip);

        string text = n.Text;
        double dw = n.DigitWidth, dh = n.DigitHeight;
        var (x, y) = (n.DigitOrigin.X, n.DigitOrigin.Y);
        // Rotated upside down, draw the digits in reverse so the number still reads left to right.
        for (int i = 0; i < text.Length; i++)
        {
            char c = flip ? text[text.Length - 1 - i] : text[i];
            var box = new Rect(x + i * (dw + NumberDisplay.DigitGap), y, dw, dh);
            if (flip)
            {
                using (ctx.PushTransform(Matrix.CreateTranslation(-box.Center.X, -box.Center.Y) * Matrix.CreateRotation(Math.PI) * Matrix.CreateTranslation(box.Center.X, box.Center.Y)))
                    DrawDigit(ctx, box, GlyphPattern(c), color);
            }
            else
            {
                DrawDigit(ctx, box, GlyphPattern(c), color);
            }
        }
        var inward = n.InputSide.Outward();
        for (int i = 0; i < n.Inputs.Count; i++)
        {
            // Text is placed by its left edge, or its right one, so a number has the same distance to its pin on both sides.
            var at = new Point(n.Inputs[i].LocalX - 16 * inward.X, n.Inputs[i].LocalY - 17 * inward.Y);
            var align = n.InputSide switch { PinSide.Left => TextAlign.Left, PinSide.Right => TextAlign.Right, _ => TextAlign.Center };
            TextCache.Draw(ctx, i.ToString(), at, 7, Paint.TextDimBrush, align, mono: true, flip: flip);
        }
    }

    /// <summary>Seven-segment pattern for a hex digit, a minus sign or a blank.</summary>
    internal static int GlyphPattern(char c) => c switch
    {
        >= '0' and <= '9' => SevenSegmentDisplay.DigitPatterns[c - '0'],
        >= 'A' and <= 'F' => SevenSegmentDisplay.DigitPatterns[c - 'A' + 10],
        '-' => 0x40,
        _ => 0,
    };

    private static void DrawSevenSegment(DrawingContext ctx, SevenSegmentDisplay s, RenderSettings settings)
    {
        DrawDisplayPanel(ctx, s);
        var color = Paint.LedColor(s.Color);
        int segments = s.Segments;
        DrawDigit(ctx, new Rect(32, 24, 34, 104), segments & 0x7F, color);
        bool dp = (segments & 0x80) != 0;
        var dot = new Point(71, 128);
        if (dp) ctx.DrawEllipse(Solid(Paint.WithAlpha(color, 0.35)), null, dot, 7, 7);
        ctx.DrawEllipse(Solid(dp ? color : Paint.WithAlpha(color, 0.09)), null, dot, 3.6, 3.6);
        if (settings.ShowPinLabels)
            for (int i = 0; i < s.Inputs.Count; i++)
                TextCache.Draw(ctx, SevenSegmentDisplay.SegmentNames[i], new Point(15, s.Inputs[i].LocalY), 7.5, Paint.TextDimBrush, TextAlign.Left, mono: true);
    }

    private static void DrawDigit(DrawingContext ctx, Rect box, int pattern, Color color)
    {
        var segments = SegmentGeometries(box);
        var off = Solid(Paint.WithAlpha(color, 0.08));
        var on = Solid(color);
        var glow = Derived(color, 3, c => (IPen)new ImmutablePen(new ImmutableSolidColorBrush(c, 0.35), 4, lineJoin: PenLineJoin.Round));
        for (int i = 0; i < 7; i++)
        {
            bool lit = ((pattern >> i) & 1) != 0;
            if (lit) ctx.DrawGeometry(null, glow, segments[i]);
            ctx.DrawGeometry(lit ? on : off, null, segments[i]);
        }
    }

    /// <summary>Slanted hexagonal segments a-g filling <paramref name="box"/>.</summary>
    internal static StreamGeometry[] SegmentGeometries(Rect box)
    {
        if (SegmentCache.TryGetValue(box, out var cached)) return cached;
        double t = Math.Max(4, box.Width * 0.19);
        double l = box.Left + t / 2, r = box.Right - t / 2;
        double top = box.Top + t / 2, mid = box.Center.Y, bot = box.Bottom - t / 2;
        const double gap = 1.2;
        double slant = 0.1;
        Point Skew(double x, double y) => new(x + (mid - y) * slant, y);

        StreamGeometry Horizontal(double y) => Poly(
            Skew(l + gap, y), Skew(l + gap + t / 2, y - t / 2), Skew(r - gap - t / 2, y - t / 2),
            Skew(r - gap, y), Skew(r - gap - t / 2, y + t / 2), Skew(l + gap + t / 2, y + t / 2));

        StreamGeometry Vertical(double x, double y0, double y1) => Poly(
            Skew(x, y0 + gap), Skew(x + t / 2, y0 + gap + t / 2), Skew(x + t / 2, y1 - gap - t / 2),
            Skew(x, y1 - gap), Skew(x - t / 2, y1 - gap - t / 2), Skew(x - t / 2, y0 + gap + t / 2));

        var result = new[]
        {
            Horizontal(top),            // a
            Vertical(r, top, mid),      // b
            Vertical(r, mid, bot),      // c
            Horizontal(bot),            // d
            Vertical(l, mid, bot),      // e
            Vertical(l, top, mid),      // f
            Horizontal(mid),            // g
        };
        SegmentCache[box] = result;
        return result;
    }

    private static StreamGeometry Poly(params Point[] points)
    {
        var geo = new StreamGeometry();
        using var sc = geo.Open();
        sc.BeginFigure(points[0], true);
        for (int i = 1; i < points.Length; i++) sc.LineTo(points[i]);
        sc.EndFigure(true);
        return geo;
    }

    // ---- Annotation ---------------------------------------------------------------------------

    private static readonly IBrush NoteFill = new ImmutableSolidColorBrush(Color.Parse("#FFD166"), 0.07);
    private static readonly IPen NotePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#FFD166"), 0.35), 1, new ImmutableDashStyle([4, 3], 0));
    private static readonly IBrush NoteText = new ImmutableSolidColorBrush(Color.Parse("#F3E2AE"));

    private static void DrawNote(DrawingContext ctx, Note n, bool flip)
    {
        ctx.DrawRectangle(NoteFill, NotePen, new Rect(0, 0, n.Width, n.Height), 6, 6);
        using (flip ? ctx.PushTransform(new Matrix(-1, 0, 0, -1, n.Width, n.Height)) : default(DrawingContext.PushedState?))
        {
            double lineHeight = n.FontSize * 1.35;
            var lines = n.Lines;
            for (int i = 0; i < lines.Count; i++)
                TextCache.Draw(ctx, lines[i], new Point(10, 7 + lineHeight * (i + 0.5)), n.FontSize, NoteText, TextAlign.Left);
        }
    }

    // ---- Chips --------------------------------------------------------------------------------

    private static void DrawChip(DrawingContext ctx, Chip chip, RenderSettings settings, bool flip)
    {
        double w = chip.Width, h = chip.Height;
        var body = new Rect(ChipLeg, 0, w - 2 * ChipLeg, h);
        var category = Paint.CategoryColor(ComponentRegistry.Describe(chip)?.Category ?? ComponentRegistry.CategoryMyChips);

        ctx.DrawRectangle(Paint.ChipFill, null, body, 6, 6, Paint.ComponentShadow);
        using (ctx.PushClip(new RoundedRect(body, 6)))
        {
            var header = new Rect(body.X, 0, body.Width, Chip.HeaderHeight - 4);
            ctx.DrawRectangle(Derived(category, 4, c => Paint.Vertical(Paint.WithAlpha(c, 0.42), Paint.WithAlpha(c, 0.12))), null, header);
            ctx.DrawRectangle(Solid(category), null, new Rect(body.X, 0, body.Width, 3));
        }
        ctx.DrawRectangle(null, Derived(category, 5, c => (IPen)new ImmutablePen(new ImmutableSolidColorBrush(Paint.Mix(c, Color.Parse("#6D7F9C"), 0.55)), 1.2)), body, 6, 6);

        TextCache.Draw(ctx, chip.Title, new Point(w / 2, 14), 10.5, Paint.TextBrush, weight: FontWeight.Bold, flip: flip);

        if (settings.ShowPinLabels)
        {
            foreach (var pin in chip.Inputs)
            {
                double x = ChipLeg + 6;
                if (pin.IsClock)
                {
                    var tri = Poly(new Point(ChipLeg, pin.LocalY - 5), new Point(ChipLeg + 7, pin.LocalY), new Point(ChipLeg, pin.LocalY + 5));
                    ctx.DrawGeometry(null, Paint.OutlinePen, tri);
                    x += 5;
                }
                TextCache.Draw(ctx, pin.Name, new Point(x, pin.LocalY), 9.5, pin.Value ? Paint.HighBrush : Paint.TextDimBrush, TextAlign.Left, flip: flip);
            }
            foreach (var pin in chip.Outputs)
                TextCache.Draw(ctx, pin.Name, new Point(w - ChipLeg - 6, pin.LocalY), 9.5, pin.Value ? Paint.HighBrush : Paint.TextDimBrush, TextAlign.Right, flip: flip);
        }

        DrawChipContents(ctx, chip, category, flip);
    }

    /// <summary>Live readouts inside chips that hold a value.</summary>
    private static void DrawChipContents(DrawingContext ctx, Chip chip, Color category, bool flip)
    {
        double cx = chip.Width / 2;
        double cy = (Chip.HeaderHeight + chip.Height) / 2 + 2;
        switch (chip)
        {
            case WordStorageChip word:
            {
                var readout = new Rect(cx - 22, cy - 18, 44, 36);
                ctx.DrawRectangle(Paint.DisplayFill, Paint.ThinOutlinePen, readout, 4, 4);
                string bits = Convert.ToString(word.Value & 0xF, 2).PadLeft(4, '0');
                TextCache.Draw(ctx, bits, new Point(cx, cy - 6), 10, Paint.AccentBrush, weight: FontWeight.SemiBold, mono: true, flip: flip);
                TextCache.Draw(ctx, $"0x{word.Value:X1}", new Point(cx, cy + 8), 9, Paint.TextDimBrush, mono: true, flip: flip);
                break;
            }
            case Alu4 alu:
            {
                var readout = new Rect(cx - 24, cy - 11, 48, 22);
                ctx.DrawRectangle(Paint.DisplayFill, Paint.ThinOutlinePen, readout, 4, 4);
                TextCache.Draw(ctx, Alu4.OperationNames[alu.Operation], new Point(cx, cy), 10, Solid(category), weight: FontWeight.Bold, mono: true, flip: flip);
                break;
            }
            case IByteMemory bytes:
            {
                // The bytes around the one the address pins point at.
                const int rows = 7;
                const double line = 17;
                int address = bytes.Address, first = Math.Clamp(address - rows / 2, 0, bytes.Memory.Count - rows);
                var readout = new Rect(cx - 31, cy - rows * line / 2 - 4, 62, rows * line + 8);
                ctx.DrawRectangle(Paint.DisplayFill, Paint.ThinOutlinePen, readout, 4, 4);
                for (int i = 0; i < rows; i++)
                {
                    bool current = first + i == address;
                    double y = readout.Y + 4 + (i + 0.5) * line;
                    if (current) ctx.DrawRectangle(Solid(Paint.WithAlpha(category, 0.35)), null, new Rect(readout.X + 3, y - line / 2 + 1, readout.Width - 6, line - 2), 3, 3);
                    TextCache.Draw(ctx, (first + i).ToString("X2"), new Point(cx - 15, y), 9.5, Paint.TextDimBrush, mono: true, flip: flip);
                    TextCache.Draw(ctx, bytes.Memory[first + i].ToString("X2"), new Point(cx + 13, y), 9.5, current ? Paint.AccentBrush : Paint.TextBrush, mono: true, flip: flip);
                }
                break;
            }
            case Ram16x4 ram:
            {
                const double cell = 17;
                int address = 0;
                for (int i = 0; i < 4; i++) if (ram.Inputs[i].Value) address |= 1 << i;
                double x0 = cx - cell * 2, y0 = cy - cell * 2;
                ctx.DrawRectangle(Paint.DisplayFill, Paint.ThinOutlinePen, new Rect(x0 - 4, y0 - 4, cell * 4 + 8, cell * 4 + 8), 4, 4);
                for (int i = 0; i < 16; i++)
                {
                    var r = new Rect(x0 + (i % 4) * cell, y0 + (i / 4) * cell, cell, cell);
                    bool current = i == address;
                    if (current) ctx.DrawRectangle(Solid(Paint.WithAlpha(category, 0.35)), null, r.Deflate(1), 3, 3);
                    TextCache.Draw(ctx, ram.Memory[i].ToString("X1"), r.Center, 9.5,
                        current ? Paint.AccentBrush : ram.Memory[i] == 0 ? Paint.TextDimBrush : Paint.TextBrush, mono: true, flip: flip);
                }
                break;
            }
        }
    }

    /// <summary>Memoises a brush or pen derived from a colour; <paramref name="kind"/> distinguishes recipes.</summary>
    private static T Derived<T>(Color color, int kind, Func<Color, T> make) where T : class
    {
        if (DerivedCache.TryGetValue((color, kind), out var existing)) return (T)existing;
        var created = make(color);
        DerivedCache[(color, kind)] = created;
        return created;
    }

    private static IBrush Solid(Color color)
    {
        if (!SolidCache.TryGetValue(color, out var brush))
        {
            if (SolidCache.Count > 512) SolidCache.Clear();
            SolidCache[color] = brush = new ImmutableSolidColorBrush(color);
        }
        return brush;
    }
}
