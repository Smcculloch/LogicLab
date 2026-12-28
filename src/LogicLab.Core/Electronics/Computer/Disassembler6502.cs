using System.Globalization;
using System.Text;

namespace LogicLab.Core.Electronics.Computer;

/// <summary>
/// Turns the bytes of a ROM back into assembly that gives exactly those bytes. It follows the program from the three addresses at the
/// end of the ROM (what to do at a reset or an interrupt), wherever it may go; what it never gets to is data, or text. The names and
/// comments that the program was written with are not in the bytes, so labels are called after their addresses.
/// </summary>
public static class Disassembler6502
{
    private const int NmiVector = 0xFFFA, ResetVector = 0xFFFC, IrqVector = 0xFFFE;
    private const int BytesPerLine = 8, ShortestText = 4, ShortestGap = 16;

    /// <summary>A line of the program: an instruction, or some data.</summary>
    private readonly record struct Piece(int Address, int Length, string Text);

    /// <param name="rom">The contents of a ROM that ends at $FFFF.</param>
    /// <param name="heading">Comments to begin with, without the semicolons.</param>
    public static string Disassemble(ReadOnlySpan<byte> rom, params string[] heading) => new Work(rom.ToArray(), heading).Source();

    private sealed class Work(byte[] rom, string[] heading)
    {
        private readonly int origin = 0x10000 - rom.Length;

        /// <summary>The instructions that can be reached, by address, with their lengths.</summary>
        private readonly Dictionary<int, int> code = [];
        private readonly Dictionary<int, string> labels = [];

        /// <summary>Addresses where only the bytes themselves give the same bytes again: the assembler prefers a shorter instruction, say.</summary>
        private readonly HashSet<int> asBytes = [];

        private byte At(int address) => rom[address - origin];
        private int WordAt(int address) => At(address) | At(address + 1) << 8;
        private bool IsInside(int address) => address >= origin && address < NmiVector;

        public string Source()
        {
            Trace();
            for (int attempt = 0; attempt < 6; attempt++)
            {
                string source = Write(out var lines);
                var result = AssembledProgram.Assemble(source);
                if (result.IsValid && result.Rom(rom.Length).AsSpan().SequenceEqual(rom)) return source;
                var wrong = result.Errors.Select(e => e.Line).ToHashSet();
                // One that came out shorter moves all that follow, which are only wrong because of it.
                foreach (var line in result.Listing)
                    if (lines.TryGetValue(line.Line, out var piece) && line.Bytes.Length != piece.Length) wrong.Add(line.Line);
                if (wrong.Count == 0)
                    foreach (var line in result.Listing)
                        if (lines.TryGetValue(line.Line, out var piece) && !rom.AsSpan(piece.Address - origin, piece.Length).SequenceEqual(line.Bytes)) wrong.Add(line.Line);
                foreach (int line in wrong)
                    if (lines.TryGetValue(line, out var piece)) asBytes.Add(piece.Address);
            }
            // Bytes, bytes and nothing else: always right.
            code.Clear();
            labels.Clear();
            asBytes.UnionWith(Enumerable.Range(origin, rom.Length));
            return Write(out _);
        }

        private void Trace()
        {
            var waiting = new Stack<int>();
            void Start(int vector, string name)
            {
                int address = WordAt(vector);
                if (!IsInside(address) || At(address) == RomFile.Erased) return;
                labels.TryAdd(address, name);
                waiting.Push(address);
            }
            Start(IrqVector, "irq");
            Start(NmiVector, "nmi");
            Start(ResetVector, "reset");

            var data = new HashSet<int>();
            while (waiting.TryPop(out int address))
                while (IsInside(address) && !code.ContainsKey(address))
                {
                    var (text, length) = W65C02.Disassemble(a => a >= origin ? At(a) : (byte)0, (ushort)address);
                    if (address + length > NmiVector) break;
                    code[address] = length;
                    string name = text.Split(' ')[0];
                    if (Target(text) is { } target && IsInside(target))
                    {
                        bool isBranch = name[0] == 'B' && name is not ("BIT" or "BRK");
                        if (name == "JSR" || isBranch || name == "JMP" && !text.Contains('('))
                        {
                            waiting.Push(target);
                            if (name == "JSR" || !labels.ContainsKey(target)) SetLabel(target, name == "JSR" ? "sub" : "at");
                        }
                        else data.Add(target);
                    }
                    if (name is "JMP" or "BRA" or "RTS" or "RTI" or "BRK" or "STP") break;
                    address += length;
                }
            foreach (int address in data)
                if (!labels.ContainsKey(address)) SetLabel(address, code.ContainsKey(address) ? "at" : "data");
        }

