using LogicLab.Core.Electronics.Computer;

namespace LogicLab.Core.Tests;

public class Assembler6502Tests
{
    private static AssembledProgram Ok(string source)
    {
        var program = AssembledProgram.Assemble(source);
        Assert.True(program.IsValid, string.Join("\n", program.Errors));
        return program;
    }

    /// <summary>Assembles <paramref name="source"/> at $8000 and returns the bytes it produced.</summary>
    private static byte[] Bytes(string source)
    {
        var program = Ok("  .org $8000\n" + source);
        return program.Memory[0x8000..(0x8000 + program.ByteCount)];
    }

    private static byte[] Hex(string hex) =>
        hex.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(b => Convert.ToByte(b, 16)).ToArray();

    private static AssemblyError SingleError(string source)
    {
        var program = AssembledProgram.Assemble(source);
        return Assert.Single(program.Errors);
    }

    // ---- Ben Eater's hello world ---------------------------------------------------------------------------------

    private const string HelloWorld = """
        PORTB = $6000
        PORTA = $6001
        DDRB = $6002
        DDRA = $6003

        E  = %10000000
        RW = %01000000
        RS = %00100000

          .org $8000

        reset:
          ldx #$ff
          txs
          lda #%11111111 ; Set all pins on port B to output
          sta DDRB
          lda #(E | RS)
          sta PORTA
          ldx #0
        print:
          lda message,x
          beq loop
          jsr print_char
          inx
          jmp print
        loop:
          jmp loop

        message: .asciiz "Hello, world!"

        lcd_wait:
          pha
          lda #%00000000
          sta DDRB
        lcdbusy:
          lda #RW
          sta PORTA
          lda PORTB
          and #%10000000
          bne lcdbusy
          pla
          rts

        print_char:
          jsr lcd_wait
          sta PORTB
          rts

          .org $fffc
          .word reset
          .word $0000
        """;

    [Fact]
    public void BenEatersHelloWorldAssemblesToTheExpectedBytes()
    {
        var program = Ok(HelloWorld);
        var m = program.Memory;

        Assert.Equal(Hex("A2 FF 9A A9 FF 8D 02 60 A9 A0 8D 01 60 A2 00"), m[0x8000..0x800F]);
        // print: lda message,x (forward reference: absolute,X) / beq loop / jsr print_char / inx / jmp print
        Assert.Equal(Hex("BD 1E 80 F0 07 20"), m[0x800F..0x8015]);
        Assert.Equal(Hex("E8 4C 0F 80 4C 1B 80"), m[0x8017..0x801E]);
        Assert.Equal("Hello, world!\0"u8.ToArray(), m[0x801E..0x802C]);
        // lcd_wait at $802C: pha / lda #0 / sta DDRB / lcdbusy: lda #RW ...
        Assert.Equal(Hex("48 A9 00 8D 02 60 A9 40 8D 01 60 AD 00 60 29 80 D0 F4 68 60"), m[0x802C..0x8040]);
        Assert.Equal(0x8040, program.Symbols["print_char"]);
        Assert.Equal(Hex("20 40 80"), m[0x8014..0x8017]);
        Assert.Equal(Hex("00 80 00 00"), m[0xFFFC..0x10000]);

        Assert.Equal(0x6000, program.Symbols["PORTB"]);
        Assert.Equal(0xA0 & 0xFF, program.Symbols["E"] | program.Symbols["RS"]);
        Assert.Equal(0x8000, program.Symbols["reset"]);
        Assert.Equal(0x47 + 4, program.ByteCount);
    }

    // ---- Addressing modes ----------------------------------------------------------------------------------------

