using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using LogicLab.Core.Electronics;
using LogicLab.Core.Electronics.Computer;

namespace LogicLab.App.Tests;

/// <summary>The window that writes a real EEPROM, with a pretend writer on its port.</summary>
public class EepromWriterUiTests
{
    /// <summary>Answers as the Arduino program does. (EepromProgrammerTests runs the program itself.)</summary>
    private sealed class PretendWriter(byte[] chip) : IWriterPort
    {
        private readonly Queue<string> answers = new(["LogicLab EEPROM writer 1"]);

        public bool IsOpen { get; private set; } = true;

        /// <summary>Waits at this page, when set, until it is let go.</summary>
        public int HoldAt { get; init; } = -1;
        public SemaphoreSlim Held { get; } = new(0);
        public SemaphoreSlim Go { get; } = new(0);

        public void Send(string line)
        {
            if (line[0] == 'U')
            {
                answers.Enqueue("OK");
                return;
            }
            int at = Convert.ToInt32(line[2..6], 16);
            if (at == HoldAt)
            {
                Held.Release();
                Go.Wait(TimeSpan.FromSeconds(20));
            }
            if (line[0] == 'W')
            {
                Convert.FromHexString(line[7..135]).CopyTo(chip, at);
                answers.Enqueue("OK");
                return;
            }
            var page = chip.AsSpan(at, 64);
            int sum = (at >> 8) + (at & 255);
            foreach (byte b in page) sum += b;
            answers.Enqueue($"D {at:X4} {Convert.ToHexString(page)} {sum & 255:X2}");
        }

        public string? Receive(TimeSpan timeout) => answers.TryDequeue(out var line) ? line : null;
        public void Dispose() => IsOpen = false;
    }

    private static (MainWindow Window, Eeprom28C256 Rom, List<string> Ports) Open(Func<string, IWriterPort> open)
    {
        var w = Ui.Open();
        var ports = new List<string> { "COM3", "COM7" };
        w.WriterPorts = (() => [.. ports], open);
        w.Canvas.Workspace.Edit(() => w.Circuit().Add(new Eeprom28C256 { X = 100, Y = 100 }));
        return (w, w.Circuit().Components.OfType<Eeprom28C256>().Single(), ports);
    }

    private static async Task Finish(EepromWriterWindow window)
    {
        await window.Work;
        Ui.Pump();
    }

    [AvaloniaFact]
    public async Task AProgramGoesIntoTheChipAndBack()
    {
        var chip = new byte[Eeprom28C256.Size];
        string? opened = null;
        PretendWriter? writer = null;
        var (w, rom, ports) = Open(name =>
        {
            opened = name;
            return writer = new PretendWriter(chip);
        });
        var window = w.OpenEepromWriter(rom);
        Assert.Same(window, w.OpenEepromWriter(rom));
        Assert.False(window.WriteButton.IsEnabled); // two ports, and which one is for the user to say
        ports.Remove("COM3");
        window.FindPorts(null);
        Assert.Equal("COM7", window.Ports.SelectedItem);
        window.Snapshot("143-eeprom-writer");

        window.WriteButton.RaiseEvent(new(Button.ClickEvent));
        await Finish(window);
        Assert.Equal("COM7", opened);
        Assert.False(writer!.IsOpen); // the port is free again
        Assert.StartsWith("Done. 512 of 512", window.StatusText);
        Assert.Equal(rom.Contents.ToArray(), chip);
        window.WriteButton.RaiseEvent(new(Button.ClickEvent));
        await Finish(window);
        Assert.Contains("already held exactly this", window.StatusText);

        // Another program in the real chip comes onto the screen, and undo takes it back.
        string before = rom.Program;
        chip[0x100] ^= 0x5A;
        window.ReadButton.RaiseEvent(new(Button.ClickEvent));
        await Finish(window);
        Eeprom28C256 Rom() => w.Circuit().Components.OfType<Eeprom28C256>().Single();
        Assert.Equal(chip, Rom().Contents.ToArray());
        Assert.Contains("Read from a real chip", Rom().Program);
        w.Canvas.Workspace.Undo();
        Assert.Equal(before, Rom().Program);

        // The next time it begins with the port that worked.
        window.Close();
        ports.Insert(0, "COM3");
        window = w.OpenEepromWriter(Rom());
        Assert.Equal("COM7", window.Ports.SelectedItem);

        // A program with errors is not written.
        w.Canvas.Workspace.Edit(() => w.Circuit().SetProperty(Rom(), "Program", "  nonsense"));
        window.WriteButton.RaiseEvent(new(Button.ClickEvent));
        Assert.Contains("has errors", window.StatusText);
        window.Close();
    }

    [AvaloniaFact]
    public async Task ItCanBeStoppedAndSaysWhatWentWrong()
    {
        var writer = new PretendWriter(new byte[Eeprom28C256.Size]) { HoldAt = 0x400 };
        var (w, rom, ports) = Open(name => name == "COM7" ? writer : throw new EepromWriterException($"{name} is in use by another program."));
        var window = w.OpenEepromWriter(rom);
        window.Ports.SelectedItem = "COM7";
        window.WriteButton.RaiseEvent(new(Button.ClickEvent));
        Assert.True(await writer.Held.WaitAsync(TimeSpan.FromSeconds(20)));
        Ui.Pump();
        Assert.True(window.StopButton.IsVisible && !window.WriteButton.IsEnabled && !window.Ports.IsEnabled);
        window.Snapshot("144-eeprom-writing");
        window.StopButton.RaiseEvent(new(Button.ClickEvent));
        writer.Go.Release(100);
        await Finish(window);
        Assert.StartsWith("Stopped.", window.StatusText);
        Assert.False(writer.IsOpen);
        Assert.True(window.WriteButton.IsEnabled);

        window.Ports.SelectedItem = "COM3";
        window.WriteButton.RaiseEvent(new(Button.ClickEvent));
        await Finish(window);
        Assert.Equal("COM3 is in use by another program.", window.StatusText);
        ports.Clear();
        window.FindPorts(null);
        Assert.False(window.WriteButton.IsEnabled);
        window.Close();
    }

    [AvaloniaFact]
    public void TheArduinoProgramGetsAFolderOfItsName()
    {
        string folder = Directory.CreateTempSubdirectory("logiclab-sketch").FullName;
        try
        {
            string file = MainWindow.WriteSketch(folder);
            Assert.Equal(Path.Combine(folder, "LogicLabEepromWriter", "LogicLabEepromWriter.ino"), file);
            Assert.Contains("void setup()", File.ReadAllText(file));
            Assert.Equal(file, MainWindow.WriteSketch(Path.Combine(folder, "LogicLabEepromWriter")));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void AskingForPortsAndAWrongPortDoesNoHarm()
    {
        _ = SerialWriterPort.Names();
        Assert.Throws<EepromWriterException>(() => new SerialWriterPort(OperatingSystem.IsWindows() ? "COM250" : "/dev/ttyNOTHERE"));
    }
}
