using System.Globalization;
using System.Text;

namespace LogicLab.Core.Electronics.Computer;

/// <summary>One bus cycle as the CPU's pins show it.</summary>
/// <param name="Address">A0-A15.</param>
/// <param name="IsRead">RWB: true for a read (high), false for a write.</param>
/// <param name="Data">The byte being written. For <see cref="W65C02.LastCycle"/> it is also the byte that was read.</param>
/// <param name="Sync">SYNC high: this cycle fetches an opcode.</param>
/// <param name="VectorPull">VPB low: this cycle reads an interrupt or reset vector.</param>
/// <param name="MemoryLock">MLB low: one of the read, modify and write cycles of a read-modify-write instruction.</param>
public readonly record struct BusCycle(ushort Address, bool IsRead, byte Data, bool Sync, bool VectorPull, bool MemoryLock);

/// <summary>
/// The WDC W65C02S, modelled one bus cycle at a time, with no knowledge of what it is wired to. The owner plays the
/// part of the clock and the rest of the computer: <see cref="Bus"/> is what the pins show during the current cycle,
/// and on each PHI2 falling edge it calls <see cref="Clock"/> with whatever was on the data bus, which ends that cycle
/// and starts the next. Every read and write the real chip makes happens in the same cycle here, dummy reads included
/// (their addresses follow the W65C02S, which re-reads an instruction byte where the NMOS 6502 read a half-computed
/// address), so a bus monitor sees the same trace as on the breadboard.
/// </summary>
/// <remarks>
/// Each instruction is a C# iterator that yields once per bus cycle. To save mid-instruction, the state keeps the
/// registers as they were when the instruction began and the bytes it has read so far; loading builds the iterator
/// again and replays those bytes without touching the bus.
/// </remarks>
public sealed class W65C02
{
    private const byte FlagC = 0x01, FlagZ = 0x02, FlagI = 0x04, FlagD = 0x08, FlagB = 0x10, FlagU = 0x20,
        FlagV = 0x40, FlagN = 0x80;

    // What the CPU is doing besides opcodes 0x00-0xFF. KindFetch is "fetch an opcode and run it".
    private const int KindIrq = 0x100, KindNmi = 0x101, KindReset = 0x102, KindFetch = 0x103;

    private enum Phase : byte { Fetch, Execute, Wait, Stop, ResetHeld }

    private byte a, x, y, s, p = FlagU;
    private ushort pc;

    private Phase phase;
    private int pending = KindFetch;            // what the opcode fetch on the bus leads to
    private int kind;                           // the routine running in Phase.Execute
    private IEnumerator<int>? routine;
    private byte data;                          // the byte read in the cycle that just ended
    private BusCycle bus;
    private bool irqLine, nmiLine, nmiPending, waiting, stopped;

    // For SaveState: the registers when the routine began and the bytes fed to it since.
    private byte startA, startX, startY, startS, startP;
    private ushort startPc;
    private readonly byte[] log = new byte[16];
    private int step;

    /// <summary>A fresh chip, running its reset sequence.</summary>
    public W65C02() => PowerOn();

    // ---- Registers and pins -----------------------------------------------------------------

    /// <summary>The accumulator.</summary>
    public byte A { get => a; set => a = value; }

    /// <summary>Index register X.</summary>
    public byte X { get => x; set => x = value; }

    /// <summary>Index register Y.</summary>
    public byte Y { get => y; set => y = value; }

    /// <summary>The stack pointer: the stack is $0100 + S, growing down.</summary>
    public byte S { get => s; set => s = value; }

    /// <summary>
    /// The program counter. Set while an opcode fetch is on the bus, the fetch moves to the new address (as a
    /// debugger's "set PC" would); otherwise the running instruction carries on with it. See also <see cref="Jump"/>.
    /// </summary>
    public ushort PC
    {
        get => pc;
        set
        {
            pc = value;
            if (phase == Phase.Fetch && pending == KindFetch)
            {
                InstructionAddress = value;
                bus = FetchCycle(value);
            }
        }
    }

    /// <summary>
    /// The status register, NV1BDIZC. Bit 5 always reads as 1; the B bit reads as 0, because it is not stored: it
    /// only exists in the copy that BRK and PHP push.
    /// </summary>
    public byte P { get => p; set => p = (byte)((value | FlagU) & ~FlagB); }

    /// <summary>The bus cycle in progress: what the address, R/W, SYNC, VPB and MLB pins show, and a write's data.</summary>
    public BusCycle Bus => bus;

    /// <summary>The cycle the last <see cref="Clock"/> completed, with <see cref="BusCycle.Data"/> filled in for reads.</summary>
    public BusCycle LastCycle { get; private set; }

    /// <summary>True while RESB is held low. While held, each clock is a read cycle and nothing runs; on release the reset sequence runs.</summary>
    public bool ResetLine { get; set; }

    /// <summary>True while IRQB is asserted (low). Level-sensitive; ignored while the I flag is set.</summary>
    public bool IrqLine { get => irqLine; set => irqLine = value; }

    /// <summary>True while NMIB is asserted (low). Edge-triggered: each assertion requests one interrupt.</summary>
    public bool NmiLine
    {
        get => nmiLine;
        set
        {
            if (value && !nmiLine) nmiPending = true;
            nmiLine = value;
        }
    }

    /// <summary>After WAI, until an interrupt line is asserted.</summary>
    public bool IsWaiting => waiting;