    [Theory]
    [InlineData("  inx", "E8")]
    [InlineData("  asl", "0A")]
    [InlineData("  asl a", "0A")]
    [InlineData("  ASL A", "0A")]
    [InlineData("  inc", "1A")]
    [InlineData("  dec a", "3A")]
    [InlineData("  lda #$12", "A9 12")]
    [InlineData("  lda #-1", "A9 FF")]
    [InlineData("  lda $12", "A5 12")]
    [InlineData("  lda $12,x", "B5 12")]
    [InlineData("  ldx $12,Y", "B6 12")]
    [InlineData("  lda $1234", "AD 34 12")]
    [InlineData("  lda $1234,X", "BD 34 12")]
    [InlineData("  lda $1234,y", "B9 34 12")]
    [InlineData("  lda $12,y", "B9 12 00")] // LDA has no zp,Y, so absolute,Y
    [InlineData("  lda ($12,x)", "A1 12")]
    [InlineData("  lda ( $12 , X )", "A1 12")]
    [InlineData("  lda ($12),y", "B1 12")]
    [InlineData("  lda ($12)", "B2 12")]
    [InlineData("  jmp ($1234)", "6C 34 12")]
    [InlineData("  jmp ($1234,x)", "7C 34 12")]
    [InlineData("  jmp $1234", "4C 34 12")]
    [InlineData("  jmp $12", "4C 12 00")]
    [InlineData("  bne *", "D0 FE")]
    [InlineData("  bra * + 4", "80 02")]
    [InlineData("  rmb3 $12", "37 12")]
    [InlineData("  smb7 $12", "F7 12")]
    [InlineData("  bbr0 $12,*", "0F 12 FD")]
    [InlineData("  bbs5 $12,* + 10", "DF 12 07")]
    [InlineData("  bit #$80", "89 80")]
    [InlineData("  bit $12,x", "34 12")]
    [InlineData("  stz $1234,x", "9E 34 12")]
    [InlineData("  lda #(1 | 4)", "A9 05")]
    [InlineData("  lda (2+3)", "B2 05")]       // brackets ending the operand mean indirect, as in vasm
    [InlineData("  lda (2+3)*2", "A5 0A")]     // ...but not when the expression goes on
    [InlineData("  lda (2+3),x", "B5 05")]
    public void EachAddressingModeEncodes(string source, string expected) =>
        Assert.Equal(Hex(expected), Bytes(source));

    /// <summary>The W65C02S opcode matrix from WDC's datasheet, row by row ("-" = no instruction).</summary>
    private static readonly string[] OpcodeMatrix =
    [
        "brk.imp ora.izx - - tsb.zp ora.zp asl.zp rmb0.zp php.imp ora.imm asl.acc - tsb.abs ora.abs asl.abs bbr0.zpr",
        "bpl.rel ora.izy ora.izp - trb.zp ora.zpx asl.zpx rmb1.zp clc.imp ora.absy inc.acc - trb.abs ora.absx asl.absx bbr1.zpr",
        "jsr.abs and.izx - - bit.zp and.zp rol.zp rmb2.zp plp.imp and.imm rol.acc - bit.abs and.abs rol.abs bbr2.zpr",
        "bmi.rel and.izy and.izp - bit.zpx and.zpx rol.zpx rmb3.zp sec.imp and.absy dec.acc - bit.absx and.absx rol.absx bbr3.zpr",
        "rti.imp eor.izx - - - eor.zp lsr.zp rmb4.zp pha.imp eor.imm lsr.acc - jmp.abs eor.abs lsr.abs bbr4.zpr",
        "bvc.rel eor.izy eor.izp - - eor.zpx lsr.zpx rmb5.zp cli.imp eor.absy phy.imp - - eor.absx lsr.absx bbr5.zpr",
        "rts.imp adc.izx - - stz.zp adc.zp ror.zp rmb6.zp pla.imp adc.imm ror.acc - jmp.ind adc.abs ror.abs bbr6.zpr",
        "bvs.rel adc.izy adc.izp - stz.zpx adc.zpx ror.zpx rmb7.zp sei.imp adc.absy ply.imp - jmp.aix adc.absx ror.absx bbr7.zpr",
        "bra.rel sta.izx - - sty.zp sta.zp stx.zp smb0.zp dey.imp bit.imm txa.imp - sty.abs sta.abs stx.abs bbs0.zpr",
        "bcc.rel sta.izy sta.izp - sty.zpx sta.zpx stx.zpy smb1.zp tya.imp sta.absy txs.imp - stz.abs sta.absx stz.absx bbs1.zpr",
        "ldy.imm lda.izx ldx.imm - ldy.zp lda.zp ldx.zp smb2.zp tay.imp lda.imm tax.imp - ldy.abs lda.abs ldx.abs bbs2.zpr",
        "bcs.rel lda.izy lda.izp - ldy.zpx lda.zpx ldx.zpy smb3.zp clv.imp lda.absy tsx.imp - ldy.absx lda.absx ldx.absy bbs3.zpr",
        "cpy.imm cmp.izx - - cpy.zp cmp.zp dec.zp smb4.zp iny.imp cmp.imm dex.imp wai.imp cpy.abs cmp.abs dec.abs bbs4.zpr",
        "bne.rel cmp.izy cmp.izp - - cmp.zpx dec.zpx smb5.zp cld.imp cmp.absy phx.imp stp.imp - cmp.absx dec.absx bbs5.zpr",
        "cpx.imm sbc.izx - - cpx.zp sbc.zp inc.zp smb6.zp inx.imp sbc.imm nop.imp - cpx.abs sbc.abs inc.abs bbs6.zpr",
        "beq.rel sbc.izy sbc.izp - - sbc.zpx inc.zpx smb7.zp sed.imp sbc.absy plx.imp - - sbc.absx inc.absx bbs7.zpr",
    ];

