using System.Collections.Frozen;
using System.Globalization;

namespace LogicLab.Core.Electronics.Computer;

/// <summary>An assembly error: 1-based line and column, with a message written for a beginner.</summary>
public sealed record AssemblyError(int Line, int Column, string Message)
{
    public override string ToString() => $"Line {Line}: {Message}";
}

/// <summary>The bytes one source line assembled to, starting at <see cref="Address"/>.</summary>
public sealed record ListingLine(int Line, int Address, byte[] Bytes);

/// <summary>The W65C02S addressing modes, named as in WDC's datasheet.</summary>
public enum AddressingMode
{
    /// <summary>No operand: <c>INX</c>.</summary>
    Implied,
    /// <summary>The accumulator: <c>ASL A</c> (or just <c>ASL</c>).</summary>
    Accumulator,
    /// <summary><c>#value</c>.</summary>
    Immediate,
    ZeroPage,
    ZeroPageX,
    ZeroPageY,
    Absolute,
    AbsoluteX,
    AbsoluteY,
    /// <summary><c>JMP (addr)</c>.</summary>
    Indirect,
    /// <summary><c>(zp,X)</c>.</summary>
    ZeroPageIndexedIndirect,
    /// <summary><c>(zp),Y</c>.</summary>
    ZeroPageIndirectIndexed,
    /// <summary><c>(zp)</c>, new in the 65C02.</summary>
    ZeroPageIndirect,
    /// <summary><c>JMP (addr,X)</c>, new in the 65C02.</summary>
    AbsoluteIndexedIndirect,
    /// <summary>Branches: a signed 8-bit offset from the next instruction.</summary>
    Relative,
    /// <summary><c>BBR0 zp,label</c>: a zero-page address, then a branch offset.</summary>
    ZeroPageRelative,
}

/// <summary>
/// A 6502/65C02 program assembled into a 64K memory image, with the errors found on the way. Source written for
/// <c>vasm6502_oldstyle -Fbin -dotdir -wdc02</c> (as in Ben Eater's breadboard computer) assembles unchanged.
/// </summary>
public sealed class AssembledProgram
{
    private readonly int[] owner;

    internal AssembledProgram(byte[] memory, int[] owner, IReadOnlyList<AssemblyError> errors,
        IReadOnlyDictionary<string, int> symbols, IReadOnlyList<ListingLine> listing)
    {
        Memory = memory;
        this.owner = owner;
        Errors = errors;
        Symbols = symbols;
        Listing = listing;
        ByteCount = owner.Count(line => line != 0);
    }

    /// <summary>Assembles <paramref name="source"/>. Never throws: problems are reported in <see cref="Errors"/>.</summary>
    public static AssembledProgram Assemble(string source) => new Assembler6502(source).Assemble();

    /// <summary>All errors, sorted by line and column.</summary>
    public IReadOnlyList<AssemblyError> Errors { get; }

    public bool IsValid => Errors.Count == 0;

    /// <summary>The full 64K address space; 0 where nothing was assembled (see <see cref="IsDefined"/>).</summary>
    public byte[] Memory { get; }

    /// <summary>True if the program put a byte at <paramref name="address"/>.</summary>
    public bool IsDefined(int address) => address is >= 0 and <= 0xFFFF && owner[address] != 0;

    /// <summary>The number of bytes the program put in memory.</summary>
    public int ByteCount { get; }

    /// <summary>Labels and constants with their values. Local labels appear as <c>global.local</c>.</summary>
    public IReadOnlyDictionary<string, int> Symbols { get; }

    /// <summary>One entry per source line that emits bytes, in source order.</summary>
    public IReadOnlyList<ListingLine> Listing { get; }

    /// <summary>The source line whose bytes start at or cover <paramref name="address"/>, or null.</summary>
    public int? LineAt(int address) => IsDefined(address) ? owner[address] : null;

    /// <summary>
    /// The image for a ROM of <paramref name="size"/> bytes that sees only the low address lines, as the EEPROM in the
    /// breadboard computer does (A15 selects it, so $8000 is its first byte). Bytes the program did not define read as
    /// <paramref name="fill"/>: an erased EEPROM reads $FF.
    /// </summary>
    public byte[] Rom(int size = 0x8000, byte fill = 0xFF)
    {
        if (size is <= 0 or > 0x10000 || (size & (size - 1)) != 0)
            throw new ArgumentOutOfRangeException(nameof(size), "A ROM size must be a power of two, at most 64K.");
        var rom = new byte[size];
        Array.Fill(rom, fill);
        for (int address = 0; address < 0x10000; address++)
            if (owner[address] != 0) rom[address & (size - 1)] = Memory[address];
        return rom;
    }

    /// <summary>All W65C02S mnemonics in lower case (including rmb0-7, smb0-7, bbr0-7, bbs0-7), for syntax colouring.</summary>
    public static IReadOnlySet<string> Mnemonics => OpcodeTable.Mnemonics;

    /// <summary>The directives, lower case with the dot (".org").</summary>
    public static IReadOnlySet<string> Directives => Assembler6502.DirectiveNames;

    /// <summary>The opcode for <paramref name="mnemonic"/> in <paramref name="mode"/>, or null if the W65C02S has none.</summary>
    public static int? Opcode(string mnemonic, AddressingMode mode) =>
        OpcodeTable.Table.TryGetValue(mnemonic.ToLowerInvariant(), out var modes) && modes.TryGetValue(mode, out byte op)
            ? op
            : null;

    /// <summary>The length in bytes of an instruction in <paramref name="mode"/>, opcode included.</summary>
    public static int InstructionLength(AddressingMode mode) => OpcodeTable.Length(mode);
}