    /// <summary>After STP, until reset.</summary>
    public bool IsStopped => stopped;

    /// <summary>Clock cycles since power-on.</summary>
    public long Cycles { get; private set; }

    /// <summary>The address of the opcode of the instruction in progress (for an interrupt, where it was taken).</summary>
    public ushort InstructionAddress { get; private set; }

    /// <summary>The opcode being executed, or -1 during an opcode fetch, an interrupt, reset, WAI or STP.</summary>
    public int CurrentOpcode => phase == Phase.Execute && kind < 0x100 ? kind : -1;

    /// <summary>Which cycle of the instruction <see cref="Bus"/> is, counting the opcode fetch as 1.</summary>
    public int InstructionCycle => phase == Phase.Execute ? step + (kind == KindReset ? 1 : 2) : 1;

    // ---- Clocking ---------------------------------------------------------------------------

    /// <summary>
    /// PHI2 falling edge: completes the cycle on <see cref="Bus"/> (<paramref name="dataIn"/> is what was on the data
    /// bus; it is ignored for a write) and puts the next cycle on the bus.
    /// </summary>
    public void Clock(byte dataIn)
    {
        Cycles++;
        var done = bus;
        if (done.IsRead) LastCycle = done with { Data = dataIn };
        else LastCycle = done;

        if (ResetLine)
        {
            // RESB low abandons whatever was going on, a latched NMI included; the chip keeps reading until it
            // is released, and the reset sequence starts with the cycle after that.
            routine = null;
            phase = Phase.ResetHeld;
            waiting = stopped = nmiPending = false;
            bus = new BusCycle(pc, true, 0, false, false, false);
            return;
        }

        switch (phase)
        {
            case Phase.ResetHeld:
                Begin(KindReset);
                break;
            case Phase.Fetch:
                Begin(pending == KindFetch ? dataIn : pending);
                break;
            case Phase.Execute:
                data = done.IsRead ? dataIn : (byte)0;
                if (step < log.Length) log[step] = data;
                step++;
                if (!routine!.MoveNext()) Finish();
                break;
            case Phase.Wait:
                if (irqLine || nmiPending)
                {
                    waiting = false;
                    Boundary();
                }
                break;
            case Phase.Stop:
                break;
        }
    }

    /// <summary>
    /// A fresh chip: registers zero (so S ends up $FD), not waiting or stopped, cycle count zero, and the reset
    /// sequence on the bus as if RESB had just been released.
    /// </summary>
    public void PowerOn()
    {
        a = x = y = s = 0;
        p = FlagU;
        pc = 0;
        waiting = stopped = nmiPending = false;
        Cycles = 0;
        LastCycle = default;
        InstructionAddress = 0;
        Begin(KindReset);
    }

    /// <summary>
    /// Abandons the instruction in progress and fetches the next opcode from <paramref name="address"/>: a debugger's
    /// "go to", also used to start a test at a known place. Clears WAI and STP.
    /// </summary>
    public void Jump(ushort address)
    {
        routine = null;
        waiting = stopped = false;
        pc = address;
        Boundary();
    }

    private void Begin(int k)
    {
        startA = a; startX = x; startY = y; startS = s; startP = p; startPc = pc;
        if (!Start(k)) Finish();
    }

    /// <summary>Creates the routine for <paramref name="k"/> and runs it up to its first bus cycle.</summary>
    private bool Start(int k)
    {
        phase = Phase.Execute;
        kind = k;
        step = 0;
        if (k < 0x100) pc++;
        routine = Create(k);
        return routine is not null && routine.MoveNext();
    }

    private void Finish()
    {
        routine = null;
        if (stopped)
            phase = Phase.Stop;
        else if (waiting && !irqLine && !nmiPending)
            phase = Phase.Wait;
        else
        {
            waiting = false;
            Boundary();
        }
    }

    /// <summary>
    /// Between instructions: the next cycle is an opcode fetch. A pending interrupt still fetches (SYNC high) but
    /// throws the opcode away and runs the interrupt sequence instead, as the real chip does.
    /// </summary>
    private void Boundary()
    {
        phase = Phase.Fetch;
        InstructionAddress = pc;
        if (nmiPending)
        {
            nmiPending = false;
            pending = KindNmi;
        }
        else if (irqLine && (p & FlagI) == 0)
            pending = KindIrq;
        else
            pending = KindFetch;
        bus = FetchCycle(pc);
    }

    // ---- Bus cycles -------------------------------------------------------------------------

    private static BusCycle FetchCycle(ushort address) => new(address, true, 0, true, false, false);

    private int Read(int address)
    {
        bus = new BusCycle((ushort)address, true, 0, false, false, false);
        return 0;
    }

    private int ReadLocked(int address)
    {
        bus = new BusCycle((ushort)address, true, 0, false, false, true);
        return 0;
    }

    private int ReadVector(int address)
    {
        bus = new BusCycle((ushort)address, true, 0, false, true, false);
        return 0;
    }

    private int Write(int address, byte value, bool locked = false)
    {
        bus = new BusCycle((ushort)address, false, value, false, false, locked);
        return 0;
    }

    private static int Stack(byte pointer) => 0x100 | pointer;

    // ---- Decoding ---------------------------------------------------------------------------

