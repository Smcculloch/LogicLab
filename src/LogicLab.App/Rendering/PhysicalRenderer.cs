using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using LogicLab.Core.Electronics;
using LogicLab.Core.Model;

namespace LogicLab.App.Rendering;

/// <summary>
/// Draws a breadboard project: the boards, and each part as it looks from above at real size (one hole, 0.1 inch,
/// is 10 units), with its legs in the holes. Everything is drawn in the part's local frame.
/// </summary>
internal static class PhysicalRenderer
{
    private const double HoleSize = 4.2;

    private static readonly Dictionary<BreadboardSize, StreamGeometry> HoleGeometry = [];
    private static readonly Dictionary<Color, IBrush> SolidCache = [];
    private static readonly Dictionary<(Color, double), IPen> PenCache = [];

    // ---- Breadboards ------------------------------------------------------------------------

    public static void DrawBoard(DrawingContext ctx, Breadboard board, bool flip)
    {
        var rect = new Rect(0, 0, board.Width, board.Height);
        ctx.DrawRectangle(Paint.BoardFill, Paint.BoardEdgePen, rect, 5, 5, Paint.ComponentShadow);

        var rows = board.Rows;
        var e = rows.First(r => r.Name == "E");
        var f = rows.First(r => r.Name == "F");
        ctx.DrawRectangle(Paint.BoardChannel, null, new Rect(6, e.Y + 7, board.Width - 12, f.Y - e.Y - 14), 2, 2);

        double left = board.ColumnX(1), right = board.ColumnX(board.Columns);
        foreach (var row in rows)
        {
            if (row.IsRail)
            {
                // The coloured line runs along the outer side of the outer rail and the inner side of the inner one.
                bool top = row.Y < e.Y;
                bool outer = row.Name is "W" or "Z";
                double offset = (top ? -1 : 1) * (outer ? 6 : -6);
                if (row.Polarity != 0)
                {
                    var pen = row.Polarity > 0 ? Paint.RailRedPen : Paint.RailBluePen;
                    ctx.DrawLine(pen, new Point(left - 4, row.Y + offset), new Point(right + 4, row.Y + offset));
                    string sign = row.Polarity > 0 ? "+" : "−";
                    var brush = (IBrush)(row.Polarity > 0 ? Paint.RailRedPen.Brush! : Paint.RailBluePen.Brush!);
                    TextCache.Draw(ctx, sign, new Point(8, row.Y), 8, brush, weight: FontWeight.Bold, flip: flip);
                    TextCache.Draw(ctx, sign, new Point(board.Width - 8, row.Y), 8, brush, weight: FontWeight.Bold, flip: flip);
                    continue;
                }
            }
            TextCache.Draw(ctx, row.Name, new Point(8, row.Y), 6.5, Paint.BoardText, weight: FontWeight.SemiBold, flip: flip);
            TextCache.Draw(ctx, row.Name, new Point(board.Width - 8, row.Y), 6.5, Paint.BoardText, weight: FontWeight.SemiBold, flip: flip);
        }

        // Column numbers beside rows A and J, every five columns as on a real board.
        double aY = rows.First(r => r.Name == "A").Y, jY = rows.First(r => r.Name == "J").Y;
        for (int c = 1; c <= board.Columns; c++)
        {
            if (c != 1 && c % 5 != 0) continue;
            string number = c.ToString(CultureInfo.InvariantCulture);
            TextCache.Draw(ctx, number, new Point(board.ColumnX(c), aY - Breadboard.Pitch), 5.5, Paint.BoardText, flip: flip);
            TextCache.Draw(ctx, number, new Point(board.ColumnX(c), jY + Breadboard.Pitch), 5.5, Paint.BoardText, flip: flip);
        }

        ctx.DrawGeometry(Paint.BoardHole, null, Holes(board));
    }

