using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using LogicLab.App.Rendering;
using LogicLab.Core.Electronics.Computer;

namespace LogicLab.App;

/// <summary>
/// Writes the program of an EEPROM into a real one, through an Arduino on a USB port, and tells how to build that writer. The ports
/// come from outside, so that tests need none.
/// </summary>
public sealed class EepromWriterWindow : Window
{
    private readonly Func<byte[]?> image;
    private readonly Func<IReadOnlyList<string>> names;
    private readonly Func<string, IWriterPort> open;
    private readonly ComboBox ports = new() { MinWidth = 190, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ProgressBar bar = new() { Minimum = 0, Maximum = 1, Height = 6, IsVisible = false };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, FontSize = 13 };
    private readonly Button write, read, stop, again;
    private CancellationTokenSource? cancel;

    /// <param name="image">The 32 KiB to write, or null if the program has errors.</param>
    /// <param name="names">Looks for ports.</param>
    /// <param name="open">Opens the port of that name.</param>
    /// <param name="lastPort">The port used the last time.</param>
    public EepromWriterWindow(Func<byte[]?> image, Func<IReadOnlyList<string>> names, Func<string, IWriterPort> open, string? lastPort)
    {
        this.image = image;
        this.names = names;
        this.open = open;
        Title = "Write a real EEPROM";
        Width = 560;
        Height = 720;
        MinWidth = 420;
        MinHeight = 320;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        write = Action("Write to the chip", () => Work = WriteChip(), primary: true);
        read = Action("Read the chip", () => Work = ReadChip());
        ToolTip.SetTip(read, "Puts what is in the real chip into the one on the screen. Undo brings back what was there");
        stop = Action("Stop", () => cancel?.Cancel());
        stop.IsVisible = false;
        again = Action("Look again", () => FindPorts(null));
        ports.SelectionChanged += (_, _) => Update();
        DockPanel.SetDock(again, Dock.Right);
        again.Margin = new Thickness(8, 0, 0, 0);

        var list = new StackPanel { Spacing = 12, Margin = new Thickness(18, 16) };
        list.Children.Add(Card("Write",
            Text("Puts the program into a real 28C256, through an Arduino with two shift registers beside it. Only what differs is written, and all of it is read back to check."),
            new TextBlock { Text = "The Arduino's port", Classes = { "dim" }, FontSize = 12 },
            new DockPanel { Children = { again, ports } },
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { write, read, stop } },
            bar, status));