    private enum Op : byte
    {
        Adc, And, Asl, Bbr, Bbs, Bcc, Bcs, Beq, Bit, Bmi, Bne, Bpl, Bra, Brk, Bvc, Bvs, Clc, Cld, Cli, Clv, Cmp, Cpx,
        Cpy, Dec, Dex, Dey, Eor, Inc, Inx, Iny, Jmp, Jsr, Lda, Ldx, Ldy, Lsr, Nop, Ora, Pha, Php, Phx, Phy, Pla, Plp,
        Plx, Ply, Rmb, Rol, Ror, Rti, Rts, Sbc, Sec, Sed, Sei, Smb, Sta, Stp, Stx, Sty, Stz, Tax, Tay, Trb, Tsb, Tsx,
        Txa, Txs, Tya, Wai,
    }

    // One = a reserved one-byte, one-cycle NOP. Zpr = zero page and relative (BBR/BBS). Iax = (abs,X).
    private enum Mode : byte { Imp, One, Acc, Imm, Zp, Zpx, Zpy, Abs, Abx, Aby, Izx, Izy, Izp, Ind, Iax, Rel, Zpr }

    // The W65C02S opcode matrix, row by row ($00-$0F first).
    private static readonly string[] Matrix =
    [
        "BRK imp,ORA izx,NOP imm,NOP one,TSB zp,ORA zp,ASL zp,RMB0 zp,PHP imp,ORA imm,ASL acc,NOP one,TSB abs,ORA abs,ASL abs,BBR0 zpr",
        "BPL rel,ORA izy,ORA izp,NOP one,TRB zp,ORA zpx,ASL zpx,RMB1 zp,CLC imp,ORA aby,INC acc,NOP one,TRB abs,ORA abx,ASL abx,BBR1 zpr",
        "JSR abs,AND izx,NOP imm,NOP one,BIT zp,AND zp,ROL zp,RMB2 zp,PLP imp,AND imm,ROL acc,NOP one,BIT abs,AND abs,ROL abs,BBR2 zpr",
        "BMI rel,AND izy,AND izp,NOP one,BIT zpx,AND zpx,ROL zpx,RMB3 zp,SEC imp,AND aby,DEC acc,NOP one,BIT abx,AND abx,ROL abx,BBR3 zpr",
        "RTI imp,EOR izx,NOP imm,NOP one,NOP zp,EOR zp,LSR zp,RMB4 zp,PHA imp,EOR imm,LSR acc,NOP one,JMP abs,EOR abs,LSR abs,BBR4 zpr",
        "BVC rel,EOR izy,EOR izp,NOP one,NOP zpx,EOR zpx,LSR zpx,RMB5 zp,CLI imp,EOR aby,PHY imp,NOP one,NOP abs,EOR abx,LSR abx,BBR5 zpr",
        "RTS imp,ADC izx,NOP imm,NOP one,STZ zp,ADC zp,ROR zp,RMB6 zp,PLA imp,ADC imm,ROR acc,NOP one,JMP ind,ADC abs,ROR abs,BBR6 zpr",
        "BVS rel,ADC izy,ADC izp,NOP one,STZ zpx,ADC zpx,ROR zpx,RMB7 zp,SEI imp,ADC aby,PLY imp,NOP one,JMP iax,ADC abx,ROR abx,BBR7 zpr",
        "BRA rel,STA izx,NOP imm,NOP one,STY zp,STA zp,STX zp,SMB0 zp,DEY imp,BIT imm,TXA imp,NOP one,STY abs,STA abs,STX abs,BBS0 zpr",
        "BCC rel,STA izy,STA izp,NOP one,STY zpx,STA zpx,STX zpy,SMB1 zp,TYA imp,STA aby,TXS imp,NOP one,STZ abs,STA abx,STZ abx,BBS1 zpr",
        "LDY imm,LDA izx,LDX imm,NOP one,LDY zp,LDA zp,LDX zp,SMB2 zp,TAY imp,LDA imm,TAX imp,NOP one,LDY abs,LDA abs,LDX abs,BBS2 zpr",
        "BCS rel,LDA izy,LDA izp,NOP one,LDY zpx,LDA zpx,LDX zpy,SMB3 zp,CLV imp,LDA aby,TSX imp,NOP one,LDY abx,LDA abx,LDX aby,BBS3 zpr",
        "CPY imm,CMP izx,NOP imm,NOP one,CPY zp,CMP zp,DEC zp,SMB4 zp,INY imp,CMP imm,DEX imp,WAI imp,CPY abs,CMP abs,DEC abs,BBS4 zpr",
        "BNE rel,CMP izy,CMP izp,NOP one,NOP zpx,CMP zpx,DEC zpx,SMB5 zp,CLD imp,CMP aby,PHX imp,STP imp,NOP abs,CMP abx,DEC abx,BBS5 zpr",
        "CPX imm,SBC izx,NOP imm,NOP one,CPX zp,SBC zp,INC zp,SMB6 zp,INX imp,SBC imm,NOP imp,NOP one,CPX abs,SBC abs,INC abs,BBS6 zpr",
        "BEQ rel,SBC izy,SBC izp,NOP one,NOP zpx,SBC zpx,INC zpx,SMB7 zp,SED imp,SBC aby,PLX imp,NOP one,NOP abs,SBC abx,INC abx,BBS7 zpr",
    ];

    private static readonly string[] Names = new string[256];
    private static readonly Op[] Ops = new Op[256];
    private static readonly Mode[] Modes = new Mode[256];

