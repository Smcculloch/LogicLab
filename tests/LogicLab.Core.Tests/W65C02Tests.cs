using System.Globalization;
using LogicLab.Core.Electronics.Computer;

namespace LogicLab.Core.Tests;

/// <summary>A W65C02 on a 64 KiB RAM bus, clocked by hand, keeping a trace of the completed cycles.</summary>
internal sealed class Machine
{
    public readonly byte[] Memory = new byte[65536];
    public readonly W65C02 Cpu = new();
    public readonly List<BusCycle> Trace = [];

    public Machine(ushort resetVector = 0x8000)
    {
        Vector(0xFFFC, resetVector);
        Vector(0xFFFE, 0x9100);
        Vector(0xFFFA, 0x9200);
    }

    public void Vector(ushort at, ushort target)
    {
        Memory[at] = (byte)target;
        Memory[at + 1] = (byte)(target >> 8);
    }

    public void Load(ushort at, string hex)
    {
        foreach (var b in Bytes(hex)) Memory[at++] = b;
    }

    public static byte[] Bytes(string hex) =>
        hex.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(h => byte.Parse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray();

    /// <summary>One clock: the memory answers a read or takes a write.</summary>
    public BusCycle Step()
    {
        var bus = Cpu.Bus;
        if (bus.IsRead) Cpu.Clock(Memory[bus.Address]);
        else
        {
            Memory[bus.Address] = bus.Data;
            Cpu.Clock(0);
        }
        Trace.Add(Cpu.LastCycle);
        return Cpu.LastCycle;
    }

    public List<BusCycle> Steps(int count)
    {
        int start = Trace.Count;
        for (int i = 0; i < count; i++) Step();
        return Trace[start..];
    }

    /// <summary>Clocks until the next opcode fetch is on the bus; returns the number of cycles taken.</summary>
    public int RunInstruction()
    {
        int cycles = 0;
        do
        {
            Step();
            cycles++;
        } while (!Cpu.Bus.Sync && cycles < 100);
        return cycles;
    }

    public void RunUntil(Func<bool> done, int limit = 100_000)
    {
        for (int i = 0; i < limit && !done(); i++) Step();
        Assert.True(done(), "condition not reached");
    }

    /// <summary>Puts <paramref name="hex"/> at $9000, jumps there and runs <paramref name="instructions"/> instructions.</summary>
    public static Machine Execute(string hex, Action<Machine>? setup = null, int instructions = 1)
    {
        var m = new Machine();
        m.Load(0x9000, hex);
        setup?.Invoke(m);
        m.Cpu.Jump(0x9000);
        for (int i = 0; i < instructions; i++) m.RunInstruction();
        return m;
    }
}

public class W65C02Tests
{
    private const byte C = 0x01, Z = 0x02, I = 0x04, D = 0x08, V = 0x40, N = 0x80;

    // ---- Reset ------------------------------------------------------------------------------

    [Fact]
    public void PowerOnRunsTheResetSequence()
    {
        var m = new Machine(0x8123);
        var trace = m.Steps(7);
        Assert.All(trace, c => Assert.True(c.IsRead));
        Assert.All(trace, c => Assert.False(c.Sync));
        Assert.Equal([0x0100, 0x01FF, 0x01FE, 0xFFFC, 0xFFFD], trace[2..].Select(c => (int)c.Address));
        Assert.Equal([false, false, false, false, false, true, true], trace.Select(c => c.VectorPull));
        Assert.Equal(new BusCycle(0x8123, true, 0, true, false, false), m.Cpu.Bus);
        Assert.Equal(0xFD, m.Cpu.S);
        Assert.Equal(0x24, m.Cpu.P);   // I set, D clear, bit 5 reads as 1
        Assert.Equal(7, m.Cpu.Cycles);
        Assert.Equal(0x8123, m.Cpu.InstructionAddress);
    }

    [Fact]
    public void HoldingResetOnlyReadsThenRestarts()
    {
        var m = new Machine();
        m.Load(0x8000, "E6 10 4C 00 80");   // INC $10 : JMP $8000
        m.Steps(30);
        m.Cpu.ResetLine = true;
        var held = m.Steps(20);
        Assert.All(held.Skip(1), c => Assert.True(c.IsRead && !c.Sync && !c.VectorPull));
        byte count = m.Memory[0x10];
        byte s = m.Cpu.S;
        m.Cpu.ResetLine = false;
        // The clock that sees RESB released completes one last held cycle; the sequence follows.
        var sequence = m.Steps(8);
        Assert.False(sequence[0].VectorPull);
        Assert.Equal([0x100 + s, 0x100 + (byte)(s - 1), 0x100 + (byte)(s - 2), 0xFFFC, 0xFFFD],
            sequence[3..].Select(c => (int)c.Address));
        Assert.True(m.Cpu.Bus.Sync);
        Assert.Equal(0x8000, m.Cpu.Bus.Address);
        Assert.Equal((byte)(s - 3), m.Cpu.S);
        Assert.Equal(count, m.Memory[0x10]);
    }