    private static readonly Dictionary<string, (string Operand, string Bytes, AddressingMode Mode)> ModeSamples = new()
    {
        ["imp"] = ("", "", AddressingMode.Implied),
        ["acc"] = ("a", "", AddressingMode.Accumulator),
        ["imm"] = ("#$12", "12", AddressingMode.Immediate),
        ["zp"] = ("$12", "12", AddressingMode.ZeroPage),
        ["zpx"] = ("$12,x", "12", AddressingMode.ZeroPageX),
        ["zpy"] = ("$12,y", "12", AddressingMode.ZeroPageY),
        ["abs"] = ("$1234", "34 12", AddressingMode.Absolute),
        ["absx"] = ("$1234,x", "34 12", AddressingMode.AbsoluteX),
        ["absy"] = ("$1234,y", "34 12", AddressingMode.AbsoluteY),
        ["ind"] = ("($1234)", "34 12", AddressingMode.Indirect),
        ["izx"] = ("($12,x)", "12", AddressingMode.ZeroPageIndexedIndirect),
        ["izy"] = ("($12),y", "12", AddressingMode.ZeroPageIndirectIndexed),
        ["izp"] = ("($12)", "12", AddressingMode.ZeroPageIndirect),
        ["aix"] = ("($1234,x)", "34 12", AddressingMode.AbsoluteIndexedIndirect),
        ["rel"] = ("*", "FE", AddressingMode.Relative),
        ["zpr"] = ("$12,*", "12 FD", AddressingMode.ZeroPageRelative),
    };

    [Fact]
    public void EveryOpcodeInTheW65C02SMatrixAssembles()
    {
        var expected = new HashSet<(string, AddressingMode)>();
        for (int row = 0; row < 16; row++)
        {
            var cells = OpcodeMatrix[row].Split(' ');
            Assert.Equal(16, cells.Length);
            for (int column = 0; column < 16; column++)
            {
                if (cells[column] == "-") continue;
                int opcode = row << 4 | column;
                var (mnemonic, mode) = (cells[column].Split('.')[0], cells[column].Split('.')[1]);
                var sample = ModeSamples[mode];
                var bytes = Bytes($"  {mnemonic} {sample.Operand}");
                Assert.True(Hex($"{opcode:X2} {sample.Bytes}").SequenceEqual(bytes),
                    $"{mnemonic} {sample.Operand}: expected {opcode:X2} {sample.Bytes}, got {Convert.ToHexString(bytes)}");
                Assert.Equal(opcode, AssembledProgram.Opcode(mnemonic, sample.Mode));
                Assert.Equal(bytes.Length, AssembledProgram.InstructionLength(sample.Mode));
                expected.Add((mnemonic, sample.Mode));
            }
        }

        // Nothing beyond the datasheet: 212 opcodes, all distinct.
        var table = (from m in AssembledProgram.Mnemonics
                     from mode in Enum.GetValues<AddressingMode>()
                     where AssembledProgram.Opcode(m, mode) is not null
                     select (m, mode)).ToHashSet();
        Assert.Equal(212, expected.Count);
        Assert.True(expected.SetEquals(table));
    }

