using System.Globalization;
using Avalonia;
using Avalonia.Media;

namespace LogicLab.App.Rendering;

public enum TextAlign { Left, Center, Right }

/// <summary>Caches <see cref="FormattedText"/> instances; canvases redraw many identical labels every frame.</summary>
public static class TextCache
{
    public static readonly FontFamily UiFont = new("fonts:Inter#Inter");
    public static readonly FontFamily MonoFont = new("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, Menlo");

    private static readonly Dictionary<(string, double, FontWeight, IBrush, bool), FormattedText> Cache = [];

    /// <summary>Drops cached text; glyph runs belong to the current platform instance.</summary>
    public static void Clear() => Cache.Clear();

    public static FormattedText Get(string text, double size, IBrush brush, FontWeight weight = FontWeight.Normal, bool mono = false)
    {
        var key = (text, size, weight, brush, mono);
        if (Cache.TryGetValue(key, out var ft)) return ft;
        if (Cache.Count > 4000) Cache.Clear();
        ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(mono ? MonoFont : UiFont, FontStyle.Normal, weight), size, brush);
        Cache[key] = ft;
        return ft;
    }

    /// <summary>
    /// Draws text vertically centred on <paramref name="anchor"/>. With <paramref name="flip"/> the text is turned
    /// 180 degrees in place so it stays readable inside components rotated upside down.
    /// </summary>
    public static Rect Draw(DrawingContext ctx, string text, Point anchor, double size, IBrush brush,
        TextAlign align = TextAlign.Center, FontWeight weight = FontWeight.Normal, bool mono = false, bool flip = false)
    {
        bool overline = text.Length > 1 && text[0] == '~';
        if (overline) text = text[1..];
        var ft = Get(text, size, brush, weight, mono);
        double x = align switch
        {
            TextAlign.Left => anchor.X,
            TextAlign.Right => anchor.X - ft.Width,
            _ => anchor.X - ft.Width / 2,
        };
        var rect = new Rect(x, anchor.Y - ft.Height / 2, ft.Width, ft.Height);

        using (flip ? ctx.PushTransform(Matrix.CreateTranslation(-rect.Center.X, -rect.Center.Y) * Matrix.CreateRotation(Math.PI) * Matrix.CreateTranslation(rect.Center.X, rect.Center.Y)) : default(DrawingContext.PushedState?))
        {
            ctx.DrawText(ft, rect.TopLeft);
            if (overline)
            {
                double y = rect.Top + ft.Height * 0.2;
                ctx.DrawLine(new Pen(brush, Math.Max(0.8, size / 12)), new Point(rect.Left + 0.5, y), new Point(rect.Right - 0.5, y));
            }
        }
        return rect;
    }
}
