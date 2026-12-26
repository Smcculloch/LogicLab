using LogicLab.Core.Electronics.Computer;

namespace LogicLab.Core.Examples;

/// <summary>
/// The wires the decoder of the 6502 made of gates switches on, in the order of its pins. Everything a line says to
/// "take" is taken at the clock tick that ends the cycle. D is the byte on the data bus, R the answer of the ALU, and P
/// and Q the two numbers that go into it.
/// </summary>
internal enum Line
{
    // What is on the address bus: the program counter, one more than that, the address register HL, the stack, or a fixed one.
    AdPc, AdNext, AdHl, AdSp, AdVec, AdVec1, Ad7F,
    Write, Lock,

    // Program counter: count, or take its low (L) and high (H) half from R, D or the register L.
    PcInc, PclR, PclRx, PclL, PchR, PchD,

    // The address register (L, H) and the buffer B, which programs do not see, and the registers they do.
    LD, LR, HD, HR, HZero, BD, BR,
    AR, XR, YR, SR, SInc, SDec,

    // What goes into the ALU on each side; nothing means 0.
    PA, PX, PY, PS, PPcl, PPch, PMask, POnes,
    QD, QL, QH, QB, QExt, QFlags,

    // What it does with them. Inv flips Q for the adder; C1, CC and CK say what is carried in: 1, the carry flag, or the
    // carry of the cycle before.
    Add, And, Or, Eor, Bic, Shl, Shr, Inv, C1, CC, CK, Rot, Dec,

    // Flags: N and Z from R, Z from P AND Q, N and V from Q, carry, overflow, all of them from Q, one from bit 5 of the
    // instruction, and I on and D off for an interrupt.
    FNz, FZand, FNv, FC, FV, FP, FlC, FlI, FlD, FlV, FInt,

    // The last cycle: always, or if a branch is not taken, stays in its page, or fails its bit test. SkipNc jumps over the
    // next cycle when nothing is carried. WAI and STP wait.
    End, EndNt, EndNx, EndBt, SkipNc, Wait, Stop,

    // This is the cycle for the operation itself: see Microcode6502.Operation. It is also the last, except when the answer
    // still has to go back to memory (BR), and for Dec in decimal mode. An operation with St writes its answer there and then.
    Do, St,
}

/// <summary>
/// What the 6502 made of gates does in each cycle of each instruction, in two halves. The steps are about finding the data
/// and moving on, and one of them is the cycle where the operation itself is done, which is the same operation wherever the
/// data comes from. The two decoders are worked out from this.
/// </summary>
internal static class Microcode6502
{
    public const int Steps = 8;

