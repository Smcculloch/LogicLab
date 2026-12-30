using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using LogicLab.Core.Electronics;
using LogicLab.Core.Model;

namespace LogicLab.App.Rendering;

/// <summary>
/// Draws breadboard parts in their local frame, as schematic-style symbols that look a little like the real part
/// (colour bands on resistors, a glowing lens on LEDs, a DIP package for the microcontroller).
/// </summary>
internal static class PartRenderer
{
    private static readonly Dictionary<(Color, int), IBrush> BrushCache = [];

    public static void Draw(DrawingContext ctx, ElectricalPart part, RenderSettings settings, bool flip)
    {
        switch (part)
        {
            case Battery b: DrawBattery(ctx, b, flip); break;
            case Ground: DrawGround(ctx); break;
            case SupplyRail: DrawRail(ctx, flip); break;
            case Resistor r: DrawResistor(ctx, r); break;
            case Potentiometer p: DrawPot(ctx, p, flip); break;
            case Capacitor c: DrawCapacitor(ctx, c, flip); break;
            case LightEmittingDiode l: DrawLed(ctx, l); break;
            case Diode { ShowsInside: true } d: InsideRenderer.Draw(ctx, d, flip); break;
            case Diode: DrawDiode(ctx); break;
            case MaterialSample m: InsideRenderer.Draw(ctx, m, flip); break;
            case Mosfet { ShowsInside: true } m: InsideRenderer.Draw(ctx, m, flip); break;
            case Mosfet m: DrawMosfet(ctx, m); break;
            case Transistor t: DrawTransistor(ctx, t); break;
            case TactileButton b: DrawButton(ctx, b); break;
            case SlideSwitch s: DrawSlideSwitch(ctx, s, flip); break;
            case TwoWaySwitch s: DrawTwoWaySwitch(ctx, s, flip); break;
            case Voltmeter m: DrawVoltmeter(ctx, m, flip); break;
            case Multimeter m: MultimeterRenderer.Draw(ctx, m, flip); break;
            case SerialTerminal t: TerminalRenderer.Draw(ctx, t, flip); break;
            case Crystal c: TerminalRenderer.DrawCrystalSymbol(ctx, c, flip); break;
            case Lcd1602 lcd: LcdRenderer.DrawSchematic(ctx, lcd, settings, flip); break;
            case DipPart chip: DrawDipSchematic(ctx, chip, settings, flip); break;
        }
        if (part.Warning is not null) DrawWarningBadge(ctx, part);
    }

    /// <summary>Terminal dots, coloured by their voltage.</summary>
    public static void DrawTerminals(DrawingContext ctx, Component c, RenderSettings settings)
    {
        foreach (var pin in c.Terminals)
            ctx.DrawEllipse(Paint.VoltageBrush(pin.Voltage, settings.SupplyVoltage), Paint.PinLowPen,
                new Point(pin.LocalX, pin.LocalY), 3.2, 3.2);
    }

    private static void Lead(DrawingContext ctx, double x0, double y0, double x1, double y1) =>
        ctx.DrawLine(Paint.LeadPen, new Point(x0, y0), new Point(x1, y1));

    // ---- Power ------------------------------------------------------------------------------

    private static void DrawBattery(DrawingContext ctx, Battery b, bool flip)
    {
        Lead(ctx, 30, 0, 30, 8);
        Lead(ctx, 30, 72, 30, 80);
        var body = new Rect(14, 10, 32, 62);
        ctx.DrawRectangle(Paint.BatteryCap, null, new Rect(24, 6, 12, 5), 2, 2);
        ctx.DrawRectangle(Paint.BatteryBody, Paint.ThinOutlinePen, body, 5, 5, Paint.ComponentShadow);
        using (ctx.PushClip(new RoundedRect(body, 5)))
            ctx.DrawRectangle(Paint.BatteryCap, null, new Rect(body.X, body.Y, body.Width, 14));
        TextCache.Draw(ctx, "+", new Point(30, 17), 12, Paint.TextBrush, weight: FontWeight.Bold, flip: flip);
        TextCache.Draw(ctx, $"{Units.Compact(b.Voltage)}V", new Point(30, 43), 10, Paint.TextBrush, weight: FontWeight.SemiBold, flip: flip);
        TextCache.Draw(ctx, "−", new Point(30, 63), 12, Paint.TextDimBrush, weight: FontWeight.Bold, flip: flip);
    }

