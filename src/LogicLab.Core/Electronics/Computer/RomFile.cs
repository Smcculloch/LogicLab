using System.Globalization;
using System.Text;

namespace LogicLab.Core.Electronics.Computer;

/// <summary>A file that cannot be put in the chip. The message says why.</summary>
public sealed class RomFileException(string message) : Exception(message);

/// <summary>
/// The files that chip programmers read and write: a binary image, which is just the bytes in order, and Intel HEX, which is text
/// with an address and a checksum on every line.
/// </summary>
public static class RomFile
{
    /// <summary>What an erased EEPROM reads, and so what a file that is shorter than the chip leaves in the rest.</summary>
    public const byte Erased = 0xFF;

    private const int BytesPerRecord = 16;

    /// <summary>
    /// The contents of a chip of <paramref name="size"/> bytes, from a file of either kind: Intel HEX is known by its first
    /// character. Its addresses may count from the chip's first byte or from where a computer sees the chip, such as $8000.
    /// </summary>
    public static byte[] Read(byte[] file, int size)
    {
        if (file.Length == 0) throw new RomFileException("The file is empty.");
        var image = new byte[size];
        Array.Fill(image, Erased);
        if (IsHex(file)) ReadHex(Encoding.ASCII.GetString(file), image);
        else if (file.Length > size) throw new RomFileException(string.Create(CultureInfo.InvariantCulture, $"The file has {file.Length:N0} bytes, and the chip holds {size:N0}."));
        else file.CopyTo(image, 0);
        return image;
    }

    private static bool IsHex(byte[] file)
    {
        var start = file.AsSpan().TrimStart(" \t\r\n"u8);
        return start.Length > 0 && start[0] == (byte)':' && !file.AsSpan().ContainsAnyExceptInRange((byte)'\t', (byte)'~');
    }

    private static void ReadHex(string text, byte[] image)
    {
        var bytes = new SortedDictionary<long, byte>();
        long high = 0;
        bool ended = false;
        int number = 0;
        foreach (var line in text.Split('\n').Select(l => l.Trim()))
        {
            number++;
            if (line.Length == 0) continue;
            if (ended) break;
            byte[] record;
            try
            {
                record = line[0] == ':' ? Convert.FromHexString(line.AsSpan(1)) : [];
            }
            catch (FormatException)
            {
                record = [];
            }
            if (record.Length < 5 || record.Length != record[0] + 5) throw new RomFileException($"Line {number} is not Intel HEX.");
            if ((record.Sum(b => b) & 255) != 0) throw new RomFileException($"Line {number} is damaged: its checksum is wrong.");
            int address = record[1] << 8 | record[2];
            var data = record.AsSpan(4, record[0]);
            switch (record[3])
            {
                case 0:
                    for (int i = 0; i < data.Length; i++) bytes[high + (address + i & 0xFFFF)] = data[i];
                    break;
                case 1: ended = true; break;
                case 2 when data.Length == 2: high = (long)(data[0] << 8 | data[1]) << 4; break;
                case 4 when data.Length == 2: high = (long)(data[0] << 8 | data[1]) << 16; break;
                case 3 or 5: break; // where a PC program starts
                default: throw new RomFileException($"Line {number} has a kind of record that is not known ({record[3]:X2}).");
            }
        }
        if (!ended) throw new RomFileException("The end of the file is missing.");
        if (bytes.Count == 0) throw new RomFileException("There are no bytes in the file.");
        long from = bytes.Keys.First() / image.Length * image.Length;
        if (bytes.Keys.Last() - from >= image.Length)
            throw new RomFileException($"The file has bytes from ${bytes.Keys.First():X4} to ${bytes.Keys.Last():X4}, more than the chip holds.");
        foreach (var (address, value) in bytes) image[address - from] = value;
    }

    /// <summary>The whole chip as Intel HEX, erased bytes included, with addresses from the chip's first byte.</summary>
    public static string ToHex(ReadOnlySpan<byte> image)
    {
        var text = new StringBuilder();
        for (int at = 0; at < image.Length; at += BytesPerRecord)
        {
            if (at > 0 && at % 0x10000 == 0) Record(text, 4, 0, [(byte)(at >> 24), (byte)(at >> 16)]);
            Record(text, 0, at & 0xFFFF, image.Slice(at, Math.Min(BytesPerRecord, image.Length - at)));
        }
        Record(text, 1, 0, []);
        return text.ToString();
    }

    private static void Record(StringBuilder text, byte kind, int address, ReadOnlySpan<byte> data)
    {
        byte[] record = [(byte)data.Length, (byte)(address >> 8), (byte)address, kind, .. data];
        text.Append(':').Append(Convert.ToHexString(record)).Append(((byte)-record.Sum(b => b)).ToString("X2", CultureInfo.InvariantCulture)).Append("\r\n");
    }
}