    static W65C02()
    {
        for (int row = 0; row < 16; row++)
        {
            var cells = Matrix[row].Split(',');
            for (int col = 0; col < 16; col++)
            {
                var parts = cells[col].Split(' ');
                int opcode = row << 4 | col;
                Names[opcode] = parts[0];
                Ops[opcode] = Enum.Parse<Op>(parts[0].TrimEnd('0', '1', '2', '3', '4', '5', '6', '7'), ignoreCase: true);
                Modes[opcode] = Enum.Parse<Mode>(parts[1], ignoreCase: true);
            }
        }
    }

    /// <summary>The mnemonic of an opcode as WDC writes it, e.g. "LDA", "BBR3"; reserved opcodes are "NOP".</summary>
    public static string Mnemonic(byte opcode) => Names[opcode];

    /// <summary>How an opcode finds its data: "imm", "zp", "abx"... as in the table above.</summary>
    internal static string AddressingOf(int opcode) => Modes[opcode].ToString().ToLowerInvariant();

    private IEnumerator<int>? Create(int k)
    {
        switch (k)
        {
            case KindIrq: return Interrupt(0xFFFE, false);
            case KindNmi: return Interrupt(0xFFFA, false);
            case KindReset: return ResetSequence();
        }
        var op = Ops[k];
        var mode = Modes[k];
        switch (op)
        {
            case Op.Brk: return Interrupt(0xFFFE, true);
            case Op.Jsr: return Jsr();
            case Op.Rts: return Rts();
            case Op.Rti: return Rti();
            case Op.Jmp: return mode switch { Mode.Abs => JmpAbsolute(), Mode.Ind => JmpIndirect(), _ => JmpIndexedIndirect() };
            case Op.Pha or Op.Php or Op.Phx or Op.Phy: return Push(op);
            case Op.Pla or Op.Plp or Op.Plx or Op.Ply: return Pull(op);
            case Op.Bpl or Op.Bmi or Op.Bvc or Op.Bvs or Op.Bcc or Op.Bcs or Op.Bne or Op.Beq or Op.Bra: return Branch(op);
            case Op.Bbr or Op.Bbs: return BitBranch(k);
            case Op.Rmb or Op.Smb: return BitModify(k);
            case Op.Wai or Op.Stp: return Halt(op);
        }
        return mode switch
        {
            Mode.One => null,
            Mode.Imp or Mode.Acc => Implied(op),
            Mode.Abs when op == Op.Nop => AbsoluteNop(k == 0x5C),
            _ => Memory(op, mode),
        };
    }

    // ---- Instructions -----------------------------------------------------------------------

    private enum Access : byte { Read, Write, Modify }

    private static Access AccessOf(Op op) => op switch
    {
        Op.Sta or Op.Stx or Op.Sty or Op.Stz => Access.Write,
        Op.Asl or Op.Lsr or Op.Rol or Op.Ror or Op.Inc or Op.Dec or Op.Tsb or Op.Trb => Access.Modify,
        _ => Access.Read,
    };

    /// <summary>Every instruction that reads, writes or modifies memory through an addressing mode.</summary>
    private IEnumerator<int> Memory(Op op, Mode mode)
    {
        var access = AccessOf(op);
        int address;
        switch (mode)
        {
            case Mode.Imm:
                address = pc++;
                break;
            case Mode.Zp:
                yield return Read(pc++);
                address = data;
                break;
            case Mode.Zpx or Mode.Zpy:
            {
                yield return Read(pc++);
                byte zp = data;
                yield return Read(zp);   // the unindexed address, read while the index is added
                address = (byte)(zp + (mode == Mode.Zpx ? x : y));
                break;
            }
            case Mode.Abs:
            {
                yield return Read(pc++);
                byte lo = data;
                yield return Read(pc++);
                address = lo | data << 8;
                break;
            }
            case Mode.Abx or Mode.Aby:
            {
                yield return Read(pc++);
                byte lo = data;
                yield return Read(pc++);
                int baseAddress = lo | data << 8;
                address = (baseAddress + (mode == Mode.Abx ? x : y)) & 0xFFFF;
                // The carry into the high byte costs a cycle. Writes and INC/DEC always take it (they must not
                // touch the wrong page); the 65C02 spends it re-reading the last operand byte.
                bool crossed = ((baseAddress ^ address) & 0xFF00) != 0;
                if (crossed || access == Access.Write || op is Op.Inc or Op.Dec)
                    yield return Read(pc - 1);
                break;
            }
            case Mode.Izx:
            {
                yield return Read(pc++);
                byte zp = data;
                yield return Read(zp);
                byte pointer = (byte)(zp + x);
                yield return Read(pointer);
                byte lo = data;
                yield return Read((byte)(pointer + 1));
                address = lo | data << 8;
                break;
            }
            case Mode.Izy:
            {
                yield return Read(pc++);
                byte zp = data;
                yield return Read(zp);
                byte lo = data;
                yield return Read((byte)(zp + 1));
                int baseAddress = lo | data << 8;
                address = (baseAddress + y) & 0xFFFF;
                if (((baseAddress ^ address) & 0xFF00) != 0 || access == Access.Write)
                    yield return Read(pc - 1);
                break;
            }
            default:   // Mode.Izp
            {
                yield return Read(pc++);
                byte zp = data;
                yield return Read(zp);
                byte lo = data;
                yield return Read((byte)(zp + 1));
                address = lo | data << 8;
                break;
            }
        }

        switch (access)
        {
            case Access.Read:
                yield return Read(address);
                Apply(op, data, mode == Mode.Imm);
                // Decimal ADC/SBC take a cycle more on the 65C02 (that is how it gets N, V and Z right). The
                // addresses for the immediate forms are what the chip puts out, odd as they look.
                if (op is Op.Adc or Op.Sbc && (p & FlagD) != 0)
                    yield return Read(mode != Mode.Imm ? address : op == Op.Adc ? 0x7F : 0);
                break;
            case Access.Write:
                yield return Write(address, op switch { Op.Sta => a, Op.Stx => x, Op.Sty => y, _ => 0 });
                break;
            default:
            {
                // The 65C02 reads twice and writes once; the NMOS 6502 wrote the old value back first.
                yield return ReadLocked(address);
                byte value = data;
                yield return ReadLocked(address);
                yield return Write(address, Modify(op, value), locked: true);
                break;
            }
        }
    }