    private static void DrawGround(DrawingContext ctx)
    {
        Lead(ctx, 20, 0, 20, 18);
        ctx.DrawLine(Paint.SymbolPen, new Point(6, 18), new Point(34, 18));
        ctx.DrawLine(Paint.SymbolPen, new Point(11, 25), new Point(29, 25));
        ctx.DrawLine(Paint.SymbolPen, new Point(16, 32), new Point(24, 32));
    }

    private static void DrawRail(DrawingContext ctx, bool flip)
    {
        Lead(ctx, 20, 40, 20, 20);
        ctx.DrawLine(Paint.SymbolPen, new Point(6, 20), new Point(34, 20));
        TextCache.Draw(ctx, "+V", new Point(20, 9), 11, Paint.TextBrush, weight: FontWeight.Bold, flip: flip);
    }

    // ---- Resistors & capacitors -------------------------------------------------------------

    private static void DrawResistor(DrawingContext ctx, Resistor r)
    {
        Lead(ctx, 0, 10, 16, 10);
        Lead(ctx, 64, 10, 80, 10);
        var body = new Rect(14, 3, 52, 14);
        ctx.DrawRectangle(Paint.ResistorBody, Paint.ThinOutlinePen, body, 6, 6, Paint.ComponentShadow);
        var bands = r.ColorBands;
        double[] xs = [24, 31, 38, 55];
        for (int i = 0; i < bands.Count && i < xs.Length; i++)
            ctx.DrawRectangle(Solid(Paint.BandColor(bands[i])), null, new Rect(xs[i] - 2, body.Y, 4, body.Height));
    }

    private static void DrawPot(DrawingContext ctx, Potentiometer p, bool flip)
    {
        Lead(ctx, 0, 20, 12, 20);
        Lead(ctx, 68, 20, 80, 20);
        var body = new Rect(10, 12, 60, 16);
        ctx.DrawRectangle(Paint.PotBody, Paint.ThinOutlinePen, body, 3, 3, Paint.ComponentShadow);
        TextCache.Draw(ctx, $"{p.Position} %", body.Center, 8.5, Paint.TextBrush, weight: FontWeight.SemiBold, flip: flip);

        // The wiper slides along the track; its terminal stays put at the bottom.
        double x = 12 + 56 * p.Position / 100.0;
        var wiper = new StreamGeometry();
        using (var sc = wiper.Open())
        {
            sc.BeginFigure(new Point(40, 50), false);
            sc.LineTo(new Point(40, 40));
            sc.LineTo(new Point(x, 40));
            sc.LineTo(new Point(x, 31));
            sc.EndFigure(false);
        }
        ctx.DrawGeometry(null, Paint.LeadPen, wiper);
        ctx.DrawGeometry(Paint.TextBrush, null, Poly(new Point(x, 29), new Point(x - 4, 35), new Point(x + 4, 35)));
    }

    private static void DrawCapacitor(DrawingContext ctx, Capacitor c, bool flip)
    {
        Lead(ctx, 0, 20, 25, 20);
        Lead(ctx, 35, 20, 60, 20);
        ctx.DrawLine(Paint.SymbolPen, new Point(25, 7), new Point(25, 33));
        if (c.IsElectrolytic)
        {
            // The − plate of an electrolytic is drawn filled; the + is marked.
            ctx.DrawRectangle(Paint.TextBrush, null, new Rect(33, 7, 4, 26));
            TextCache.Draw(ctx, "+", new Point(17, 9), 10, Paint.TextBrush, weight: FontWeight.Bold, flip: flip);
        }
        else
        {
            ctx.DrawLine(Paint.SymbolPen, new Point(35, 7), new Point(35, 33));
        }
        TextCache.Draw(ctx, Units.Format(c.Capacitance, "F"), new Point(30, 39), 8.5, Paint.TextDimBrush, flip: flip);
    }

    // ---- Semiconductors ---------------------------------------------------------------------

    private static void DrawDiode(DrawingContext ctx)
    {
        Lead(ctx, 0, 10, 22, 10);
        Lead(ctx, 38, 10, 60, 10);
        ctx.DrawGeometry(Paint.TextBrush, null, Poly(new Point(22, 2), new Point(37, 10), new Point(22, 18)));
        ctx.DrawLine(Paint.SymbolPen, new Point(38, 2), new Point(38, 18));
    }