    [Fact]
    public void MnemonicsAndDirectivesAreLowerCase()
    {
        Assert.Contains("lda", AssembledProgram.Mnemonics);
        Assert.Contains("bbs7", AssembledProgram.Mnemonics);
        Assert.Contains("stz", AssembledProgram.Mnemonics);
        Assert.Contains(".org", AssembledProgram.Directives);
        Assert.Contains(".dc.b", AssembledProgram.Directives);
        Assert.All(AssembledProgram.Mnemonics, m => Assert.Equal(m.ToLowerInvariant(), m));
    }

    // ---- Zero page, forward references, labels -------------------------------------------------------------------

    [Fact]
    public void ZeroPageIsUsedOnlyWhenTheValueIsKnownInPassOne()
    {
        var bytes = Bytes("""
            zp = $10
              lda zp        ; known, fits: zero page
              lda later     ; forward reference: absolute, even though it turns out to be $20
              lda big       ; known but too big: absolute
              sta zp,x
              sta later,x
            big = $1234
            later = $20
            """);
        Assert.Equal(Hex("A5 10 AD 20 00 AD 34 12 95 10 9D 20 00"), bytes);
    }

    [Fact]
    public void ForwardReferencesResolveAndSizesStayStable()
    {
        var program = Ok("""
              .org $8000
              jmp start
              bne done
              lda table,x
            start:
              lda #<table
              ldx #>table
            done:
              rts
            table: .byte 1, 2, 3
            """);
        var m = program.Memory;
        // jmp(3) bne(2) lda abs,x(3) -> start = $8008; lda #(2) ldx #(2) -> done = $800C; rts -> table = $800D.
        Assert.Equal(0x8008, program.Symbols["start"]);
        Assert.Equal(0x800D, program.Symbols["table"]);
        Assert.Equal(Hex("4C 08 80 D0 07 BD 0D 80 A9 0D A2 80 60 01 02 03"), m[0x8000..0x8010]);
    }

    [Fact]
    public void ConstantsDefinedInTermsOfLaterLabelsResolve()
    {
        var program = Ok("""
              .org $8000
            END_PTR = finish + 1
            OFFSET = END_PTR - $8000
              .word END_PTR, OFFSET
            finish:
              nop
            """);
        Assert.Equal(0x8005, program.Symbols["END_PTR"]);
        Assert.Equal(Hex("05 80 05 00"), program.Memory[0x8000..0x8004]);
    }

    [Fact]
    public void LocalLabelsAreScopedToTheirGlobalLabel()
    {
        var program = Ok("""
              .org $8000
            first:
              ldx #3
            .loop:
              dex
              bne .loop
            second:
              ldy #3
            .loop:
              dey
              bne .loop
              jmp first.loop
            """);
        Assert.Equal(0x8002, program.Symbols["first.loop"]);
        Assert.Equal(0x8007, program.Symbols["second.loop"]);
        Assert.Equal(Hex("A2 03 CA D0 FD A0 03 88 D0 FD 4C 02 80"), program.Memory[0x8000..0x800D]);
    }

    [Fact]
    public void LabelsWithoutColonsInTheFirstColumnAndInstructionsAfterLabels()
    {
        var program = Ok("""
              .org $8000
            start lda #1
            again: inx
              bne again
            loop jmp loop
            """);
        Assert.Equal(0x8000, program.Symbols["start"]);
        Assert.Equal(0x8002, program.Symbols["again"]);
        Assert.Equal(0x8005, program.Symbols["loop"]);
        Assert.Equal(Hex("A9 01 E8 D0 FD 4C 05 80"), program.Memory[0x8000..0x8008]);
    }

    [Fact]
    public void MnemonicsAndDirectivesIgnoreCaseButSymbolsDoNot()
    {
        var program = AssembledProgram.Assemble("""
            Value = 1
              .ORG $8000
              LDA #Value
              Lda #value
            """);
        var error = Assert.Single(program.Errors);
        Assert.Equal(4, error.Line);
        Assert.Equal(8, error.Column);
        Assert.Contains("'value' isn't defined", error.Message);
        Assert.Contains("Did you mean 'Value'", error.Message);
    }

    // ---- Constants, expressions, data ----------------------------------------------------------------------------