    private IEnumerator<int> Implied(Op op)
    {
        yield return Read(pc);   // the next byte, read and ignored
        switch (op)
        {
            case Op.Clc: p &= unchecked((byte)~FlagC); break;
            case Op.Sec: p |= FlagC; break;
            case Op.Cli: p &= unchecked((byte)~FlagI); break;
            case Op.Sei: p |= FlagI; break;
            case Op.Cld: p &= unchecked((byte)~FlagD); break;
            case Op.Sed: p |= FlagD; break;
            case Op.Clv: p &= unchecked((byte)~FlagV); break;
            case Op.Tax: x = SetNZ(a); break;
            case Op.Txa: a = SetNZ(x); break;
            case Op.Tay: y = SetNZ(a); break;
            case Op.Tya: a = SetNZ(y); break;
            case Op.Tsx: x = SetNZ(s); break;
            case Op.Txs: s = x; break;
            case Op.Inx: x = SetNZ((byte)(x + 1)); break;
            case Op.Iny: y = SetNZ((byte)(y + 1)); break;
            case Op.Dex: x = SetNZ((byte)(x - 1)); break;
            case Op.Dey: y = SetNZ((byte)(y - 1)); break;
            case Op.Nop: break;
            default: a = Modify(op, a); break;   // ASL A, LSR A, ROL A, ROR A, INC A, DEC A
        }
    }

    /// <summary>The reserved 3-byte NOPs. $DC and $FC take 4 cycles; $5C takes 8, mostly reading $FFFF.</summary>
    private IEnumerator<int> AbsoluteNop(bool slow)
    {
        yield return Read(pc++);
        byte lo = data;
        yield return Read(pc++);
        if (!slow)
        {
            yield return Read(pc - 1);
            yield break;
        }
        yield return Read(0xFF00 | lo);
        for (int i = 0; i < 4; i++) yield return Read(0xFFFF);
    }

    private IEnumerator<int> Push(Op op)
    {
        yield return Read(pc);
        byte value = op switch { Op.Pha => a, Op.Phx => x, Op.Phy => y, _ => (byte)(p | FlagB | FlagU) };
        yield return Write(Stack(s--), value);
    }

    private IEnumerator<int> Pull(Op op)
    {
        yield return Read(pc);
        yield return Read(Stack(s));   // the stack pointer is incremented in this cycle
        yield return Read(Stack(++s));
        switch (op)
        {
            case Op.Pla: a = SetNZ(data); break;
            case Op.Plx: x = SetNZ(data); break;
            case Op.Ply: y = SetNZ(data); break;
            default: P = data; break;
        }
    }

    private bool Taken(Op op) => op switch
    {
        Op.Bpl => (p & FlagN) == 0,
        Op.Bmi => (p & FlagN) != 0,
        Op.Bvc => (p & FlagV) == 0,
        Op.Bvs => (p & FlagV) != 0,
        Op.Bcc => (p & FlagC) == 0,
        Op.Bcs => (p & FlagC) != 0,
        Op.Bne => (p & FlagZ) == 0,
        Op.Beq => (p & FlagZ) != 0,
        _ => true,
    };

    private IEnumerator<int> Branch(Op op)
    {
        yield return Read(pc++);
        sbyte offset = (sbyte)data;
        if (!Taken(op)) yield break;
        yield return Read(pc);
        ushort target = (ushort)(pc + offset);
        // Crossing a page costs one more cycle, which reads the target's offset in the old page.
        if (((target ^ pc) & 0xFF00) != 0)
            yield return Read((pc & 0xFF00) | (target & 0xFF));
        pc = target;
    }

    /// <summary>BBR0-7 and BBS0-7: test a bit of a zero-page byte and branch.</summary>
    private IEnumerator<int> BitBranch(int opcode)
    {
        yield return Read(pc++);
        byte zp = data;
        yield return Read(zp);
        bool bit = (data >> (opcode >> 4 & 7) & 1) != 0;
        yield return Read(zp);
        yield return Read(pc++);
        sbyte offset = (sbyte)data;
        if (bit != (Ops[opcode] == Op.Bbs)) yield break;
        yield return Read(pc);
        ushort target = (ushort)(pc + offset);
        if (((target ^ pc) & 0xFF00) != 0)
            yield return Read(pc);
        pc = target;
    }