    private static void DrawLed(DrawingContext ctx, LightEmittingDiode l)
    {
        Lead(ctx, 0, 20, 18, 20);
        Lead(ctx, 42, 20, 60, 20);
        var color = Paint.LedColor(l.Color);
        var center = new Point(30, 20);
        if (l.IsBurnt) color = BurnRenderer.Charred(color);
        int glow = (int)Math.Round(Math.Clamp(l.Brightness, 0, 1) * 10);
        if (glow > 0)
            ctx.DrawEllipse(Cached(color, 100 + glow, c => Paint.Radial(Paint.WithAlpha(c, 0.07 * glow), Paint.WithAlpha(c, 0))), null, center, 26, 26);
        var lens = Cached(color, glow, c => Paint.Radial(
            Paint.Mix(Paint.Mix(c, Colors.Black, 0.6), Paint.Mix(c, Colors.White, 0.6), glow / 10.0),
            Paint.Mix(Paint.Mix(c, Colors.Black, 0.82), c, glow / 10.0)));
        ctx.DrawEllipse(lens, Paint.ThinOutlinePen, center, 13, 13);
        // The flat on the rim marks the cathode (K), as on a real LED.
        ctx.DrawLine(Paint.OutlinePen, new Point(42, 13), new Point(42, 27));
        var symbol = new ImmutablePen(new ImmutableSolidColorBrush(Colors.Black, 0.45), 1.4);
        ctx.DrawGeometry(null, symbol, Poly(new Point(25, 14), new Point(34, 20), new Point(25, 26)));
        ctx.DrawLine(symbol, new Point(35, 14), new Point(35, 26));
        ctx.DrawEllipse(Solid(Color.FromArgb((byte)(50 + 9 * glow), 255, 255, 255)), null, new Point(25, 14), 3.5, 2.2);
        BurnRenderer.DrawDamage(ctx, l, center, 13);
    }

    private static void DrawTransistor(DrawingContext ctx, Transistor t)
    {
        var pen = t.IsConducting ? Paint.ActiveSymbolPen : Paint.SymbolPen;
        ctx.DrawEllipse(Paint.PlateFill, Paint.ThinOutlinePen, new Point(32, 30), 21, 21);
        Lead(ctx, 0, 30, 22, 30);
        ctx.DrawLine(Paint.SymbolPen, new Point(22, 18), new Point(22, 42));
        ctx.DrawLine(pen, new Point(22, 24), new Point(40, 13));
        Lead(ctx, 40, 13, 40, 0);
        ctx.DrawLine(pen, new Point(22, 36), new Point(40, 47));
        Lead(ctx, 40, 47, 40, 60);

        // Arrow on the emitter: pointing out for NPN, in for PNP.
        var (tip, tail) = t.IsPnp ? (new Point(25, 38), new Point(37, 45)) : (new Point(39, 46.5), new Point(27, 39));
        var dir = new Vector(tip.X - tail.X, tip.Y - tail.Y);
        dir /= Math.Sqrt(dir.X * dir.X + dir.Y * dir.Y);
        var normal = new Vector(-dir.Y, dir.X);
        var back = tip - dir * 8;
        ctx.DrawGeometry(t.IsConducting ? Paint.HighBrush : Paint.TextBrush, null, Poly(tip, back + normal * 4, back - normal * 4));
    }

    /// <summary>The usual logic symbol: a plate beside a bar, and for a P-channel one a circle, since a low switches it on.</summary>
    private static void DrawMosfet(DrawingContext ctx, Mosfet m)
    {
        var pen = m.IsOn ? Paint.ActiveSymbolPen : Paint.SymbolPen;
        ctx.DrawEllipse(Paint.PlateFill, Paint.ThinOutlinePen, new Point(32, 30), 21, 21);
        Lead(ctx, 0, 30, m.IsPChannel ? 13 : 20, 30);
        if (m.IsPChannel) ctx.DrawEllipse(null, Paint.SymbolPen, new Point(16.5, 30), 3, 3);
        ctx.DrawLine(Paint.SymbolPen, new Point(21, 19), new Point(21, 41));
        // The bar is whole only while there is a channel.
        if (m.IsOn) ctx.DrawLine(pen, new Point(27, 17), new Point(27, 43));
        else foreach (double y in new[] { 17, 27, 37 }) ctx.DrawLine(pen, new Point(27, y), new Point(27, y + 6));
        ctx.DrawLine(pen, new Point(27, 20), new Point(40, 20));
        ctx.DrawLine(pen, new Point(27, 40), new Point(40, 40));
        Lead(ctx, 40, 20, 40, 0);
        Lead(ctx, 40, 40, 40, 60);
    }

    // ---- Switches ---------------------------------------------------------------------------