        var sketch = Action("Save the Arduino program…", () => SketchRequested?.Invoke(this, EventArgs.Empty));
        list.Children.Add(Card("What you need", [.. EepromProgrammer.Parts.Select(p => (Control)Text("•  " + p))]));
        list.Children.Add(Card("Build it once",
            Text("1.  Leave the USB cable out. Push the three chips into the breadboard, each across the gap in the middle, with the notch to the left. Pin 1 is then the first at the bottom left, and the numbers go round against the clock."),
            Text("2.  Make the wires below. The 10 kΩ resistor goes from A0 to 5V: it keeps the chip from being written while the Arduino starts."),
            Text("3.  Save the Arduino program and open it in the Arduino IDE (free, from arduino.cc). Plug in the cable, choose your board and its port, and press Upload. If a Nano does not take it, choose the processor “ATmega328P (Old Bootloader)”."),
            sketch,
            Text("4.  Close the Arduino IDE's Serial Monitor if it is open, choose the port above, and write. Take the cable out before you put in or take out the EEPROM.")));
        list.Children.Add(Card("The wires", WireTable()));
        Content = new ScrollViewer { Content = list, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && cancel is null) Close();
        };
        Closing += (_, _) => cancel?.Cancel(); // it ends after the page it is at, which does the chip no harm
        ScreenFit.Keep(this);
        FindPorts(lastPort);
    }

    /// <summary>The chip was read: its 32 KiB.</summary>
    public event EventHandler<byte[]>? ChipRead;

    /// <summary>The user wants the Arduino program in a file.</summary>
    public event EventHandler? SketchRequested;

    /// <summary>A port worked: to begin with the next time.</summary>
    public event EventHandler<string>? PortWorked;

    /// <summary>The writing or reading that is going on, or the last one.</summary>
    internal Task Work { get; private set; } = Task.CompletedTask;

    internal ComboBox Ports => ports;
    internal Button WriteButton => write;
    internal Button ReadButton => read;
    internal Button StopButton => stop;
    internal string StatusText => status.Text ?? "";

    // ---- Ports --------------------------------------------------------------------------------

    internal void FindPorts(string? wanted)
    {
        wanted ??= ports.SelectedItem as string;
        var found = names();
        ports.ItemsSource = found;
        ports.PlaceholderText = found.Count == 0 ? "No port found: plug in the Arduino" : "Choose a port";
        // With one port there is nothing to choose.
        ports.SelectedItem = wanted is not null && found.Contains(wanted) ? wanted : found.Count == 1 ? found[0] : null;
        Update();
    }

    private void Update()
    {
        bool busy = cancel is not null;
        write.IsEnabled = read.IsEnabled = !busy && ports.SelectedItem is string;
        ports.IsEnabled = again.IsEnabled = !busy;
        stop.IsVisible = bar.IsVisible = busy;
    }

    // ---- Work ---------------------------------------------------------------------------------

    private Task WriteChip()
    {
        if (image() is not { } bytes)
        {
            Say("The program has errors, so there is nothing to write yet. Mend them first.", Paint.ErrorBrush);
            return Task.CompletedTask;
        }
        return Run((programmer, progress, token) =>
        {
            int pages = programmer.Write(bytes, progress, token);
            return () => Say(pages == 0
                ? "The chip already held exactly this program. Nothing had to be written."
                : $"Done. {pages} of 512 pages differed and were written, and the whole chip is as it should be. Take out the USB cable before you take out the chip.", Paint.HighBrush);
        });
    }

    private Task ReadChip() => Run((programmer, progress, token) =>
    {
        var bytes = programmer.Read(progress, token);
        return () =>
        {
            Say("Read. What was in the chip is now in the one on the screen.", Paint.HighBrush);
            ChipRead?.Invoke(this, bytes);
        };
    });

    private async Task Run(Func<EepromProgrammer, IProgress<WriterProgress>, CancellationToken, Action> work)
    {
        if (cancel is not null || ports.SelectedItem is not string name) return;
        cancel = new CancellationTokenSource();
        var token = cancel.Token;
        bar.Value = 0;
        Update();
        Say("Waiting for the Arduino to start…", Paint.TextBrush);
        var progress = new Progress<WriterProgress>(p =>
        {
            if (cancel?.Token != token) return; // a late one, after the end
            bar.Value = p.Fraction;
            Say($"{p.Doing}: {p.Fraction * 100:0}%", Paint.TextBrush);
        });
        try
        {
            var finish = await Task.Run(() =>
            {
                using var port = open(name);
                var programmer = new EepromProgrammer(port);
                programmer.Connect(token);
                return work(programmer, progress, token);
            }, token);
            EndWork();
            PortWorked?.Invoke(this, name);
            finish();
        }
        catch (OperationCanceledException)
        {
            EndWork();
            Say("Stopped. If it was writing, the chip holds part of the program: writing again goes on from there.", Paint.TextBrush);
        }
        catch (EepromWriterException ex)
        {
            EndWork();
            Say(ex.Message, Paint.ErrorBrush);
        }
    }

    private void EndWork()
    {
        cancel?.Dispose();
        cancel = null;
        Update();
    }

    private void Say(string text, IBrush brush)
    {
        status.Text = text;
        status.Foreground = brush;
    }

    // ---- Looks --------------------------------------------------------------------------------

    /// <summary>The wires, by the part they come from.</summary>
    private static Control WireTable()
    {
        var table = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*"), ColumnSpacing = 18, RowSpacing = 3 };
        void Row(string from, string to, string what, bool isHead = false)
        {
            int row = table.RowDefinitions.Count;
            table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            foreach (var (text, column) in new[] { (from, 0), (to, 1), (what, 2) })
            {
                var cell = new TextBlock { Text = text, FontSize = 12, TextWrapping = column == 2 ? TextWrapping.Wrap : TextWrapping.NoWrap };
                if (isHead || column == 2) cell.Classes.Add("dim");
                if (!isHead && column < 2) cell.FontFamily = TextCache.MonoFont;
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, column);
                table.Children.Add(cell);
            }
        }
        static string End(string part, string pin) => part == EepromProgrammer.Arduino ? $"{part} {pin}" : $"{part} pin {pin}";
        Row("From", "To", "", isHead: true);
        foreach (var wire in EepromProgrammer.Wires) Row(End(wire.From, wire.FromPin), End(wire.To, wire.ToPin), wire.What);
        return table;
    }

    private static Border Card(string title, params Control[] rows)
    {
        var body = new StackPanel { Spacing = 8, Children = { new TextBlock { Text = title.ToUpperInvariant(), Classes = { "section" } } } };
        body.Children.AddRange(rows);
        return new Border { Classes = { "card" }, Child = body };
    }

    private static TextBlock Text(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = Paint.TextBrush };

    private static Button Action(string text, Action click, bool primary = false)
    {
        var button = new Button { Content = text, CornerRadius = new CornerRadius(7), Padding = new Thickness(14, 6) };
        if (primary) button.Classes.Add("primary");
        button.Click += (_, _) => click();
        return button;
    }
}
