namespace LogicLab.Core.Electronics.Programming;

public enum ChipPinMode { Input, PullUp, Output, Analog }

/// <summary>What the CPU needs from the chip it runs in: its pins, A/D converter and PWM generator.</summary>
public interface IChipIo
{
    /// <summary>Logic level seen on an I/O pin (Schmitt-trigger input).</summary>
    bool ReadPin(int io);

    /// <summary>The value last written to an output pin.</summary>
    bool OutputLatch(int io);

    void WritePin(int io, bool high);
    void SetMode(int io, ChipPinMode mode);

    /// <summary>A/D conversion of channel 0-3 (PB0-PB3): 0 at VSS up to 511 at VDD.</summary>
    int ReadAdc(int channel);

    /// <summary>PWM duty 0-255 on PD0; 0 switches PWM off.</summary>
    void SetPwm(int duty);

    /// <summary>
    /// True when the program has changed how a pin drives the circuit since the circuit was last solved, so a read
    /// now would see old voltages. The CPU then stops its time slice before the read and resumes once solved.
    /// </summary>
    bool IsStale => false;
}

public enum CpuState { Running, Waiting, Halted, Finished, Error }

/// <summary>
/// Runs a <see cref="ChipProgram"/>. Every instruction costs one instruction cycle (1 µs, as on an HT46R47 at
/// 4 MHz), so timing loops and waits behave like real firmware. Like the real chip, subroutine calls may only nest
/// <see cref="StackLevels"/> deep.
/// </summary>
public sealed class ChipCpu
{
    /// <summary>The HT46R47's hardware stack has six levels.</summary>
    public const int StackLevels = 6;

    public const double MicrosecondsPerInstruction = 1;

    private readonly int[] stack = new int[64];
    private readonly List<int> calls = [];
    private ChipProgram program = ChipProgram.Compile("");
    private int[] variables = [];
    private int sp;
    private int pc;
    private double waitUntil;
    private Random random = new(1);

    public CpuState State { get; private set; } = CpuState.Running;

    /// <summary>Microseconds since the program started.</summary>
    public double Time { get; private set; }

    public string? Error { get; private set; }

    /// <summary>Source line of the instruction about to run (or the one waiting / that failed).</summary>
    public int CurrentLine { get; private set; }

    public ChipProgram Program => program;

    public int CallDepth => calls.Count;

    /// <summary>Visible variables (hidden loop counters excluded) with their current values.</summary>
    public IEnumerable<(string Name, int Value)> Variables =>
        program.Variables.Select((name, i) => (name, variables[i])).Where(v => !v.name.StartsWith('('));

    public int Variable(string name) =>
        program.Variables.ToList().IndexOf(name.ToLowerInvariant()) is var i and >= 0 ? variables[i] : 0;

    public void Load(ChipProgram compiled)
    {
        program = compiled;
        Reset();
    }

    /// <summary>Starts the program from the top with all variables cleared (power-on or RES).</summary>
    public void Reset()
    {
        variables = new int[program.Variables.Count];
        sp = 0;
        pc = 0;
        calls.Clear();
        Time = 0;
        waitUntil = 0;
        random = new Random(1);
        behind = 0;
        Error = null;
        State = program.IsValid ? CpuState.Running : CpuState.Error;
        if (!program.IsValid) Error = "The program has errors, so the chip can't run it.";
        CurrentLine = program.Code.Count > 0 ? program.Code[0].Line : 1;
    }

    /// <summary>Runs for <paramref name="microseconds"/> of chip time.</summary>
    public void Run(double microseconds, IChipIo io)
    {
        double end = Time + microseconds + behind;
        behind = 0;
        int guard = 0;
        while (Time < end)
        {
            switch (State)
            {
                case CpuState.Halted or CpuState.Finished or CpuState.Error:
                    Time = end;
                    return;
                case CpuState.Waiting:
                    if (waitUntil > end)
                    {
                        Time = end;
                        return;
                    }
                    Time = Math.Max(Time, waitUntil);
                    State = CpuState.Running;
                    continue;
            }
            if (io.IsStale && ReadsInput(pc))
            {
                // Let the circuit catch up with the outputs before reading an input, and make up the time later.
                behind = Math.Min(end - Time, MaxBehind);
                return;
            }
            Step(io);
            Time += MicrosecondsPerInstruction;
            if (++guard > 5_000_000) return; // only reachable with absurd time slices
        }
    }

