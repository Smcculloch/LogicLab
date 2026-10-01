using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LogicLab.App.Controls;
using LogicLab.Core.Model;

[assembly: Avalonia.Headless.AvaloniaTestApplication(typeof(LogicLab.App.Tests.TestApp))]

namespace LogicLab.App.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
        .WithInterFont();
}

/// <summary>Drives the real main window through simulated mouse and keyboard input.</summary>
internal static class Ui
{
    /// <summary>Temp location for a recent-files store, so tests never touch the real user settings.</summary>
    public static string TempStorePath() =>
        Path.Combine(Path.GetTempPath(), "logiclab-tests", $"{Guid.NewGuid():N}.json");

    public static MainWindow Open(RecentFiles? recent = null)
    {
        var window = new MainWindow(null, recent ?? new RecentFiles(TempStorePath())) { Width = 1440, Height = 900 };
        window.Show();
        Pump();
        return window;
    }

    public static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    public static LogicLab.Core.Model.Circuit Circuit(this MainWindow w) => w.Canvas.Workspace.Circuit;

    public static Point Center(this Visual visual, Visual relativeTo) =>
        visual.TranslatePoint(new Point(visual.Bounds.Width / 2, visual.Bounds.Height / 2), relativeTo)!.Value;

    /// <summary>Window coordinates of a point in circuit (world) space.</summary>
    public static Point At(this MainWindow w, Point2 world) =>
        w.Canvas.TranslatePoint(w.Canvas.WorldToScreen(world), w)!.Value;

    public static Point At(this MainWindow w, double x, double y) => w.At(new Point2(x, y));

    public static Border Tile(this MainWindow w, string typeId) =>
        w.Palette.GetVisualDescendants().OfType<ComponentPreview>()
            .First(p => p.TypeId == typeId)
            .FindAncestorOfType<Border>()!;

    /// <summary>Types into the palette search box.</summary>
    public static void Search(this MainWindow w, string text)
    {
        w.Palette.GetVisualDescendants().OfType<TextBox>().First().Text = text;
        Pump();
    }

    public static void Click(this MainWindow w, Point p, KeyModifiers modifiers = KeyModifiers.None)
    {
        var raw = ToRaw(modifiers);
        w.MouseMove(p, raw);
        w.MouseDown(p, MouseButton.Left, raw);
        w.MouseUp(p, MouseButton.Left, raw);
        Pump();
    }

    public static void Drag(this MainWindow w, Point from, Point to, MouseButton button = MouseButton.Left, int steps = 12)
    {
        w.MouseMove(from);
        w.MouseDown(from, button);
        for (int i = 1; i <= steps; i++)
            w.MouseMove(new Point(from.X + (to.X - from.X) * i / steps, from.Y + (to.Y - from.Y) * i / steps));
        w.MouseUp(to, button);
        Pump();
    }

    public static void Key(this MainWindow w, Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        w.KeyPress(key, ToRaw(modifiers), PhysicalKey.None, null);
        w.KeyRelease(key, ToRaw(modifiers), PhysicalKey.None, null);
        Pump();
    }

    private static RawInputModifiers ToRaw(KeyModifiers m) =>
        (m.HasFlag(KeyModifiers.Control) ? RawInputModifiers.Control : 0) |
        (m.HasFlag(KeyModifiers.Shift) ? RawInputModifiers.Shift : 0) |
        (m.HasFlag(KeyModifiers.Alt) ? RawInputModifiers.Alt : 0);

    /// <summary>Saves a frame when LOGICLAB_SCREENSHOTS names a folder (for visual review).</summary>
    public static void Snapshot(this MainWindow w, string name)
    {
        var dir = Environment.GetEnvironmentVariable("LOGICLAB_SCREENSHOTS");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        Pump();
        using WriteableBitmap? frame = w.CaptureRenderedFrame();
        frame?.Save(Path.Combine(dir, name + ".png"), PngBitmapEncoderOptions.Default);
    }
}
