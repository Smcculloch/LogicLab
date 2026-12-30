using Avalonia;
using Avalonia.Media;
using LogicLab.Core.Electronics;
using LogicLab.Core.Model;

namespace LogicLab.App.Rendering;

/// <summary>
/// Draws the <see cref="Multimeter"/> as it looks in the hand: everything where it is on a UNI-T UT33A, so that what is pressed and
/// plugged in here is found again on the real one.
/// </summary>
internal static class MultimeterRenderer
{
    private static readonly StreamGeometry Case = Shape(
        [(20, 3), (100, 0), (180, 3), (193, 12), (194, 105), (187, 160), (191, 235), (183, 316), (172, 330), (100, 341), (28, 330), (17, 316), (9, 235), (13, 160), (6, 105), (7, 12)]);

    private static readonly StreamGeometry Panel = Shape(
        [(30, 24), (100, 20), (170, 24), (175, 30), (177, 100), (172, 200), (160, 262), (143, 296), (122, 309), (78, 309), (57, 296), (40, 262), (28, 200), (23, 100), (25, 30)]);

    public static void Draw(DrawingContext ctx, Multimeter m, bool flip)
    {
        using (ctx.PushTransform(Matrix.CreateTranslation(2, 4))) ctx.DrawGeometry(Paint.MeterShadow, null, Case);
        ctx.DrawGeometry(Paint.MeterRed, Paint.MeterEdgePen, Case);
        ctx.DrawGeometry(Paint.MeterPanel, Paint.ThinOutlinePen, Panel);
        DrawDisplay(ctx, m, flip);
        DrawButtons(ctx, m, flip);
        DrawDial(ctx, m, flip);
        DrawSockets(ctx, m, flip);
    }

    // ---- Display --------------------------------------------------------------------------------

    private static void DrawDisplay(DrawingContext ctx, Multimeter m, bool flip)
    {
        var glass = new Rect(36, 40, 128, 42);
        TextCache.Draw(ctx, "UT33A", new Point(glass.Right, 32), 7, Paint.MeterPrint, TextAlign.Right, FontWeight.SemiBold, flip: flip);
        ctx.DrawRectangle(Paint.MeterLcd, Paint.ThinOutlinePen, glass, 3, 3);
        var shown = m.Display;
        void Sign(string text, double x, double y, bool isOn, double size = 7.5, TextAlign align = TextAlign.Left)
        {
            if (isOn) TextCache.Draw(ctx, text, new Point(x, y), size, Paint.MeterLcdText, align, FontWeight.Bold, flip: flip);
        }
        Sign("AUTO", 40, 48, shown.IsAuto, 6.5);
        Sign("DC", 40, 58, shown.IsDc);
        Sign("AC", 40, 74, shown.IsAc);
        if (shown.Digits.StartsWith('-')) ctx.DrawRectangle(Paint.MeterLcdText, null, new Rect(41, 64.5, 9, 2.6));

        // Four digits, the last one always in the same place.
        double x = 124;
        string digits = shown.Digits.TrimStart('-');
        for (int i = digits.Length - 1; i >= 0; i--)
        {
            if (digits[i] == '.')
            {
                ctx.DrawEllipse(Paint.MeterLcdText, null, new Point(x + 17.4, 74.5), 1.6, 1.6);
                continue;
            }
            var segments = ComponentRenderer.SegmentGeometries(new Rect(x, 46, 15, 30));
            int pattern = digits[i] switch { 'L' => 0x38, 'O' => ComponentRenderer.GlyphPattern('0'), var c => ComponentRenderer.GlyphPattern(c) };
            for (int s = 0; s < 7; s++)
                if ((pattern >> s & 1) != 0) ctx.DrawGeometry(Paint.MeterLcdText, null, segments[s]);
            x -= 20.5;
        }

        Sign(shown.Unit, 160, 73, true, 9, TextAlign.Right);
        if (shown.IsDiode) DrawDiode(ctx, Paint.MeterLcdText, new Point(154, 50));
        if (shown.IsBeeper) DrawWaves(ctx, Paint.MeterLcdText, new Point(151, 50));
        if (!m.IsBeeping) return;
        // The beep, for those who read it.
        DrawWaves(ctx, Paint.WarningBrush, new Point(203, 60), 2.4);
        TextCache.Draw(ctx, "beep", new Point(207, 78), 9, Paint.WarningBrush, weight: FontWeight.SemiBold, flip: flip);
    }