    /// <summary>RMB0-7 and SMB0-7: clear or set a bit of a zero-page byte.</summary>
    private IEnumerator<int> BitModify(int opcode)
    {
        yield return Read(pc++);
        byte zp = data;
        yield return ReadLocked(zp);
        byte value = data;
        yield return ReadLocked(zp);
        int mask = 1 << (opcode >> 4 & 7);
        yield return Write(zp, (byte)(Ops[opcode] == Op.Smb ? value | mask : value & ~mask), locked: true);
    }

    private IEnumerator<int> JmpAbsolute()
    {
        yield return Read(pc++);
        byte lo = data;
        yield return Read(pc);
        pc = (ushort)(lo | data << 8);
    }

    private IEnumerator<int> JmpIndirect()
    {
        yield return Read(pc++);
        byte lo = data;
        yield return Read(pc++);
        int pointer = lo | data << 8;
        yield return Read(pointer);
        byte target = data;
        // The NMOS 6502 took the high byte from the same page ($xxFF wrapped to $xx00). The 65C02 still reads
        // that address, then spends an extra cycle fetching the right one.
        yield return Read((pointer & 0xFF00) | ((pointer + 1) & 0xFF));
        yield return Read((pointer + 1) & 0xFFFF);
        pc = (ushort)(target | data << 8);
    }

    private IEnumerator<int> JmpIndexedIndirect()
    {
        yield return Read(pc++);
        byte lo = data;
        yield return Read(pc++);
        int pointer = ((lo | data << 8) + x) & 0xFFFF;
        yield return Read(pc - 2);
        yield return Read(pointer);
        byte target = data;
        yield return Read((pointer + 1) & 0xFFFF);
        pc = (ushort)(target | data << 8);
    }

    private IEnumerator<int> Jsr()
    {
        yield return Read(pc++);
        byte lo = data;
        yield return Read(Stack(s));
        // The return address pushed is that of JSR's last byte, which RTS steps past.
        yield return Write(Stack(s--), (byte)(pc >> 8));
        yield return Write(Stack(s--), (byte)pc);
        yield return Read(pc);
        pc = (ushort)(lo | data << 8);
    }

    private IEnumerator<int> Rts()
    {
        yield return Read(pc);
        yield return Read(Stack(s));
        yield return Read(Stack(++s));
        byte lo = data;
        yield return Read(Stack(++s));
        int target = lo | data << 8;
        yield return Read(target);
        pc = (ushort)(target + 1);
    }

    private IEnumerator<int> Rti()
    {
        yield return Read(pc);
        yield return Read(Stack(s));
        yield return Read(Stack(++s));
        P = data;
        yield return Read(Stack(++s));
        byte lo = data;
        yield return Read(Stack(++s));
        pc = (ushort)(lo | data << 8);
    }

    /// <summary>BRK, IRQ and NMI: push PC and P, set I, clear D, jump through the vector.</summary>
    private IEnumerator<int> Interrupt(int vector, bool brk)
    {
        // BRK skips its signature byte; an interrupt re-reads the opcode it discarded and leaves PC on it.
        if (brk) yield return Read(pc++);
        else yield return Read(pc);
        yield return Write(Stack(s--), (byte)(pc >> 8));
        yield return Write(Stack(s--), (byte)pc);
        yield return Write(Stack(s--), (byte)(p | FlagU | (brk ? FlagB : 0)));
        p = (byte)((p | FlagI) & ~FlagD);
        yield return ReadVector(vector);
        byte lo = data;
        yield return ReadVector(vector + 1);
        pc = (ushort)(lo | data << 8);
    }

    /// <summary>
    /// The 7-cycle reset sequence from the W65C02S datasheet: two cycles, three stack reads (an interrupt whose
    /// pushes are reads, so S drops by 3), then the vector at $FFFC.
    /// </summary>
    private IEnumerator<int> ResetSequence()
    {
        yield return Read(pc);
        yield return Read(pc);
        yield return Read(Stack(s--));
        yield return Read(Stack(s--));
        yield return Read(Stack(s--));
        yield return ReadVector(0xFFFC);
        byte lo = data;
        yield return ReadVector(0xFFFD);
        pc = (ushort)(lo | data << 8);
        p = (byte)((p | FlagI) & ~FlagD);
    }

    /// <summary>WAI and STP: two more cycles, then the clock stops doing anything until an interrupt (or reset).</summary>
    private IEnumerator<int> Halt(Op op)
    {
        yield return Read(pc);
        yield return Read(pc);
        if (op == Op.Wai) waiting = true;
        else stopped = true;
    }

    // ---- Arithmetic -------------------------------------------------------------------------

    private byte SetNZ(byte value)
    {
        p = (byte)((p & ~(FlagN | FlagZ)) | (value & FlagN) | (value == 0 ? FlagZ : 0));
        return value;
    }

    private void SetFlag(byte flag, bool on) => p = on ? (byte)(p | flag) : (byte)(p & ~flag);