    [Fact]
    public void ResetSetsIAndClearsD()
    {
        var m = new Machine();
        m.Load(0x8000, "58 F8 EA");   // CLI : SED : NOP
        m.Steps(7);
        m.RunInstruction();
        m.RunInstruction();
        Assert.Equal(D, m.Cpu.P & (I | D));
        m.Cpu.ResetLine = true;
        m.Step();
        m.Cpu.ResetLine = false;
        m.Steps(8);
        Assert.Equal(I, m.Cpu.P & (I | D));
    }

    // ---- Loads and stores -------------------------------------------------------------------

    [Fact]
    public void LoadsInEveryAddressingMode()
    {
        var m = new Machine();
        m.Memory[0x20] = 0x01;
        m.Memory[0x24] = 0x02;
        m.Memory[0x0300] = 0x03;
        m.Memory[0x0304] = 0x04;
        m.Memory[0x0310] = 0x05;
        m.Vector(0x40, 0x0400);
        m.Memory[0x0400] = 0x06;
        m.Memory[0x0410] = 0x07;
        m.Vector(0x44, 0x0500);
        m.Memory[0x0500] = 0x08;
        m.Memory[0x03] = 0x0A;   // $FF,X wraps within the zero page
        m.Load(0x8000,
            "A2 04 A0 10 A9 09 A5 20 B5 20 AD 00 03 BD 00 03 B9 00 03 B2 40 B1 40 A1 40 B5 FF " +
            "A6 20 B6 14 AE 00 03 BE F4 02 A4 20 B4 20 AC 10 03 BC 0C 03");
        m.Steps(7);
        m.RunInstruction();
        m.RunInstruction();
        var values = new List<int>();
        for (int i = 0; i < 9; i++)
        {
            m.RunInstruction();
            values.Add(m.Cpu.A);
        }
        Assert.Equal([0x09, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x0A], [.. values, NextA()]);
        var xs = new List<int>();
        for (int i = 0; i < 4; i++)
        {
            m.RunInstruction();
            xs.Add(m.Cpu.X);
        }
        Assert.Equal([0x01, 0x02, 0x03, 0x04], xs);
        var ys = new List<int>();
        for (int i = 0; i < 4; i++)
        {
            m.RunInstruction();
            ys.Add(m.Cpu.Y);
        }
        Assert.Equal([0x01, 0x02, 0x05, 0x05], ys);

        int NextA()
        {
            m.RunInstruction();
            return m.Cpu.A;
        }
    }

    [Fact]
    public void StoresInEveryAddressingMode()
    {
        var m = new Machine();
        m.Vector(0x40, 0x0400);
        m.Vector(0x44, 0x0500);
        m.Load(0x8000,
            "A2 04 A0 10 A9 11 85 20 95 20 8D 00 03 9D 00 03 99 00 03 " +
            "A9 22 92 40 91 40 A9 33 81 40 " +
            "86 50 96 50 8E 00 06 84 51 94 51 8C 01 06 DB");
        m.RunUntil(() => m.Cpu.IsStopped);
        Assert.Equal(0x11, m.Memory[0x20]);
        Assert.Equal(0x11, m.Memory[0x24]);
        Assert.Equal(0x11, m.Memory[0x0300]);
        Assert.Equal(0x11, m.Memory[0x0304]);
        Assert.Equal(0x11, m.Memory[0x0310]);
        Assert.Equal(0x22, m.Memory[0x0400]);
        Assert.Equal(0x22, m.Memory[0x0410]);
        Assert.Equal(0x33, m.Memory[0x0500]);
        Assert.Equal(0x04, m.Memory[0x50]);
        Assert.Equal(0x04, m.Memory[0x60]);
        Assert.Equal(0x04, m.Memory[0x0600]);
        Assert.Equal(0x10, m.Memory[0x51]);
        Assert.Equal(0x10, m.Memory[0x55]);
        Assert.Equal(0x10, m.Memory[0x0601]);
    }

    [Fact]
    public void ReadModifyWriteReadsTwiceAndWritesOnceWithMemoryLock()
    {
        var m = Machine.Execute("EE 34 12", x => x.Memory[0x1234] = 0x7F);
        var t = m.Trace;
        Assert.Equal(6, t.Count);
        Assert.Equal(0x80, m.Memory[0x1234]);
        Assert.Equal([true, true, true, true, true, false], t.Select(c => c.IsRead));
        Assert.Equal([false, false, false, true, true, true], t.Select(c => c.MemoryLock));
        Assert.Equal([0x9000, 0x9001, 0x9002, 0x1234, 0x1234, 0x1234], t.Select(c => (int)c.Address));
        Assert.True(t[0].Sync);
        Assert.Equal(N, m.Cpu.P & (N | Z));
    }

    [Fact]
    public void IndexedReadAcrossAPageReReadsTheOperand()
    {
        var m = Machine.Execute("BD FF 12", x => x.Memory[0x1300] = 0x42, instructions: 0);
        m.Cpu.X = 1;
        m.RunInstruction();
        Assert.Equal([0x9000, 0x9001, 0x9002, 0x9002, 0x1300], m.Trace.Select(c => (int)c.Address));
        Assert.Equal(0x42, m.Cpu.A);
    }

