using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using LogicLab.Core.Electronics;

namespace LogicLab.App.Rendering;

/// <summary>
/// Draws the 16x2 character LCD: as the real module in breadboard projects (green board, header, bezel, glass), and as
/// a box with the same glass in schematics. Characters are drawn dot by dot from the controller's own font.
/// </summary>
internal static class LcdRenderer
{
    private const int Columns = 16, Rows = 2;
    private static readonly Dictionary<Color, IBrush> BrushCache = [];

    public static void DrawModule(DrawingContext ctx, Lcd1602 lcd, bool flip)
    {
        var board = new Rect(0, 2, lcd.Width, lcd.Height - 2);
        ctx.DrawRectangle(Paint.LcdBoard, Paint.ThinOutlinePen, board, 3, 3, Paint.ComponentShadow);
        foreach (var corner in new[] { new Point(7, 9), new Point(board.Right - 7, 9), new Point(7, board.Bottom - 7), new Point(board.Right - 7, board.Bottom - 7) })
            ctx.DrawEllipse(Paint.BoardChannel, null, corner, 3, 3);

        // The header's pads along the top edge, with the pins beneath them in the holes.
        foreach (var pin in lcd.Terminals)
        {
            var at = new Point(pin.LocalX, pin.LocalY);
            ctx.DrawEllipse(Paint.LcdPad, null, at, 3.4, 3.4);
            ctx.DrawEllipse(Paint.LegTip, null, at, 1.6, 1.6);
        }
        var first = lcd.Terminals[0];
        var last = lcd.Terminals[^1];
        TextCache.Draw(ctx, "1", new Point(first.LocalX, first.LocalY + 8), 5, Paint.ChipPrint, weight: FontWeight.SemiBold, flip: flip);
        TextCache.Draw(ctx, "16", new Point(last.LocalX, last.LocalY + 8), 5, Paint.ChipPrint, weight: FontWeight.SemiBold, flip: flip);

        var bezel = new Rect(12, 26, lcd.Width - 24, lcd.Height - 40);
        ctx.DrawRectangle(Paint.LcdBezel, Paint.ThinOutlinePen, bezel, 2, 2);
        DrawGlass(ctx, lcd, bezel.Deflate(new Thickness(9, 10)));
    }

    public static void DrawSchematic(DrawingContext ctx, Lcd1602 lcd, RenderSettings settings, bool flip)
    {
        const double leg = 12;
        double w = lcd.Width, h = lcd.Height;
        foreach (var pin in lcd.Terminals)
            ctx.DrawRectangle(Paint.IcLeg, null, new Rect(pin.LocalX - 3, h - leg, 6, leg), 1, 1);
        var body = new Rect(2, 2, w - 4, h - leg - 2);
        ctx.DrawRectangle(Paint.LcdBoard, Paint.ThinOutlinePen, body, 4, 4, Paint.ComponentShadow);
        TextCache.Draw(ctx, "16×2 LCD (HD44780)", new Point(w / 2, 14), 10, Paint.ChipPrint, weight: FontWeight.Bold, flip: flip);
        DrawGlass(ctx, lcd, new Rect(16, 26, w - 32, 74));

        if (!settings.ShowPinLabels) return;
        foreach (var pin in lcd.Terminals)
            TextCache.Draw(ctx, pin.Name, new Point(pin.LocalX, h - leg - 8), 7.5, Paint.ChipPrint, weight: FontWeight.Medium, flip: flip);
    }

    /// <summary>The glass: backlight colour, a faint grid of unlit dots where the contrast is high, then the characters.</summary>
    private static void DrawGlass(DrawingContext ctx, Lcd1602 lcd, Rect glass)
    {
        var lit = Blend(Paint.LcdGlassDark, Paint.LcdGlassLit, lcd.Backlight);
        ctx.DrawRectangle(Solid(lit), null, glass, 1.5, 1.5);
        if (!lcd.IsPowered) return;

        // Each character is 5x8 dots with a dot's gap between characters and two between the rows.
        double dot = Math.Min(glass.Width / (Columns * 6 + 1), glass.Height / (Rows * 9 + 1));
        double left = glass.X + (glass.Width - dot * (Columns * 6 - 1)) / 2;
        double top = glass.Y + (glass.Height - dot * (Rows * 9 - 1)) / 2;
        var controller = lcd.Controller;
        double contrast = lcd.Contrast;
        bool showing = controller.DisplayOn && contrast > 0.01;
        var on = Solid(Blend(lit, Paint.LcdDot, contrast));

        for (int row = 0; row < Rows; row++)
        {
            double background = lcd.Background(row);
            var off = background > 0.01 ? Solid(Blend(lit, Paint.LcdDot, background)) : null;
            for (int column = 0; column < Columns; column++)
            {
                double x0 = left + column * 6 * dot, y0 = top + row * 9 * dot;
                if (off is not null)
                    ctx.DrawRectangle(off, null, new Rect(x0, y0, 5 * dot, 8 * dot));
                if (!showing) continue;

                int code = controller.CodeAt(row, column);
                if (code < 0) continue; // a row the controller does not drive (one-line mode)
                bool cursor = controller.CursorAt(row, column);
                bool block = cursor && controller.BlinkShowsBlock;
                var glyph = controller.Glyph(code);
                for (int y = 0; y < 8; y++)
                {
                    int bits = block ? 0x1F : glyph[y];
                    if (y == 7 && cursor && controller.CursorOn) bits = 0x1F;
                    for (int x = 0; x < 5; x++)
                        if ((bits >> (4 - x) & 1) != 0)
                            ctx.DrawRectangle(on, null, new Rect(x0 + x * dot, y0 + y * dot, dot * 0.88, dot * 0.88));
                }
            }
        }
    }

    private static Color Blend(Color from, Color to, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        byte Mix(byte a, byte b) => (byte)Math.Round(a + (b - a) * amount);
        return Color.FromRgb(Mix(from.R, to.R), Mix(from.G, to.G), Mix(from.B, to.B));
    }

    private static IBrush Solid(Color color)
    {
        if (!BrushCache.TryGetValue(color, out var brush))
        {
            if (BrushCache.Count > 512) BrushCache.Clear(); // contrast and backlight vary smoothly: don't keep every shade
            BrushCache[color] = brush = new ImmutableSolidColorBrush(color);
        }
        return brush;
    }
}