    private void Apply(Op op, byte value, bool immediate)
    {
        switch (op)
        {
            case Op.Lda: a = SetNZ(value); break;
            case Op.Ldx: x = SetNZ(value); break;
            case Op.Ldy: y = SetNZ(value); break;
            case Op.Ora: a = SetNZ((byte)(a | value)); break;
            case Op.And: a = SetNZ((byte)(a & value)); break;
            case Op.Eor: a = SetNZ((byte)(a ^ value)); break;
            case Op.Adc: AddWithCarry(value); break;
            case Op.Sbc: SubtractWithBorrow(value); break;
            case Op.Cmp: Compare(a, value); break;
            case Op.Cpx: Compare(x, value); break;
            case Op.Cpy: Compare(y, value); break;
            case Op.Bit:
                SetFlag(FlagZ, (a & value) == 0);
                // BIT # has no memory byte to copy bits 7 and 6 from, so it only sets Z.
                if (!immediate) p = (byte)((p & ~(FlagN | FlagV)) | (value & (FlagN | FlagV)));
                break;
        }
    }

    private void Compare(byte register, byte value)
    {
        SetFlag(FlagC, register >= value);
        SetNZ((byte)(register - value));
    }

    private void AddWithCarry(byte value)
    {
        int carry = p & FlagC;
        if ((p & FlagD) == 0)
        {
            int sum = a + value + carry;
            SetFlag(FlagV, (~(a ^ value) & (a ^ sum) & 0x80) != 0);
            SetFlag(FlagC, sum > 0xFF);
            a = SetNZ((byte)sum);
            return;
        }
        // Decimal: Bruce Clark's description of the 65C02 (6502.org, "Decimal Mode"), exact for invalid BCD too.
        int low = (a & 0x0F) + (value & 0x0F) + carry;
        if (low >= 0x0A) low = ((low + 0x06) & 0x0F) + 0x10;
        int result = (a & 0xF0) + (value & 0xF0) + low;
        int signed = (sbyte)(a & 0xF0) + (sbyte)(value & 0xF0) + low;
        SetFlag(FlagV, signed is < -128 or > 127);
        if (result >= 0xA0) result += 0x60;
        SetFlag(FlagC, result >= 0x100);
        a = SetNZ((byte)result);
    }

    private void SubtractWithBorrow(byte value)
    {
        int borrow = 1 - (p & FlagC);
        int difference = a - value - borrow;
        SetFlag(FlagV, ((a ^ value) & (a ^ difference) & 0x80) != 0);
        SetFlag(FlagC, difference >= 0);
        if ((p & FlagD) != 0)
        {
            int low = (a & 0x0F) - (value & 0x0F) - borrow;
            if (difference < 0) difference -= 0x60;
            if (low < 0) difference -= 0x06;
        }
        a = SetNZ((byte)difference);
    }

    private byte Modify(Op op, byte value)
    {
        switch (op)
        {
            case Op.Asl:
                SetFlag(FlagC, value >= 0x80);
                return SetNZ((byte)(value << 1));
            case Op.Lsr:
                SetFlag(FlagC, (value & 1) != 0);
                return SetNZ((byte)(value >> 1));
            case Op.Rol:
            {
                int carry = p & FlagC;
                SetFlag(FlagC, value >= 0x80);
                return SetNZ((byte)(value << 1 | carry));
            }
            case Op.Ror:
            {
                int carry = p & FlagC;
                SetFlag(FlagC, (value & 1) != 0);
                return SetNZ((byte)(value >> 1 | carry << 7));
            }
            case Op.Inc: return SetNZ((byte)(value + 1));
            case Op.Dec: return SetNZ((byte)(value - 1));
            case Op.Tsb:
                SetFlag(FlagZ, (a & value) == 0);
                return (byte)(value | a);
            default:   // Op.Trb
                SetFlag(FlagZ, (a & value) == 0);
                return (byte)(value & ~a);
        }
    }

    // ---- Saving -----------------------------------------------------------------------------

    private const string StateTag = "W65C02/1";

    /// <summary>
    /// Everything needed to carry on exactly where the chip is, even mid-instruction, as one culture-invariant line.
    /// </summary>
    public string SaveState()
    {
        var sb = new StringBuilder(128);
        sb.Append(StateTag);
        void Hex(int value) => sb.Append(',').Append(value.ToString("X", CultureInfo.InvariantCulture));
        Hex((int)phase); Hex(kind); Hex(pending);
        Hex(a); Hex(x); Hex(y); Hex(s); Hex(p); Hex(pc);
        Hex(startA); Hex(startX); Hex(startY); Hex(startS); Hex(startP); Hex(startPc);
        int recorded = phase == Phase.Execute ? Math.Min(step, log.Length) : 0;
        Hex(recorded);
        sb.Append(',').Append(Convert.ToHexString(log, 0, recorded));
        Hex((irqLine ? 1 : 0) | (nmiLine ? 2 : 0) | (nmiPending ? 4 : 0) | (waiting ? 8 : 0) | (stopped ? 16 : 0)
            | (ResetLine ? 32 : 0));
        sb.Append(',').Append(Cycles.ToString(CultureInfo.InvariantCulture));
        Hex(InstructionAddress);
        AppendCycle(bus);
        AppendCycle(LastCycle);
        return sb.ToString();

        void AppendCycle(BusCycle c)
        {
            Hex(c.Address);
            Hex((c.IsRead ? 1 : 0) | (c.Sync ? 2 : 0) | (c.VectorPull ? 4 : 0) | (c.MemoryLock ? 8 : 0));
            Hex(c.Data);
        }
    }

    /// <summary>
    /// Restores a <see cref="SaveState"/> string, after which the chip produces exactly the bus trace the saved one
    /// would have. Malformed input never throws: the chip powers on afresh instead.
    /// </summary>
    public void LoadState(string? state)
    {
        try
        {
            if (!TryLoad(state)) PowerOn();
        }
        catch (Exception e) when (e is FormatException or OverflowException or ArgumentException or IndexOutOfRangeException)
        {
            PowerOn();
        }
    }