    /// <summary>All of a board's holes as one geometry (the same for every board of a size).</summary>
    private static StreamGeometry Holes(Breadboard board)
    {
        if (HoleGeometry.TryGetValue(board.Size, out var geo)) return geo;
        geo = new StreamGeometry();
        using (var sc = geo.Open())
        {
            foreach (var hole in board.Terminals)
            {
                double x = hole.LocalX - HoleSize / 2, y = hole.LocalY - HoleSize / 2;
                sc.BeginFigure(new Point(x, y), true);
                sc.LineTo(new Point(x + HoleSize, y));
                sc.LineTo(new Point(x + HoleSize, y + HoleSize));
                sc.LineTo(new Point(x, y + HoleSize));
                sc.EndFigure(true);
            }
        }
        return HoleGeometry[board.Size] = geo;
    }

    /// <summary>Outlines the holes joined to <paramref name="hole"/>, in world coordinates.</summary>
    public static void DrawStrip(DrawingContext ctx, Breadboard board, Pin hole)
    {
        var strip = board.StripOf(hole);
        if (strip.Count == 0) return;
        double l = double.MaxValue, t = double.MaxValue, r = double.MinValue, b = double.MinValue;
        foreach (var p in strip)
        {
            var w = p.WorldPosition;
            l = Math.Min(l, w.X);
            t = Math.Min(t, w.Y);
            r = Math.Max(r, w.X);
            b = Math.Max(b, w.Y);
        }
        var rect = new Rect(l - 4.5, t - 4.5, r - l + 9, b - t + 9);
        ctx.DrawRectangle(Paint.StripHighlight, Paint.StripHighlightPen, rect, 4, 4);
        var center = hole.WorldPosition;
        ctx.DrawEllipse(null, new Pen(Paint.AccentBrush, 1.4), new Point(center.X, center.Y), 4.2, 4.2);
    }

    // ---- Jumper wires -----------------------------------------------------------------------

    public static void DrawJumper(DrawingContext ctx, WirePath path, string? color, bool selected, bool hover)
    {
        var insulation = Paint.JumperColor(color ?? JumperColors.Default);
        var geometry = path.ToGeometry();
        if (selected) ctx.DrawGeometry(null, Paint.WireSelectedGlowPen, geometry);
        else if (hover) ctx.DrawGeometry(null, Paint.WireHoverPen, geometry);
        ctx.DrawGeometry(null, Pen(Paint.Mix(insulation, Colors.Black, 0.45), 4.2), geometry);
        ctx.DrawGeometry(null, Pen(insulation, 3), geometry);
        // A sheen along the top of the insulation.
        using (ctx.PushTransform(Matrix.CreateTranslation(0, -0.6)))
            ctx.DrawGeometry(null, Pen(Paint.WithAlpha(Colors.White, 0.28), 0.9), geometry);
        // Bare metal ends in the holes.
        ctx.DrawEllipse(Paint.LegTip, null, path.Points[0], 1.7, 1.7);
        ctx.DrawEllipse(Paint.LegTip, null, path.Points[^1], 1.7, 1.7);
    }

    /// <summary>
    /// Handles on a selected jumper: a dot on each bend (drag to move, double-click to remove), and a ring halfway
    /// along each stretch, where dragging adds a bend. The white dots at the ends can be plugged in elsewhere.
    /// </summary>
    public static void DrawBendHandles(DrawingContext ctx, IReadOnlyList<Point> points, double zoom)
    {
        double r = 3.6 / Math.Max(zoom, 0.5) + 1.2;
        var ring = new Pen(Paint.AccentBrush, 1.1);
        for (int i = 0; i + 1 < points.Count; i++)
        {
            var mid = new Point((points[i].X + points[i + 1].X) / 2, (points[i].Y + points[i + 1].Y) / 2);
            ctx.DrawEllipse(Paint.TooltipFill, ring, mid, r * 0.75, r * 0.75);
        }
        for (int i = 1; i + 1 < points.Count; i++)
            ctx.DrawEllipse(Paint.AccentBrush, new Pen(Brushes.White, 1), points[i], r, r);
        foreach (var end in new[] { points[0], points[^1] })
            ctx.DrawEllipse(Brushes.White, new Pen(Paint.AccentBrush, 1.6), end, r * 0.9, r * 0.9);
    }

