using System.IO.Compression;
using LogicLab.Core.Electronics.Computer;
using LogicLab.Core.Model;

namespace LogicLab.Core.Electronics;

/// <summary>
/// A 32 KiB memory in the JEDEC 28-pin wide DIP shared by the 28C256 EEPROM and the 62256 static RAM: fifteen address
/// lines, eight data lines, and three active-low controls. With CE̅ and OE̅ low (and WE̅ high) it drives the byte at
/// the address onto the data lines; otherwise it lets go of them, so several chips can share one data bus.
/// </summary>
public abstract class MemoryIc(string typeId, IcPin[] pins) : LogicIc(typeId, "", pins)
{
    /// <summary>Pin numbers of A0-A14 and D0-D7, in bit order.</summary>
    protected static readonly int[] AddressPins = [10, 9, 8, 7, 6, 5, 4, 3, 25, 24, 21, 23, 2, 26, 1];
    protected static readonly int[] DataPins = [11, 12, 13, 15, 16, 17, 18, 19];

    protected const int ChipEnablePin = 20, OutputEnablePin = 22, WriteEnablePin = 27;

    public const int Size = 0x8000;

    protected static IcPin[] MemoryPins(string chipEnable, string chipEnableDescription) =>
    [
        Input("A14", "Address bit 14"), Input("A12", "Address bit 12"), Input("A7", "Address bit 7"), Input("A6", "Address bit 6"),
        Input("A5", "Address bit 5"), Input("A4", "Address bit 4"), Input("A3", "Address bit 3"), Input("A2", "Address bit 2"),
        Input("A1", "Address bit 1"), Input("A0", "Address bit 0"),
        Both("D0", "Data bit 0"), Both("D1", "Data bit 1"), Both("D2", "Data bit 2"), Gnd,
        Both("D3", "Data bit 3"), Both("D4", "Data bit 4"), Both("D5", "Data bit 5"), Both("D6", "Data bit 6"), Both("D7", "Data bit 7"),
        Input(Bar(chipEnable), chipEnableDescription), Input("A10", "Address bit 10"),
        Input(Bar("OE"), "Output enable (active low): low to read"), Input("A11", "Address bit 11"),
        Input("A9", "Address bit 9"), Input("A8", "Address bit 8"), Input("A13", "Address bit 13"),
        Input(Bar("WE"), "Write enable (active low): low to write"), Vcc,
    ];

    protected readonly byte[] contents = new byte[Size];

    /// <summary>The 32 KiB the chip holds.</summary>
    public ReadOnlySpan<byte> Contents => contents;

    public override int RowSpan => 6;
    protected override bool HasFamily => false;
    protected override LogicSpec Spec => CmosTtlInputs;

    /// <summary>The address on A0-A14 now.</summary>
    public int Address => Read(AddressPins);

    /// <summary>True while the chip drives the data lines.</summary>
    public bool IsReading { get; private set; }

    protected bool Selected => !In(ChipEnablePin);
    protected bool Writing => Selected && !In(WriteEnablePin);

    protected override void Evaluate()
    {
        IsReading = Selected && !In(OutputEnablePin) && In(WriteEnablePin);
        if (IsReading) Write(contents[Address], DataPins);
        else Release(DataPins);
        Store();
    }

    /// <summary>Takes a byte from the data lines when the chip is being written.</summary>
    protected abstract void Store();

    /// <summary>Saves the contents compressed: mostly erased or empty memory squeezes to a few bytes.</summary>
    protected override void SaveChipState(IDictionary<string, string> state) => state["data"] = Pack(contents);

    protected override void LoadChipState(IReadOnlyDictionary<string, string> state)
    {
        if (state.GetValueOrDefault("data") is { } data) Unpack(data, contents);
    }

    internal static string Pack(byte[] bytes)
    {
        using var buffer = new MemoryStream();
        using (var deflate = new DeflateStream(buffer, CompressionLevel.Optimal)) deflate.Write(bytes);
        return Convert.ToBase64String(buffer.ToArray());
    }