    /// <summary>Chip time owed after a slice ended early (see <see cref="IChipIo.IsStale"/>).</summary>
    private double behind;

    /// <summary>The most time a chip can fall behind before it simply runs slower than real time.</summary>
    private const double MaxBehind = 10_000;

    private bool ReadsInput(int address) =>
        address >= 0 && address < program.Code.Count && program.Code[address].Op is OpCode.ReadPin or OpCode.ReadPort or OpCode.Adc;

    private void Fail(string message, int line)
    {
        State = CpuState.Error;
        Error = $"Line {line}: {message}";
        CurrentLine = line;
    }

    private void Push(int value)
    {
        if (sp >= stack.Length) throw new InvalidOperationException("expression too complex");
        stack[sp++] = value;
    }

    private int Pop() => sp > 0 ? stack[--sp] : 0;

    private void Step(IChipIo io)
    {
        if (pc < 0 || pc >= program.Code.Count)
        {
            State = CpuState.Finished;
            return;
        }
        var ins = program.Code[pc++];
        CurrentLine = ins.Line;
        switch (ins.Op)
        {
            case OpCode.Push: Push(ins.A); break;
            case OpCode.Load: Push(variables[ins.A]); break;
            case OpCode.Store: variables[ins.A] = Pop(); break;
            case OpCode.LoadTable:
            {
                int index = Pop();
                var table = program.Tables[ins.A];
                if (index < 0 || index >= table.Length)
                {
                    Fail($"Table index {index} is outside 0 to {table.Length - 1}.", ins.Line);
                    return;
                }
                Push(table[index]);
                break;
            }

            case OpCode.ReadPin: Push(io.ReadPin(ins.A) ? 1 : 0); break;
            case OpCode.ReadPort:
            {
                var (_, first, width) = ChipIo.Ports[ins.A];
                int value = 0;
                for (int i = 0; i < width; i++)
                    if (io.ReadPin(first + i)) value |= 1 << i;
                Push(value);
                break;
            }
            case OpCode.WritePin: io.WritePin(ins.A, Pop() != 0); break;
            case OpCode.WritePort:
            {
                var (_, first, width) = ChipIo.Ports[ins.A];
                int value = Pop();
                for (int i = 0; i < width; i++) io.WritePin(first + i, ((value >> i) & 1) != 0);
                break;
            }
            case OpCode.High: io.WritePin(ins.A, true); break;
            case OpCode.Low: io.WritePin(ins.A, false); break;
            case OpCode.Toggle: io.WritePin(ins.A, !io.OutputLatch(ins.A)); break;
            case OpCode.InputPin: io.SetMode(ins.A, ChipPinMode.Input); break;
            case OpCode.PullupPin: io.SetMode(ins.A, ChipPinMode.PullUp); break;
            case OpCode.OutputPin: io.SetMode(ins.A, ChipPinMode.Output); break;
            case OpCode.InputPort or OpCode.PullupPort or OpCode.OutputPort:
            {
                var (_, first, width) = ChipIo.Ports[ins.A];
                var mode = ins.Op switch
                {
                    OpCode.InputPort => ChipPinMode.Input,
                    OpCode.PullupPort => ChipPinMode.PullUp,
                    _ => ChipPinMode.Output,
                };
                for (int i = 0; i < width; i++) io.SetMode(first + i, mode);
                break;
            }

            case OpCode.Wait:
            case OpCode.WaitUs:
            {
                long amount = Math.Max(0, Pop());
                double us = ins.Op == OpCode.Wait ? amount * 1000.0 : amount;
                if (us > 0)
                {
                    waitUntil = Time + MicrosecondsPerInstruction + us;
                    State = CpuState.Waiting;
                }
                break;
            }
            case OpCode.Pwm: io.SetPwm(Math.Clamp(Pop(), 0, 255)); break;
            case OpCode.Adc:
            {
                int channel = Pop();
                if (channel is < 0 or > 3)
                {
                    Fail($"adc({channel}): the HT46R47 has A/D channels 0 to 3 (PB0-PB3).", ins.Line);
                    return;
                }
                Push(io.ReadAdc(channel));
                break;
            }
            case OpCode.Random:
            {
                int n = Pop();
                Push(n > 0 ? random.Next(n) : 0);
                break;
            }
            case OpCode.Millis: Push((int)(Time / 1000)); break;
            case OpCode.Abs: Push(Math.Abs(Pop())); break;
            case OpCode.Min:
            {
                int b = Pop(), a = Pop();
                Push(Math.Min(a, b));
                break;
            }
            case OpCode.Max:
            {
                int b = Pop(), a = Pop();
                Push(Math.Max(a, b));
                break;
            }

            case OpCode.Neg: Push(unchecked(-Pop())); break;
            case OpCode.BitNot: Push(~Pop()); break;
            case OpCode.Not: Push(Pop() == 0 ? 1 : 0); break;

            case OpCode.ForCheck:
            {
                int step = Pop(), end = Pop(), counter = Pop();
                Push((step >= 0 ? counter <= end : counter >= end) ? 1 : 0);
                break;
            }
            case OpCode.Jump: pc = ins.A; break;
            case OpCode.JumpIfZero:
                if (Pop() == 0) pc = ins.A;
                break;
            case OpCode.Call:
                if (calls.Count >= StackLevels)
                {
                    Fail($"Stack overflow: subroutines are nested more than {StackLevels} deep. The HT46R47's stack only has {StackLevels} levels.", ins.Line);
                    return;
                }
                calls.Add(pc);
                pc = ins.A;
                break;
            case OpCode.Return:
                if (calls.Count == 0)
                {
                    Fail("'return' without a gosub to return to.", ins.Line);
                    return;
                }
                pc = calls[^1];
                calls.RemoveAt(calls.Count - 1);
                break;
            case OpCode.Halt:
                State = CpuState.Halted;
                pc--;
                break;

            default:
            {
                int b = Pop(), a = Pop();
                if (ins.Op is OpCode.Div or OpCode.Mod && b == 0)
                {
                    Fail("Division by zero.", ins.Line);
                    return;
                }
                Push(Apply(ins.Op, a, b));
                break;
            }
        }
    }

