using LogicLab.Core.Electronics;

namespace LogicLab.App;

/// <summary>The window of a serial terminal, one for each.</summary>
public partial class MainWindow
{
    internal TerminalWindow OpenTerminal(SerialTerminal terminal)
    {
        if (active.Companions.OfType<TerminalWindow>().FirstOrDefault(w => w.Terminal == terminal) is { } open)
        {
            open.Activate();
            return open;
        }
        var window = new TerminalWindow(Current, terminal);
        active.Accompany(window);
        window.Closed += (_, _) => Canvas.Focus();
        window.Show(this);
        return window;
    }

    private void RefreshTerminals()
    {
        foreach (var document in documents)
            foreach (var window in document.Companions.OfType<TerminalWindow>())
            {
                window.IsRunning = running && document == active; // only the open tab simulates
                window.Refresh();
            }
    }
}