    // ---- Front ----------------------------------------------------------------------------------

    private static void DrawButtons(DrawingContext ctx, Multimeter m, bool flip)
    {
        var select = new Rect(Multimeter.SelectButton.X, Multimeter.SelectButton.Y, Multimeter.SelectButton.Width, Multimeter.SelectButton.Height);
        ctx.DrawRectangle(Paint.MeterYellow, Paint.ThinOutlinePen, select.Deflate(1), 6, 6);
        TextCache.Draw(ctx, "SELECT", select.Center, 6.5, Paint.MeterLcdText, weight: FontWeight.Bold, flip: flip);

        // The socket for transistors, which LogicLab's meter has only to look right.
        var socket = new Rect(145, 93, 27, 18);
        ctx.DrawRectangle(Paint.MeterSocketBlue, Paint.ThinOutlinePen, socket, 6, 6);
        foreach (var (x, y) in new[] { (0, -5), (0, 5), (-6, 0), (6, 0), (0, 0) })
            ctx.DrawRectangle(Paint.MeterKnob, null, new Rect(socket.Center.X + x - 1.6, socket.Center.Y + y - 1.6, 3.2, 3.2));
    }

    private static void DrawDial(DrawingContext ctx, Multimeter m, bool flip)
    {
        var center = new Point(Multimeter.DialCenter.X, Multimeter.DialCenter.Y);
        foreach (var position in Enum.GetValues<MeterDial>())
        {
            bool here = position == m.Dial;
            Point At(double radius)
            {
                double angle = Multimeter.AngleOf(position) * Math.PI / 180;
                return new Point(center.X + radius * Math.Sin(angle), center.Y - radius * Math.Cos(angle));
            }
            var dot = At(Multimeter.DialRadius + 4);
            ctx.DrawEllipse(here ? Paint.AccentBrush : Paint.MeterPrint, null, dot, here ? 3 : 2, here ? 3 : 2);
            var label = At(Multimeter.DialRadius + 14);
            var ink = here ? Paint.AccentBrush : Paint.MeterPrint;
            void Text(string text, double dx = 0, double dy = 0, TextAlign align = TextAlign.Center) =>
                TextCache.Draw(ctx, text, new Point(label.X + dx, label.Y + dy), 8, ink, align, FontWeight.SemiBold, flip: flip);
            // What the yellow button changes to is printed in its colour, as on the meter.
            void Second(double x, double y) => TextCache.Draw(ctx, "≂", new Point(x, y), 9, Paint.MeterYellowPrint, TextAlign.Left, FontWeight.Bold, flip: flip);
            switch (position)
            {
                case MeterDial.Off: Text("OFF", 4, 0, TextAlign.Right); break;
                case MeterDial.DcVolts: Text("V⎓", 4, 0, TextAlign.Right); break;
                case MeterDial.AcVolts: Text("V~", 1, 1); break;
                case MeterDial.Ohms: Text("Ω"); break;
                case MeterDial.Diode:
                    DrawDiode(ctx, ink, new Point(label.X - 6, label.Y));
                    DrawWaves(ctx, Paint.MeterYellowPrint, new Point(label.X + 5, label.Y));
                    break;
                case MeterDial.MicroAmps:
                    Text("µA", -5, 0, TextAlign.Left);
                    Second(label.X + 8, label.Y);
                    break;
                case MeterDial.MilliAmps:
                    Text("mA", -4, 2, TextAlign.Left);
                    Second(label.X + 10, label.Y + 2);
                    break;
                case MeterDial.Amps:
                    Text("A", -4, 0, TextAlign.Left);
                    Second(label.X + 3, label.Y);
                    break;
                default: Text("hFE", -4, 0, TextAlign.Left); break;
            }
        }

        double r = Multimeter.DialRadius - 1;
        ctx.DrawEllipse(Paint.MeterKnob, Paint.MeterEdgePen, center, r, r);
        using (ctx.PushTransform(Matrix.CreateTranslation(-center.X, -center.Y) * Matrix.CreateRotation(Multimeter.AngleOf(m.Dial) * Math.PI / 180) * Matrix.CreateTranslation(center.X, center.Y)))
        {
            ctx.DrawRectangle(Paint.MeterGrip, Paint.ThinOutlinePen, new Rect(center.X - 12, center.Y - r + 1, 24, 2 * r - 2), 8, 8);
            ctx.DrawLine(Paint.MeterPointerPen, new Point(center.X, center.Y - r + 6), new Point(center.X, center.Y - r + 26));
        }
    }

