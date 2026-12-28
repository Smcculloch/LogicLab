using Avalonia;
using Avalonia.Headless.XUnit;

namespace LogicLab.App.Tests;

/// <summary>The window opens within the screen, so that its title bar can be reached.</summary>
public class ScreenFitTests
{
    private static readonly Size Frame = new(16, 39);

    [Theory]
    [InlineData(0, 0, 1920, 1020, 1.25)]     // 1920 x 1080 at 125 %, less the taskbar: 816 units high
    [InlineData(0, 0, 1366, 728, 1)]
    [InlineData(0, 0, 1366, 720, 1.5)]       // smaller than the usual least size
    [InlineData(1920, -165, 2560, 1392, 1)]  // a second screen, higher than the first
    [InlineData(-1920, 40, 1920, 1040, 1)]
    public void ACentredWindowEndsUpWithinTheScreen(int x, int y, int width, int height, double scaling)
    {
        var area = new PixelRect(x, y, width, height);
        var wanted = new Size(1440, 900);
        var outer = PixelSize.FromSize(new Size(wanted.Width + Frame.Width, wanted.Height + Frame.Height), scaling);
        var centred = new PixelPoint(x + (width - outer.Width) / 2, y + (height - outer.Height) / 2);

        var size = ScreenFit.Shrink(wanted, Frame, area, scaling);
        var framed = new Size(size.Width + Frame.Width, size.Height + Frame.Height);
        var place = ScreenFit.Place(centred, framed, area, scaling);
        Assert.True(area.Contains(new PixelRect(place, PixelSize.FromSize(framed, scaling))));
        Assert.True(size.Width <= wanted.Width && size.Height <= wanted.Height);
    }

    [Fact]
    public void AWindowThatFitsStaysAsItIs()
    {
        var area = new PixelRect(0, 0, 2560, 1392);
        Assert.Equal(new Size(1440, 900), ScreenFit.Shrink(new Size(1440, 900), Frame, area, 1));
        Assert.Equal(new PixelPoint(552, 226), ScreenFit.Place(new PixelPoint(552, 226), new Size(1456, 939), area, 1));
    }

    [AvaloniaFact]
    public void TheMainWindowShrinksToItsScreen()
    {
        var w = new MainWindow(null, new RecentFiles(Ui.TempStorePath()), new Preferences(Ui.TempStorePath()), new ChipLibrary(Ui.TempChipFolder()), new Recovery(Ui.TempRecoveryFolder())) { Width = 6000, Height = 5000 };
        w.Show();
        w.FollowsRealTime = false;
        Ui.Pump();
        var screen = w.Screens.ScreenFromWindow(w)!;
        Assert.True(w.ClientSize.Width * screen.Scaling <= screen.WorkingArea.Width, $"{w.ClientSize} on {screen.WorkingArea}");
        Assert.True(w.ClientSize.Height * screen.Scaling <= screen.WorkingArea.Height, $"{w.ClientSize} on {screen.WorkingArea}");
        Assert.True(screen.WorkingArea.Contains(w.Position));
        w.Close();
    }
}
