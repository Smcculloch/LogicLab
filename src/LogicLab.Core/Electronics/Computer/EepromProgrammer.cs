using System.Globalization;
using System.Text;

namespace LogicLab.Core.Electronics.Computer;

/// <summary>The line to an Arduino that runs <see cref="EepromProgrammer.Sketch"/>: lines of text both ways.</summary>
public interface IWriterPort : IDisposable
{
    void Send(string line);

    /// <summary>The next line without its end, or null if none came in time.</summary>
    string? Receive(TimeSpan timeout);
}

/// <summary>Something went wrong with the chip or its writer. The message is for the user.</summary>
public sealed class EepromWriterException(string message) : Exception(message);

/// <summary>What is being done, and how far it is, from 0 to 1.</summary>
public readonly record struct WriterProgress(string Doing, double Fraction);

/// <summary>
/// Writes a real 28C256 through an Arduino with two shift registers. The Arduino runs <see cref="Sketch"/>, which knows a page
/// of 64 bytes at a time; this decides which pages differ, writes those and reads each one back.
/// </summary>
public sealed class EepromProgrammer(IWriterPort port)
{
    public const int PageSize = 64;

    /// <summary>The Arduino program's name: the Arduino IDE wants it in a folder of the same name.</summary>
    public const string SketchName = "LogicLabEepromWriter";
    public const int BaudRate = 115200;

    private const string Greeting = "LogicLab EEPROM writer ";
    private const string Version = "1";
    private const int Tries = 3;

    /// <summary>The pages that hold $5555 and $2AAA, which a chip without write protection takes the unlock commands for data at.</summary>
    private static readonly int[] UnlockPages = [0x5540, 0x2A80];

    /// <summary>The source of the Arduino program.</summary>
    public static string Sketch
    {
        get
        {
            using var stream = typeof(EepromProgrammer).Assembly.GetManifestResourceStream(SketchName + ".ino")!;
            return new StreamReader(stream).ReadToEnd().ReplaceLineEndings("\n");
        }
    }

    /// <summary>Waits for the Arduino, which starts again when the port is opened and greets when it is ready.</summary>
    public void Connect(CancellationToken cancel = default)
    {
        for (int i = 0; i < 12; i++)
        {
            cancel.ThrowIfCancellationRequested();
            // At first only listen: its boot loader could take what we send for a new program.
            if (i is 4 or 7 or 10) port.Send("?");
            if (port.Receive(TimeSpan.FromSeconds(1)) is not { } line || line.IndexOf(Greeting, StringComparison.Ordinal) is not (>= 0 and var at)) continue;
            string version = line[(at + Greeting.Length)..].Trim();
            if (version != Version)
                throw new EepromWriterException($"The Arduino has version {version} of the writer program, and this LogicLab needs version {Version}. Save the Arduino program again and upload it.");
            return;
        }
        throw new EepromWriterException("The Arduino does not answer. Is this its port, and has the writer program been uploaded to it? Close the Arduino IDE's Serial Monitor: only one program can use the port.");
    }

    /// <summary>Everything in the chip.</summary>
    public byte[] Read(IProgress<WriterProgress>? progress = null, CancellationToken cancel = default)
    {
        var bytes = new byte[Eeprom28C256.Size];
        for (int at = 0; at < bytes.Length; at += PageSize)
        {
            cancel.ThrowIfCancellationRequested();
            ReadPage(at).CopyTo(bytes, at);
            progress?.Report(new("Reading", (at + PageSize) / (double)bytes.Length));
        }
        return bytes;
    }

    /// <summary>
    /// Makes the chip hold <paramref name="image"/>: reads each page, writes it only if it differs, and reads it back. Stopping
    /// halfway does no harm, and writing again goes on where it was. Returns how many pages it wrote.
    /// </summary>
    public int Write(ReadOnlyMemory<byte> image, IProgress<WriterProgress>? progress = null, CancellationToken cancel = default)
    {
        if (image.Length != Eeprom28C256.Size) throw new ArgumentException($"A 28C256 holds {Eeprom28C256.Size} bytes.", nameof(image));
        int written = 0;
        bool unlocked = false;
        void Page(int at)
        {
            var wanted = image.Slice(at, PageSize).Span;
            var found = ReadPage(at);
            for (int i = 0; !wanted.SequenceEqual(found); i++)
            {
                if (i == Tries) throw new EepromWriterException(Describe(at, wanted, found));
                if (!unlocked)
                {
                    Ask("U", "OK");
                    unlocked = true;
                }
                WritePage(at, wanted);
                if (i == 0) written++;
                found = ReadPage(at);
            }
        }
        for (int at = 0; at < image.Length; at += PageSize)
        {
            cancel.ThrowIfCancellationRequested();
            Page(at);
            progress?.Report(new(written > 0 ? "Writing" : "Comparing", (at + PageSize) / (double)image.Length));
        }
        if (unlocked)
            foreach (int at in UnlockPages) Page(at);
        return written;
    }

    // ---- Pages --------------------------------------------------------------------------------

    private byte[] ReadPage(int address)
    {
        string start = string.Create(CultureInfo.InvariantCulture, $"D {address:X4} ");
        for (int i = 0; i < Tries; i++)
        {
            string? answer = Ask(string.Create(CultureInfo.InvariantCulture, $"R {address:X4}"), start);
            if (answer?.Length != start.Length + 2 * PageSize + 3) continue;
            var page = new byte[PageSize];
            if (Convert.FromHexString(answer.AsSpan(start.Length, 2 * PageSize), page, out _, out _) != System.Buffers.OperationStatus.Done) continue;
            if (answer.EndsWith(Sum(address, page), StringComparison.Ordinal)) return page;
        }
        throw new EepromWriterException("What the Arduino sends does not arrive whole. Try another USB cable or port, and keep it away from hubs.");
    }