    // ---- Parts ------------------------------------------------------------------------------

    public static void DrawPart(DrawingContext ctx, ElectricalPart part, RenderSettings settings, bool flip)
    {
        switch (part)
        {
            case Resistor r: DrawResistor(ctx, r); break;
            case Diode d: DrawDiode(ctx, d); break;
            case LightEmittingDiode l: DrawLed(ctx, l); break;
            case Capacitor c: DrawCapacitor(ctx, c); break;
            case Potentiometer p: DrawPot(ctx, p); break;
            case Crystal c: DrawCrystal(ctx, c, flip); break;
            case Transistor t: DrawTransistor(ctx, t, t.IsPnp ? "8550" : "8050", t.IsConducting, flip); break;
            case Mosfet m: DrawTransistor(ctx, m, m.IsPChannel ? "BS250" : "2N7000", m.IsOn, flip); break;
            case TactileButton b: DrawButton(ctx, b); break;
            case SlideSwitch s: DrawSlideSwitch(ctx, s, s.IsOn); break;
            case TwoWaySwitch s: DrawSlideSwitch(ctx, s, s.IsUp); break;
            case Lcd1602 lcd: LcdRenderer.DrawModule(ctx, lcd, flip); break;
            case DipPart chip: DrawDip(ctx, chip, flip); break;
            case Battery b: DrawBatteryHolder(ctx, b, flip); break;
            case Voltmeter m: DrawMultimeter(ctx, m, flip); break;
            default: PartRenderer.Draw(ctx, part, settings, flip); return;
        }
        if (part.Warning is not null) PartRenderer.DrawWarningBadge(ctx, part);
    }

    /// <summary>Bent leads from the body down into the holes, for parts lying flat on the board.</summary>
    private static void DrawLeads(DrawingContext ctx, ElectricalPart part)
    {
        var body = part.Body;
        foreach (var leg in part.Legs)
        {
            var p = new Point(leg.Local.X, leg.Local.Y);
            var near = new Point(Math.Clamp(p.X, body.X + 1, body.Right - 1), Math.Clamp(p.Y, body.Y + 1, body.Bottom - 1));
            ctx.DrawLine(Paint.LeadMetalPen, p, near);
        }
        DrawLegTips(ctx, part);
    }

    /// <summary>Where each leg goes into its hole.</summary>
    private static void DrawLegTips(DrawingContext ctx, ElectricalPart part)
    {
        foreach (var leg in part.Legs)
            ctx.DrawEllipse(Paint.LegTip, null, new Point(leg.Local.X, leg.Local.Y), 1.8, 1.8);
    }

    private static void DrawResistor(DrawingContext ctx, Resistor r)
    {
        DrawLeads(ctx, r);
        var body = ToRect(r.Body);
        ctx.DrawRectangle(Paint.ResistorBody, Paint.ThinOutlinePen, body, 3.5, 3.5);
        var bands = r.ColorBands;
        // Three bands bunched at one end, the tolerance band apart at the other, as on the real part.
        double[] at = [0.2, 0.34, 0.48, 0.8];
        using (ctx.PushClip(new RoundedRect(body, 3.5)))
            for (int i = 0; i < bands.Count && i < at.Length; i++)
                ctx.DrawRectangle(Solid(Paint.BandColor(bands[i])), null,
                    new Rect(body.X + body.Width * at[i] - 1.2, body.Y, 2.4, body.Height));
    }

    private static void DrawDiode(DrawingContext ctx, Diode d)
    {
        DrawLeads(ctx, d);
        var body = ToRect(d.Body);
        ctx.DrawRectangle(Paint.DarkBody, Paint.ThinOutlinePen, body, 2, 2);
        // The band marks the cathode, terminal 1 (the right-hand leg).
        ctx.DrawRectangle(Solid(Color.Parse("#C9CDD3")), null, new Rect(body.Right - body.Width * 0.25, body.Y, 2.2, body.Height));
    }