    // ---- Arithmetic -------------------------------------------------------------------------

    [Theory]
    // binary ADC: a, b, carry in -> result, flags (N V Z C)
    [InlineData(false, true, 0x50, 0x50, false, 0xA0, N | V)]
    [InlineData(false, true, 0xFF, 0x01, false, 0x00, Z | C)]
    [InlineData(false, true, 0x80, 0xFF, false, 0x7F, V | C)]
    [InlineData(false, true, 0x01, 0x01, true, 0x03, 0)]
    // binary SBC
    [InlineData(false, false, 0x50, 0xF0, true, 0x60, 0)]
    [InlineData(false, false, 0x50, 0xB0, true, 0xA0, N | V)]
    [InlineData(false, false, 0x05, 0x05, true, 0x00, Z | C)]
    [InlineData(false, false, 0x05, 0x05, false, 0xFF, N)]
    // decimal ADC: N and Z follow the result on the 65C02
    [InlineData(true, true, 0x09, 0x01, false, 0x10, 0)]
    [InlineData(true, true, 0x99, 0x01, false, 0x00, Z | C)]
    [InlineData(true, true, 0x58, 0x46, true, 0x05, V | C)]
    [InlineData(true, true, 0x79, 0x00, true, 0x80, N | V)]
    // decimal SBC
    [InlineData(true, false, 0x10, 0x01, true, 0x09, C)]
    [InlineData(true, false, 0x00, 0x01, true, 0x99, N)]
    [InlineData(true, false, 0x46, 0x12, true, 0x34, C)]
    [InlineData(true, false, 0x40, 0x13, false, 0x26, C)]
    public void AddAndSubtract(bool decimalMode, bool add, int a, int b, bool carry, int result, int flags)
    {
        string code = (decimalMode ? "F8 " : "D8 ") + (carry ? "38 " : "18 ")
            + $"A9 {a:X2} {(add ? "69" : "E9")} {b:X2}";
        var m = Machine.Execute(code, instructions: 3);
        int cycles = m.RunInstruction();
        Assert.Equal(result, m.Cpu.A);
        Assert.Equal(flags, m.Cpu.P & (N | V | Z | C));
        Assert.Equal(decimalMode ? 3 : 2, cycles);   // decimal costs the 65C02 a cycle
    }

    [Fact]
    public void CompareAndBit()
    {
        var m = Machine.Execute("A9 40 C9 40", instructions: 2);
        Assert.Equal(Z | C, m.Cpu.P & (N | Z | C));
        m = Machine.Execute("A2 10 E0 20", instructions: 2);
        Assert.Equal(N, m.Cpu.P & (N | Z | C));
        m = Machine.Execute("A9 01 24 30", x => x.Memory[0x30] = 0xC0, instructions: 2);
        Assert.Equal(N | V | Z, m.Cpu.P & (N | V | Z));
        // BIT # only sets Z: V keeps what it was (N was cleared by the LDA).
        m = Machine.Execute("A9 01 89 80", x => x.Cpu.P = N | V, instructions: 2);
        Assert.Equal(V | Z, m.Cpu.P & (N | V | Z));
    }

    // ---- Branches and jumps -----------------------------------------------------------------

    [Theory]
    [InlineData(0x9000, "D0 10", 0, 0x9012, 3)]       // taken
    [InlineData(0x9000, "D0 10", Z, 0x9002, 2)]       // not taken
    [InlineData(0x90F0, "D0 10", 0, 0x9102, 4)]       // taken across a page
    [InlineData(0x9000, "D0 FC", 0, 0x8FFE, 4)]       // taken backwards across a page
    [InlineData(0x9000, "80 FE", Z, 0x9000, 3)]       // BRA always branches
    [InlineData(0x9000, "B0 02", C, 0x9004, 3)]
    [InlineData(0x9000, "90 02", C, 0x9002, 2)]
    [InlineData(0x9000, "30 02", N, 0x9004, 3)]
    [InlineData(0x9000, "70 02", V, 0x9004, 3)]
    [InlineData(0x9000, "50 02", V, 0x9002, 2)]
    public void Branches(int at, string code, int flags, int target, int cycles)
    {
        var m = new Machine();
        m.Load((ushort)at, code);
        m.Cpu.P = (byte)flags;
        m.Cpu.Jump((ushort)at);
        Assert.Equal(cycles, m.RunInstruction());
        Assert.Equal(target, m.Cpu.PC);
    }

    [Fact]
    public void BranchAcrossAPageReadsTheTargetOffsetInTheOldPage()
    {
        var m = new Machine();
        m.Load(0x90F0, "D0 10");
        m.Cpu.Jump(0x90F0);
        m.RunInstruction();
        Assert.Equal([0x90F0, 0x90F1, 0x90F2, 0x9002], m.Trace.Select(c => (int)c.Address));
    }