    /// <summary>Binary operators, shared with the compiler's constant folding. Arithmetic wraps like 32-bit hardware.</summary>
    internal static int Apply(OpCode op, int a, int b) => unchecked(op switch
    {
        OpCode.Add => a + b,
        OpCode.Sub => a - b,
        OpCode.Mul => a * b,
        OpCode.Div => b == 0 ? 0 : a == int.MinValue && b == -1 ? a : a / b,
        OpCode.Mod => b == 0 ? 0 : a == int.MinValue && b == -1 ? 0 : a % b,
        OpCode.BitAnd => a & b,
        OpCode.BitOr => a | b,
        OpCode.BitXor => a ^ b,
        OpCode.Shl => a << (b & 31),
        OpCode.Shr => a >> (b & 31),
        OpCode.Eq => a == b ? 1 : 0,
        OpCode.Ne => a != b ? 1 : 0,
        OpCode.Lt => a < b ? 1 : 0,
        OpCode.Gt => a > b ? 1 : 0,
        OpCode.Le => a <= b ? 1 : 0,
        OpCode.Ge => a >= b ? 1 : 0,
        OpCode.And => a != 0 && b != 0 ? 1 : 0,
        OpCode.Or => a != 0 || b != 0 ? 1 : 0,
        _ => 0,
    });
}
