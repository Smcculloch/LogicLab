using LogicLab.Core.Electronics;
using LogicLab.Core.Electronics.Programming;

namespace LogicLab.Core.Tests;

/// <summary>Pins and A/D values for running a program without a circuit.</summary>
internal sealed class FakeIo : IChipIo
{
    public readonly bool[] Inputs = new bool[ChipIo.Count];
    public readonly bool[] Latches = new bool[ChipIo.Count];
    public readonly ChipPinMode[] Modes = new ChipPinMode[ChipIo.Count];
    public readonly int[] Adc = new int[4];
    public int Pwm;

    public bool ReadPin(int io) => Modes[io] == ChipPinMode.Output ? Latches[io] : Inputs[io];
    public bool OutputLatch(int io) => Latches[io];

    public void WritePin(int io, bool high)
    {
        Latches[io] = high;
        Modes[io] = ChipPinMode.Output;
    }

    public void SetMode(int io, ChipPinMode mode) => Modes[io] = mode;
    public int ReadAdc(int channel) => Adc[channel];
    public void SetPwm(int duty) => Pwm = duty;

    public int Port(int first, int width) =>
        Enumerable.Range(0, width).Sum(i => Latches[first + i] ? 1 << i : 0);
}

public class ChipTests
{
    private static (ChipCpu Cpu, FakeIo Io) Run(string source, double microseconds = 10_000)
    {
        var program = ChipProgram.Compile(source);
        Assert.True(program.IsValid, string.Join("\n", program.Errors));
        var cpu = new ChipCpu();
        cpu.Load(program);
        var io = new FakeIo();
        cpu.Run(microseconds, io);
        return (cpu, io);
    }

    [Fact]
    public void ExpressionsFollowPrecedence()
    {
        var (cpu, _) = Run("""
            a = 2 + 3 * 4
            b = (2 + 3) * 4
            c = 1 << 3 | 1
            d = 17 mod 5
            e = -7 / 2
            f = 3 > 2 and not 1 = 2
            g = 0x10 + 0b11
            h = ~0 & 0xFF
            const K = 6 * 7
            i = K
            """);
        Assert.Equal(14, cpu.Variable("a"));
        Assert.Equal(20, cpu.Variable("b"));
        Assert.Equal(9, cpu.Variable("c"));
        Assert.Equal(2, cpu.Variable("d"));
        Assert.Equal(-3, cpu.Variable("e"));
        Assert.Equal(1, cpu.Variable("f"));
        Assert.Equal(19, cpu.Variable("g"));
        Assert.Equal(255, cpu.Variable("h"));
        Assert.Equal(42, cpu.Variable("i"));
        Assert.Equal(CpuState.Halted, cpu.State);
    }

    [Fact]
    public void LoopsAndBranches()
    {
        var (cpu, _) = Run("""
            total = 0
            for i = 1 to 10
              total = total + i
            next i
            down = 0
            for j = 10 to 1 step -3
              down = down + 1
            next
            n = 0
            while n < 5
              n = n + 1
            wend
            k = 0
            do
              k = k + 2
              if k >= 8 then break
            loop
            m = 0
            do
              m = m + 1
            loop until m = 3
            if total > 100 then
              size = 3
            elseif total > 50 then
              size = 2
            else
              size = 1
            end if
            """);
        Assert.Equal(55, cpu.Variable("total"));
        Assert.Equal(4, cpu.Variable("down")); // 10, 7, 4, 1
        Assert.Equal(5, cpu.Variable("n"));
        Assert.Equal(8, cpu.Variable("k"));
        Assert.Equal(3, cpu.Variable("m"));
        Assert.Equal(2, cpu.Variable("size"));
    }

    [Fact]
    public void SubsGotoAndTables()
    {
        var (cpu, _) = Run("""
            table squares = 0, 1, 4, 9,
                            16, 25
            x = 0
            gosub addfive
            call addfive
            goto skip
            x = 1000
            skip:
            y = squares(5)
            halt

            sub addfive
              x = x + 5
            end sub
            """);
        Assert.Equal(10, cpu.Variable("x"));
        Assert.Equal(25, cpu.Variable("y"));
        Assert.Equal(CpuState.Halted, cpu.State);
    }

    [Fact]
    public void PinsAndPorts()
    {
        var (_, io) = Run("""
            PA = 0b10100101
            PB = 0xF
            low PB3
            toggle PB0
            high PD0
            pullup PB1
            """);
        Assert.Equal(0b10100101, io.Port(0, 8));
        Assert.Equal(0b0110, io.Port(8, 4));
        Assert.True(io.Latches[ChipIo.Pd0]);
        Assert.Equal(ChipPinMode.PullUp, io.Modes[9]);
    }