    [Fact]
    public void JsrAndRts()
    {
        var m = new Machine();
        m.Load(0x8000, "20 00 90 DB");
        m.Load(0x9000, "60");
        m.Steps(7);
        int jsrCycles = m.RunInstruction();
        Assert.Equal(6, jsrCycles);
        var jsr = m.Trace[^6..];
        Assert.Equal([0x8000, 0x8001, 0x01FD, 0x01FD, 0x01FC, 0x8002], jsr.Select(c => (int)c.Address));
        Assert.Equal([true, true, true, false, false, true], jsr.Select(c => c.IsRead));
        Assert.Equal(0x80, m.Memory[0x01FD]);
        Assert.Equal(0x02, m.Memory[0x01FC]);   // the address of JSR's last byte
        Assert.Equal(0xFB, m.Cpu.S);
        Assert.Equal(0x9000, m.Cpu.PC);

        Assert.Equal(6, m.RunInstruction());
        Assert.Equal([0x9000, 0x9001, 0x01FB, 0x01FC, 0x01FD, 0x8002], m.Trace[^6..].Select(c => (int)c.Address));
        Assert.Equal(0x8003, m.Cpu.PC);
        Assert.Equal(0xFD, m.Cpu.S);
    }

    [Fact]
    public void Jumps()
    {
        var m = Machine.Execute("4C 34 12");
        Assert.Equal(0x1234, m.Cpu.PC);
        Assert.Equal(3, m.Trace.Count);

        // JMP ($12FF): the 65C02 takes the high byte from $1300, not $1200 as the NMOS 6502 did.
        m = Machine.Execute("6C FF 12", x =>
        {
            x.Memory[0x12FF] = 0x78;
            x.Memory[0x1300] = 0x56;
            x.Memory[0x1200] = 0xEE;
        });
        Assert.Equal(0x5678, m.Cpu.PC);
        Assert.Equal([0x9000, 0x9001, 0x9002, 0x12FF, 0x1200, 0x1300], m.Trace.Select(c => (int)c.Address));

        m = Machine.Execute("7C 00 03", x =>
        {
            x.Cpu.X = 2;
            x.Vector(0x0302, 0x1234);
        });
        Assert.Equal(0x1234, m.Cpu.PC);
        Assert.Equal(6, m.Trace.Count);
    }

    // ---- Interrupts -------------------------------------------------------------------------

    [Fact]
    public void BrkAndRti()
    {
        var m = new Machine();
        m.Load(0x8000, "58 F8 00 EA E8 DB");   // CLI : SED : BRK #$EA : INX : STP
        m.Load(0x9100, "C8 40");               // INY : RTI
        m.Steps(7);
        m.RunInstruction();
        m.RunInstruction();
        Assert.Equal(7, m.RunInstruction());
        var brk = m.Trace[^7..];
        Assert.Equal([0x8002, 0x8003, 0x01FD, 0x01FC, 0x01FB, 0xFFFE, 0xFFFF], brk.Select(c => (int)c.Address));
        Assert.Equal([false, false, false, false, false, true, true], brk.Select(c => c.VectorPull));
        Assert.Equal(0x80, m.Memory[0x01FD]);
        Assert.Equal(0x04, m.Memory[0x01FC]);              // BRK skips its signature byte
        Assert.Equal(0x20 | 0x10 | D, m.Memory[0x01FB]);   // B and bit 5 set in the pushed copy
        Assert.Equal(I, m.Cpu.P & (I | D));
        Assert.Equal(0x9100, m.Cpu.PC);

        m.RunUntil(() => m.Cpu.IsStopped);
        Assert.Equal(1, m.Cpu.X);
        Assert.Equal(1, m.Cpu.Y);
        Assert.Equal(D, m.Cpu.P & (I | D));
        Assert.Equal(0xFD, m.Cpu.S);
    }

    [Fact]
    public void IrqIsMaskedByIAndLevelSensitive()
    {
        var m = new Machine();
        // SEI ; loop: LDA $20 : BEQ loop ; CLI ; spin: NOP : JMP spin
        m.Load(0x8000, "78 A5 20 F0 FC 58 EA 4C 06 80");
        m.Load(0x9100, "E6 10 40");   // INC $10 : RTI
        m.Cpu.IrqLine = true;
        m.Steps(100);
        Assert.Equal(0, m.Memory[0x10]);

        m.Memory[0x20] = 1;
        m.RunUntil(() => m.Memory[0x10] != 0);
        int entry = m.Trace.FindIndex(c => c.VectorPull && c.Address == 0xFFFE);
        var pushes = m.Trace[(entry - 3)..entry];
        Assert.All(pushes, c => Assert.False(c.IsRead));
        Assert.Equal(0, pushes[2].Data & 0x10);   // B clear: an interrupt, not BRK
        Assert.Equal(0x20, pushes[2].Data & 0x20);
        var fetch = m.Trace[entry - 5];
        Assert.True(fetch.Sync);                  // the opcode fetched and thrown away
        Assert.Equal(fetch.Address, pushes[0].Data << 8 | pushes[1].Data);

        // Held low it interrupts again after every RTI; released, it stops.
        m.Steps(100);
        Assert.True(m.Memory[0x10] > 2);
        m.Cpu.IrqLine = false;
        m.Steps(20);
        byte count = m.Memory[0x10];
        m.Steps(200);
        Assert.Equal(count, m.Memory[0x10]);
    }

