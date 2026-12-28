using System.Collections.Concurrent;
using System.Diagnostics;
using LogicLab.Core.Electronics;
using LogicLab.Core.Electronics.Computer;

namespace LogicLab.Core.Tests;

/// <summary>
/// A test that needs a C++ compiler, to run the Arduino program on this computer: g++ or clang++ on the path, or the one that
/// the environment variable LOGICLAB_CXX names. Without it the test is skipped. CI has it on Linux.
/// </summary>
public sealed class CompilerFactAttribute : FactAttribute
{
    public CompilerFactAttribute()
    {
        if (PretendArduino.Compiler is null) Skip = "There is no C++ compiler.";
    }
}

/// <summary>The real Arduino program on a pretend Arduino, with a pretend chip (Files/ArduinoHost.cpp).</summary>
internal sealed class PretendArduino : IWriterPort
{
    public static string? Compiler { get; } = Environment.GetEnvironmentVariable("LOGICLAB_CXX") is { Length: > 0 } named ? named
        : (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Where(d => d.Length > 0)
            .SelectMany(d => new[] { "g++", "clang++" }.Select(n => Path.Combine(d, OperatingSystem.IsWindows() ? n + ".exe" : n))).FirstOrDefault(File.Exists);

    private static readonly Lazy<string> Program = new(() =>
    {
        string folder = Directory.CreateTempSubdirectory("logiclab-arduino").FullName;
        File.WriteAllText(Path.Combine(folder, "sketch.ino"), EepromProgrammer.Sketch);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Files", "ArduinoHost.cpp"), Path.Combine(folder, "host.cpp"));
        string program = Path.Combine(folder, "host.exe");
        var start = new ProcessStartInfo(Compiler!, ["-std=c++17", "-O1", "host.cpp", "-o", "host.exe"]) { WorkingDirectory = folder, RedirectStandardError = true };
        using var compile = Process.Start(start)!;
        string errors = compile.StandardError.ReadToEnd();
        compile.WaitForExit();
        Assert.True(compile.ExitCode == 0, errors);
        return program;
    });

    private readonly Process process;
    private readonly string file = Path.GetTempFileName();
    private readonly BlockingCollection<string> lines = [];

    public PretendArduino(byte[] contents, params string[] options)
    {
        File.WriteAllBytes(file, contents);
        process = Process.Start(new ProcessStartInfo(Program.Value, [file, .. options]) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
        process.ErrorDataReceived += (_, e) => Errors += e.Data;
        process.BeginErrorReadLine();
        var output = process.StandardOutput;
        new Thread(() =>
        {
            while (output.ReadLine() is { } line) lines.Add(line);
            lines.CompleteAdding();
        }) { IsBackground = true }.Start();
    }

    public string Errors { get; private set; } = "";

    /// <summary>Turns up in a line on the way, once: noise.</summary>
    public Func<string, string>? Noise { get; set; }

    public void Send(string line)
    {
        if (Noise is { } noise) line = noise(line);
        process.StandardInput.Write(line + "\n");
        process.StandardInput.Flush();
    }

    public string? Receive(TimeSpan timeout) => lines.TryTake(out var line, timeout) ? line : null;

    /// <summary>Switches off, and gives what the chip holds.</summary>
    public byte[] Finish()
    {
        process.StandardInput.Close();
        Assert.True(process.WaitForExit(10_000));
        Assert.True(process.ExitCode == 0, Errors);
        return File.ReadAllBytes(file);
    }

    public void Dispose()
    {
        if (!process.HasExited) process.Kill();
        process.Dispose();
        File.Delete(file);
    }
}

/// <summary>Writing real EEPROMs through an Arduino, as far as that can be tested without one.</summary>
public class EepromProgrammerTests
{
    private static byte[] Random(int seed)
    {
        var bytes = new byte[Eeprom28C256.Size];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    private static byte[] Hello => new Eeprom28C256().Contents.ToArray();

    private static byte[] Blank
    {
        get
        {
            var bytes = new byte[Eeprom28C256.Size];
            Array.Fill(bytes, (byte)0xFF);
            return bytes;
        }
    }

    [CompilerFact]
    public void AProgramGoesIntoANewChipAndBack()
    {
        using var arduino = new PretendArduino(Blank);
        var programmer = new EepromProgrammer(arduino);
        programmer.Connect();
        int pages = Hello.Chunk(EepromProgrammer.PageSize).Count(p => p.Any(b => b != 0xFF));
        Assert.InRange(pages, 2, 20);
        Assert.Equal(pages, programmer.Write(Hello));
        Assert.Equal(Hello, programmer.Read());
        Assert.Equal(0, programmer.Write(Hello)); // it holds that already
        Assert.Equal(Hello, arduino.Finish());
    }

    [CompilerFact]
    public void EveryByteIsWrittenAlsoOverAnOldProtectedProgram()
    {
        using var arduino = new PretendArduino(Random(1), "protected");
        var programmer = new EepromProgrammer(arduino);
        programmer.Connect();
        Assert.Equal(512, programmer.Write(Random(2)));
        Assert.Equal(Random(2), arduino.Finish());
    }

    [CompilerFact]
    public void AChipWithoutProtectionIsRightInTheEndToo()
    {
        // It takes the unlock commands for data, in pages that may have been compared already.
        var wanted = Blank;
        wanted[0x7000] = 1;
        using var arduino = new PretendArduino(Blank, "noprotect");
        var programmer = new EepromProgrammer(arduino);
        programmer.Connect();
        programmer.Write(wanted);
        Assert.Equal(wanted, arduino.Finish());
    }

    [CompilerFact]
    public void ItSaysWhatIsWrongWithTheChip()
    {
        using (var arduino = new PretendArduino(Blank, "absent"))
        {
            var programmer = new EepromProgrammer(arduino);
            programmer.Connect();
            var error = Assert.Throws<EepromWriterException>(() => programmer.Write(Hello));
            Assert.Contains("may not be answering", error.Message);
        }
        using (var arduino = new PretendArduino(Random(1), "readonly"))
        {
            var programmer = new EepromProgrammer(arduino);
            programmer.Connect();
            var error = Assert.Throws<EepromWriterException>(() => programmer.Write(Hello));
            Assert.Contains($"${Hello[0]:X2} at $0000: it gives ${Random(1)[0]:X2}", error.Message);
        }
    }

    [CompilerFact]
    public void NoiseOnTheLineIsNoticed()
    {
        using var arduino = new PretendArduino(Blank);
        int count = 0;
        // Now and then a digit changes, a character is lost, or a line does not come over.
        arduino.Noise = line => ++count % 7 == 0 && line.Length > 20 ? line[..12] + (line[12] == '0' ? '1' : '0') + line[13..]
            : count % 11 == 0 ? line.Remove(3, 1) : line;
        var programmer = new EepromProgrammer(arduino);
        programmer.Connect();
        programmer.Write(Hello);
        Assert.Equal(Hello, arduino.Finish());
    }

    // ---- Without the Arduino program ------------------------------------------------------------

    private sealed class Script(params string?[] answers) : IWriterPort
    {
        private readonly Queue<string?> left = new(answers);
        public List<string> Sent { get; } = [];
        public void Send(string line) => Sent.Add(line);
        public string? Receive(TimeSpan timeout) => left.TryDequeue(out var line) ? line : null;
        public void Dispose() { }
    }

    [Fact]
    public void ItWaitsForTheArduinoToStart()
    {
        var slow = new Script(null, null, "\u0002\u00FFLogicLab EEPROM writer 1");
        new EepromProgrammer(slow).Connect();
        Assert.Empty(slow.Sent); // it does not talk to the boot loader

        var silent = new Script();
        Assert.Contains("does not answer", Assert.Throws<EepromWriterException>(() => new EepromProgrammer(silent).Connect()).Message);
        Assert.All(silent.Sent, s => Assert.Equal("?", s));
        Assert.Contains("version 7", Assert.Throws<EepromWriterException>(() => new EepromProgrammer(new Script("LogicLab EEPROM writer 7")).Connect()).Message);
        Assert.Contains("stopped answering", Assert.Throws<EepromWriterException>(() => new EepromProgrammer(new Script()).Read()).Message);
    }

    [Fact]
    public void TheWiresGoToTheRightPins()
    {
        // The pins by name, from the same chips on LogicLab's breadboard.
        var eeprom = new Eeprom28C256().PinStates.ToDictionary(p => p.Number.ToString(), p => p.Name.TrimEnd('\u0305').Replace("\u0305", ""));
        var register = new Ic74595().PinStates.ToDictionary(p => p.Number.ToString(), p => p.Name.Replace("\u0305", ""));
        string Name(string part, string pin) => part switch
        {
            EepromProgrammer.Chip => eeprom[pin],
            EepromProgrammer.First or EepromProgrammer.Second => register[pin],
            _ => pin,
        };
        var wires = EepromProgrammer.Wires.Select(w => (w.From, A: Name(w.From, w.FromPin), w.To, B: Name(w.To, w.ToPin))).ToList();
        string From(string part, string pin) => Assert.Single(wires, w => w.To == part && w.B == pin) is var w ? $"{w.From} {w.A}" : "";

        for (int i = 0; i < 15; i++)
            Assert.Equal($"{(i < 8 ? EepromProgrammer.First : EepromProgrammer.Second)} Q{"ABCDEFGH"[i % 8]}", From(EepromProgrammer.Chip, $"A{i}"));
        for (int i = 0; i < 8; i++) Assert.Equal($"Arduino D{5 + i}", From(EepromProgrammer.Chip, $"D{i}"));
        Assert.Equal($"{EepromProgrammer.Second} QH", From(EepromProgrammer.Chip, "OE"));
        Assert.Equal("Arduino A0", From(EepromProgrammer.Chip, "WE"));
        Assert.Equal("Arduino GND", From(EepromProgrammer.Chip, "CE"));
        Assert.Equal("Arduino D2", From(EepromProgrammer.First, "SER"));
        Assert.Equal($"{EepromProgrammer.First} QH'", From(EepromProgrammer.Second, "SER"));
        foreach (string part in new[] { EepromProgrammer.First, EepromProgrammer.Second })
        {
            Assert.Equal(("Arduino D3", "Arduino D4", "Arduino GND", "Arduino 5V"), (From(part, "SRCLK"), From(part, "RCLK"), From(part, "OE"), From(part, "SRCLR")));
            Assert.Equal(("Arduino 5V", "Arduino GND"), (From(part, "VCC"), From(part, "GND")));
        }
        // Every pin of the EEPROM has a wire, and every pin is wired once.
        Assert.Equal(28, wires.Count(w => w.To == EepromProgrammer.Chip));
        Assert.Equal(wires.Count, wires.Select(w => (w.To, w.B)).Distinct().Count());
    }

    [Fact]
    public void TheArduinoProgramAgreesWithTheWires()
    {
        string sketch = EepromProgrammer.Sketch;
        Assert.Contains($"LogicLab EEPROM writer 1\"", sketch);
        Assert.Contains($"Serial.begin({EepromProgrammer.BaudRate})", sketch);
        foreach (string line in new[] { "D2        data", "D3        shift clock", "D4        output clock", "D5 - D12  the EEPROM's data", "A0        the EEPROM's WE" })
            Assert.Contains(line, sketch);
    }
}