    private static void DrawLed(DrawingContext ctx, LightEmittingDiode l)
    {
        DrawLeads(ctx, l);
        var color = Paint.LedColor(l.Color);
        var body = l.Body;
        var center = new Point(body.Center.X, body.Center.Y);
        if (l.IsBurnt) color = BurnRenderer.Charred(color);
        double glow = Math.Clamp(l.Brightness, 0, 1);
        if (glow > 0.02)
            ctx.DrawEllipse(Paint.Radial(Paint.WithAlpha(color, 0.75 * glow), Paint.WithAlpha(color, 0)), null, center, 24, 24);

        // A 5 mm LED from above: a round dome on a slightly wider rim. The real rim has a tiny flat on the cathode
        // side, but drawn at this size it looks like the part is clipped, so the rim is drawn round; the panel names
        // the hole each leg is in instead.
        const double flangeRadius = 10, domeRadius = 7.4;
        var dome = Paint.Radial(Paint.Mix(Paint.Mix(color, Colors.Black, 0.45), Colors.White, glow * 0.75),
            Paint.Mix(color, Colors.Black, 0.65 - 0.4 * glow));
        ctx.DrawEllipse(Solid(Paint.Mix(color, Colors.Black, 0.55)), Paint.ThinOutlinePen, center, flangeRadius, flangeRadius);
        ctx.DrawEllipse(dome, Pen(Paint.Mix(color, Colors.Black, 0.7), 0.6), center, domeRadius, domeRadius);
        ctx.DrawEllipse(Solid(Color.FromArgb((byte)(90 + 120 * glow), 255, 255, 255)), null, new Point(center.X - 2.8, center.Y - 2.8), 2.1, 1.5);
        BurnRenderer.DrawDamage(ctx, l, center, domeRadius);
    }

    private static void DrawCapacitor(DrawingContext ctx, Capacitor c)
    {
        DrawLeads(ctx, c);
        var body = ToRect(c.Body);
        if (c.IsElectrolytic)
        {
            // A standing can seen from above: the stripe marks the − side (terminal 1, to the right).
            var center = body.Center;
            ctx.DrawEllipse(Paint.ElectrolyticCan, Paint.ThinOutlinePen, center, body.Width / 2, body.Height / 2);
            using (ctx.PushClip(new RoundedRect(body, body.Width / 2)))
                ctx.DrawRectangle(Solid(Color.Parse("#B9C6DE")), null, new Rect(body.Right - 4.5, body.Y, 4.5, body.Height));
            var vent = Pen(Color.Parse("#8C9BB5"), 0.8);
            ctx.DrawLine(vent, center + new Vector(-3.5, 0), center + new Vector(3.5, 0));
            ctx.DrawLine(vent, center + new Vector(0, -3.5), center + new Vector(0, 3.5));
        }
        else
        {
            ctx.DrawRectangle(Paint.CeramicDisc, Paint.ThinOutlinePen, body, 5, 5);
        }
    }

    /// <summary>The metal can, seen from above.</summary>
    private static void DrawCrystal(DrawingContext ctx, Crystal c, bool flip)
    {
        DrawLeads(ctx, c);
        var body = ToRect(c.Body);
        ctx.DrawRectangle(Paint.ContactMetal, Paint.ThinOutlinePen, body, 8, 8, Paint.ComponentShadow);
        TextCache.Draw(ctx, c.FrequencyText.Split(' ')[0], body.Center, 8, Paint.MeterLcdText, weight: FontWeight.SemiBold, flip: flip);
    }