    [Fact]
    public void NmiIsEdgeTriggeredAndIgnoresI()
    {
        var m = new Machine();
        m.Load(0x8000, "78 EA 4C 01 80");   // SEI ; spin: NOP : JMP spin
        m.Load(0x9200, "E6 11 40");         // INC $11 : RTI
        m.Steps(20);
        m.Cpu.NmiLine = true;
        m.Steps(200);
        Assert.Equal(1, m.Memory[0x11]);
        Assert.Contains(m.Trace, c => c.VectorPull && c.Address == 0xFFFA);
        m.Cpu.NmiLine = false;
        m.Steps(50);
        Assert.Equal(1, m.Memory[0x11]);
        m.Cpu.NmiLine = true;
        m.Steps(50);
        Assert.Equal(2, m.Memory[0x11]);
    }

    [Fact]
    public void NmiTakesPriorityOverIrq()
    {
        var m = new Machine();
        m.Load(0x8000, "58 EA 4C 01 80");
        m.Load(0x9100, "E6 10 40");
        m.Load(0x9200, "E6 11 40");
        m.Steps(7);
        m.RunInstruction();
        m.RunInstruction();
        m.Cpu.IrqLine = true;
        m.Cpu.NmiLine = true;
        int start = m.Trace.Count;
        m.RunInstruction();
        m.RunInstruction();
        Assert.Equal(0xFFFA, m.Trace.Skip(start).First(c => c.VectorPull).Address);
    }

    // ---- WAI and STP ------------------------------------------------------------------------

    [Fact]
    public void WaiSleepsUntilAnInterruptAndAMaskedIrqJustWakesIt()
    {
        var m = new Machine();
        m.Load(0x8000, "78 CB E6 12 DB");   // SEI : WAI : INC $12 : STP
        m.Load(0x9100, "E6 10 40");
        m.RunUntil(() => m.Cpu.IsWaiting);
        var sleeping = m.Steps(50);
        Assert.All(sleeping, c => Assert.True(c.IsRead && !c.Sync && c.Address == 0x8002));
        Assert.Equal(0, m.Memory[0x12]);

        m.Cpu.IrqLine = true;
        m.RunUntil(() => m.Cpu.IsStopped);
        Assert.False(m.Cpu.IsWaiting);
        Assert.Equal(1, m.Memory[0x12]);
        Assert.Equal(0, m.Memory[0x10]);   // masked: resumed without servicing it
    }

    [Fact]
    public void WaiThenNmiRunsTheHandlerFirst()
    {
        var m = new Machine();
        m.Load(0x8000, "78 CB E6 12 DB");
        m.Load(0x9200, "E6 11 40");
        m.RunUntil(() => m.Cpu.IsWaiting);
        m.Steps(10);
        m.Cpu.NmiLine = true;
        m.RunUntil(() => m.Cpu.IsStopped);
        Assert.Equal(1, m.Memory[0x11]);
        Assert.Equal(1, m.Memory[0x12]);
    }

    [Fact]
    public void StpStopsUntilReset()
    {
        var m = new Machine();
        m.Load(0x8000, "E6 13 DB");   // INC $13 : STP
        m.RunUntil(() => m.Cpu.IsStopped);
        var bus = m.Cpu.Bus;
        m.Steps(100);
        Assert.Equal(bus, m.Cpu.Bus);
        m.Cpu.IrqLine = true;
        m.Cpu.NmiLine = true;
        m.Steps(100);
        Assert.True(m.Cpu.IsStopped);
        Assert.Equal(1, m.Memory[0x13]);

        m.Cpu.IrqLine = m.Cpu.NmiLine = false;
        m.Cpu.ResetLine = true;
        m.Step();
        m.Cpu.ResetLine = false;
        m.RunUntil(() => m.Cpu.IsStopped);
        Assert.Equal(2, m.Memory[0x13]);
    }

    // ---- 65C02 instructions -----------------------------------------------------------------

    [Fact]
    public void StoreZero()
    {
        var m = Machine.Execute("64 30 9E 00 03", x =>
        {
            x.Memory[0x30] = 0xFF;
            x.Memory[0x0301] = 0xFF;
            x.Cpu.X = 1;
        }, instructions: 2);
        Assert.Equal(0, m.Memory[0x30]);
        Assert.Equal(0, m.Memory[0x0301]);
    }