    private static void DrawSockets(DrawingContext ctx, Multimeter m, bool flip)
    {
        void Small(string text, double x, double y, IBrush brush, double size = 5.2) =>
            TextCache.Draw(ctx, text, new Point(x, y), size, brush, weight: FontWeight.SemiBold, flip: flip);
        Small("UNFUSED", 52, 251, Paint.MeterYellowPrint);
        Small("MAX 10 s", 52, 257, Paint.MeterYellowPrint);
        Small("400 mA MAX", 100, 251, Paint.MeterYellowPrint);
        Small("FUSED", 100, 257, Paint.MeterYellowPrint);
        Small("10A", 52, 266, Paint.MeterPrint, 8);
        Small("VΩmA", 100, 266, Paint.MeterPrint, 8);
        Small("COM", 148, 266, Paint.MeterYellowPrint, 8);

        foreach (var pin in m.Terminals)
        {
            var at = new Point(pin.LocalX, 284);
            var end = new Point(pin.LocalX, pin.LocalY);
            ctx.DrawEllipse(Paint.MeterSocketRing, Paint.ThinOutlinePen, at, 11, 11);
            ctx.DrawEllipse(Paint.MeterRed, null, at, 8.5, 8.5);
            ctx.DrawEllipse(Paint.MeterSocketRing, null, at, 5, 5);
            if (!pin.IsConnected)
            {
                ctx.DrawLine(Paint.MeterEmptyPen, new Point(at.X, at.Y + 12), end);
                continue;
            }
            // The plug of a lead, in the colour of its wire.
            var color = Paint.JumperColor(pin.Wires.FirstOrDefault()?.Color ?? JumperColors.For(pin, pin));
            var ink = new SolidColorBrush(color);
            ctx.DrawLine(new Pen(Paint.ThinOutlinePen.Brush, 8, lineCap: PenLineCap.Round), at, new Point(at.X, at.Y + 24));
            ctx.DrawLine(new Pen(Paint.ThinOutlinePen.Brush, 4.4), at, end);
            ctx.DrawLine(new Pen(ink, 3), at, end);
            ctx.DrawLine(new Pen(ink, 7, lineCap: PenLineCap.Round), at, new Point(at.X, at.Y + 24));
            ctx.DrawEllipse(ink, Paint.ThinOutlinePen, at, 7.5, 7.5);
        }
    }

    // ---- Signs ----------------------------------------------------------------------------------

    private static void DrawDiode(DrawingContext ctx, IBrush ink, Point at)
    {
        var pen = new Pen(ink, 1.1);
        ctx.DrawLine(pen, new Point(at.X - 6, at.Y), new Point(at.X + 6, at.Y));
        ctx.DrawGeometry(ink, null, Shape([(at.X - 2.5, at.Y - 3), (at.X + 2.5, at.Y), (at.X - 2.5, at.Y + 3)]));
        ctx.DrawLine(pen, new Point(at.X + 2.8, at.Y - 3), new Point(at.X + 2.8, at.Y + 3));
    }

    private static void DrawWaves(DrawingContext ctx, IBrush ink, Point at, double scale = 1)
    {
        var pen = new Pen(ink, 1.1 * Math.Sqrt(scale));
        ctx.DrawEllipse(ink, null, at, 1.1 * scale, 1.1 * scale);
        for (int i = 1; i <= 3; i++)
        {
            double r = (1 + 1.8 * i) * scale;
            var arc = new StreamGeometry();
            using (var g = arc.Open())
            {
                g.BeginFigure(new Point(at.X + r * 0.7, at.Y - r * 0.7), false);
                g.ArcTo(new Point(at.X + r * 0.7, at.Y + r * 0.7), new Size(r, r), 0, false, SweepDirection.Clockwise);
                g.EndFigure(false);
            }
            ctx.DrawGeometry(null, pen, arc);
        }
    }

    private static StreamGeometry Shape((double X, double Y)[] points)
    {
        var shape = new StreamGeometry();
        using var g = shape.Open();
        g.BeginFigure(new Point(points[0].X, points[0].Y), true);
        foreach (var (x, y) in points.AsSpan(1)) g.LineTo(new Point(x, y));
        g.EndFigure(true);
        return shape;
    }
}