    [Fact]
    public void ReadsInputsAndAdc()
    {
        var program = ChipProgram.Compile("""
            do
              level = adc(2)
              if PB1 = 0 then pressed = pressed + 1
              wait 1
            loop
            """);
        var cpu = new ChipCpu();
        cpu.Load(program);
        var io = new FakeIo();
        io.Inputs[9] = true;
        io.Adc[2] = 300;
        cpu.Run(5_000, io);
        Assert.Equal(300, cpu.Variable("level"));
        Assert.Equal(0, cpu.Variable("pressed"));
        io.Inputs[9] = false;
        cpu.Run(5_000, io);
        Assert.InRange(cpu.Variable("pressed"), 4, 6);
    }

    [Fact]
    public void WaitTakesChipTime()
    {
        var program = ChipProgram.Compile("""
            high PA0
            wait 100
            low PA0
            wait 100
            high PA1
            """);
        var cpu = new ChipCpu();
        cpu.Load(program);
        var io = new FakeIo();
        cpu.Run(50_000, io);
        Assert.True(io.Latches[0]);
        Assert.Equal(CpuState.Waiting, cpu.State);
        Assert.Equal(2, cpu.CurrentLine);
        cpu.Run(60_000, io);
        Assert.False(io.Latches[0]);
        Assert.False(io.Latches[1]);
        cpu.Run(100_000, io);
        Assert.True(io.Latches[1]);
    }

    [Fact]
    public void BusyLoopsCostOneMicrosecondPerInstruction()
    {
        var (cpu, _) = Run("""
            do
              n = n + 1
            loop
            """, microseconds: 1000);
        // Load, Push, Add, Store, Jump = 5 instructions per pass.
        Assert.InRange(cpu.Variable("n"), 195, 205);
    }

    [Fact]
    public void StackIsSixLevelsDeep()
    {
        var (cpu, _) = Run("""
            depth = 0
            gosub dive
            sub dive
              depth = depth + 1
              gosub dive
            end sub
            """);
        Assert.Equal(CpuState.Error, cpu.State);
        Assert.Contains("Stack overflow", cpu.Error);
        Assert.Equal(ChipCpu.StackLevels, cpu.Variable("depth")); // the 7th call is the one that overflows
    }

    [Theory]
    [InlineData("x = 10 / y", "Division by zero")]
    [InlineData("table t = 1, 2\nx = t(5)", "outside 0 to 1")]
    [InlineData("return", "without a gosub")]
    [InlineData("x = adc(7)", "channels 0 to 3")]
    public void RuntimeErrorsStopTheChip(string source, string message)
    {
        var (cpu, _) = Run(source);
        Assert.Equal(CpuState.Error, cpu.State);
        Assert.Contains(message, cpu.Error);
    }

    [Theory]
    [InlineData("high PZ9", 1, "pin name")]
    [InlineData("if x > 1\n  y = 2\nend if", 1, "'then'")]
    [InlineData("for i = 1 to 3\n  x = i", 1, "never closed")]
    [InlineData("goto nowhere", 1, "no label")]
    [InlineData("x = 1\nwait\ny = 2", 2, "Expected a value")]
    [InlineData("x = (1 + 2", 1, "Missing ')'")]
    [InlineData("next", 1, "doesn't belong")]
    [InlineData("const A = x", 1, "numbers and other consts")]
    [InlineData("loop:\nx = 1", 1, "reserved word")]
    [InlineData("x = 5 $ 3", 1, "Unexpected character")]
    public void CompileErrorsPointAtTheLine(string source, int line, string message)
    {
        var program = ChipProgram.Compile(source);
        Assert.False(program.IsValid);
        var error = program.Errors[0];
        Assert.Equal(line, error.Line);
        Assert.Contains(message, error.Message);
    }

    [Fact]
    public void ErrorsOnSeveralLinesAreAllReported()
    {
        var program = ChipProgram.Compile("high\nx = 1\nlow\ny = 2\nwait");
        Assert.Equal([1, 3, 5], program.Errors.Select(e => e.Line));
    }

    [Fact]
    public void EveryExampleProgramCompiles()
    {
        foreach (var example in ExamplePrograms.All)
        {
            var program = ChipProgram.Compile(example.Source);
            Assert.True(program.IsValid, $"{example.Name}: {string.Join("; ", program.Errors)}");
        }
    }

    [Fact]
    public void CommentsAndLabelsAreAccepted()
    {
        var (cpu, _) = Run("""
            ' a comment
            rem another one
            x = 1 ' trailing comment
            again: x = x + 1 : y = 7   // statements separated by colons
            if x < 5 then goto again
            """);
        Assert.Equal(5, cpu.Variable("x"));
        Assert.Equal(7, cpu.Variable("y"));
    }
}