    [Fact]
    public void TestAndSetOrResetBits()
    {
        var m = Machine.Execute("04 31", x => { x.Cpu.A = 0x3C; x.Memory[0x31] = 0x0F; });
        Assert.Equal(0x3F, m.Memory[0x31]);
        Assert.Equal(0, m.Cpu.P & Z);
        m = Machine.Execute("0C 00 03", x => { x.Cpu.A = 0x3C; x.Memory[0x0300] = 0x03; });
        Assert.Equal(0x3F, m.Memory[0x0300]);
        Assert.Equal(Z, m.Cpu.P & Z);   // no bits in common
        m = Machine.Execute("14 31", x => { x.Cpu.A = 0x3C; x.Memory[0x31] = 0x3F; });
        Assert.Equal(0x03, m.Memory[0x31]);
        Assert.Equal(0, m.Cpu.P & Z);
        m = Machine.Execute("1C 00 03", x => { x.Cpu.A = 0x3C; x.Memory[0x0300] = 0x81; });
        Assert.Equal(0x81, m.Memory[0x0300]);
        Assert.Equal(Z, m.Cpu.P & Z);
    }

    [Fact]
    public void ResetAndSetMemoryBits()
    {
        var m = Machine.Execute("37 32 D7 33", x => { x.Memory[0x32] = 0xFF; }, instructions: 2);
        Assert.Equal(0xF7, m.Memory[0x32]);   // RMB3
        Assert.Equal(0x20, m.Memory[0x33]);   // SMB5
        Assert.Equal(10, m.Trace.Count);
    }

    [Theory]
    [InlineData("2F 33 10", 0x04, 0x9003)]   // BBR2, bit set: not taken
    [InlineData("AF 33 10", 0x04, 0x9013)]   // BBS2, bit set: taken
    [InlineData("AF 33 FD", 0x04, 0x9000)]   // BBS2 backwards
    [InlineData("0F 33 10", 0x04, 0x9013)]   // BBR0, bit clear: taken
    [InlineData("FF 33 10", 0x7F, 0x9003)]   // BBS7, bit clear: not taken
    public void BranchOnBit(string code, int value, int target)
    {
        var m = Machine.Execute(code, x => x.Memory[0x33] = (byte)value);
        Assert.Equal(target, m.Cpu.PC);
    }

    [Fact]
    public void PushAndPullIndexRegisters()
    {
        var m = Machine.Execute("DA 5A 7A FA", x => { x.Cpu.X = 0x5A; x.Cpu.Y = 0x80; x.Cpu.S = 0xFF; },
            instructions: 4);
        Assert.Equal(0x5A, m.Memory[0x01FF]);
        Assert.Equal(0x80, m.Memory[0x01FE]);
        Assert.Equal(0x80, m.Cpu.Y);
        Assert.Equal(0x5A, m.Cpu.X);
        Assert.Equal(0xFF, m.Cpu.S);
        Assert.Equal(0, m.Cpu.P & (N | Z));   // from PLX $5A
    }

    [Fact]
    public void IncrementAndDecrementAccumulator()
    {
        var m = Machine.Execute("1A", x => x.Cpu.A = 0xFF);
        Assert.Equal(0, m.Cpu.A);
        Assert.Equal(Z, m.Cpu.P & (N | Z));
        m = Machine.Execute("3A", x => x.Cpu.A = 0);
        Assert.Equal(0xFF, m.Cpu.A);
        Assert.Equal(N, m.Cpu.P & (N | Z));
    }

    [Fact]
    public void ZeroPageIndirect()
    {
        var m = Machine.Execute("B2 40 49 FF 92 42", x =>
        {
            x.Vector(0x40, 0x1234);
            x.Vector(0x42, 0x2345);
            x.Memory[0x1234] = 0x0F;
        }, instructions: 3);
        Assert.Equal(0xF0, m.Memory[0x2345]);
    }

    // ---- Timing -----------------------------------------------------------------------------