        private void SetLabel(int address, string kind)
        {
            if (labels.TryGetValue(address, out var name) && !name.StartsWith("at_", StringComparison.Ordinal)) return; // reset, irq
            labels[address] = $"{kind}_{address.ToString("x4", CultureInfo.InvariantCulture)}";
        }

        /// <summary>The 16-bit address in an instruction, if it has one.</summary>
        private static int? Target(string text)
        {
            int at = text.LastIndexOf('$');
            return at >= 0 && text.Length >= at + 5 && int.TryParse(text.AsSpan(at + 1, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int address) ? address : null;
        }

        private string Write(out Dictionary<int, Piece> lines)
        {
            lines = [];
            var pieces = Pieces().ToList();
            var starts = pieces.Select(p => p.Address).ToHashSet();
            var text = new StringBuilder();
            int line = 1, next = -1;
            bool isGap = false;
            void Line(string content)
            {
                if (content.Length == 0 && isGap) return;
                isGap = content.Length == 0;
                text.Append(content).Append('\n');
                line++;
            }
            foreach (var comment in heading) Line("; " + comment);
            foreach (var piece in pieces)
            {
                if (piece.Address != next)
                {
                    Line("");
                    Line($"  .org ${piece.Address:x4}");
                }
                if (labels.TryGetValue(piece.Address, out var name))
                {
                    if (piece.Address == next && !name.StartsWith("at_", StringComparison.Ordinal)) Line("");
                    Line(name + ":");
                }
                lines[line] = piece;
                string content = piece.Text;
                if (Target(content) is { } target && labels.TryGetValue(target, out var label) && starts.Contains(target) && code.ContainsKey(piece.Address) && !asBytes.Contains(piece.Address))
                    content = content[..content.LastIndexOf('$')] + label + content[(content.LastIndexOf('$') + 5)..];
                Line("  " + content);
                next = piece.Address + piece.Length;
                // A gap after the end of a routine, as people write it.
                if (code.ContainsKey(piece.Address) && content.Split(' ')[0] is "jmp" or "rts" or "rti" or "bra") Line("");
            }
            return text.ToString();
        }

        private IEnumerable<Piece> Pieces()
        {
            int address = origin, end = origin;
            while (address < NmiVector)
            {
                if (code.TryGetValue(address, out int length))
                {
                    string text = W65C02.Disassemble(a => a >= origin ? At(a) : (byte)0, (ushort)address).Text.ToLowerInvariant();
                    yield return new Piece(address, length, asBytes.Contains(address) ? $"{Bytes(address, length)}  ; {text}" : text);
                    address += length;
                    // Another way in, in the middle of an instruction, is code too: skip what has been written.
                    continue;
                }
                if (end <= address) end = address + 1;
                while (end < NmiVector && !code.ContainsKey(end) && !labels.ContainsKey(end)) end++;
                int erased = address;
                while (erased < end && At(erased) == RomFile.Erased) erased++;
                if (erased - address >= ShortestGap || erased == end)
                {
                    address = erased;
                    continue;
                }
                var piece = Data(address, end);
                yield return piece;
                address += piece.Length;
            }
            foreach (int vector in new[] { NmiVector, ResetVector, IrqVector })
            {
                int target = WordAt(vector);
                if (target == 0xFFFF) continue;
                string comment = vector switch { NmiVector => "NMI", ResetVector => "where to start", _ => "IRQ and BRK" };
                yield return new Piece(vector, 2, $".word {(labels.TryGetValue(target, out var name) && code.ContainsKey(target) ? name : $"${target:x4}")}  ; {comment}");
            }
        }

        private Piece Data(int address, int end)
        {
            int text = address;
            while (text < end && At(text) is >= 0x20 and < 0x7F and not (byte)'"' and not (byte)'\\') text++;
            if (text - address >= ShortestText && !asBytes.Contains(address))
            {
                bool isEnded = text < end && At(text) == 0;
                string letters = Encoding.ASCII.GetString(rom, address - origin, text - address);
                return new Piece(address, text - address + (isEnded ? 1 : 0), $"{(isEnded ? ".asciiz" : ".ascii")} \"{letters}\"");
            }
            int length = Math.Min(BytesPerLine, end - address);
            // Up to where text or a long gap begins.
            for (int i = 1; i < length; i++)
                if (address + i + ShortestGap <= end && rom.AsSpan(address + i - origin, ShortestGap).IndexOfAnyExcept(RomFile.Erased) < 0
                    || At(address + i - 1) == 0 && address + i + ShortestText <= end && !rom.AsSpan(address + i - origin, ShortestText).ContainsAnyExceptInRange((byte)' ', (byte)'~'))
                    length = i;
            return new Piece(address, length, Bytes(address, length));
        }

        private string Bytes(int address, int length) => ".byte " + string.Join(", ", rom.AsSpan(address - origin, length).ToArray().Select(b => $"${b:x2}"));
    }
}