    /// <summary>Fills <paramref name="into"/> from <see cref="Pack"/>'s text; leaves it alone if the text is damaged.</summary>
    internal static bool Unpack(string text, byte[] into)
    {
        try
        {
            using var deflate = new DeflateStream(new MemoryStream(Convert.FromBase64String(text)), CompressionMode.Decompress);
            var bytes = new byte[into.Length];
            deflate.ReadExactly(bytes);
            bytes.CopyTo(into, 0);
            return true;
        }
        catch (Exception e) when (e is FormatException or InvalidDataException or EndOfStreamException)
        {
            return false;
        }
    }

    public override IEnumerable<Reading> Readings =>
    [
        .. base.Readings,
        new("Address", $"${Address:X4}"),
        new("Data", IsReading ? $"${contents[Address]:X2} (reading)" : "not driving the bus"),
    ];
}

/// <summary>
/// AT28C256: a 32 KiB EEPROM, the program memory of a breadboard 6502 computer. It keeps its contents without power.
/// The chip is programmed from assembly source in the app (as a programmer such as the TL866 would burn a file); a
/// running circuit can also write it, a byte at a time with WE̅, like the real chip (without its 10 ms write cycle).
/// </summary>
public sealed class Eeprom28C256 : MemoryIc
{
    private static readonly PropertyDescriptor ProgramProperty = new("Program", "Program", PropertyKind.Code);

    private string program = "";
    private bool writeStarted;
    private int writeAddress;
    private byte writeData;

    public Eeprom28C256() : base("AT28C256", MemoryPins("CE", "Chip enable (active low)")) => Program = ExampleRoms.Default.Source;

    public override string PartNumber => "AT28C256";

    public override Pin Supply => PinNumber(28);
    public override Pin Ground => PinNumber(14);

    /// <summary>
    /// The assembly source burnt into the chip. Setting it assembles it and fills the chip: addresses the program
    /// leaves out read $FF, as on an erased EEPROM. A program with errors leaves the chip erased.
    /// </summary>
    public string Program
    {
        get => program;
        set
        {
            program = value;
            Assembled = AssembledProgram.Assemble(value);
            var image = Assembled.IsValid ? Assembled.Rom(Size) : Erased();
            image.CopyTo(contents, 0);
        }
    }

    /// <summary>The program as assembled, with its listing and any errors.</summary>
    public AssembledProgram Assembled { get; private set; } = null!;

    private static byte[] Erased()
    {
        var bytes = new byte[Size];
        Array.Fill(bytes, (byte)0xFF);
        return bytes;
    }

    /// <summary>
    /// The 28C256 latches the address when a write starts (WE̅ or CE̅ falling) and the data when it ends.
    /// </summary>
    protected override void Store()
    {
        if (Writing)
        {
            if (!writeStarted) writeAddress = Address;
            writeStarted = true;
            writeData = (byte)Read(DataPins);
        }
        else if (writeStarted)
        {
            writeStarted = false;
            contents[writeAddress] = writeData;
        }
    }

    protected override void PowerOn() => writeStarted = false;

    public override IEnumerable<PropertyDescriptor> GetProperties()
    {
        foreach (var p in base.GetProperties()) yield return p;
        yield return ProgramProperty;
    }

    public override string GetProperty(string name) => name == ProgramProperty.Name ? Program : base.GetProperty(name);

    public override void SetProperty(string name, string value)
    {
        if (name == ProgramProperty.Name) Program = value;
        else base.SetProperty(name, value);
    }

    protected override string? ChipProblem() => Assembled.IsValid ? null
        : $"The program has {Assembled.Errors.Count} error{(Assembled.Errors.Count == 1 ? "" : "s")}, so the chip is still blank. Fix it in the editor.";
}

/// <summary>
/// 62256: 32 KiB of static RAM. While CS̅ and WE̅ are both low it stores the byte on the data lines; with CS̅ and OE̅
/// low it reads. It forgets everything when the power goes (here it powers up empty, a real one holds random bytes).
/// </summary>
public sealed class Sram62256() : MemoryIc("SRAM62256", MemoryPins("CS", "Chip select (active low)"))
{
    public override string PartNumber => "62256";

    public override Pin Supply => PinNumber(28);
    public override Pin Ground => PinNumber(14);

    protected override void Store()
    {
        if (Writing) contents[Address] = (byte)Read(DataPins);
    }

    protected override void PowerOn() => Array.Clear(contents);
}
