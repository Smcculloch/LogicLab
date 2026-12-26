using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using LogicLab.App.Rendering;
using LogicLab.Core.Components;
using LogicLab.Core.Electronics;
using LogicLab.Core.Model;

namespace LogicLab.App.Controls;

/// <summary>Palette icon: gates and I/O are drawn for real, chips as a compact IC symbol.</summary>
public sealed class ComponentPreview : Control
{
    private static readonly RenderSettings PreviewSettings = new(ShowGateNames: false, ShowPinLabels: false);

    private Component? sample;
    private ChipDefinition? chipShown;
    private ComponentInfo? info;
    private CircuitStyle style;

    public string? TypeId
    {
        get => sample?.TypeId;
        set
        {
            info = value is null ? null : ComponentRegistry.Find(value);
            sample = info?.Create();
            if (sample is not null) Circuit.Shape(sample, style);
            InvalidateVisual();
        }
    }

    /// <summary>Shows a user-made chip, without building the circuit inside it.</summary>
    public ChipDefinition? Chip
    {
        get => chipShown;
        set
        {
            chipShown = value;
            InvalidateVisual();
        }
    }

    /// <summary>The kind of project the part is shown for: in a breadboard project, as the real part.</summary>
    public CircuitStyle Style
    {
        get => style;
        set
        {
            style = value;
            if (sample is not null) Circuit.Shape(sample, style);
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext ctx)
    {
        var size = Bounds.Size;
        if (chipShown is not null)
        {
            DrawChipIcon(ctx, chipShown.Name, chipShown.InputNames.Count(), chipShown.OutputNames.Count(), size, ComponentRegistry.CategoryMyChips);
            return;
        }
        if (sample is null) return;
        if (sample is Chip chip)
        {
            DrawChipIcon(ctx, chip.Title, chip.Inputs.Count, chip.Outputs.Count, size);
            return;
        }
        if (sample is DipPart mcu and not Lcd1602 && style == CircuitStyle.Schematic)
        {
            DrawChipIcon(ctx, info!.DisplayName, (mcu.Terminals.Count + 1) / 2, mcu.Terminals.Count / 2, size);
            return;
        }
        if (sample is Note)
        {
            DrawNoteIcon(ctx, size);
            return;
        }
        // Real-size parts are small (a resistor is 0.6 inch long), so they may be enlarged more.
        double scale = Math.Min(style == CircuitStyle.Breadboard ? 2.2 : 1.1, Math.Min((size.Width - 6) / sample.Width, (size.Height - 6) / sample.Height));
        var transform = Matrix.CreateTranslation(-sample.Width / 2, -sample.Height / 2)
                        * Matrix.CreateScale(scale, scale)
                        * Matrix.CreateTranslation(size.Width / 2, size.Height / 2);
        using (ctx.PushTransform(transform))
            ComponentRenderer.Draw(ctx, sample, PreviewSettings);
    }

    private void DrawChipIcon(DrawingContext ctx, string title, int leftPins, int rightPins, Size size, string? category = null)
    {
        var color = Paint.CategoryColor(category ?? info?.Category);
        double w = Math.Min(70, size.Width - 20), h = Math.Min(46, size.Height - 6);
        var body = new Rect((size.Width - w) / 2, (size.Height - h) / 2, w, h);

        var legPen = new Pen(new SolidColorBrush(Color.Parse("#8C9DB8")), 1.6);
        DrawLegs(ctx, legPen, body.Left, -7, body, Math.Min(leftPins, 5));
        DrawLegs(ctx, legPen, body.Right, 7, body, Math.Min(rightPins, 5));

        ctx.DrawRectangle(Paint.ChipFill, new Pen(new SolidColorBrush(Paint.Mix(color, Color.Parse("#6D7F9C"), 0.5)), 1.2), body, 5, 5, Paint.ComponentShadow);
        using (ctx.PushClip(new RoundedRect(body, 5)))
            ctx.DrawRectangle(new SolidColorBrush(color), null, new Rect(body.X, body.Y, body.Width, 3));

        // Fit the title on one line (shrink long names).
        double fontSize = 10;
        var ft = TextCache.Get(title, fontSize, Paint.TextBrush, FontWeight.Bold);
        if (ft.Width > w - 8) fontSize = Math.Max(7, fontSize * (w - 8) / ft.Width);
        TextCache.Draw(ctx, title, new Point(body.Center.X, body.Center.Y + 1.5), fontSize, Paint.TextBrush, weight: FontWeight.Bold);
    }

    private static void DrawLegs(DrawingContext ctx, IPen pen, double x, double dx, Rect body, int count)
    {
        for (int i = 0; i < count; i++)
        {
            double y = body.Top + body.Height * (i + 1) / (count + 1);
            ctx.DrawLine(pen, new Point(x, y), new Point(x + dx, y));
        }
    }

    private static readonly IBrush NoteIconText = new SolidColorBrush(Color.Parse("#F3E2AE"));

    private static void DrawNoteIcon(DrawingContext ctx, Size size)
    {
        var rect = new Rect(size.Width / 2 - 30, size.Height / 2 - 18, 60, 36);
        ctx.DrawRectangle(new SolidColorBrush(Color.Parse("#FFD166"), 0.1), new Pen(new SolidColorBrush(Color.Parse("#FFD166"), 0.5), 1, new DashStyle([4, 3], 0)), rect, 5, 5);
        TextCache.Draw(ctx, "Aa", rect.Center, 16, NoteIconText, weight: FontWeight.SemiBold);
    }
}
