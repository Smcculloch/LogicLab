using Avalonia;
using Avalonia.Controls;

namespace LogicLab.App;

/// <summary>
/// Keeps a window on its screen. A size that suits one computer is too tall for another, or for the same one with its
/// display scaled up, and a centred window that is too tall has its title bar above the top edge, out of reach.
/// </summary>
internal static class ScreenFit
{
    /// <summary>Room for a title bar and borders while the window is not there yet to ask.</summary>
    private static readonly Size UsualFrame = new(16, 40);

    /// <summary>Makes the window small enough before it is shown, and corrects it once it is clear which screen it is on.</summary>
    public static void Keep(Window window)
    {
        if (window.Screens.Primary is { } primary)
            Resize(window, Shrink(new Size(window.Width, window.Height), UsualFrame, primary.WorkingArea, primary.Scaling));
        window.Opened += (_, _) => Correct(window);
    }

    private static void Correct(Window window)
    {
        // Not every platform knows the screen of a window that has only just opened.
        if (window.WindowState != WindowState.Normal || (window.Screens.ScreenFromWindow(window) ?? window.Screens.Primary) is not { } screen) return;
        var client = window.ClientSize;
        var frame = window.FrameSize is { } outer ? new Size(Math.Max(0, outer.Width - client.Width), Math.Max(0, outer.Height - client.Height)) : default;
        var size = Shrink(client, frame, screen.WorkingArea, screen.Scaling);
        if (size != client) Resize(window, size);
        var position = Place(window.Position, new Size(size.Width + frame.Width, size.Height + frame.Height), screen.WorkingArea, screen.Scaling);
        if (position != window.Position) window.Position = position;
    }

    private static void Resize(Window window, Size size)
    {
        window.MinWidth = Math.Min(window.MinWidth, size.Width);
        window.MinHeight = Math.Min(window.MinHeight, size.Height);
        window.Width = size.Width;
        window.Height = size.Height;
    }

    /// <summary>The size of a window's contents, reduced if need be so that they and the frame fit in the area (in pixels).</summary>
    internal static Size Shrink(Size client, Size frame, PixelRect area, double scaling) => new(
        Math.Min(client.Width, Math.Max(1, Math.Floor(area.Width / scaling - frame.Width))),
        Math.Min(client.Height, Math.Max(1, Math.Floor(area.Height / scaling - frame.Height))));

    /// <summary>The nearest place where all of the window is in the area, its top left corner above all.</summary>
    internal static PixelPoint Place(PixelPoint position, Size outer, PixelRect area, double scaling)
    {
        var size = PixelSize.FromSize(outer, scaling);
        return new PixelPoint(
            Math.Max(area.X, Math.Min(position.X, area.Right - size.Width)),
            Math.Max(area.Y, Math.Min(position.Y, area.Bottom - size.Height)));
    }
}