    [Theory]
    [InlineData("EA", 0, 0, 2)]
    [InlineData("03", 0, 0, 1)]          // reserved one-byte NOPs take one cycle
    [InlineData("02 00", 0, 0, 2)]
    [InlineData("44 00", 0, 0, 3)]
    [InlineData("54 00", 0, 0, 4)]
    [InlineData("DC 00 00", 0, 0, 4)]
    [InlineData("5C 00 00", 0, 0, 8)]
    [InlineData("A9 00", 0, 0, 2)]
    [InlineData("A5 00", 0, 0, 3)]
    [InlineData("B5 00", 0, 0, 4)]
    [InlineData("AD 00 03", 0, 0, 4)]
    [InlineData("BD 00 03", 0, 0, 4)]
    [InlineData("BD 01 03", 0xFF, 0, 5)]
    [InlineData("B9 FF 03", 0, 1, 5)]
    [InlineData("9D 00 03", 0, 0, 5)]    // stores always take the indexing cycle
    [InlineData("A1 40", 0, 0, 6)]
    [InlineData("B1 40", 0, 0, 5)]
    [InlineData("B1 40", 0, 1, 6)]       // ($40) = $03FF, +1 crosses
    [InlineData("91 40", 0, 0, 6)]
    [InlineData("B2 40", 0, 0, 5)]
    [InlineData("92 40", 0, 0, 5)]
    [InlineData("06 00", 0, 0, 5)]
    [InlineData("16 00", 0, 0, 6)]
    [InlineData("0E 00 03", 0, 0, 6)]
    [InlineData("1E 00 03", 0, 0, 6)]    // 65C02: shifts abs,X take 6 unless they cross
    [InlineData("1E 01 03", 0xFF, 0, 7)]
    [InlineData("FE 00 03", 0, 0, 7)]    // INC/DEC abs,X always take 7
    [InlineData("DE 00 03", 0, 0, 7)]
    [InlineData("04 00", 0, 0, 5)]
    [InlineData("0C 00 03", 0, 0, 6)]
    [InlineData("07 00", 0, 0, 5)]
    [InlineData("0F 00 00", 0, 0, 6)]    // BBR0 taken
    [InlineData("8F 00 00", 0, 0, 5)]    // BBS0 not taken
    [InlineData("20 00 90", 0, 0, 6)]
    [InlineData("60", 0, 0, 6)]
    [InlineData("40", 0, 0, 6)]
    [InlineData("00", 0, 0, 7)]
    [InlineData("4C 00 90", 0, 0, 3)]
    [InlineData("6C 40 00", 0, 0, 6)]
    [InlineData("7C 00 03", 0, 0, 6)]
    [InlineData("48", 0, 0, 3)]
    [InlineData("68", 0, 0, 4)]
    [InlineData("08", 0, 0, 3)]
    [InlineData("28", 0, 0, 4)]
    [InlineData("DA", 0, 0, 3)]
    [InlineData("7A", 0, 0, 4)]
    [InlineData("1A", 0, 0, 2)]
    [InlineData("89 00", 0, 0, 2)]
    [InlineData("3C 00 03", 0, 0, 4)]
    [InlineData("64 00", 0, 0, 3)]
    [InlineData("74 00", 0, 0, 4)]
    [InlineData("9C 00 03", 0, 0, 4)]
    [InlineData("9E 00 03", 0, 0, 5)]
    [InlineData("CB", 0, 0, 3)]
    [InlineData("DB", 0, 0, 3)]
    public void CycleCounts(string code, int x, int y, int cycles)
    {
        var m = new Machine();
        m.Load(0x9000, code);
        m.Vector(0x40, 0x03FF);
        m.Cpu.X = (byte)x;
        m.Cpu.Y = (byte)y;
        m.Cpu.Jump(0x9000);
        int count = 0;
        // WAI and STP leave no opcode fetch to stop at; count up to the cycle they halt in.
        while (count < 20 && !m.Cpu.IsWaiting && !m.Cpu.IsStopped)
        {
            m.Step();
            count++;
            if (m.Cpu.Bus.Sync) break;
        }
        Assert.Equal(cycles, count);
    }

    // ---- Saving -----------------------------------------------------------------------------

    // A loop that runs a little of everything: decimal ADC, (zp),Y across a page, RMW abs,X across a page,
    // JSR/RTS, BBR, BRK/RTI, then WAI. Interrupt lines are driven from the cycle count, so both machines see the
    // same signals at the same moments.
    private const string BusyProgram =
        "A2 FF 9A 58 A0 00 F8 18 A5 50 69 01 85 50 D8 91 52 E6 54 20 00 90 0F 50 02 00 EA C8 3E 01 03 " +
        "C0 04 D0 E3 CB 4C 06 80";

    private static Machine Busy()
    {
        var m = new Machine();
        m.Load(0x8000, BusyProgram);
        m.Load(0x9000, "5A 7A 60");        // PHY : PLY : RTS
        m.Load(0x9100, "48 E6 55 68 40");  // PHA : INC $55 : PLA : RTI
        m.Load(0x9200, "E6 56 40");        // INC $56 : RTI
        m.Vector(0x52, 0x02FE);
        return m;
    }

    private static void Drive(Machine m)
    {
        long t = m.Cpu.Cycles;
        m.Cpu.IrqLine = t is >= 420 and < 450;
        m.Cpu.NmiLine = t is >= 600 and < 640;
        m.Cpu.ResetLine = t is >= 900 and < 905;
    }

    private static List<BusCycle> RunDriven(Machine m, int cycles)
    {
        var trace = new List<BusCycle>(cycles);
        for (int i = 0; i < cycles; i++)
        {
            Drive(m);
            trace.Add(m.Cpu.Bus);
            m.Step();
        }
        return trace;
    }

    [Fact]
    public void BusyProgramCoversInterruptsAndWaiting()
    {
        var m = Busy();
        bool waited = false;
        for (int i = 0; i < 1000; i++)
        {
            Drive(m);
            m.Step();
            waited |= m.Cpu.IsWaiting;
        }
        Assert.True(waited);
        Assert.True(m.Memory[0x55] > 1);    // BRKs and the IRQ
        Assert.Equal(1, m.Memory[0x56]);    // the NMI
        Assert.Contains(m.Trace, c => !c.IsRead && c.Address == 0x0300);   // STA ($52),Y across a page
        Assert.Contains(m.Trace, c => !c.IsRead && c.Address == 0x0400);   // ROL $0301,X across a page
    }

