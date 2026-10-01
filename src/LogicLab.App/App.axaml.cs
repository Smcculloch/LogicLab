using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace LogicLab.App;

public partial class App : Application
{
    public override void Initialize()
    {
        Rendering.ComponentRenderer.ResetCaches();
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow(desktop.Args?.FirstOrDefault(File.Exists));
        base.OnFrameworkInitializationCompleted();
    }
}