    private static void DrawPot(DrawingContext ctx, Potentiometer p)
    {
        DrawLeads(ctx, p);
        var body = ToRect(p.Body);
        ctx.DrawRectangle(Paint.PotBlue, Paint.ThinOutlinePen, body, 3, 3, Paint.ComponentShadow);
        var center = new Point(body.Center.X, body.Center.Y);
        ctx.DrawEllipse(Paint.KnobWhite, Paint.ThinOutlinePen, center, 9, 9);
        // The slot turns from −135° (at A) to +135° (at B) with the wiper.
        double angle = (-135 + 270 * p.Position / 100.0) * Math.PI / 180;
        var dir = new Vector(Math.Sin(angle), -Math.Cos(angle));
        ctx.DrawLine(Pen(Color.Parse("#5A6270"), 2), center - dir * 6, center + dir * 6);
    }

    private static void DrawTransistor(DrawingContext ctx, ElectricalPart t, string print, bool isOn, bool flip)
    {
        var body = ToRect(t.Body);
        // TO-92 from above: round at the back, flat face to the front.
        var shape = new StreamGeometry();
        using (var sc = shape.Open())
        {
            sc.BeginFigure(new Point(body.Left, body.Bottom), true);
            sc.ArcTo(new Point(body.Right, body.Bottom), new Size(body.Width / 2, body.Height), 0, false, SweepDirection.Clockwise);
            sc.EndFigure(true);
        }
        ctx.DrawGeometry(Paint.DarkBody, isOn ? Pen(Paint.High, 1) : Paint.ThinOutlinePen, shape);
        TextCache.Draw(ctx, print, new Point(body.Center.X, body.Bottom - 4), print.Length > 4 ? 3.8 : 4.5, Paint.ChipPrint, flip: flip);
        DrawLegTips(ctx, t);
    }

    private static void DrawButton(DrawingContext ctx, TactileButton b)
    {
        var body = ToRect(b.Body);
        foreach (var leg in b.Legs)
        {
            var p = new Point(leg.Local.X, leg.Local.Y);
            ctx.DrawLine(Pen(Color.Parse("#B9C0C9"), 2.2), p, new Point(p.X < body.Center.X ? body.Left + 2 : body.Right - 2, p.Y));
        }
        DrawLegTips(ctx, b);
        ctx.DrawRectangle(Paint.DarkBody, Paint.ThinOutlinePen, body, 2, 2, Paint.ComponentShadow);
        foreach (var (dx, dy) in new[] { (3.5, 3.5), (body.Width - 3.5, 3.5), (3.5, body.Height - 3.5), (body.Width - 3.5, body.Height - 3.5) })
            ctx.DrawEllipse(Solid(Color.Parse("#111214")), null, new Point(body.X + dx, body.Y + dy), 1.5, 1.5);
        var center = new Point(body.Center.X, body.Center.Y);
        if (b.IsPressed) ctx.DrawEllipse(null, Pen(Paint.High, 1.6), center, 8.5, 8.5);
        ctx.DrawEllipse(Paint.ButtonCap, Paint.ThinOutlinePen, center, b.IsPressed ? 6.2 : 7, b.IsPressed ? 6.2 : 7);
    }

    private static void DrawSlideSwitch(DrawingContext ctx, ElectricalPart s, bool isLeft)
    {
        DrawLegTips(ctx, s);
        var body = ToRect(s.Body);
        ctx.DrawRectangle(Paint.DarkBody, Paint.ThinOutlinePen, body, 2, 2, Paint.ComponentShadow);
        var slot = body.Deflate(new Thickness(3, 4));
        ctx.DrawRectangle(Solid(Color.Parse("#0E0F11")), null, slot, 1, 1);
        // On (or up): the slider is towards legs 1 and 2 (left), which it joins.
        var knob = isLeft ? new Rect(slot.X, slot.Y, slot.Width / 2, slot.Height) : new Rect(slot.Center.X, slot.Y, slot.Width / 2, slot.Height);
        ctx.DrawRectangle(Paint.KnobWhite, null, knob.Deflate(0.5), 1, 1);
    }