    /// <summary>
    /// The steps: the lines that are on in each cycle of an instruction after the fetch, entry 0 for step 1. Opcode 0 is also used for
    /// interrupts and reset, where the step after its last holds while the reset line is on.
    /// </summary>
    public static IReadOnlyList<Line[]> Cycles(int opcode)
    {
        string name = W65C02.Mnemonic((byte)opcode), mode = W65C02.AddressingOf(opcode);
        return (name, mode) switch
        {
            (_, "one") => [],
            ("BRK", _) =>
            [
                [Line.AdPc, Line.PcInc],
                [Line.AdSp, Line.Write, Line.PPch, Line.Or, Line.SDec],
                [Line.AdSp, Line.Write, Line.PPcl, Line.Or, Line.SDec],
                [Line.AdSp, Line.Write, Line.QFlags, Line.Or, Line.SDec, Line.FInt],
                [Line.AdVec, Line.QD, Line.Or, Line.PclR],
                [Line.AdVec, Line.AdVec1, Line.PchD, Line.End],
                [Line.AdPc],
            ],
            ("JSR", _) =>
            [
                [Line.AdPc, Line.PcInc, Line.LD],
                [Line.AdSp],
                [Line.AdSp, Line.Write, Line.PPch, Line.Or, Line.SDec],
                [Line.AdSp, Line.Write, Line.PPcl, Line.Or, Line.SDec],
                [Line.AdPc, Line.PchD, Line.QL, Line.Or, Line.PclR, Line.End],
            ],
            ("RTS", _) =>
            [
                [Line.AdPc],
                [Line.AdSp, Line.SInc],
                [Line.AdSp, Line.SInc, Line.QD, Line.Or, Line.PclR],
                [Line.AdSp, Line.PchD],
                [Line.AdPc, Line.PcInc, Line.End],
            ],
            ("RTI", _) =>
            [
                [Line.AdPc],
                [Line.AdSp, Line.SInc],
                [Line.AdSp, Line.SInc, Line.QD, Line.FP],
                [Line.AdSp, Line.SInc, Line.QD, Line.Or, Line.PclR],
                [Line.AdSp, Line.PchD, Line.End],
            ],
            ("JMP", "abs") => [[Line.AdPc, Line.PcInc, Line.LD], [Line.AdPc, Line.PchD, Line.QL, Line.Or, Line.PclR, Line.End]],
            ("JMP", "ind") =>
            [
                [Line.AdPc, Line.PcInc, Line.LD],
                [Line.AdPc, Line.PcInc, Line.HD],
                [Line.AdHl, Line.BD, Line.QL, Line.C1, Line.Add, Line.LR],
                [Line.AdHl, Line.QH, Line.CK, Line.Add, Line.HR],
                [Line.AdHl, Line.PchD, Line.QB, Line.Or, Line.PclR, Line.End],
            ],
            ("JMP", _) =>
            [
                [Line.AdPc, Line.LD],
                [Line.AdNext, Line.HD, Line.PX, Line.QL, Line.Add, Line.LR],
                [Line.AdPc, Line.PclL, Line.QH, Line.CK, Line.Add, Line.PchR],
                [Line.AdPc, Line.PcInc, Line.BD],
                [Line.AdPc, Line.PchD, Line.QB, Line.Or, Line.PclR, Line.End],
            ],
            ("WAI", _) => [[Line.AdPc], [Line.AdPc, Line.Wait, Line.End]],
            ("STP", _) => [[Line.AdPc], [Line.AdPc, Line.Stop]],
            ("PHA" or "PHX" or "PHY" or "PHP", _) =>
                [[Line.AdPc], [Line.AdSp, Line.Do, Line.SDec]],
            ("PLA" or "PLX" or "PLY" or "PLP", _) =>
                [[Line.AdPc], [Line.AdSp, Line.SInc], [Line.AdSp, Line.Do]],
            (_, "rel") =>
            [
                name == "BRA" ? [Line.AdPc, Line.PcInc, Line.BD] : [Line.AdPc, Line.PcInc, Line.BD, Line.EndNt],
                [Line.AdPc, Line.PPcl, Line.QB, Line.Add, Line.PclR, Line.EndNx],
                [Line.AdPc, Line.PPch, Line.QExt, Line.CK, Line.Add, Line.PchR, Line.End],
            ],
            (_, "zpr") =>
            [
                [Line.AdPc, Line.PcInc, Line.LD, Line.HZero],
                [Line.AdHl, Line.BD],
                [Line.AdHl],
                [Line.AdPc, Line.PcInc, Line.BD, Line.PMask, Line.QB, Line.EndBt],
                [Line.AdPc, Line.PPcl, Line.QB, Line.Add, Line.LR, Line.PclRx, Line.EndNx],
                [Line.AdPc, Line.PclL, Line.PPch, Line.QExt, Line.CK, Line.Add, Line.PchR, Line.End],
            ],
            ("NOP", "abs") when opcode == 0x5C =>
            [
                [Line.AdPc, Line.PcInc, Line.LD],
                [Line.AdPc, Line.PcInc, Line.POnes, Line.Or, Line.HR],
                [Line.AdHl, Line.POnes, Line.Or, Line.LR],
                [Line.AdHl], [Line.AdHl], [Line.AdHl], [Line.AdHl, Line.End],
            ],
            ("NOP", "abs") => [[Line.AdPc, Line.PcInc], [Line.AdPc], [Line.AdPc, Line.PcInc, Line.End]],
            (_, "imp" or "acc") => [[Line.AdPc, Line.Do]],
            _ => Memory(name, mode),
        };
    }