    private bool TryLoad(string? state)
    {
        var f = state?.Split(',');
        if (f is null || f.Length != 27 || f[0] != StateTag) return false;
        int H(int i) => int.Parse(f[i], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        byte B(int i) => checked((byte)H(i));

        int savedPhase = H(1), savedKind = H(2), savedPending = H(3);
        if (savedPhase > (int)Phase.ResetHeld || savedKind > KindReset
            || savedPending is not (KindFetch or KindIrq or KindNmi)) return false;
        byte ca = B(4), cx = B(5), cy = B(6), cs = B(7), cp = B(8);
        ushort cpc = checked((ushort)H(9));
        byte sa = B(10), sx = B(11), sy = B(12), ss = B(13), sp = B(14);
        ushort spc = checked((ushort)H(15));
        int recorded = H(16);
        var bytes = Convert.FromHexString(f[17]);
        if (recorded > log.Length || bytes.Length != recorded) return false;
        int flags = H(18);
        long cycles = long.Parse(f[19], NumberStyles.None, CultureInfo.InvariantCulture);
        ushort instruction = checked((ushort)H(20));
        var savedBus = ParseCycle(21);
        var savedLast = ParseCycle(24);

        // Rebuild the routine by replaying the recorded reads from the registers it started with.
        routine = null;
        phase = (Phase)savedPhase;
        startA = sa; startX = sx; startY = sy; startS = ss; startP = sp; startPc = spc;
        if (phase == Phase.Execute)
        {
            a = sa; x = sx; y = sy; s = ss; P = sp; pc = spc;
            waiting = stopped = false;
            if (!Start(savedKind)) return false;
            for (int i = 0; i < recorded; i++)
            {
                data = log[i] = bytes[i];
                step++;
                if (!routine!.MoveNext()) return false;
            }
        }
        else
        {
            kind = savedKind;
            step = 0;
            bus = savedBus;
        }

        a = ca; x = cx; y = cy; s = cs; P = cp; pc = cpc;
        pending = savedPending;
        irqLine = (flags & 1) != 0;
        nmiLine = (flags & 2) != 0;
        nmiPending = (flags & 4) != 0;
        waiting = (flags & 8) != 0;
        stopped = (flags & 16) != 0;
        ResetLine = (flags & 32) != 0;
        Cycles = cycles;
        InstructionAddress = instruction;
        LastCycle = savedLast;
        return true;

        BusCycle ParseCycle(int i)
        {
            int bits = H(i + 1);
            return new BusCycle(checked((ushort)H(i)), (bits & 1) != 0, B(i + 2), (bits & 2) != 0, (bits & 4) != 0,
                (bits & 8) != 0);
        }
    }

    // ---- Disassembly ------------------------------------------------------------------------

    /// <summary>
    /// The instruction at <paramref name="address"/> in WDC syntax, e.g. ("LDA #$FF", 2), ("BNE $8010", 2) with the
    /// branch target worked out, ("BBR0 $12,$8020", 3), and its length in bytes.
    /// </summary>
    public static (string Text, int Length) Disassemble(Func<ushort, byte> read, ushort address)
    {
        byte opcode = read(address);
        string name = Names[opcode];
        var mode = Modes[opcode];
        int b1 = mode is Mode.Imp or Mode.One or Mode.Acc ? 0 : read((ushort)(address + 1));
        int b2 = mode is Mode.Abs or Mode.Abx or Mode.Aby or Mode.Ind or Mode.Iax or Mode.Zpr
            ? read((ushort)(address + 2)) : 0;
        int word = b1 | b2 << 8;
        var ic = CultureInfo.InvariantCulture;
        return mode switch
        {
            Mode.Imp or Mode.One => (name, 1),
            Mode.Acc => (name + " A", 1),
            Mode.Imm => (string.Create(ic, $"{name} #${b1:X2}"), 2),
            Mode.Zp => (string.Create(ic, $"{name} ${b1:X2}"), 2),
            Mode.Zpx => (string.Create(ic, $"{name} ${b1:X2},X"), 2),
            Mode.Zpy => (string.Create(ic, $"{name} ${b1:X2},Y"), 2),
            Mode.Izx => (string.Create(ic, $"{name} (${b1:X2},X)"), 2),
            Mode.Izy => (string.Create(ic, $"{name} (${b1:X2}),Y"), 2),
            Mode.Izp => (string.Create(ic, $"{name} (${b1:X2})"), 2),
            Mode.Rel => (string.Create(ic, $"{name} ${(ushort)(address + 2 + (sbyte)b1):X4}"), 2),
            Mode.Abs => (string.Create(ic, $"{name} ${word:X4}"), 3),
            Mode.Abx => (string.Create(ic, $"{name} ${word:X4},X"), 3),
            Mode.Aby => (string.Create(ic, $"{name} ${word:X4},Y"), 3),
            Mode.Ind => (string.Create(ic, $"{name} (${word:X4})"), 3),
            Mode.Iax => (string.Create(ic, $"{name} (${word:X4},X)"), 3),
            _ => (string.Create(ic, $"{name} ${b1:X2},${(ushort)(address + 3 + (sbyte)b2):X4}"), 3),
        };
    }
}