    private static void DrawDip(DrawingContext ctx, DipPart chip, bool flip)
    {
        var body = ToRect(chip.Body);
        foreach (var pin in chip.Terminals)
        {
            double x = pin.LocalX, y0 = pin.LocalY, y1 = y0 < body.Center.Y ? body.Top : body.Bottom;
            ctx.DrawRectangle(Paint.IcLeg, null, new Rect(x - 1.8, Math.Min(y0, y1) - 1, 3.6, Math.Abs(y1 - y0) + 2), 0.6, 0.6);
        }
        DrawLegTips(ctx, chip);
        ctx.DrawRectangle(Paint.DarkBody, Paint.ThinOutlinePen, body, 1.5, 1.5, Paint.ComponentShadow);
        // The notch marks the pin-1 end; the dot sits next to pin 1.
        ctx.DrawEllipse(Paint.BoardChannel, null, new Point(body.Left, body.Center.Y), 3.2, 3.2);
        ctx.DrawEllipse(Solid(Color.Parse("#4A4E55")), null, new Point(body.Left + 5, body.Bottom - 4.5), 1.6, 1.6);
        // The part number, shrunk to fit a short 8-pin body.
        double size = Math.Min(6.5, body.Width / (chip.PartNumber.Length * 0.62));
        if (chip is not Ht46r47 mcu)
        {
            TextCache.Draw(ctx, chip.PartNumber, body.Center, size, Paint.ChipPrint, weight: FontWeight.SemiBold, flip: flip);
            return;
        }
        TextCache.Draw(ctx, chip.PartNumber, new Point(body.Center.X, body.Center.Y - 3), size, Paint.ChipPrint, weight: FontWeight.SemiBold, flip: flip);
        var (status, brush) = mcu.Status switch
        {
            ChipStatus.Running or ChipStatus.Waiting => ($"▶ line {mcu.Cpu.CurrentLine}", (IBrush)Paint.HighBrush),
            ChipStatus.Reset => ("RESET", Paint.WarningBrush),
            ChipStatus.Error or ChipStatus.ProgramError => ("✖ error", Solid(Paint.NegativeVolts)),
            ChipStatus.Halted or ChipStatus.Finished => ("■ stopped", Paint.TextDimBrush),
            _ => ("no power", Paint.TextDimBrush),
        };
        TextCache.Draw(ctx, status, new Point(body.Center.X, body.Center.Y + 5), 4.5, brush, mono: true, flip: flip);
    }

    private static void DrawBatteryHolder(DrawingContext ctx, Battery b, bool flip)
    {
        // Leads from the holder up to the wire ends (the terminals), on whichever side the lead order puts them.
        double plus = b.Positive.LocalX, minus = b.Negative.LocalX;
        ctx.DrawLine(Pen(Paint.JumperColor("Red"), 2.6), new Point(plus, 14), new Point(plus, 0));
        ctx.DrawLine(Pen(Paint.JumperColor("Black"), 2.6), new Point(minus, 14), new Point(minus, 0));
        var holder = new Rect(2, 12, 76, 106);
        ctx.DrawRectangle(Solid(Color.Parse("#1E2024")), Paint.ThinOutlinePen, holder, 5, 5, Paint.ComponentShadow);
        int cells = Math.Clamp((int)Math.Round(b.Voltage / 1.5), 1, 3);
        double cellWidth = 20, gap = (holder.Width - cells * cellWidth) / (cells + 1);
        for (int i = 0; i < cells; i++)
        {
            var cell = new Rect(holder.X + gap + i * (cellWidth + gap), holder.Y + 8, cellWidth, 82);
            ctx.DrawRectangle(Paint.AaCell, Paint.ThinOutlinePen, cell, 4, 4);
            using (ctx.PushClip(new RoundedRect(cell, 4)))
                ctx.DrawRectangle(Paint.AaCellTop, null, new Rect(cell.X, i % 2 == 0 ? cell.Y : cell.Bottom - 14, cell.Width, 14));
            TextCache.Draw(ctx, i % 2 == 0 ? "+" : "−", new Point(cell.Center.X, i % 2 == 0 ? cell.Y + 7 : cell.Bottom - 7), 8, Paint.TextBrush, weight: FontWeight.Bold, flip: flip);
        }
        TextCache.Draw(ctx, $"{Units.Compact(b.Voltage)} V", new Point(40, holder.Bottom - 8), 9, Paint.TextBrush, weight: FontWeight.SemiBold, flip: flip);
        // The sign sits on the outer side of its lead.
        TextCache.Draw(ctx, "+", new Point(plus < minus ? plus - 8 : plus + 8, 6), 8, Paint.ProbePlus, weight: FontWeight.Bold, flip: flip);
        TextCache.Draw(ctx, "−", new Point(minus < plus ? minus - 8 : minus + 8, 6), 8, Paint.TextDimBrush, weight: FontWeight.Bold, flip: flip);
    }

