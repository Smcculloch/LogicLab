using System.Text;
using LogicLab.Core.Electronics;
using LogicLab.Core.Electronics.Computer;
using Xunit.Abstractions;

namespace LogicLab.Core.Tests;

/// <summary>The files of chip programmers, and programs read back from the bytes.</summary>
public class RomFileTests(ITestOutputHelper output)
{
    private const int Size = Eeprom28C256.Size;

    public static TheoryData<string> Programs => [.. ExampleRoms.All.Select(p => p.Name)];

    private static byte[] Rom(string name) => AssembledProgram.Assemble(ExampleRoms.All.Single(p => p.Name == name).Source).Rom();

    [Fact]
    public void ABinaryFileFillsTheChipFromTheStart()
    {
        var image = RomFile.Read([1, 2, 3], Size);
        Assert.Equal(Size, image.Length);
        Assert.Equal([1, 2, 3, 0xFF, 0xFF], image[..5]);
        Assert.Equal("The file has 32,769 bytes, and the chip holds 32,768.", Assert.Throws<RomFileException>(() => RomFile.Read(new byte[Size + 1], Size)).Message);
        Assert.Throws<RomFileException>(() => RomFile.Read([], Size));
        // A binary file that begins with a colon is still binary.
        Assert.Equal((byte)':', RomFile.Read([(byte)':', 0, 200], Size)[0]);
    }

    [Fact]
    public void IntelHexIsReadAsInItsStandard()
    {
        // The example that everyone uses for the checksum.
        const string file = ":0300300002337A1E\r\n:00000001FF\r\n";
        Assert.Equal([0x02, 0x33, 0x7A], RomFile.Read(Encoding.ASCII.GetBytes(file), Size)[0x30..0x33]);

        string Problem(string text) => Assert.Throws<RomFileException>(() => RomFile.Read(Encoding.ASCII.GetBytes(text), Size)).Message;
        Assert.Equal("Line 1 is damaged: its checksum is wrong.", Problem(":0300300002337B1E\n:00000001FF"));
        Assert.Equal("Line 1 is not Intel HEX.", Problem(":03003000\n"));
        Assert.Equal("Line 2 is not Intel HEX.", Problem(":0300300002337A1E\nhello\n:00000001FF"));
        Assert.Equal("The end of the file is missing.", Problem(":0300300002337A1E\n"));
        Assert.Equal("There are no bytes in the file.", Problem(":00000001FF"));
    }

    /// <summary>Addresses as the 6502 sees them, from $8000, and as the chip does, from 0.</summary>
    [Fact]
    public void HexAddressesMayBeTheComputersOrTheChips()
    {
        byte[] Read(string text) => RomFile.Read(Encoding.ASCII.GetBytes(text), Size);
        Assert.Equal(0xEA, Read(":01800000EA95\n:00000001FF")[0]);
        Assert.Equal(0xEA, Read(":01000000EA15\n:00000001FF")[0]);
        Assert.Equal(0xEA, Read(":020000040001F9\n:01800000EA95\n:00000001FF")[0]);
        Assert.Equal("The file has bytes from $0000 to $8000, more than the chip holds.",
            Assert.Throws<RomFileException>(() => Read(":01000000EA15\n:01800000EA95\n:00000001FF")).Message);
    }

    [Theory]
    [MemberData(nameof(Programs))]
    public void ExamplesSurviveBothKindsOfFile(string name)
    {
        var rom = Rom(name);
        Assert.Equal(rom, RomFile.Read(rom, Size));
        string hex = RomFile.ToHex(rom);
        Assert.Equal(Size / 16 + 1, hex.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Equal(rom, RomFile.Read(Encoding.ASCII.GetBytes(hex), Size));
    }

    [Theory]
    [MemberData(nameof(Programs))]
    public void AProgramReadBackGivesTheSameBytes(string name)
    {
        var rom = Rom(name);
        string source = Disassembler6502.Disassemble(rom, "Read back.");
        output.WriteLine(source[..Math.Min(source.Length, 6000)]);
        var again = AssembledProgram.Assemble(source);
        Assert.Empty(again.Errors);
        Assert.Equal(rom, again.Rom());
        Assert.StartsWith("; Read back.\n", source);
        Assert.Contains("\nreset:\n", source);
        Assert.DoesNotContain("...", source);
        // Mostly instructions, not a heap of bytes.
        var lines = source.Split('\n');
        Assert.True(lines.Count(l => l.Contains(".byte")) < lines.Length / 3, name);
    }

    [Fact]
    public void ATextComesBackAsText() =>
        Assert.Contains(".asciiz \"Hello, world!\"", Disassembler6502.Disassemble(AssembledProgram.Assemble(ExampleRoms.HelloWorld.Source).Rom()));

    [Fact]
    public void AnyBytesAtAllComeBack()
    {
        var random = new Random(6502);
        for (int round = 0; round < 12; round++)
        {
            var rom = new byte[Size];
            Array.Fill(rom, (byte)0xFF);
            random.NextBytes(rom.AsSpan(0, round < 2 ? Size : 1500));
            // Addresses to start at, somewhere in the noise.
            for (int v = 0x7FFA; v < Size; v += 2) (rom[v], rom[v + 1]) = ((byte)random.Next(256), (byte)(0x80 + random.Next(5)));
            var again = AssembledProgram.Assemble(Disassembler6502.Disassemble(rom));
            Assert.Empty(again.Errors);
            Assert.True(rom.AsSpan().SequenceEqual(again.Rom()), $"round {round}");
        }
        Assert.True(AssembledProgram.Assemble(Disassembler6502.Disassemble(new byte[Size])).Rom().All(b => b == 0));
    }

    /// <summary>The assembler takes the shortest way to say it, and the program may not have.</summary>
    [Fact]
    public void AnInstructionTheAssemblerWouldShortenIsKeptAsBytes()
    {
        var rom = AssembledProgram.Assemble("  .org $8000\nreset:\n  .byte $ad, $12, $00\n  jmp reset\n  .org $fffc\n  .word reset\n").Rom();
        string source = Disassembler6502.Disassemble(rom);
        Assert.Contains(".byte $ad, $12, $00  ; lda $0012", source);
        Assert.Contains("jmp reset", source);
        Assert.Equal(rom, AssembledProgram.Assemble(source).Rom());
    }
}