/// <summary>The W65C02S instruction set: every mnemonic with its opcode in each addressing mode (WDC values).</summary>
internal static class OpcodeTable
{
    // Mode abbreviations: imp acc imm zp zpx zpy abs absx absy ind izx (zp,X) izy (zp),Y izp (zp) aix (abs,X) rel.
    private const string Spec = """
        adc imm 69 zp 65 zpx 75 abs 6D absx 7D absy 79 izx 61 izy 71 izp 72
        and imm 29 zp 25 zpx 35 abs 2D absx 3D absy 39 izx 21 izy 31 izp 32
        asl acc 0A zp 06 zpx 16 abs 0E absx 1E
        bcc rel 90
        bcs rel B0
        beq rel F0
        bit imm 89 zp 24 zpx 34 abs 2C absx 3C
        bmi rel 30
        bne rel D0
        bpl rel 10
        bra rel 80
        brk imp 00
        bvc rel 50
        bvs rel 70
        clc imp 18
        cld imp D8
        cli imp 58
        clv imp B8
        cmp imm C9 zp C5 zpx D5 abs CD absx DD absy D9 izx C1 izy D1 izp D2
        cpx imm E0 zp E4 abs EC
        cpy imm C0 zp C4 abs CC
        dec acc 3A zp C6 zpx D6 abs CE absx DE
        dex imp CA
        dey imp 88
        eor imm 49 zp 45 zpx 55 abs 4D absx 5D absy 59 izx 41 izy 51 izp 52
        inc acc 1A zp E6 zpx F6 abs EE absx FE
        inx imp E8
        iny imp C8
        jmp abs 4C ind 6C aix 7C
        jsr abs 20
        lda imm A9 zp A5 zpx B5 abs AD absx BD absy B9 izx A1 izy B1 izp B2
        ldx imm A2 zp A6 zpy B6 abs AE absy BE
        ldy imm A0 zp A4 zpx B4 abs AC absx BC
        lsr acc 4A zp 46 zpx 56 abs 4E absx 5E
        nop imp EA
        ora imm 09 zp 05 zpx 15 abs 0D absx 1D absy 19 izx 01 izy 11 izp 12
        pha imp 48
        php imp 08
        phx imp DA
        phy imp 5A
        pla imp 68
        plp imp 28
        plx imp FA
        ply imp 7A
        rol acc 2A zp 26 zpx 36 abs 2E absx 3E
        ror acc 6A zp 66 zpx 76 abs 6E absx 7E
        rti imp 40
        rts imp 60
        sbc imm E9 zp E5 zpx F5 abs ED absx FD absy F9 izx E1 izy F1 izp F2
        sec imp 38
        sed imp F8
        sei imp 78
        sta zp 85 zpx 95 abs 8D absx 9D absy 99 izx 81 izy 91 izp 92
        stp imp DB
        stx zp 86 zpy 96 abs 8E
        sty zp 84 zpx 94 abs 8C
        stz zp 64 zpx 74 abs 9C absx 9E
        tax imp AA
        tay imp A8
        trb zp 14 abs 1C
        tsb zp 04 abs 0C
        tsx imp BA
        txa imp 8A
        txs imp 9A
        tya imp 98
        wai imp CB
        """;

    public static readonly FrozenDictionary<string, FrozenDictionary<AddressingMode, byte>> Table = Build();

    public static readonly FrozenSet<string> Mnemonics = Table.Keys.ToFrozenSet(StringComparer.Ordinal);

    public static int Length(AddressingMode mode) => mode switch
    {
        AddressingMode.Implied or AddressingMode.Accumulator => 1,
        AddressingMode.Absolute or AddressingMode.AbsoluteX or AddressingMode.AbsoluteY or AddressingMode.Indirect
            or AddressingMode.AbsoluteIndexedIndirect or AddressingMode.ZeroPageRelative => 3,
        _ => 2,
    };