    private static void DrawMultimeter(DrawingContext ctx, Voltmeter m, bool flip)
    {
        var bumper = new Rect(0, 0, 100, 124);
        ctx.DrawRectangle(Paint.MeterYellow, Paint.ThinOutlinePen, bumper, 10, 10, Paint.ComponentShadow);
        ctx.DrawRectangle(Solid(Color.Parse("#2A2C31")), null, bumper.Deflate(6), 6, 6);
        var lcd = new Rect(14, 14, 72, 30);
        ctx.DrawRectangle(Paint.MeterLcd, Paint.ThinOutlinePen, lcd, 3, 3);
        double v = m.Reading;
        string text = Math.Abs(v) < 0.0005 ? "0.000" : v.ToString(Math.Abs(v) >= 10 ? "0.00" : "0.000", CultureInfo.InvariantCulture);
        TextCache.Draw(ctx, text, new Point(lcd.Right - 12, lcd.Center.Y), 15, Paint.MeterLcdText, TextAlign.Right, FontWeight.SemiBold, mono: true, flip: flip);
        TextCache.Draw(ctx, "V", new Point(lcd.Right - 6, lcd.Center.Y + 2), 8, Paint.MeterLcdText, weight: FontWeight.Bold, flip: flip);
        ctx.DrawEllipse(Solid(Color.Parse("#3A3D44")), Paint.ThinOutlinePen, new Point(50, 76), 17, 17);
        ctx.DrawLine(Pen(Color.Parse("#E7E9EC"), 2.4), new Point(50, 76), new Point(38, 66));
        TextCache.Draw(ctx, "V⎓", new Point(32, 58), 7, Paint.TextBrush, weight: FontWeight.Bold, flip: flip);
        // Probe sockets, with the leads running down to where the wires attach.
        foreach (var (x, color, label) in new[] { (30.0, Paint.JumperColor("Red"), "V"), (70.0, Paint.JumperColor("Black"), "COM") })
        {
            ctx.DrawLine(Pen(color, 2.6), new Point(x, 112), new Point(x, 140));
            ctx.DrawEllipse(Solid(color), Paint.ThinOutlinePen, new Point(x, 110), 5, 5);
            TextCache.Draw(ctx, label, new Point(x, 100), 6, Paint.TextDimBrush, weight: FontWeight.SemiBold, flip: flip);
        }
    }

    // ---- Shared -----------------------------------------------------------------------------

    private static Rect ToRect(Rect2 r) => new(r.X, r.Y, r.Width, r.Height);

    private static IBrush Solid(Color color)
    {
        if (!SolidCache.TryGetValue(color, out var brush)) SolidCache[color] = brush = new ImmutableSolidColorBrush(color);
        return brush;
    }

    private static IPen Pen(Color color, double thickness)
    {
        if (!PenCache.TryGetValue((color, thickness), out var pen))
            PenCache[(color, thickness)] = pen = new ImmutablePen(new ImmutableSolidColorBrush(color), thickness, lineCap: PenLineCap.Round);
        return pen;
    }
}