    [Fact]
    public void ConstantsWithEquAndSet()
    {
        var bytes = Bytes("""
            A1 .equ 5
            B1: .equ A1 + 1
            C1 = 7
            count .set 1
              .byte A1, B1, C1, count
            count .set count + 1
              .byte count
            """);
        Assert.Equal(Hex("05 06 07 01 02"), bytes);
    }

    [Theory]
    [InlineData("1 + 2 * 3", 7)]
    [InlineData("(1 + 2) * 3", 9)]
    [InlineData("$10 | %0101", 0x15)]
    [InlineData("0x10 + 0b11", 0x13)]
    [InlineData("0FFh", 0xFF)]
    [InlineData("1 << 4 | 1", 0x11)]
    [InlineData("$F0 & $3C ^ $FF", 0xF0 & 0x3C ^ 0xFF)]
    [InlineData("$1234 >> 8", 0x12)]
    [InlineData("<$1234", 0x34)]
    [InlineData(">$1234", 0x12)]
    [InlineData("~0 & $FF", 0xFF)]
    [InlineData("-1 & $FF", 0xFF)]
    [InlineData("17 % 5", 2)]
    [InlineData("17 / 5", 3)]
    [InlineData("'A'", 65)]
    [InlineData("\"a\" - 'a' + 1", 1)]
    [InlineData("'A' + 1", 66)]
    [InlineData("'\\n'", 10)]
    [InlineData("10 - 2 - 3", 5)]
    [InlineData("(3 > 2) & 1", 1)]
    [InlineData("!0 & 1", 1)]
    public void ExpressionsFollowCPrecedence(string expression, int expected)
    {
        var program = Ok($"X = {expression}");
        Assert.Equal(expected, program.Symbols["X"]);
    }

    [Fact]
    public void StarIsTheCurrentAddress()
    {
        var bytes = Bytes("""
              nop
            here = *
              .word *, here
              jmp *
            """);
        Assert.Equal(Hex("EA 01 80 01 80 4C 05 80"), bytes);
    }

    [Fact]
    public void DataDirectives()
    {
        var bytes = Bytes("""
              .byte 1, $FF, -1, 'A', "Hi"
              .db 2
              .dc.b 3
              .word $1234, label
              .dw 1
              .dc.w 2
              .ascii "ab", 'c'
              .asciiz "x;y"   ; a semicolon inside quotes is not a comment
              .string "z\n"
            label:
            """);
        Assert.Equal(Hex("01 FF FF 41 48 69 02 03 34 12 1A 80 01 00 02 00 61 62 63 78 3B 79 00 7A 0A 00"), bytes);
    }

    [Fact]
    public void ReserveAndAlign()
    {
        var program = Ok("""
              .org $8001
              .blk 2
              .ds 1, $EA
              .res 2, 7
            aligned:
              .align 4
            next:
              .byte $AA
            """);
        Assert.Equal(Hex("00 00 EA 07 07"), program.Memory[0x8001..0x8006]);
        Assert.Equal(0x8006, program.Symbols["aligned"]);
        Assert.Equal(0x8010, program.Symbols["next"]);
        Assert.Equal(0xAA, program.Memory[0x8010]);
        Assert.True(program.IsDefined(0x800F));
        Assert.Equal(16, program.ByteCount);
    }

    [Fact]
    public void StarEqualsSetsTheAddressAndEndStopsAssembly()
    {
        var program = Ok("""
            * = $9000
              nop
              .end
              this is not assembled
            """);
        Assert.Equal(0xEA, program.Memory[0x9000]);
        Assert.Equal(1, program.ByteCount);
    }

    // ---- Errors --------------------------------------------------------------------------------------------------

    [Fact]
    public void UndefinedSymbolIsReportedWithLineAndColumn()
    {
        var error = SingleError("  .org $8000\n  nop\n  lda mesage,x\nmessage: .byte 0");
        Assert.Equal(3, error.Line);
        Assert.Equal(7, error.Column);
        Assert.Equal("'mesage' isn't defined. Did you mean 'message'?", error.Message);
    }