    /// <summary>The operation: the lines that are on in the cycle with <see cref="Line.Do"/>, if the instruction has one.</summary>
    public static Line[] Operation(int opcode)
    {
        string name = W65C02.Mnemonic((byte)opcode), mode = W65C02.AddressingOf(opcode);
        if (mode == "acc")
            return name switch
            {
                "INC" => [Line.PA, Line.C1, Line.Add, Line.AR, Line.FNz],
                "DEC" => [Line.PA, Line.Inv, Line.Add, Line.AR, Line.FNz], // nothing, flipped, is -1
                _ => [Line.PA, .. Shift(name), Line.AR],
            };
        return name[..3] switch
        {
            "CLC" or "SEC" => [Line.FlC],
            "CLI" or "SEI" => [Line.FlI],
            "CLD" or "SED" => [Line.FlD],
            "CLV" => [Line.FlV],
            "TAX" => [Line.PA, Line.Or, Line.XR, Line.FNz],
            "TXA" => [Line.PX, Line.Or, Line.AR, Line.FNz],
            "TAY" => [Line.PA, Line.Or, Line.YR, Line.FNz],
            "TYA" => [Line.PY, Line.Or, Line.AR, Line.FNz],
            "TSX" => [Line.PS, Line.Or, Line.XR, Line.FNz],
            "TXS" => [Line.PX, Line.Or, Line.SR],
            "INX" => [Line.PX, Line.C1, Line.Add, Line.XR, Line.FNz],
            "INY" => [Line.PY, Line.C1, Line.Add, Line.YR, Line.FNz],
            "DEX" => [Line.PX, Line.Inv, Line.Add, Line.XR, Line.FNz],
            "DEY" => [Line.PY, Line.Inv, Line.Add, Line.YR, Line.FNz],

            "LDA" or "PLA" => [Line.QD, Line.Or, Line.AR, Line.FNz],
            "LDX" or "PLX" => [Line.QD, Line.Or, Line.XR, Line.FNz],
            "LDY" or "PLY" => [Line.QD, Line.Or, Line.YR, Line.FNz],
            "PLP" => [Line.QD, Line.FP],
            "STA" or "PHA" => [Line.PA, Line.Or, Line.St],
            "STX" or "PHX" => [Line.PX, Line.Or, Line.St],
            "STY" or "PHY" => [Line.PY, Line.Or, Line.St],
            "STZ" => [Line.Or, Line.St],
            "PHP" => [Line.QFlags, Line.Or, Line.St],

            "ORA" => [Line.PA, Line.QD, Line.Or, Line.AR, Line.FNz],
            "AND" => [Line.PA, Line.QD, Line.And, Line.AR, Line.FNz],
            "EOR" => [Line.PA, Line.QD, Line.Eor, Line.AR, Line.FNz],
            "ADC" => [Line.PA, Line.QD, Line.Add, Line.CC, Line.Dec, Line.AR, Line.FNz, Line.FC, Line.FV],
            "SBC" => [Line.PA, Line.QD, Line.Inv, Line.Add, Line.CC, Line.Dec, Line.AR, Line.FNz, Line.FC, Line.FV],
            "CMP" => [Line.PA, Line.QD, Line.Inv, Line.Add, Line.C1, Line.FNz, Line.FC],
            "CPX" => [Line.PX, Line.QD, Line.Inv, Line.Add, Line.C1, Line.FNz, Line.FC],
            "CPY" => [Line.PY, Line.QD, Line.Inv, Line.Add, Line.C1, Line.FNz, Line.FC],
            "BIT" => mode == "imm" ? [Line.PA, Line.QD, Line.FZand] : [Line.PA, Line.QD, Line.FZand, Line.FNv],

            "INC" => [Line.QB, Line.C1, Line.Add, Line.BR, Line.FNz],
            "DEC" => [Line.QB, Line.POnes, Line.Add, Line.BR, Line.FNz],
            "TSB" => [Line.QB, Line.PA, Line.Or, Line.BR, Line.FZand],
            "TRB" => [Line.QB, Line.PA, Line.Bic, Line.BR, Line.FZand],
            "SMB" => [Line.QB, Line.PMask, Line.Or, Line.BR],
            "RMB" => [Line.QB, Line.PMask, Line.Bic, Line.BR],
            "ASL" or "LSR" or "ROL" or "ROR" => [Line.QB, .. Shift(name), Line.BR],
            _ => [],
        };
    }

