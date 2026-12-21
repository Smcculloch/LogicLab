namespace LogicLab.Core.Electronics.Programming;

/// <summary>Bytecode for the chip's stack machine. Each instruction takes one instruction cycle (1 µs at 4 MHz).</summary>
public enum OpCode
{
    Push, Load, Store, LoadTable,
    ReadPin, ReadPort, WritePin, WritePort,
    High, Low, Toggle,
    InputPin, PullupPin, OutputPin, InputPort, PullupPort, OutputPort,
    Wait, WaitUs, Pwm, Adc, Random, Millis, Abs, Min, Max,
    Add, Sub, Mul, Div, Mod, BitAnd, BitOr, BitXor, Shl, Shr,
    Eq, Ne, Lt, Gt, Le, Ge, And, Or, Neg, BitNot, Not,
    ForCheck, Jump, JumpIfZero, Call, Return, Halt,
}

/// <summary>One bytecode instruction; <see cref="Line"/> is the source line it came from (1-based).</summary>
public readonly record struct Instruction(OpCode Op, int A, int Line);

public sealed record CompileError(int Line, int Column, string Message)
{
    public override string ToString() => $"Line {Line}: {Message}";
}

/// <summary>A compiled program, ready to run on a <see cref="ChipCpu"/>.</summary>
public sealed class ChipProgram
{
    internal ChipProgram(string source, IReadOnlyList<Instruction> code, IReadOnlyList<string> variables,
        IReadOnlyList<int[]> tables, IReadOnlyList<CompileError> errors)
    {
        Source = source;
        Code = code;
        Variables = variables;
        Tables = tables;
        Errors = errors;
    }

    public string Source { get; }
    public IReadOnlyList<Instruction> Code { get; }

    /// <summary>Variable names in slot order (as written the first time they were used).</summary>
    public IReadOnlyList<string> Variables { get; }

    public IReadOnlyList<int[]> Tables { get; }
    public IReadOnlyList<CompileError> Errors { get; }
    public bool IsValid => Errors.Count == 0;

    public static ChipProgram Compile(string source) => new ProgramCompiler(source).Compile();

    /// <summary>The language's reserved words (lower case), for syntax colouring.</summary>
    public static IReadOnlySet<string> Keywords => ProgramCompiler.Keywords;
}

/// <summary>
/// The HT46R47's 13 I/O lines as the language names them. Index 0-7 = PA0-PA7, 8-11 = PB0-PB3, 12 = PD0.
/// </summary>
public static class ChipIo
{
    public const int Count = 13;
    public const int Pd0 = 12;

    public static readonly string[] PinNames =
        ["PA0", "PA1", "PA2", "PA3", "PA4", "PA5", "PA6", "PA7", "PB0", "PB1", "PB2", "PB3", "PD0"];

    /// <summary>Ports: name, first I/O index, width in bits.</summary>
    public static readonly (string Name, int First, int Width)[] Ports = [("PA", 0, 8), ("PB", 8, 4), ("PD", 12, 1)];

    public static int PinIndex(string name) => Array.FindIndex(PinNames, n => n.Equals(name, StringComparison.OrdinalIgnoreCase));

    public static int PortIndex(string name) => Array.FindIndex(Ports, p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}