    [Fact]
    public void BranchOutOfRange()
    {
        var error = SingleError("  .org $8000\nstart:\n  .blk 128\n  bne start");
        Assert.Equal(4, error.Line);
        Assert.Equal("Branch target is 130 bytes away; a branch reaches only -128..+127. Use JMP.", error.Message);

        Ok("  .org $8000\nstart:\n  .blk 126\n  bne start"); // exactly -128
        Ok("  .org $8000\n  beq end\n  .blk 127\nend:");     // exactly +127
        Assert.Contains("128 bytes away", SingleError("  .org $8000\n  beq end\n  .blk 128\nend:").Message);
    }

    [Theory]
    [InlineData("  sta #5", "STA can't be used with an immediate value (#)")]
    [InlineData("  ldx $1234,x", "LDX can't be used with an address indexed by X")]
    [InlineData("  jmp ($12),y", "JMP can't be used with (zp),Y")]
    [InlineData("  inx 5", "INX doesn't take an operand.")]
    [InlineData("  lda", "LDA needs an operand")]
    [InlineData("  lda a", "LDA can't be used with the accumulator")]
    [InlineData("  lda ($12,y)", "There is no (zp,Y) mode")]
    [InlineData("  lda #1,x", "can't have an index")]
    [InlineData("  lda $12,z", "write X or Y")]
    public void BadAddressingModes(string source, string message)
    {
        var error = SingleError(source);
        Assert.Equal(1, error.Line);
        Assert.Contains(message, error.Message);
    }

    [Fact]
    public void BadModeListsTheFormsThatExist()
    {
        var error = SingleError("  stx $10,x");
        Assert.Equal("STX can't be used with an address indexed by X (addr,X). It can be written as: STX zp, STX zp,Y, STX addr.",
            error.Message);
        Assert.Equal(7, error.Column);
    }

    [Theory]
    [InlineData("  lad #1", "Unknown instruction 'lad'. Did you mean LDA?", 3)]
    [InlineData("lad #1", "Unknown instruction 'lad'. Did you mean LDA?", 1)]
    [InlineData("  org $8000", "Directives start with a dot: write .org.", 3)]
    [InlineData("org $8000", "Directives start with a dot: write .org.", 1)]
    [InlineData("  loop", "If it is a label, put a colon after it (loop:)", 3)]
    [InlineData("  .bytes 1", "Unknown directive '.bytes'. Did you mean .byte?", 3)]
    [InlineData("  .include \"x.s\"", "Unknown directive '.include'.", 3)]
    public void UnknownInstructionsAndDirectives(string source, string message, int column)
    {
        var error = SingleError(source);
        Assert.Contains(message, error.Message);
        Assert.Equal(column, error.Column);
    }

    [Fact]
    public void DuplicateLabelsAndConstants()
    {
        var program = AssembledProgram.Assemble("""
            loop:
              nop
            loop:
              nop
            X = 1
            X = 2
            Y .set 1
            Y .set 2
            """);
        Assert.Equal(2, program.Errors.Count);
        Assert.Equal((3, 1, "'loop' is already defined on line 1."),
            (program.Errors[0].Line, program.Errors[0].Column, program.Errors[0].Message));
        Assert.Equal(6, program.Errors[1].Line);
        Assert.Equal("'X' is already defined on line 5.", program.Errors[1].Message);
    }

    [Fact]
    public void OverlappingBytesAreReported()
    {
        var program = AssembledProgram.Assemble("""
              .org $8000
              lda #1
              .org $8001
              nop
            """);
        var error = Assert.Single(program.Errors);
        Assert.Equal(4, error.Line);
        Assert.Contains("$8001 already holds a byte from line 2", error.Message);
    }

    [Theory]
    [InlineData("  lda #300", "#300 does not fit in a byte")]
    [InlineData("BIG = 300\n  lda #BIG", "#BIG (300) does not fit in a byte")]
    [InlineData("  .byte 256", "256 does not fit in a byte")]
    [InlineData("  .word $10000", "does not fit in a 16-bit word")]
    [InlineData("  stx $1234,y", "STX zp,Y works only with a zero-page address ($00-$FF), and $1234 isn't one.")]
    [InlineData("  lda ($1234),y", "works only with a zero-page address")]
    [InlineData("  lda $10000", "outside the 6502's 64K address space")]
    [InlineData("  .org $10000", "outside the 6502's 64K address space")]
    [InlineData("  .org later\nlater:", "must be known here")]
    [InlineData("  .org $FFFF\n  .word 1", "past the end of memory")]
    [InlineData("X = 1 / 0", "Division by zero")]
    [InlineData("A = B\nB = A", "depends on itself")]
    [InlineData("  lda #'AB'", "stands for one byte")]
    [InlineData("  .byte \"abc", "no closing quote")]
    [InlineData("  lda #$", "'$' must be followed by hex digits")]
    [InlineData("  lda #12z", "'12z' isn't a number")]
    [InlineData("  lda #(1+2", "A ')' is missing")]
    [InlineData("  lda #1 2", "Unexpected '2'")]
    [InlineData("  .equ 5", ".equ needs a name in front of it")]
    public void ValueErrors(string source, string message)
    {
        var program = AssembledProgram.Assemble(source);
        Assert.Contains(program.Errors, e => e.Message.Contains(message));
    }