    private static Line[] Shift(string name) =>
        [name is "ASL" or "ROL" ? Line.Shl : Line.Shr, Line.FNz, Line.FC, .. name is "ROL" or "ROR" ? [Line.Rot] : Array.Empty<Line>()];

    private static List<Line[]> Memory(string name, string mode)
    {
        bool writes = name is "STA" or "STX" or "STY" or "STZ";
        bool bit = name[..3] is "RMB" or "SMB";
        bool modifies = bit || name is "ASL" or "LSR" or "ROL" or "ROR" or "INC" or "DEC" or "TSB" or "TRB";
        bool decimals = name is "ADC" or "SBC";

        // First the address, into H and L.
        var cycles = new List<Line[]>();
        var index = mode is "zpy" or "aby" or "izy" ? Line.PY : Line.PX;
        // Going over into the next page takes a cycle more, always so when writing. The program counter waits with its last
        // step until then, since that cycle reads the last byte of the instruction again.
        Line[] skip = writes || name is "INC" or "DEC" ? [] : [Line.SkipNc];
        Line[] fix = [Line.AdPc, Line.QH, Line.CK, Line.Add, Line.HR];
        bool late = mode is "abx" or "aby" or "izy";
        Line[] step = late ? [Line.PcInc] : [];
        switch (mode)
        {
            case "zp":
                cycles.Add([Line.AdPc, Line.PcInc, Line.LD, Line.HZero]);
                break;
            case "zpx" or "zpy":
                cycles.Add([Line.AdPc, Line.PcInc, Line.LD, Line.HZero]);
                cycles.Add([Line.AdHl, index, Line.QL, Line.Add, Line.LR]);
                break;
            case "abs":
                cycles.Add([Line.AdPc, Line.PcInc, Line.LD]);
                cycles.Add([Line.AdPc, Line.PcInc, Line.HD]);
                break;
            case "abx" or "aby":
                cycles.Add([Line.AdPc, Line.PcInc, Line.LD]);
                cycles.Add([Line.AdPc, Line.HD, index, Line.QL, Line.Add, Line.LR, .. skip]);
                cycles.Add(fix);
                break;
            case "izx":
                cycles.Add([Line.AdPc, Line.PcInc, Line.LD, Line.HZero]);
                cycles.Add([Line.AdHl, Line.PX, Line.QL, Line.Add, Line.LR]);
                cycles.Add([Line.AdHl, Line.BD, Line.QL, Line.C1, Line.Add, Line.LR]);
                cycles.Add([Line.AdHl, Line.HD, Line.QB, Line.Or, Line.LR]);
                break;
            case "izy":
                cycles.Add([Line.AdPc, Line.LD, Line.HZero]);
                cycles.Add([Line.AdHl, Line.BD, Line.QL, Line.C1, Line.Add, Line.LR]);
                cycles.Add([Line.AdHl, Line.HD, Line.PY, Line.QB, Line.Add, Line.LR, .. skip]);
                cycles.Add(fix);
                break;
            case "izp":
                cycles.Add([Line.AdPc, Line.PcInc, Line.LD, Line.HZero]);
                cycles.Add([Line.AdHl, Line.BD, Line.QL, Line.C1, Line.Add, Line.LR]);
                cycles.Add([Line.AdHl, Line.HD, Line.QB, Line.Or, Line.LR]);
                break;
        }

        // Then what to do there.
        if (writes)
        {
            cycles.Add([Line.AdHl, .. step, Line.Do]);
        }
        else if (modifies)
        {
            cycles.Add([Line.AdHl, .. step, Line.BD, Line.Lock]);
            cycles.Add([Line.AdHl, Line.Lock, Line.Do]);
            cycles.Add([Line.AdHl, Line.Lock, Line.Write, Line.QB, Line.Or, Line.End]);
        }
        else
        {
            Line[] address = mode == "imm" ? [Line.AdPc, Line.PcInc] : [Line.AdHl, .. step];
            cycles.Add([.. address, Line.Do]);
            // Decimal arithmetic takes a cycle more, reading something of no use.
            if (decimals) cycles.Add([.. mode != "imm" ? [Line.AdHl] : name == "ADC" ? [Line.Ad7F] : Array.Empty<Line>(), Line.End]);
        }
        return cycles;
    }

