using Avalonia;
using Avalonia.Media;
using LogicLab.Core.Electronics;
using LogicLab.Core.Model;

namespace LogicLab.App.Rendering;

/// <summary>
/// Draws what too much current does to an LED: it glows too hot, pops with a flash and a puff of smoke, and is left
/// scorched and cracked. It all follows simulated time, so it pauses and slows down with the simulation.
/// </summary>
internal static class BurnRenderer
{
    private const double FlashSeconds = 0.18;
    private const double SmokeSeconds = 2.4;
    private const int Puffs = 6;

    /// <summary>What is left of a burnt lens's colour.</summary>
    public static Color Charred(Color color) => Paint.Mix(color, Paint.Scorch, 0.8);

    /// <summary>The marks on the LED itself, over its lens, in its own frame.</summary>
    public static void DrawDamage(DrawingContext ctx, LightEmittingDiode led, Point center, double radius)
    {
        if (led.Heat > 0.01)
        {
            double halo = radius * (1.6 + 1.2 * led.Heat);
            ctx.DrawEllipse(Paint.Radial(Paint.WithAlpha(Paint.Overheated, 0.85 * led.Heat), Paint.WithAlpha(Paint.Overheated, 0)), null, center, halo, halo);
            ctx.DrawEllipse(Paint.Radial(Paint.WithAlpha(Colors.White, 0.9 * led.Heat), Paint.WithAlpha(Paint.Overheated, 0.7 * led.Heat)), null, center, radius, radius);
        }
        if (!led.IsBurnt) return;

        double soot = radius * 1.9;
        ctx.DrawEllipse(Paint.Radial(Paint.WithAlpha(Paint.Scorch, 0.9), Paint.WithAlpha(Paint.Scorch, 0)), null, center, soot, soot);
        var crack = new Pen(new SolidColorBrush(Paint.Smoke, 0.75), radius / 9);
        Point At(double x, double y) => new(center.X + x * radius, center.Y + y * radius);
        ctx.DrawLine(crack, At(-0.65, -0.45), At(-0.1, -0.1));
        ctx.DrawLine(crack, At(-0.1, -0.1), At(0.1, 0.3));
        ctx.DrawLine(crack, At(0.1, 0.3), At(0.6, 0.5));
        ctx.DrawLine(crack, At(-0.1, -0.1), At(0.4, -0.55));
    }

    /// <summary>The flash and the smoke, in world coordinates above everything else: smoke rises whichever way the LED is turned.</summary>
    public static void DrawSmoke(DrawingContext ctx, LightEmittingDiode led)
    {
        double age = led.SecondsSinceBurnt;
        if (!led.IsBurnt || age > SmokeSeconds) return;
        var center = new Point(led.Bounds.Center.X, led.Bounds.Center.Y);
        if (age < FlashSeconds)
        {
            double left = 1 - age / FlashSeconds, size = 18 + 26 * (1 - left);
            ctx.DrawEllipse(Paint.Radial(Paint.WithAlpha(Colors.White, left), Paint.WithAlpha(Paint.Overheated, 0)), null, center, size, size);
        }
        for (int i = 0; i < Puffs; i++)
        {
            double t = (age - i * 0.16) / (SmokeSeconds - Puffs * 0.16);
            if (t is <= 0 or >= 1) continue;
            var at = new Point(center.X + Math.Sin(i * 2.1 + t * 4) * (2 + 7 * t), center.Y - 4 - 46 * t);
            double size = 4 + 11 * t, alpha = 0.8 * (1 - t) * Math.Min(1, t * 8);
            ctx.DrawEllipse(Paint.Radial(Paint.WithAlpha(Paint.Smoke, alpha), Paint.WithAlpha(Paint.Smoke, 0)), null, at, size, size);
        }
    }
}