    [Fact]
    public void AllErrorsAreCollectedInLineOrder()
    {
        var program = AssembledProgram.Assemble("""
              .org $8000
              lad #1
              lda nowhere
              sta #2
              nop
              bne away
            """);
        Assert.Equal(new[] { 2, 3, 4, 6 }, program.Errors.Select(e => e.Line));
        Assert.False(program.IsValid);
        Assert.Equal(0xEA, program.Memory[0x8003]); // the good lines still assemble
    }

    [Theory]
    [InlineData("")]
    [InlineData(";")]
    [InlineData("((((")]
    [InlineData("  lda ((((")]
    [InlineData("  lda #'")]
    [InlineData("  .byte \"\\")]
    [InlineData("  lda (,x)")]
    [InlineData("  lda ,")]
    [InlineData(":")]
    [InlineData("  .org")]
    [InlineData("  .blk")]
    [InlineData("  .align 99")]
    [InlineData("  bbr0 $12")]
    [InlineData("x = = 3")]
    [InlineData("  .word \"hello\"")]
    [InlineData("  lda #-")]
    [InlineData("  lda #1 <<")]
    [InlineData("\t*")]
    public void MalformedSourceNeverThrows(string source)
    {
        var program = AssembledProgram.Assemble(source);
        Assert.All(program.Errors, e => Assert.True(e.Line >= 1 && e.Column >= 1));
    }

    // ---- Output --------------------------------------------------------------------------------------------------

    [Fact]
    public void RomSeesOnlyTheLowAddressLines()
    {
        var program = Ok(HelloWorld);
        var rom = program.Rom();
        Assert.Equal(0x8000, rom.Length);
        Assert.Equal(0xA2, rom[0x0000]);
        Assert.Equal(0xFF, rom[0x0001]);
        Assert.Equal(0xFF, rom[0x1000]);           // never assembled: erased EEPROM
        Assert.Equal(Hex("00 80 00 00"), rom[0x7FFC..0x8000]);

        var zeroFilled = program.Rom(0x8000, 0x00);
        Assert.Equal(0x00, zeroFilled[0x1000]);

        var small = program.Rom(0x2000);            // an 8K ROM: $8000 and $E000 both land in it
        Assert.Equal(0xA2, small[0x0000]);
        Assert.Equal(0x00, small[0x1FFC]);
        Assert.Equal(0x80, small[0x1FFD]);

        Assert.Throws<ArgumentOutOfRangeException>(() => program.Rom(0x3000));
    }

    [Fact]
    public void ListingAndLineAt()
    {
        var program = Ok("""
            ; comment
              .org $8000
            start:
              lda #1      ; line 4
              sta $6000   ; line 5
              .byte 1,2,3 ; line 6
            """);
        Assert.Equal(
            new[] { (4, 0x8000, "A901"), (5, 0x8002, "8D0060"), (6, 0x8005, "010203") },
            program.Listing.Select(l => (l.Line, l.Address, Convert.ToHexString(l.Bytes))));
        Assert.Equal(4, program.LineAt(0x8000));
        Assert.Equal(4, program.LineAt(0x8001));
        Assert.Equal(5, program.LineAt(0x8004));
        Assert.Equal(6, program.LineAt(0x8007));
        Assert.Null(program.LineAt(0x8008));
        Assert.Null(program.LineAt(0x7FFF));
        Assert.False(program.IsDefined(-1));
        Assert.Equal(8, program.ByteCount);
    }
}