    [Fact]
    public void SaveAndLoadAtEveryCycleResumeExactly()
    {
        const int Span = 1000, After = 150;
        for (int k = 0; k < Span; k++)
        {
            var original = Busy();
            RunDriven(original, k);
            string state = original.Cpu.SaveState();

            var copy = new Machine();
            original.Memory.CopyTo(copy.Memory, 0);
            copy.Cpu.LoadState(state);
            Assert.Equal(state, copy.Cpu.SaveState());

            var expected = RunDriven(original, After);
            var actual = RunDriven(copy, After);
            Assert.True(expected.SequenceEqual(actual), $"traces differ after loading at cycle {k}");
            Assert.Equal(original.Cpu.SaveState(), copy.Cpu.SaveState());
        }
    }

    [Fact]
    public void LoadStateRestoresRegistersAndCounters()
    {
        var m = Busy();
        RunDriven(m, 333);
        var copy = new W65C02();
        copy.LoadState(m.Cpu.SaveState());
        Assert.Equal((m.Cpu.A, m.Cpu.X, m.Cpu.Y, m.Cpu.S, m.Cpu.P, m.Cpu.PC),
            (copy.A, copy.X, copy.Y, copy.S, copy.P, copy.PC));
        Assert.Equal(m.Cpu.Cycles, copy.Cycles);
        Assert.Equal(m.Cpu.InstructionAddress, copy.InstructionAddress);
        Assert.Equal(m.Cpu.InstructionCycle, copy.InstructionCycle);
        Assert.Equal(m.Cpu.Bus, copy.Bus);
        Assert.Equal(m.Cpu.LastCycle, copy.LastCycle);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("W65C02/1,1,A9")]
    [InlineData("W65C02/1,1,A9,103,0,0,0,FD,24,8000,0,0,0,FD,24,8000,9,00,0,0,8000,8000,1,0,0,0,0")]   // 9 bytes claimed, 1 given
    [InlineData("W65C02/1,1,1FF,103,0,0,0,FD,24,8000,0,0,0,FD,24,8000,0,,0,0,8000,8000,1,0,0,0,0")]  // kind out of range
    [InlineData("W65C02/1,1,EA,103,0,0,0,FD,24,8000,0,0,0,FD,24,8000,5,0000000000,0,0,8000,8000,1,0,0,0,0")]  // NOP replayed past its end
    public void MalformedStateIsRepairedNotThrown(string? state)
    {
        var cpu = new W65C02();
        cpu.Clock(0);
        cpu.LoadState(state!);
        Assert.Equal(0, cpu.Cycles);   // powered on afresh
        var m = new Machine();
        for (int i = 0; i < 20; i++) cpu.Clock(m.Memory[cpu.Bus.Address]);
        Assert.Equal(20, cpu.Cycles);
    }

    // ---- Disassembly ------------------------------------------------------------------------

    [Theory]
    [InlineData(0x8000, "A9 FF", "LDA #$FF", 2)]
    [InlineData(0x8000, "8D 02 60", "STA $6002", 3)]
    [InlineData(0x8010, "D0 FE", "BNE $8010", 2)]
    [InlineData(0x8000, "F0 10", "BEQ $8012", 2)]
    [InlineData(0x8020, "0F 12 FD", "BBR0 $12,$8020", 3)]
    [InlineData(0x8000, "FF 12 00", "BBS7 $12,$8003", 3)]
    [InlineData(0x8000, "6C 34 12", "JMP ($1234)", 3)]
    [InlineData(0x8000, "7C 34 12", "JMP ($1234,X)", 3)]
    [InlineData(0x8000, "B1 40", "LDA ($40),Y", 2)]
    [InlineData(0x8000, "A1 40", "LDA ($40,X)", 2)]
    [InlineData(0x8000, "B2 40", "LDA ($40)", 2)]
    [InlineData(0x8000, "B6 10", "LDX $10,Y", 2)]
    [InlineData(0x8000, "BD 00 02", "LDA $0200,X", 3)]
    [InlineData(0x8000, "0A", "ASL A", 1)]
    [InlineData(0x8000, "1A", "INC A", 1)]
    [InlineData(0x8000, "EA", "NOP", 1)]
    [InlineData(0x8000, "03", "NOP", 1)]
    [InlineData(0x8000, "5C 34 12", "NOP $1234", 3)]
    [InlineData(0x8000, "77 10", "RMB7 $10", 2)]
    [InlineData(0x8000, "9C 00 60", "STZ $6000", 3)]
    [InlineData(0x8000, "CB", "WAI", 1)]
    public void Disassemble(int at, string code, string text, int length)
    {
        var bytes = Machine.Bytes(code);
        var (actual, actualLength) = W65C02.Disassemble(a => a - at < bytes.Length ? bytes[a - at] : (byte)0, (ushort)at);
        Assert.Equal(text, actual);
        Assert.Equal(length, actualLength);
    }

    [Fact]
    public void EveryOpcodeDisassembles()
    {
        for (int op = 0; op < 256; op++)
        {
            var (text, length) = W65C02.Disassemble(a => a == 0x8000 ? (byte)op : (byte)0x12, 0x8000);
            Assert.StartsWith(W65C02.Mnemonic((byte)op), text);
            Assert.InRange(length, 1, 3);
        }
    }
}
