using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using LogicLab.Core.Electronics;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;

namespace LogicLab.App.Tests;

/// <summary>The window of a serial terminal: a screen that shows what comes in, and a keyboard.</summary>
public class TerminalUiTests
{
    private static void Advance(MainWindow w, double seconds)
    {
        for (double t = 0; t < seconds; t += 0.015) w.Canvas.Workspace.Simulator.Run(0.015);
    }

    [AvaloniaFact]
    public void YouTypeInItsWindow()
    {
        var w = Ui.Open();
        // Its own output comes back to it.
        w.Canvas.Workspace.Edit(() =>
        {
            var added = w.Circuit().Add(new SerialTerminal { X = 200, Y = 100, Label = "Loop" });
            w.Circuit().Connect(added.TxD, added.RxD);
        });
        Ui.Pump();
        SerialTerminal Terminal() => w.Circuit().Components.OfType<SerialTerminal>().Single();
        Advance(w, 0.03);

        var at = w.At(350, 200);
        w.Click(at);
        w.CanvasClick(at, 2);
        Ui.Pump();
        var window = Assert.Single(w.OwnedWindows.OfType<TerminalWindow>());
        Assert.Equal("Loop", window.Title);
        Assert.Same(window, w.OpenTerminal(Terminal())); // one window for each

        window.KeyTextInput("Hi R");                      // R would rotate the part, were it typed on the canvas
        window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
        window.KeyTextInput("!");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        window.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, null);
        Assert.Equal(8, Terminal().Waiting + (Terminal().IsSending ? 1 : 0));
        Assert.Contains("waiting to go out", window.StatusText);
        Advance(w, 1.3);
        window.Refresh();
        Assert.Equal("Hi !", Terminal().Lines[0]);
        Assert.Equal(0, Terminal().Rotation);
        Assert.StartsWith("Hi !", window.ShownText);
        Assert.Contains("300 baud", window.StatusText);

        // Undo replaces the parts, and the window finds its terminal again.
        w.Canvas.Workspace.Edit(() => w.Circuit().SetProperty(Terminal(), "Baud", "1200"));
        w.Canvas.Workspace.Undo();
        window.Refresh();
        Assert.Same(Terminal(), window.Terminal);
        w.Canvas.Workspace.Undo();
        window.Refresh();
        Assert.Contains("no longer", window.StatusText);

        w.OpenExample(ExampleCircuits.All.Single(e => e.Name == "Half Adder"));
        Assert.Equal([], w.Circuit().Components.OfType<SerialTerminal>());
        window.Close();
    }

    [AvaloniaFact]
    public void TheComputerAnswersOnTheScreen()
    {
        var w = Ui.Open();
        w.OpenExample(ExampleCircuits.All.Single(e => e.Name == "6502 Computer: Serial Terminal"));
        Ui.Pump();
        var terminal = w.Circuit().Components.OfType<SerialTerminal>().Single();
        for (int i = 0; i < 200 && terminal.Lines[0].Length < 6; i++) Advance(w, 0.015);
        Assert.StartsWith("Hello!", terminal.Lines[0]);
        w.Snapshot("140-serial-terminal");
        w.Canvas.Select([terminal]);
        w.Canvas.Reveal(terminal);
        var window = w.OpenTerminal(terminal);
        window.Refresh();
        w.Snapshot("141-serial-terminal-near");
        window.Snapshot("142-terminal-window");
        Assert.StartsWith("Hello!", window.ShownText);
    }
}