    private static void DrawButton(DrawingContext ctx, TactileButton b)
    {
        Lead(ctx, 0, 20, 14, 20);
        Lead(ctx, 46, 20, 60, 20);
        ctx.DrawEllipse(Paint.TextBrush, null, new Point(14, 20), 2.5, 2.5);
        ctx.DrawEllipse(Paint.TextBrush, null, new Point(46, 20), 2.5, 2.5);
        double y = b.IsPressed ? 17 : 10;
        var pen = b.IsPressed ? Paint.ActiveSymbolPen : Paint.SymbolPen;
        ctx.DrawLine(pen, new Point(11, y), new Point(49, y));
        ctx.DrawLine(Paint.SymbolPen, new Point(30, y), new Point(30, y - 7));
        ctx.DrawRectangle(b.IsPressed ? Paint.HighBrush : Paint.TextBrush, null, new Rect(22, y - 10, 16, 4), 2, 2);
    }

    private static void DrawSlideSwitch(DrawingContext ctx, SlideSwitch s, bool flip)
    {
        Lead(ctx, 0, 20, 14, 20);
        Lead(ctx, 46, 20, 60, 20);
        ctx.DrawEllipse(Paint.TextBrush, null, new Point(14, 20), 2.5, 2.5);
        ctx.DrawEllipse(Paint.TextBrush, null, new Point(46, 20), 2.5, 2.5);
        ctx.DrawLine(s.IsOn ? Paint.ActiveSymbolPen : Paint.SymbolPen, new Point(14, 20), s.IsOn ? new Point(45, 19) : new Point(42, 6));
        TextCache.Draw(ctx, s.IsOn ? "ON" : "OFF", new Point(30, 33), 8, s.IsOn ? Paint.HighBrush : Paint.TextDimBrush, weight: FontWeight.SemiBold, flip: flip);
    }

    private static void DrawTwoWaySwitch(DrawingContext ctx, TwoWaySwitch s, bool flip)
    {
        Lead(ctx, 0, 10, 14, 10);
        Lead(ctx, 0, 50, 14, 50);
        Lead(ctx, 46, 30, 60, 30);
        foreach (var at in new[] { new Point(14, 10), new Point(14, 50), new Point(46, 30) }) ctx.DrawEllipse(Paint.TextBrush, null, at, 2.5, 2.5);
        ctx.DrawLine(s.IsUp ? Paint.ActiveSymbolPen : Paint.SymbolPen, new Point(46, 30), new Point(15, s.IsUp ? 11 : 49));
        TextCache.Draw(ctx, "1", new Point(27, 7), 9, s.IsUp ? Paint.HighBrush : Paint.TextDimBrush, weight: FontWeight.SemiBold, flip: flip);
        TextCache.Draw(ctx, "0", new Point(27, 53), 9, s.IsUp ? Paint.TextDimBrush : Paint.TextBrush, weight: FontWeight.SemiBold, flip: flip);
    }

    // ---- Meters -----------------------------------------------------------------------------

    private static void DrawVoltmeter(DrawingContext ctx, Voltmeter m, bool flip)
    {
        Lead(ctx, 20, 50, 20, 60);
        Lead(ctx, 60, 50, 60, 60);
        var body = new Rect(2, 0, 76, 50);
        ctx.DrawRectangle(Paint.ChipFill, Paint.ThinOutlinePen, body, 6, 6, Paint.ComponentShadow);
        var face = new Rect(8, 6, 64, 24);
        ctx.DrawRectangle(Paint.MeterFace, Paint.ThinOutlinePen, face, 3, 3);
        double v = m.Reading;
        string format = Math.Abs(v) >= 100 ? "0.0" : Math.Abs(v) >= 10 ? "0.00" : "0.000";
        string text = Math.Abs(v) < 0.0005 ? "0.000" : v.ToString(format, CultureInfo.InvariantCulture);
        TextCache.Draw(ctx, text, new Point(face.Right - 14, face.Center.Y), 13, Paint.MeterText, TextAlign.Right, FontWeight.SemiBold, mono: true, flip: flip);
        TextCache.Draw(ctx, "V", new Point(face.Right - 7, face.Center.Y + 1), 9, Paint.MeterText, weight: FontWeight.Bold, flip: flip);
        TextCache.Draw(ctx, "V+", new Point(20, 40), 8.5, Paint.ProbePlus, weight: FontWeight.Bold, flip: flip);
        TextCache.Draw(ctx, "COM", new Point(60, 40), 8, Paint.TextDimBrush, weight: FontWeight.SemiBold, flip: flip);
    }

    // ---- Chips (microcontroller, logic chips) ------------------------------------------------