    private void WritePage(int address, ReadOnlySpan<byte> page)
    {
        string command = string.Create(CultureInfo.InvariantCulture, $"W {address:X4} ") + Convert.ToHexString(page) + " " + Sum(address, page);
        for (int i = 0; i < Tries; i++)
            if (Ask(command, "OK", "E chip") is not null) return; // whether the chip took it shows when the page is read back
        throw new EepromWriterException("The Arduino does not understand what is sent to it. Save the Arduino program again and upload it.");
    }

    private static string Sum(int address, ReadOnlySpan<byte> page)
    {
        int sum = (address >> 8) + (address & 0xFF);
        foreach (byte b in page) sum += b;
        return (sum & 0xFF).ToString("X2", CultureInfo.InvariantCulture);
    }

    /// <summary>Sends a command and returns the answer that starts with one of <paramref name="expected"/>, or null after any other.</summary>
    private string? Ask(string command, params ReadOnlySpan<string> expected)
    {
        port.Send(command);
        for (int i = 0; i < 4; i++)
        {
            string? line = port.Receive(TimeSpan.FromSeconds(2));
            if (line is null) throw new EepromWriterException("The Arduino stopped answering. Is it still plugged in?");
            foreach (string start in expected)
                if (line.StartsWith(start, StringComparison.Ordinal)) return line;
            if (line.StartsWith('E')) return null;
            // Something left from before: listen on.
        }
        return null;
    }

    private static string Describe(int address, ReadOnlySpan<byte> wanted, ReadOnlySpan<byte> found)
    {
        int i = wanted.CommonPrefixLength(found);
        var text = new StringBuilder($"The chip did not take the byte ${wanted[i]:X2} at ${address + i:X4}: it gives ${found[i]:X2}. ");
        bool same = found.IndexOfAnyExcept(found[0]) < 0;
        text.Append(same && found[0] is 0xFF or 0
            ? "Every byte there reads the same, so it may not be answering at all: check its power (pins 28 and 14), CE to − (pin 20), OE (pin 22) and WE (pin 27)."
            : "Check the wires: a swapped data or address line shows as wrong bytes. A worn-out chip does this too.");
        return text.ToString();
    }

    // ---- Building the writer --------------------------------------------------------------------

    /// <summary>What to buy for the writer.</summary>
    public static IReadOnlyList<string> Parts { get; } =
    [
        "Arduino Uno R3 or Nano (with the ATmega328P; not the Uno R4 or a Nano Every), and its USB cable",
        "2 × 74HC595 shift register, 16-pin DIP",
        "28C256 EEPROM, 28-pin DIP: the AT28C256 of the 6502 computer",
        "Resistor 10 kΩ",
        "Breadboard, full size, and jumper wires",
    ];

    /// <summary>A wire of the writer. An end is a part and a pin: ("Arduino", "D2") or ("EEPROM", "10").</summary>
    public sealed record WriterWire(string From, string FromPin, string To, string ToPin, string What);

    public const string Arduino = "Arduino", First = "595 no. 1", Second = "595 no. 2", Chip = "EEPROM";

    /// <summary>Every wire of the writer.</summary>
    public static IReadOnlyList<WriterWire> Wires { get; } = [.. MakeWires()];

    private static IEnumerable<WriterWire> MakeWires()
    {
        foreach (string register in new[] { First, Second })
        {
            yield return new(Arduino, "5V", register, "16", "power");
            yield return new(Arduino, "5V", register, "10", "SRCLR̅ high: never cleared");
            yield return new(Arduino, "GND", register, "8", "ground");
            yield return new(Arduino, "GND", register, "13", "OE̅ low: always on");
            yield return new(Arduino, "D3", register, "11", "SRCLK, the shift clock");
            yield return new(Arduino, "D4", register, "12", "RCLK, the output clock");
        }
        yield return new(Arduino, "D2", First, "14", "SER, the address bit by bit");
        yield return new(First, "9", Second, "14", "QH' to SER: on to the next one");
        yield return new(Arduino, "5V", Chip, "28", "power");
        yield return new(Arduino, "GND", Chip, "14", "ground");
        yield return new(Arduino, "GND", Chip, "20", "CE̅ low: always selected");
        yield return new(Arduino, "A0", Chip, "27", "WE̅, and 10 kΩ from here to 5V");
        yield return new(Second, "7", Chip, "22", "QH to OE̅");
        int[] register8 = [15, 1, 2, 3, 4, 5, 6, 7];                                      // QA to QH
        int[] address = [10, 9, 8, 7, 6, 5, 4, 3, 25, 24, 21, 23, 2, 26, 1];
        for (int i = 0; i < address.Length; i++)
            yield return new(i < 8 ? First : Second, $"{register8[i % 8]}", Chip, $"{address[i]}", $"A{i}");
        int[] data = [11, 12, 13, 15, 16, 17, 18, 19];
        for (int i = 0; i < data.Length; i++)
            yield return new(Arduino, $"D{5 + i}", Chip, $"{data[i]}", $"I/O{i}");
    }
}
