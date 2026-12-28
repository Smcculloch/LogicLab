using Avalonia;
using Avalonia.Media;
using LogicLab.Core.Electronics;

namespace LogicLab.App.Rendering;

/// <summary>Draws a serial terminal as a small screen with its text, and the plug its three wires go to; the same in both styles.</summary>
internal static class TerminalRenderer
{
    private const double LineHeight = 12.4, TextSize = 10;

    public static void Draw(DrawingContext ctx, SerialTerminal terminal, bool flip)
    {
        double w = terminal.Width;
        var body = new Rect(0, 0, w, terminal.Height - 32);
        ctx.DrawRectangle(Paint.LcdBezel, Paint.ThinOutlinePen, body, 9, 9, Paint.ComponentShadow);
        var screen = new Rect(9, 9, w - 18, body.Height - 18);
        ctx.DrawRectangle(Paint.CodeBackground, Paint.ThinOutlinePen, screen, 5, 5);

        double y = screen.Y + 11;
        var lines = terminal.VisibleLines.ToList();
        using (ctx.PushClip(screen))
            for (int i = 0; i < lines.Count; i++, y += LineHeight)
            {
                string line = i == lines.Count - 1 ? TerminalWindow.WithCursor(lines[i], terminal.CursorColumn) : lines[i];
                if (line.Length > 0) TextCache.Draw(ctx, line, new Point(screen.X + 8, y), TextSize, Paint.TerminalText, TextAlign.Left, mono: true, flip: false);
            }

        // The adapter at the end of its cable, with a light for each direction.
        var plug = new Rect(terminal.GroundPin.LocalX - 18, body.Bottom + 3, terminal.TxD.LocalX - terminal.GroundPin.LocalX + 36, 18);
        ctx.DrawRectangle(Paint.DarkBody, Paint.ThinOutlinePen, plug, 3, 3);
        foreach (var pin in terminal.Terminals)
        {
            ctx.DrawLine(Paint.LeadMetalPen, new Point(pin.LocalX, plug.Bottom), new Point(pin.LocalX, pin.LocalY));
            bool lit = pin == terminal.TxD ? terminal.IsSending : pin == terminal.RxD && terminal.IsReceiving;
            TextCache.Draw(ctx, pin.Name, new Point(pin.LocalX, plug.Center.Y), 7.5, lit ? Paint.HighBrush : Paint.ChipPrint, weight: FontWeight.SemiBold, flip: flip);
        }
    }

    public static void DrawCrystalSymbol(DrawingContext ctx, Crystal crystal, bool flip)
    {
        double y = crystal.Terminals[0].LocalY;
        ctx.DrawLine(Paint.LeadPen, new Point(0, y), new Point(20, y));
        ctx.DrawLine(Paint.LeadPen, new Point(40, y), new Point(60, y));
        foreach (double x in new[] { 20.0, 40.0 }) ctx.DrawLine(Paint.LeadPen, new Point(x, y - 11), new Point(x, y + 11));
        ctx.DrawRectangle(Paint.ChipFill, Paint.LeadPen, new Rect(25, y - 13, 10, 26));
    }
}