    private static void DrawDipSchematic(DrawingContext ctx, DipPart chip, RenderSettings settings, bool flip)
    {
        double w = chip.Width, h = chip.Height;
        const double leg = 12;
        foreach (var pin in chip.Terminals)
        {
            double x = pin.LocalX == 0 ? 0 : w - leg;
            ctx.DrawRectangle(Paint.IcLeg, null, new Rect(x, pin.LocalY - 3, leg, 6), 1, 1);
        }
        var body = new Rect(leg, 2, w - 2 * leg, h - 4);
        ctx.DrawRectangle(Paint.IcBody, Paint.ThinOutlinePen, body, 4, 4, Paint.ComponentShadow);
        ctx.DrawEllipse(Paint.BackgroundBrush, Paint.ThinOutlinePen, new Point(w / 2, 2), 8, 8); // pin-1 notch
        ctx.DrawEllipse(Paint.PinLowFill, Paint.ThinOutlinePen, new Point(leg + 9, 14), 3, 3); // pin-1 dot

        TextCache.Draw(ctx, chip.PartNumber, new Point(w / 2, 20), 11, Paint.TextBrush, weight: FontWeight.Bold, flip: flip);
        var (statusText, statusBrush) = chip is not Ht46r47 mcu
            ? (chip is LogicIc { IsPowered: false } ? "no power" : "", (IBrush)Paint.TextDimBrush)
            : mcu.Status switch
        {
            ChipStatus.Running or ChipStatus.Waiting => ($"▶ line {mcu.Cpu.CurrentLine}", (IBrush)Paint.HighBrush),
            ChipStatus.Halted => ("■ halted", Paint.TextDimBrush),
            ChipStatus.Finished => ("■ finished", Paint.TextDimBrush),
            ChipStatus.Reset => ("RESET", Paint.WarningBrush),
            ChipStatus.Error => ("✖ error", Solid(Paint.NegativeVolts)),
            ChipStatus.ProgramError => ("✖ program", Solid(Paint.NegativeVolts)),
            _ => ("no power", Paint.TextDimBrush),
        };
        TextCache.Draw(ctx, statusText, new Point(w / 2, 31), 8.5, statusBrush, weight: FontWeight.SemiBold, mono: true, flip: flip);

        if (!settings.ShowPinLabels) return;
        double vdd = chip.SupplyVoltage;
        foreach (var pin in chip.Terminals)
        {
            bool left = pin.LocalX == 0;
            int number = pin.Index + 1;
            bool high = vdd > 0.5 && pin != chip.Supply && pin.Voltage - chip.Ground.Voltage > 0.7 * vdd;
            var nameBrush = high ? Paint.HighBrush : Paint.TextDimBrush;
            TextCache.Draw(ctx, number.ToString(), new Point(left ? leg + 5 : w - leg - 5, pin.LocalY), 7.5, Paint.TextDimBrush,
                left ? TextAlign.Left : TextAlign.Right, mono: true, flip: flip);
            TextCache.Draw(ctx, pin.Name, new Point(left ? leg + 18 : w - leg - 18, pin.LocalY), 8.5, nameBrush,
                left ? TextAlign.Left : TextAlign.Right, FontWeight.Medium, flip: flip);
        }
    }

    // ---- Shared -----------------------------------------------------------------------------

    /// <summary>A warning triangle at the part's corner, upright whichever way the part is turned.</summary>
    internal static void DrawWarningBadge(DrawingContext ctx, Component c)
    {
        var center = new Point(c.Width - 2, -2);
        using var upright = ctx.PushTransform(Matrix.CreateTranslation(-center.X, -center.Y)
            * Matrix.CreateRotation(-c.Rotation * Math.PI / 2) * Matrix.CreateTranslation(center.X, center.Y));
        ctx.DrawGeometry(Paint.WarningBrush, Paint.ThinOutlinePen,
            Poly(new Point(center.X, center.Y - 8), new Point(center.X + 8, center.Y + 6), new Point(center.X - 8, center.Y + 6)));
        TextCache.Draw(ctx, "!", new Point(center.X, center.Y + 1.5), 9, Paint.WarningTextBrush, weight: FontWeight.Black);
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

    private static IBrush Cached(Color color, int kind, Func<Color, IBrush> make)
    {
        if (!BrushCache.TryGetValue((color, kind), out var brush))
            BrushCache[(color, kind)] = brush = make(color);
        return brush;
    }

    private static IBrush Solid(Color color) => Cached(color, -1, c => new ImmutableSolidColorBrush(c));
}