    private static FrozenDictionary<string, FrozenDictionary<AddressingMode, byte>> Build()
    {
        var modeNames = new Dictionary<string, AddressingMode>
        {
            ["imp"] = AddressingMode.Implied, ["acc"] = AddressingMode.Accumulator, ["imm"] = AddressingMode.Immediate,
            ["zp"] = AddressingMode.ZeroPage, ["zpx"] = AddressingMode.ZeroPageX, ["zpy"] = AddressingMode.ZeroPageY,
            ["abs"] = AddressingMode.Absolute, ["absx"] = AddressingMode.AbsoluteX, ["absy"] = AddressingMode.AbsoluteY,
            ["ind"] = AddressingMode.Indirect, ["izx"] = AddressingMode.ZeroPageIndexedIndirect,
            ["izy"] = AddressingMode.ZeroPageIndirectIndexed, ["izp"] = AddressingMode.ZeroPageIndirect,
            ["aix"] = AddressingMode.AbsoluteIndexedIndirect, ["rel"] = AddressingMode.Relative,
        };
        var table = new Dictionary<string, FrozenDictionary<AddressingMode, byte>>(StringComparer.Ordinal);
        foreach (var row in Spec.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var fields = row.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var modes = new Dictionary<AddressingMode, byte>();
            for (int i = 1; i + 1 < fields.Length; i += 2)
                modes[modeNames[fields[i]]] = byte.Parse(fields[i + 1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            table[fields[0]] = modes.ToFrozenDictionary();
        }

        // The Rockwell bit instructions: the bit number is part of the mnemonic and the opcode's high nibble.
        for (int bit = 0; bit < 8; bit++)
        {
            table[$"rmb{bit}"] = Single(AddressingMode.ZeroPage, 0x07 | bit << 4);
            table[$"smb{bit}"] = Single(AddressingMode.ZeroPage, 0x87 | bit << 4);
            table[$"bbr{bit}"] = Single(AddressingMode.ZeroPageRelative, 0x0F | bit << 4);
            table[$"bbs{bit}"] = Single(AddressingMode.ZeroPageRelative, 0x8F | bit << 4);
        }
        return table.ToFrozenDictionary(StringComparer.Ordinal);

        static FrozenDictionary<AddressingMode, byte> Single(AddressingMode mode, int opcode) =>
            new Dictionary<AddressingMode, byte> { [mode] = (byte)opcode }.ToFrozenDictionary();
    }
}

/// <summary>
/// A two-pass assembler. Pass 1 parses every line, picks each instruction's addressing mode (and so its size) and
/// places the labels; pass 2 evaluates the operands and emits the bytes. Sizes chosen in pass 1 never change, so a
/// forward reference takes the absolute form even if its value turns out to fit in zero page.
/// </summary>
internal sealed class Assembler6502
{
    public static readonly FrozenSet<string> DirectiveNames = new[]
    {
        ".org", ".byte", ".db", ".dc.b", ".word", ".dw", ".dc.w", ".ascii", ".asciiz", ".string",
        ".blk", ".ds", ".res", ".align", ".equ", ".set", ".end",
    }.ToFrozenSet(StringComparer.Ordinal);

    private const int MemorySize = 0x10000;

    private readonly string[] lines;
    private readonly List<AssemblyError> errors = [];
    private readonly Dictionary<string, Symbol> symbols = new(StringComparer.Ordinal);
    private readonly List<Statement> statements = [];
    private readonly byte[] memory = new byte[MemorySize];
    private readonly int[] owner = new int[MemorySize];
    private readonly List<ListingLine> listing = [];
    private string scope = "";
    private int pc;
    private bool pass2;

    public Assembler6502(string source) =>
        lines = source.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

    public AssembledProgram Assemble()
    {
        for (int i = 0; i < lines.Length; i++)
            if (!FirstPass(i + 1, lines[i])) break;
        ResolveForwardDefinitions();

        pass2 = true;
        foreach (var statement in statements)
        {
            switch (statement)
            {
                case Definition d: Define(d); break;
                case Instruction instruction: Encode(instruction); break;
                case Data data: EmitData(data); break;
                case Fill fill: EmitFill(fill); break;
            }
        }

        var sorted = errors.OrderBy(e => e.Line).ThenBy(e => e.Column).ToList();
        var known = symbols.Where(s => s.Value.Known).ToDictionary(s => s.Key, s => (int)s.Value.Value, StringComparer.Ordinal);
        return new AssembledProgram(memory, owner, sorted, known, listing);
    }

    // ---- Model ---------------------------------------------------------------------------------------------------

    private enum SymbolKind { Label, Constant, Variable }

    private sealed class Symbol(SymbolKind kind, int line)
    {
        public SymbolKind Kind { get; } = kind;
        public int Line { get; } = line;
        public long Value { get; set; }
        public bool Known { get; set; }
    }

    /// <summary>How the operand was written, before the instruction picks a mode.</summary>
    private enum Syntax { None, Accumulator, Immediate, Direct, DirectX, DirectY, Indirect, IndirectX, IndirectY, Pair, Bad }

    // Expressions keep 1-based columns for error messages.
    private abstract record Expr(int Column);
    private sealed record Num(int Column, long Value) : Expr(Column);
    private sealed record Here(int Column) : Expr(Column);
    private sealed record Sym(int Column, string Key, string Written, string Scope) : Expr(Column);
    private sealed record Unary(int Column, char Op, Expr Operand) : Expr(Column);
    private sealed record Binary(int Column, string Op, Expr Left, Expr Right) : Expr(Column);

    /// <summary>One expression of an operand with its source text.</summary>
    private sealed record Part(Expr? Expr, string Text, int Column);

    private sealed record Operand(Syntax Syntax, Part? A = null, Part? B = null);

    private abstract class Statement
    {
        public int Line { get; init; }
        public int Column { get; init; }
        public int Pc { get; set; }
        public int Size { get; init; }
    }

    private sealed class Instruction : Statement
    {
        public required string Mnemonic { get; init; }
        public AddressingMode Mode { get; init; }
        public byte Opcode { get; init; }
        public Part? A { get; init; }
        public Part? B { get; init; }
    }

    private sealed record DataItem(Expr? Value, byte[]? Text, string Source, int Column);

    private sealed class Data : Statement
    {
        public int Width { get; init; }
        public bool ZeroTerminate { get; init; }
        public required List<DataItem> Items { get; init; }
    }

    /// <summary>.blk and .align: <see cref="Statement.Size"/> copies of one byte.</summary>
    private sealed class Fill : Statement
    {
        public Part? Value { get; init; }
    }

    private sealed class Definition : Statement
    {
        public required string Key { get; init; }
        public required string Name { get; init; }
        public Expr? Value { get; init; }
        public bool IsVariable { get; init; }
    }

    private void Error(int line, int column, string message) => errors.Add(new AssemblyError(line, Math.Max(1, column), message));

    private void Add(Statement statement)
    {
        statement.Pc = pc;
        pc += statement.Size;
        statements.Add(statement);
    }

    private string Key(string name) => name.StartsWith('.') ? scope + name : name;

    // ---- Pass 1: lines -------------------------------------------------------------------------------------------

    /// <summary>Parses one line. Returns false after <c>.end</c>.</summary>
    private bool FirstPass(int line, string text)
    {
        int end = CodeEnd(text);
        int pos = SkipSpace(text, 0, end);
        if (pos >= end) return true;
        bool firstColumn = pos == 0;

        if (IsWordStart(text, pos, end))
        {
            int wordEnd = WordEnd(text, pos, end);
            string word = text[pos..wordEnd];
            int after = SkipSpace(text, wordEnd, end);
            if (after < end && text[after] == ':')
            {
                int rest = SkipSpace(text, after + 1, end);
                if (TryDefinition(line, text, word, pos, rest, end)) return true;
                DefineLabel(line, word, pos);
                pos = rest;
            }
            else if (TryDefinition(line, text, word, pos, after, end)) return true;
            else if (firstColumn && !OpcodeTable.Mnemonics.Contains(word.ToLowerInvariant())
                     && !DirectiveNames.Contains(word.ToLowerInvariant()))
            {
                // vasm's oldstyle syntax: a word in the first column is a label, even without a colon. If what follows
                // can't be an instruction, the word was more likely a mistyped instruction ("lad #1", "org $8000").
                if (after < end && !IsWordStart(text, after, end) && text[after] != '*'
                    && InstructionHint(word) is { } hint)
                {
                    Error(line, pos + 1, hint);
                    return true;
                }
                DefineLabel(line, word, pos);
                pos = after;
            }
        }

        return pos >= end || ParseStatement(line, text, pos, end);
    }

    private bool TryDefinition(int line, string text, string name, int nameAt, int pos, int end)
    {
        if (pos >= end) return false;
        if (text[pos] == '=' && (pos + 1 >= end || text[pos + 1] != '='))
        {
            DefineConstant(line, name, nameAt, text, pos + 1, end, variable: false);
            return true;
        }
        if (text[pos] == '.' && IsWordStart(text, pos, end))
        {
            int wordEnd = WordEnd(text, pos, end);
            string directive = text[pos..wordEnd].ToLowerInvariant();
            if (directive is ".equ" or ".set")
            {
                DefineConstant(line, name, nameAt, text, wordEnd, end, variable: directive == ".set");
                return true;
            }
        }
        return false;
    }

    private void DefineLabel(int line, string name, int at)
    {
        if (!name.StartsWith('.')) scope = name;
        string key = Key(name);
        if (symbols.TryGetValue(key, out var existing))
        {
            Duplicate(line, at, name, existing);
            return;
        }
        symbols[key] = new Symbol(SymbolKind.Label, line) { Value = pc, Known = true };
    }

    private void DefineConstant(int line, string name, int nameAt, string text, int start, int end, bool variable)
    {
        var value = ParseExpression(line, text, start, end);
        string key = Key(name);
        if (symbols.TryGetValue(key, out var symbol))
        {
            if (!variable || symbol.Kind != SymbolKind.Variable)
            {
                Duplicate(line, nameAt, name, symbol);
                return;
            }
        }
        else
        {
            symbols[key] = symbol = new Symbol(variable ? SymbolKind.Variable : SymbolKind.Constant, line);
        }

        (symbol.Value, symbol.Known) = value is null ? (0, false) : Eval(value, pc, line);
        Add(new Definition { Line = line, Column = nameAt + 1, Key = key, Name = name, Value = value, IsVariable = variable });
    }

    private void Duplicate(int line, int at, string name, Symbol existing) =>
        Error(line, at + 1, existing.Kind == SymbolKind.Variable
            ? $"'{name}' was made with .set on line {existing.Line}, so it can only be changed with .set."
            : $"'{name}' is already defined on line {existing.Line}.");

    private bool ParseStatement(int line, string text, int pos, int end)
    {
        if (text[pos] == '*')
        {
            int eq = SkipSpace(text, pos + 1, end);
            if (eq < end && text[eq] == '=')
            {
                Org(line, text, eq + 1, end);
                return true;
            }
        }

        if (!IsWordStart(text, pos, end))
        {
            Error(line, pos + 1, $"Expected an instruction or a directive here, not '{text[pos..end]}'.");
            return true;
        }

        int wordEnd = WordEnd(text, pos, end);
        string word = text[pos..wordEnd];
        string lower = word.ToLowerInvariant();
        if (lower.StartsWith('.'))
        {
            if (DirectiveNames.Contains(lower)) return Directive(line, lower, pos, text, wordEnd, end);
            string? near = Closest(lower, DirectiveNames, 2);
            Error(line, pos + 1, near is not null
                ? $"Unknown directive '{word}'. Did you mean {near}?"
                : $"Unknown directive '{word}'. The directives are {string.Join(", ", DirectiveNames.Order(StringComparer.Ordinal))}.");
            return true;
        }

        if (OpcodeTable.Table.TryGetValue(lower, out var modes))
            ParseInstruction(line, lower, modes, pos, text, wordEnd, end);
        else
            Error(line, pos + 1, InstructionHint(word) ?? $"Unknown instruction '{word}'. If it is a label, put a colon after it ({word}:).");
        return true;
    }

    /// <summary>A message for a word that looks like a mistyped instruction or a directive without its dot.</summary>
    private static string? InstructionHint(string word)
    {
        string lower = word.ToLowerInvariant();
        if (DirectiveNames.Contains("." + lower))
            return $"'{word}' is not an instruction. Directives start with a dot: write .{lower}.";
        return Closest(lower, OpcodeTable.Mnemonics, 1) is { } near
            ? $"Unknown instruction '{word}'. Did you mean {near.ToUpperInvariant()}?"
            : null;
    }

    // ---- Pass 1: directives --------------------------------------------------------------------------------------

    private bool Directive(int line, string name, int at, string text, int start, int end)
    {
        start = SkipSpace(text, start, end);
        switch (name)
        {
            case ".org": Org(line, text, start, end); break;
            case ".byte" or ".db" or ".dc.b": DataDirective(line, name, at, text, start, end, 1, false); break;
            case ".word" or ".dw" or ".dc.w": DataDirective(line, name, at, text, start, end, 2, false); break;
            case ".ascii": DataDirective(line, name, at, text, start, end, 1, false); break;
            case ".asciiz" or ".string": DataDirective(line, name, at, text, start, end, 1, true); break;
            case ".blk" or ".ds" or ".res": Reserve(line, name, at, text, start, end); break;
            case ".align": Align(line, at, text, start, end); break;
            case ".equ" or ".set":
                Error(line, at + 1, $"{name} needs a name in front of it, as in: SPEED {name} 10");
                break;
            case ".end": return false;
        }
        return true;
    }

    private void Org(int line, string text, int start, int end)
    {
        start = SkipSpace(text, start, end);
        var e = ParseExpression(line, text, start, end);
        if (e is null) return;
        var (value, known) = Eval(e, pc, line);
        if (!known)
            Error(line, start + 1, "The address for .org must be known here: use a number, or constants defined above this line.");
        else if (value is < 0 or > 0xFFFF)
            Error(line, start + 1, $"{text[start..end]} is outside the 6502's 64K address space ($0000-$FFFF).");
        else
            pc = (int)value;
    }

    private void DataDirective(int line, string name, int at, string text, int start, int end, int width, bool zero)
    {
        if (start >= end)
        {
            Error(line, at + 1, $"{name} needs at least one value after it.");
            return;
        }

        var items = new List<DataItem>();
        int size = 0;
        foreach (var (partStart, partEnd) in SplitTopLevel(text, start, end))
        {
            int s = SkipSpace(text, partStart, partEnd), e = TrimEnd(text, s, partEnd);
            if (s >= e)
            {
                Error(line, partStart + 1, "A value is missing between these commas.");
                continue;
            }

            if (text[s] is '"' or '\'' && SkipQuoted(text, s, e) == e)
            {
                var bytes = ParseString(line, text, s, e, out _);
                if (bytes is null) continue;
                if (width == 2 && bytes.Length != 1)
                {
                    Error(line, s + 1, $"{name} holds 16-bit numbers, not text. Use .byte or .ascii for text.");
                    continue;
                }
                if (width == 2) items.Add(new DataItem(new Num(s + 1, bytes[0]), null, text[s..e], s + 1));
                else items.Add(new DataItem(null, bytes, text[s..e], s + 1));
                size += width == 2 ? 2 : bytes.Length + (zero ? 1 : 0);
                continue;
            }

            items.Add(new DataItem(ParseExpression(line, text, s, e), null, text[s..e], s + 1));
            size += width;
        }
        Add(new Data { Line = line, Column = at + 1, Size = size, Width = width, ZeroTerminate = zero, Items = items });
    }

    private void Reserve(int line, string name, int at, string text, int start, int end)
    {
        var parts = SplitTopLevel(text, start, end);
        if (start >= end || parts.Count > 2)
        {
            Error(line, at + 1, $"Write {name} count or {name} count,value (the value defaults to 0).");
            return;
        }
        if (KnownCount(line, text, parts[0], $"The count for {name}", 0, MemorySize) is not { } count) return;
        var fill = parts.Count > 1 ? MakePart(line, text, parts[1].Start, parts[1].End) : null;
        Add(new Fill { Line = line, Column = at + 1, Size = count, Value = fill });
    }

    /// <summary>vasm's oldstyle <c>.align n</c>: pad to the next multiple of 2^n.</summary>
    private void Align(int line, int at, string text, int start, int end)
    {
        var parts = SplitTopLevel(text, start, end);
        if (start >= end || parts.Count > 2)
        {
            Error(line, at + 1, "Write .align bits or .align bits,value: .align 8 pads to the next multiple of 256.");
            return;
        }
        if (KnownCount(line, text, parts[0], "The number of bits for .align", 0, 16) is not { } bits) return;
        int step = 1 << bits;
        int size = (pc + step - 1) / step * step - pc;
        var fill = parts.Count > 1 ? MakePart(line, text, parts[1].Start, parts[1].End) : null;
        Add(new Fill { Line = line, Column = at + 1, Size = size, Value = fill });
    }

    private int? KnownCount(int line, string text, (int Start, int End) part, string what, int min, int max)
    {
        int s = SkipSpace(text, part.Start, part.End);
        var e = ParseExpression(line, text, s, TrimEnd(text, s, part.End));
        if (e is null) return null;
        var (value, known) = Eval(e, pc, line);
        if (!known)
        {
            Error(line, s + 1, $"{what} must be known here: use a number, or constants defined above this line.");
            return null;
        }
        if (value < min || value > max)
        {
            Error(line, s + 1, $"{what} must be between {min} and {max}.");
            return null;
        }
        return (int)value;
    }

    // ---- Pass 1: instructions ------------------------------------------------------------------------------------

    private void ParseInstruction(int line, string mnemonic, FrozenDictionary<AddressingMode, byte> modes, int at,
        string text, int start, int end)
    {
        var operand = ParseOperand(line, text, start, end, modes.ContainsKey(AddressingMode.ZeroPageRelative), mnemonic);
        if (operand.Syntax == Syntax.Bad) return;

        if (Resolve(modes, operand) is not { } mode)
        {
            int column = operand.A?.Column ?? at + 1;
            Error(line, column, BadMode(mnemonic, modes, operand.Syntax));
            return;
        }
        Add(new Instruction
        {
            Line = line, Column = at + 1, Mnemonic = mnemonic, Mode = mode, Opcode = modes[mode],
            Size = OpcodeTable.Length(mode), A = operand.A, B = operand.B,
        });
    }

    /// <summary>
    /// Works out how an operand was written. "(" starts an indirect operand only when its ")" ends the operand or is
    /// followed by ",Y", so "#(E | RS)" and "(base+1)*2" are ordinary expressions.
    /// </summary>
    private Operand ParseOperand(int line, string text, int start, int end, bool pair, string mnemonic)
    {
        start = SkipSpace(text, start, end);
        end = TrimEnd(text, start, end);
        if (start >= end) return new Operand(Syntax.None);

        if (pair)
        {
            var parts = SplitTopLevel(text, start, end);
            if (parts.Count != 2)
            {
                Error(line, start + 1, $"{mnemonic.ToUpperInvariant()} needs a zero-page address and a label: {mnemonic.ToUpperInvariant()} zp,label");
                return new Operand(Syntax.Bad);
            }
            return new Operand(Syntax.Pair, MakePart(line, text, parts[0].Start, parts[0].End),
                MakePart(line, text, parts[1].Start, parts[1].End));
        }

        if (end - start == 1 && text[start] is 'a' or 'A') return new Operand(Syntax.Accumulator);

        if (text[start] == '#')
        {
            if (SplitTopLevel(text, start + 1, end).Count > 1)
            {
                Error(line, start + 1, "An immediate value (#) can't have an index (,X or ,Y).");
                return new Operand(Syntax.Bad);
            }
            return new Operand(Syntax.Immediate, MakePart(line, text, start + 1, end));
        }

        if (text[start] == '(')
        {
            int close = MatchParen(text, start, end);
            if (close < 0)
            {
                Error(line, start + 1, "This '(' has no matching ')'.");
                return new Operand(Syntax.Bad);
            }
            int rest = SkipSpace(text, close + 1, end);
            if (rest >= end)
            {
                var inner = SplitTopLevel(text, start + 1, close);
                if (inner.Count == 1) return new Operand(Syntax.Indirect, MakePart(line, text, start + 1, close));
                char register = inner.Count == 2 ? IndexRegister(text, inner[1]) : '\0';
                if (register == 'x') return new Operand(Syntax.IndirectX, MakePart(line, text, inner[0].Start, inner[0].End));
                Error(line, inner[1].Start + 1, register == 'y'
                    ? "There is no (zp,Y) mode. Did you mean (zp),Y?"
                    : "Only X can go inside the brackets, as in (zp,X).");
                return new Operand(Syntax.Bad);
            }
            if (text[rest] == ',' && IndexRegister(text, (rest + 1, end)) == 'y')
                return new Operand(Syntax.IndirectY, MakePart(line, text, start + 1, close));
            // Otherwise the brackets are just grouping part of an expression.
        }

        var split = SplitTopLevel(text, start, end);
        if (split.Count == 1) return new Operand(Syntax.Direct, MakePart(line, text, start, end));
        char index = split.Count == 2 ? IndexRegister(text, split[1]) : '\0';
        if (index == '\0')
        {
            Error(line, split[1].Start + 1, "After the comma, write X or Y for the index register.");
            return new Operand(Syntax.Bad);
        }
        return new Operand(index == 'x' ? Syntax.DirectX : Syntax.DirectY, MakePart(line, text, split[0].Start, split[0].End));
    }

    private static char IndexRegister(string text, (int Start, int End) part)
    {
        int s = SkipSpace(text, part.Start, part.End), e = TrimEnd(text, s, part.End);
        return e - s == 1 ? char.ToLowerInvariant(text[s]) switch { 'x' => 'x', 'y' => 'y', _ => '\0' } : '\0';
    }

    private Part MakePart(int line, string text, int start, int end)
    {
        start = SkipSpace(text, start, end);
        end = TrimEnd(text, start, end);
        return new Part(ParseExpression(line, text, start, end), text[start..end], start + 1);
    }

    /// <summary>
    /// Picks the addressing mode. Zero page wins over absolute only when the value is already known in pass 1 and
    /// fits, so the size never changes between passes.
    /// </summary>
    private AddressingMode? Resolve(FrozenDictionary<AddressingMode, byte> modes, Operand operand)
    {
        AddressingMode? First(params AddressingMode[] candidates) =>
            candidates.Where(modes.ContainsKey).Select(m => (AddressingMode?)m).FirstOrDefault();

        AddressingMode? Pick(AddressingMode zeroPage, AddressingMode absolute)
        {
            if (!modes.ContainsKey(zeroPage)) return First(absolute);
            if (!modes.ContainsKey(absolute)) return zeroPage;
            var (value, known) = operand.A?.Expr is { } e ? Eval(e, pc, 0) : (0, false);
            return known && value is >= 0 and <= 0xFF ? zeroPage : absolute;
        }

        return operand.Syntax switch
        {
            Syntax.None => First(AddressingMode.Implied, AddressingMode.Accumulator),
            Syntax.Accumulator => First(AddressingMode.Accumulator),
            Syntax.Immediate => First(AddressingMode.Immediate),
            Syntax.Direct => modes.ContainsKey(AddressingMode.Relative)
                ? AddressingMode.Relative
                : Pick(AddressingMode.ZeroPage, AddressingMode.Absolute),
            Syntax.DirectX => Pick(AddressingMode.ZeroPageX, AddressingMode.AbsoluteX),
            Syntax.DirectY => Pick(AddressingMode.ZeroPageY, AddressingMode.AbsoluteY),
            Syntax.Indirect => First(AddressingMode.Indirect, AddressingMode.ZeroPageIndirect),
            Syntax.IndirectX => First(AddressingMode.AbsoluteIndexedIndirect, AddressingMode.ZeroPageIndexedIndirect),
            Syntax.IndirectY => First(AddressingMode.ZeroPageIndirectIndexed),
            Syntax.Pair => First(AddressingMode.ZeroPageRelative),
            _ => null,
        };
    }

    private static string BadMode(string mnemonic, FrozenDictionary<AddressingMode, byte> modes, Syntax syntax)
    {
        string name = mnemonic.ToUpperInvariant();
        if (modes.Count == 1 && modes.ContainsKey(AddressingMode.Implied)) return $"{name} doesn't take an operand.";
        string forms = string.Join(", ", modes.Keys.Order().Select(m => Form(mnemonic, m)));
        if (syntax == Syntax.None) return $"{name} needs an operand. It can be written as: {forms}.";
        string what = syntax switch
        {
            Syntax.Accumulator => "the accumulator (A)",
            Syntax.Immediate => "an immediate value (#)",
            Syntax.Direct => "an address",
            Syntax.DirectX => "an address indexed by X (addr,X)",
            Syntax.DirectY => "an address indexed by Y (addr,Y)",
            Syntax.Indirect => "an indirect address (addr)",
            Syntax.IndirectX => "(addr,X)",
            Syntax.IndirectY => "(zp),Y",
            _ => "this operand",
        };
        return $"{name} can't be used with {what}. It can be written as: {forms}.";
    }

    private static string Form(string mnemonic, AddressingMode mode)
    {
        string name = mnemonic.ToUpperInvariant();
        return mode switch
        {
            AddressingMode.Implied => name,
            AddressingMode.Accumulator => $"{name} A",
            AddressingMode.Immediate => $"{name} #value",
            AddressingMode.ZeroPage => $"{name} zp",
            AddressingMode.ZeroPageX => $"{name} zp,X",
            AddressingMode.ZeroPageY => $"{name} zp,Y",
            AddressingMode.Absolute => $"{name} addr",
            AddressingMode.AbsoluteX => $"{name} addr,X",
            AddressingMode.AbsoluteY => $"{name} addr,Y",
            AddressingMode.Indirect => $"{name} (addr)",
            AddressingMode.ZeroPageIndexedIndirect => $"{name} (zp,X)",
            AddressingMode.ZeroPageIndirectIndexed => $"{name} (zp),Y",
            AddressingMode.ZeroPageIndirect => $"{name} (zp)",
            AddressingMode.AbsoluteIndexedIndirect => $"{name} (addr,X)",
            AddressingMode.Relative => $"{name} label",
            _ => $"{name} zp,label",
        };
    }

    /// <summary>Gives constants that referred forward a value before pass 2, following chains of them.</summary>
    private void ResolveForwardDefinitions()
    {
        var pending = statements.OfType<Definition>().Where(d => !d.IsVariable && d.Value is not null).ToList();
        bool progress = true;
        while (progress)
        {
            progress = false;
            foreach (var definition in pending)
            {
                var symbol = symbols[definition.Key];
                if (symbol.Known) continue;
                var (value, known) = Eval(definition.Value!, definition.Pc, definition.Line);
                if (!known) continue;
                (symbol.Value, symbol.Known) = (value, true);
                progress = true;
            }
        }
    }

    // ---- Pass 2 --------------------------------------------------------------------------------------------------

    private void Define(Definition definition)
    {
        if (definition.Value is null) return;
        int before = errors.Count;
        var (value, known) = Eval(definition.Value, definition.Pc, definition.Line);
        var symbol = symbols[definition.Key];
        if (known || definition.IsVariable) (symbol.Value, symbol.Known) = (value, known);
        if (!known && errors.Count == before)
            Error(definition.Line, definition.Column, $"The value of '{definition.Name}' can't be worked out: it depends on itself.");
    }

    private long? Value(Part? part, Statement statement)
    {
        if (part?.Expr is not { } e) return null;
        var (value, known) = Eval(e, statement.Pc, statement.Line);
        return known ? value : null;
    }

    private void Encode(Instruction s)
    {
        var bytes = new byte[s.Size];
        bytes[0] = s.Opcode;
        switch (s.Mode)
        {
            case AddressingMode.Immediate:
                if (Value(s.A, s) is { } immediate)
                {
                    if (immediate is < -128 or > 255)
                        Error(s.Line, s.A!.Column, $"#{Describe(s.A, immediate, hex: false)} does not fit in a byte (0-255). "
                            + "Use #<value for its low byte or #>value for its high byte.");
                    bytes[1] = (byte)immediate;
                }
                break;

            case AddressingMode.ZeroPage or AddressingMode.ZeroPageX or AddressingMode.ZeroPageY
                or AddressingMode.ZeroPageIndexedIndirect or AddressingMode.ZeroPageIndirectIndexed
                or AddressingMode.ZeroPageIndirect:
                bytes[1] = ZeroPage(s, s.A);
                break;

            case AddressingMode.Absolute or AddressingMode.AbsoluteX or AddressingMode.AbsoluteY
                or AddressingMode.Indirect or AddressingMode.AbsoluteIndexedIndirect:
                if (Value(s.A, s) is { } address)
                {
                    if (address is < 0 or > 0xFFFF)
                        Error(s.Line, s.A!.Column, $"{Describe(s.A, address, hex: true)} is outside the 6502's 64K address space ($0000-$FFFF).");
                    bytes[1] = (byte)address;
                    bytes[2] = (byte)(address >> 8);
                }
                break;

            case AddressingMode.Relative:
                bytes[1] = Branch(s, s.A);
                break;

            case AddressingMode.ZeroPageRelative:
                bytes[1] = ZeroPage(s, s.A);
                bytes[2] = Branch(s, s.B);
                break;
        }
        Emit(s, bytes);
    }

    private byte ZeroPage(Instruction s, Part? part)
    {
        if (Value(part, s) is not { } address) return 0;
        if (address is < 0 or > 0xFF)
            Error(s.Line, part!.Column, $"{Form(s.Mnemonic, s.Mode)} works only with a zero-page address ($00-$FF), "
                + $"and {Describe(part, address, hex: true)} isn't one.");
        return (byte)address;
    }

    /// <summary>A branch offset, counted from the address after the instruction.</summary>
    private byte Branch(Instruction s, Part? part)
    {
        if (Value(part, s) is not { } target) return 0;
        long offset = target - (s.Pc + s.Size);
        if (offset is < -128 or > 127)
            Error(s.Line, part!.Column, $"Branch target is {Math.Abs(offset)} bytes away; a branch reaches only -128..+127. Use JMP.");
        return (byte)offset;
    }

    private static string Describe(Part part, long value, bool hex) =>
        part.Expr is Num ? part.Text : $"{part.Text} ({(hex ? Hex(value) : value.ToString(CultureInfo.InvariantCulture))})";

    private static string Hex(long value) =>
        value < 0 ? value.ToString(CultureInfo.InvariantCulture) : "$" + value.ToString("X4", CultureInfo.InvariantCulture);

    private void EmitData(Data data)
    {
        var bytes = new List<byte>(data.Size);
        foreach (var item in data.Items)
        {
            if (item.Text is not null)
            {
                bytes.AddRange(item.Text);
                if (data.ZeroTerminate) bytes.Add(0);
                continue;
            }

            long value = 0;
            if (item.Value is not null)
            {
                var (v, known) = Eval(item.Value, data.Pc, data.Line);
                if (known) value = v;
                if (known && data.Width == 1 && v is < -128 or > 255)
                    Error(data.Line, item.Column, $"{DescribeItem(item, v)} does not fit in a byte (-128 to 255). "
                        + "Use <value for its low byte or >value for its high byte.");
                if (known && data.Width == 2 && v is < -32768 or > 65535)
                    Error(data.Line, item.Column, $"{DescribeItem(item, v)} does not fit in a 16-bit word (-32768 to 65535).");
            }
            bytes.Add((byte)value);
            if (data.Width == 2) bytes.Add((byte)(value >> 8));
        }
        Emit(data, [.. bytes]);
    }

    private static string DescribeItem(DataItem item, long value) =>
        item.Value is Num ? item.Source : $"{item.Source} ({value.ToString(CultureInfo.InvariantCulture)})";

    private void EmitFill(Fill fill)
    {
        byte value = 0;
        if (Value(fill.Value, fill) is { } v)
        {
            if (v is < -128 or > 255)
                Error(fill.Line, fill.Value!.Column, $"The fill value {Describe(fill.Value, v, hex: false)} does not fit in a byte.");
            value = (byte)v;
        }
        var bytes = new byte[fill.Size];
        Array.Fill(bytes, value);
        Emit(fill, bytes);
    }

    private void Emit(Statement statement, byte[] bytes)
    {
        if (bytes.Length == 0) return;
        int count = 0;
        bool overlapReported = false;
        for (; count < bytes.Length; count++)
        {
            int address = statement.Pc + count;
            if (address >= MemorySize)
            {
                Error(statement.Line, statement.Column, "This runs past the end of memory at $FFFF.");
                break;
            }
            if (owner[address] != 0 && !overlapReported)
            {
                overlapReported = true;
                Error(statement.Line, statement.Column, $"Address {Hex(address)} already holds a byte from line {owner[address]}. "
                    + "Two parts of the program are assembled to the same place; check your .org lines.");
            }
            memory[address] = bytes[count];
            owner[address] = statement.Line;
        }
        if (count > 0) listing.Add(new ListingLine(statement.Line, statement.Pc, bytes[..count]));
    }

    // ---- Expressions ---------------------------------------------------------------------------------------------

    private Expr? ParseExpression(int line, string text, int start, int end)
    {
        start = SkipSpace(text, start, end);
        end = TrimEnd(text, start, end);
        if (start >= end)
        {
            Error(line, start + 1, "A value is missing here.");
            return null;
        }
        return new ExpressionParser(this, line, text, start, end).Parse();
    }

    /// <summary>
    /// Evaluates an expression. In pass 1 a symbol not yet defined is simply unknown; in pass 2 it is an error.
    /// Comparisons and logical operators give -1 for true and 0 for false, as vasm does.
    /// </summary>
    private (long Value, bool Known) Eval(Expr e, int here, int line)
    {
        switch (e)
        {
            case Num n:
                return (n.Value, true);
            case Here:
                return (here, true);
            case Sym s:
                if (symbols.TryGetValue(s.Key, out var symbol)) return symbol.Known ? (symbol.Value, true) : (0, false);
                if (pass2) Error(line, s.Column, Undefined(s));
                return (0, false);
            case Unary u:
            {
                var (v, known) = Eval(u.Operand, here, line);
                if (!known) return (0, false);
                return (u.Op switch
                {
                    '-' => -v,
                    '~' => ~v,
                    '!' => v == 0 ? -1 : 0,
                    '<' => v & 0xFF,
                    '>' => (v >> 8) & 0xFF,
                    _ => v,
                }, true);
            }
            case Binary b:
            {
                var (l, leftKnown) = Eval(b.Left, here, line);
                var (r, rightKnown) = Eval(b.Right, here, line);
                if (!leftKnown || !rightKnown) return (0, false);
                if (b.Op is "/" or "%" && r == 0)
                {
                    if (pass2) Error(line, b.Column, "Division by zero.");
                    return (0, false);
                }
                return (b.Op switch
                {
                    "*" => l * r,
                    "/" => l / r,
                    "%" => l % r,
                    "+" => l + r,
                    "-" => l - r,
                    "<<" => l << (int)Math.Clamp(r, 0, 63),
                    ">>" => l >> (int)Math.Clamp(r, 0, 63),
                    "<" => l < r ? -1 : 0,
                    ">" => l > r ? -1 : 0,
                    "<=" => l <= r ? -1 : 0,
                    ">=" => l >= r ? -1 : 0,
                    "==" => l == r ? -1 : 0,
                    "!=" => l != r ? -1 : 0,
                    "&" => l & r,
                    "^" => l ^ r,
                    "|" => l | r,
                    "&&" => l != 0 && r != 0 ? -1 : 0,
                    "||" => l != 0 || r != 0 ? -1 : 0,
                    _ => 0,
                }, true);
            }
        }
        return (0, false);
    }

    private string Undefined(Sym s)
    {
        var candidates = new List<string>();
        foreach (string key in symbols.Keys)
        {
            candidates.Add(key);
            if (s.Scope.Length > 0 && key.StartsWith(s.Scope + ".", StringComparison.Ordinal))
                candidates.Add(key[s.Scope.Length..]);
        }
        string message = $"'{s.Written}' isn't defined.";
        if (candidates.FirstOrDefault(c => string.Equals(c, s.Written, StringComparison.OrdinalIgnoreCase)) is { } sameLetters)
            return $"{message} Did you mean '{sameLetters}'? Names are case-sensitive.";
        return Closest(s.Written, candidates, s.Written.Length >= 5 ? 2 : 1) is { } near
            ? $"{message} Did you mean '{near}'?"
            : message;
    }

    /// <summary>Precedence climbing over C's operator levels; columns are 1-based.</summary>
    private sealed class ExpressionParser(Assembler6502 asm, int line, string text, int start, int end)
    {
        private static readonly (string Op, int Level)[] Operators =
        [
            ("||", 0), ("&&", 1), ("==", 5), ("!=", 5), ("<=", 6), (">=", 6), ("<<", 7), (">>", 7),
            ("|", 2), ("^", 3), ("&", 4), ("<", 6), (">", 6), ("+", 8), ("-", 8), ("*", 9), ("/", 9), ("%", 9),
        ];

        private int pos = start;
        private bool failed;

        public Expr? Parse()
        {
            var e = Binary(0);
            if (e is null) return null;
            Skip();
            return pos < end ? Fail(pos, $"Unexpected '{text[pos]}' in this expression.") : e;
        }

        private Expr? Binary(int minLevel)
        {
            var left = Unary();
            while (left is not null)
            {
                Skip();
                var match = Operators.FirstOrDefault(o =>
                    pos + o.Op.Length <= end && string.CompareOrdinal(text, pos, o.Op, 0, o.Op.Length) == 0);
                if (match.Op is null || match.Level < minLevel) break;
                int column = pos + 1;
                pos += match.Op.Length;
                var right = Binary(match.Level + 1);
                if (right is null) return null;
                left = new Assembler6502.Binary(column, match.Op, left, right);
            }
            return left;
        }

        private Expr? Unary()
        {
            Skip();
            if (pos >= end) return Fail(pos, "A value is missing here.");
            char c = text[pos];
            int column = pos + 1;
            switch (c)
            {
                case '-' or '+' or '~' or '!' or '<' or '>':
                {
                    pos++;
                    var operand = Unary();
                    return operand is null ? null : new Assembler6502.Unary(column, c, operand);
                }
                case '(':
                {
                    pos++;
                    var inner = Binary(0);
                    if (inner is null) return null;
                    Skip();
                    if (pos >= end || text[pos] != ')') return Fail(pos, "A ')' is missing.");
                    pos++;
                    return inner;
                }
                case '$':
                    pos++;
                    return Digits(column, 16, "'$' must be followed by hex digits, as in $FF.");
                case '%':
                    pos++;
                    return Digits(column, 2, "'%' must be followed by binary digits, as in %1010.");
                case '\'' or '"':
                {
                    var bytes = asm.ParseString(line, text, pos, end, out int next);
                    pos = next;
                    if (bytes is null)
                    {
                        failed = true;
                        return null;
                    }
                    return bytes.Length == 1
                        ? new Num(column, bytes[0])
                        : Fail(column - 1, $"A quoted character stands for one byte; {text[(column - 1)..next]} has {bytes.Length}.");
                }
                case '*':
                    pos++;
                    return new Here(column);
            }

            if (char.IsAsciiDigit(c)) return Number(column);
            if (IsWordStart(text, pos, end))
            {
                int wordEnd = WordEnd(text, pos, end);
                string name = text[pos..wordEnd];
                pos = wordEnd;
                return new Sym(column, name.StartsWith('.') ? asm.scope + name : name, name, asm.scope);
            }
            return Fail(pos, $"'{c}' can't start a value.");
        }

        private Expr? Digits(int column, int radix, string message)
        {
            int s = pos;
            while (pos < end && char.IsAsciiLetterOrDigit(text[pos])) pos++;
            if (pos == s) return Fail(column - 1, message);
            return ParseDigits(text[s..pos], radix) is { } value
                ? new Num(column, value)
                : Fail(column - 1, $"'{text[(column - 1)..pos]}' isn't a valid {(radix == 16 ? "hex" : "binary")} number.");
        }

        private Expr? Number(int column)
        {
            int s = pos;
            while (pos < end && char.IsAsciiLetterOrDigit(text[pos])) pos++;
            string token = text[s..pos];
            long? value =
                token.Length > 2 && token[0] == '0' && token[1] is 'x' or 'X' ? ParseDigits(token[2..], 16)
                : token.Length > 2 && token[0] == '0' && token[1] is 'b' or 'B' && token[2..].All(d => d is '0' or '1')
                    ? ParseDigits(token[2..], 2)
                : token.Length > 1 && token[^1] is 'h' or 'H' ? ParseDigits(token[..^1], 16)
                : ParseDigits(token, 10);
            return value is { } v
                ? new Num(column, v)
                : Fail(s, $"'{token}' isn't a number. Write hex as $FF, binary as %1010 and decimal as 255.");
        }

        private static long? ParseDigits(string digits, int radix)
        {
            if (digits.Length == 0) return null;
            long value = 0;
            foreach (char d in digits)
            {
                int digit = char.IsAsciiDigit(d) ? d - '0' : char.IsAsciiLetter(d) ? char.ToUpperInvariant(d) - 'A' + 10 : 99;
                if (digit >= radix) return null;
                value = value * radix + digit;
                if (value > 0xFFFF_FFFFL) return null;
            }
            return value;
        }

        private void Skip() => pos = SkipSpace(text, pos, end);

        private Expr? Fail(int index, string message)
        {
            if (!failed) asm.Error(line, index + 1, message);
            failed = true;
            return null;
        }
    }

    /// <summary>Reads a quoted string with C escapes (\n \r \t \0 \e \\ \" \' \xHH). Null (with an error) if malformed.</summary>
    private byte[]? ParseString(int line, string text, int start, int end, out int next)
    {
        char quote = text[start];
        var bytes = new List<byte>();
        int i = start + 1;
        while (i < end && text[i] != quote)
        {
            char c = text[i++];
            if (c == '\\' && i < end)
            {
                char escape = text[i++];
                int? value = escape switch
                {
                    'n' => 10, 'r' => 13, 't' => 9, '0' => 0, 'e' => 27, '\\' => '\\', '"' => '"', '\'' => '\'',
                    _ => null,
                };
                if (escape == 'x')
                {
                    int digits = 0, hex = 0;
                    while (digits < 2 && i < end && char.IsAsciiHexDigit(text[i]))
                    {
                        hex = hex * 16 + Convert.ToInt32(text[i].ToString(), 16);
                        i++;
                        digits++;
                    }
                    value = digits > 0 ? hex : null;
                }
                if (value is null)
                {
                    Error(line, i - 1, $"Unknown escape '\\{escape}'. Use \\n, \\r, \\t, \\0, \\\\, \\\" or \\xHH.");
                    next = end;
                    return null;
                }
                bytes.Add((byte)value.Value);
            }
            else if (c > 0xFF)
            {
                Error(line, i, $"'{c}' can't be stored in one byte; use plain ASCII characters.");
                next = end;
                return null;
            }
            else
            {
                bytes.Add((byte)c);
            }
        }
        if (i >= end)
        {
            Error(line, start + 1, "This text has no closing quote.");
            next = end;
            return null;
        }
        next = i + 1;
        return [.. bytes];
    }

    // ---- Scanning helpers ----------------------------------------------------------------------------------------

    private static bool IsIdentStart(char c) => char.IsAsciiLetter(c) || c == '_';

    private static bool IsIdentChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '_' or '.';

    /// <summary>A name, a mnemonic, or (with a leading dot) a directive or local label.</summary>
    private static bool IsWordStart(string text, int i, int end) =>
        i < end && (IsIdentStart(text[i]) || (text[i] == '.' && i + 1 < end && IsIdentStart(text[i + 1])));

    private static int WordEnd(string text, int i, int end)
    {
        i++;
        while (i < end && IsIdentChar(text[i])) i++;
        return i;
    }

    private static int SkipSpace(string text, int i, int end)
    {
        while (i < end && char.IsWhiteSpace(text[i])) i++;
        return i;
    }

    private static int TrimEnd(string text, int start, int end)
    {
        while (end > start && char.IsWhiteSpace(text[end - 1])) end--;
        return end;
    }

    /// <summary>The index after the closing quote of the string starting at <paramref name="i"/> (or end).</summary>
    private static int SkipQuoted(string text, int i, int end)
    {
        char quote = text[i++];
        while (i < end)
        {
            if (text[i] == '\\') i += 2;
            else if (text[i++] == quote) return i;
        }
        return end;
    }

    /// <summary>Where the code on a line ends: at a ';' outside quotes, with trailing space trimmed.</summary>
    private static int CodeEnd(string text)
    {
        int i = 0;
        while (i < text.Length)
        {
            if (text[i] is '"' or '\'') i = SkipQuoted(text, i, text.Length);
            else if (text[i] == ';') break;
            else i++;
        }
        return TrimEnd(text, 0, Math.Min(i, text.Length));
    }

    private static int MatchParen(string text, int open, int end)
    {
        int depth = 0;
        for (int i = open; i < end;)
        {
            char c = text[i];
            if (c is '"' or '\'') { i = SkipQuoted(text, i, end); continue; }
            if (c == '(') depth++;
            else if (c == ')' && --depth == 0) return i;
            i++;
        }
        return -1;
    }

    /// <summary>Splits at commas outside brackets and quotes.</summary>
    private static List<(int Start, int End)> SplitTopLevel(string text, int start, int end)
    {
        var parts = new List<(int, int)>();
        int depth = 0, from = start;
        for (int i = start; i < end;)
        {
            char c = text[i];
            if (c is '"' or '\'') { i = SkipQuoted(text, i, end); continue; }
            if (c == '(') depth++;
            else if (c == ')') depth--;
            else if (c == ',' && depth == 0)
            {
                parts.Add((from, i));
                from = i + 1;
            }
            i++;
        }
        parts.Add((from, end));
        return parts;
    }

    /// <summary>The nearest candidate within <paramref name="maxDistance"/> edits (a swap counts as one), or null.</summary>
    private static string? Closest(string word, IEnumerable<string> candidates, int maxDistance) =>
        candidates.Select(c => (Candidate: c, Distance: Distance(word, c)))
            .Where(x => x.Distance <= maxDistance)
            .OrderBy(x => x.Distance).ThenBy(x => x.Candidate, StringComparer.Ordinal)
            .Select(x => x.Candidate)
            .FirstOrDefault();

    private static int Distance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                    d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
            }
        }
        return d[a.Length, b.Length];
    }
}