    // ---- What does not matter ---------------------------------------------------------------

    private static readonly Line[] AluLines = [.. Enumerable.Range((int)Line.PA, Line.Dec - Line.PA + 1).Select(l => (Line)l)];
    private static readonly Line[] AluFunctions = [.. Enumerable.Range((int)Line.Add, Line.Dec - Line.Add + 1).Select(l => (Line)l)];
    private static readonly Line[] AdderLines = [Line.Inv, Line.C1, Line.CC, Line.CK, Line.Dec];

    /// <summary>
    /// The lines that may be on or off in each cycle of an instruction, because nothing comes of it: what the ALU does when
    /// no one takes its answer, and what goes into L, H and B when the instruction makes no use of it afterwards. The more
    /// of these, the simpler the decoders.
    /// </summary>
    public static IReadOnlyList<IReadOnlySet<Line>> Free(int opcode)
    {
        var steps = Cycles(opcode);
        var all = steps.Select(c => c.Contains(Line.Do) ? c.Concat(Operation(opcode)).ToHashSet() : [.. c]).ToList();
        var free = all.Select(_ => new HashSet<Line>()).ToList();
        (Line[] Loads, Line[] Uses)[] registers =
        [
            ([Line.LD, Line.LR], [Line.AdHl, Line.QL, Line.PclL]),
            ([Line.HD, Line.HR, Line.HZero], [Line.AdHl, Line.QH]),
            ([Line.BD, Line.BR], [Line.QB, Line.QExt, Line.EndNx]),
        ];
        foreach (var (loads, uses) in registers)
            for (int i = 0; i < all.Count; i++)
            {
                // Follow the cycles after this one until the register is used, or replaced first.
                bool needed = false;
                for (int j = i + 1; j < all.Count && !needed; j++)
                {
                    needed = all[j].Overlaps(uses);
                    if (all[j].Overlaps(loads) && !all[j - 1].Contains(Line.SkipNc)) break;
                }
                if (!needed) free[i].UnionWith(loads);
            }
        for (int i = 0; i < all.Count; i++)
        {
            bool Takes(params Line[] lines) => lines.Any(l => all[i].Contains(l) && !free[i].Contains(l));
            bool answer = Takes(Line.PclR, Line.PclRx, Line.PchR, Line.LR, Line.HR, Line.BR, Line.AR, Line.XR, Line.YR, Line.SR, Line.Write, Line.St, Line.FNz, Line.FC, Line.FV);
            bool adding = Takes(Line.Add) && answer || Takes(Line.SkipNc, Line.EndNx);
            if (!answer && !Takes(Line.FZand, Line.FNv, Line.FP, Line.EndBt, Line.SkipNc, Line.EndNx)) free[i].UnionWith(AluLines);
            if (!answer) free[i].UnionWith(AluFunctions);
            if (!adding) free[i].UnionWith(AdderLines);
            if (!Takes(Line.Shl, Line.Shr)) free[i].Add(Line.Rot);
            if (all[i].Contains(Line.Do)) free[i].ExceptWith([Line.BR, Line.Dec]); // these also decide whether it is the last
        }
        return free;
    }
}
