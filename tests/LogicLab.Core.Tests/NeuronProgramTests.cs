using LogicLab.Core.Components;
using LogicLab.Core.Electronics.Computer;
using LogicLab.Core.Examples;

namespace LogicLab.Core.Tests;

/// <summary>
/// The program of the neuron that learns, on a 6502, VIA and LCD without the breadboard around them, so it runs thousands
/// of times faster. ComputerTests checks the real wiring.
/// </summary>
public class NeuronProgramTests
{
    private sealed class Machine
    {
        private readonly W65C02 cpu = new();
        private readonly W65C22 via = new();
        private readonly Hd44780 lcd = new();
        private readonly byte[] memory = AssembledProgram.Assemble(ExampleRoms.Neuron.Source).Memory;
        private bool enabled;

        public Machine(int wanted) => Wanted = wanted;

        /// <summary>The four switches: bit 0 for neither input, 1 for only B, 2 for only A, 3 for both.</summary>
        public int Wanted { get; set; }

        public bool Light => (via.OutputA & via.DirectionA & 0x10) != 0;
        public (int A, int B, int T) Numbers => ((sbyte)memory[0], (sbyte)memory[1], (sbyte)memory[2]);
        public string Line(int row) => string.Concat(Enumerable.Range(0, 16).Select(i => (char)lcd.CodeAt(row, i)));

        public void Clock()
        {
            // The LCD, on the pins as they are now: it takes a byte when E falls.
            int control = via.OutputA & via.DirectionA;
            bool e = (control & 0x80) != 0, read = (control & 0x40) != 0, rs = (control & 0x20) != 0;
            byte portB = read && e ? lcd.ReadValue(rs) : (byte)(via.OutputB & via.DirectionB);
            Assert.False(read && e && via.DirectionB != 0, "The VIA and the LCD both drive the data lines.");
            if (enabled && !e)
            {
                if (read) lcd.CompleteRead(rs);
                else
                {
                    Assert.False(lcd.Busy, "The LCD was still busy.");
                    lcd.Write(rs, portB);
                }
            }
            enabled = e;
            lcd.Elapse(1 / 2500.0);
            via.SetInputs((byte)(control & 0xF0 | Wanted), portB, true, true, true, true);

            var bus = cpu.Bus;
            byte data = 0;
            if (bus.Address is >= 0x6000 and < 0x8000)
            {
                if (bus.IsRead)
                {
                    data = via.Peek(bus.Address & 15);
                    via.CompleteRead(bus.Address & 15);
                }
                else via.Write(bus.Address & 15, bus.Data);
            }
            else if (bus.IsRead) data = memory[bus.Address];
            else
            {
                Assert.True(bus.Address < 0x4000);
                memory[bus.Address] = bus.Data;
            }
            via.Tick();
            cpu.Clock(data);
        }

        public bool RunUntil(Func<bool> done, int cycles)
        {
            for (int i = 0; i < cycles; i++)
            {
                if (done()) return true;
                Clock();
            }
            return false;
        }
    }

    private const int Or = 0b1110, And = 0b1000, Xor = 0b0110, Same = 0b1001;

    /// <summary>The rule the notes give, in a few lines. Returns the round without mistakes, or null if none comes.</summary>
    private static int? Learn(int wanted, ref (int A, int B, int T) n)
    {
        for (int round = 1; round < 100; round++)
        {
            bool mistakes = false;
            for (int i = 0; i < 4; i++)
            {
                int a = i >> 1, b = i & 1, error = (wanted >> i & 1) - (a * n.A + b * n.B > n.T ? 1 : 0);
                n = (n.A + error * a, n.B + error * b, n.T - error);
                mistakes |= error != 0;
            }
            if (!mistakes) return round;
        }
        return null;
    }

    [Fact]
    public void LearnsAllButTwoOfTheSixteen()
    {
        for (int wanted = 0; wanted < 16; wanted++)
        {
            var numbers = (0, 0, 0);
            var rounds = Learn(wanted, ref numbers);
            Assert.Equal(wanted is Xor or Same, rounds is null);
            var machine = new Machine(wanted);
            Assert.Equal(rounds is not null, machine.RunUntil(() => machine.Light, 100_000));
            if (rounds is null) continue;
            Assert.Equal(numbers, machine.Numbers);
            machine.RunUntil(() => false, 10_000); // two more rounds: nothing changes
            Assert.True(machine.Light);
            Assert.Equal($"A{numbers.Item1:+0;-0;+0} B{numbers.Item2:+0;-0;+0} T{numbers.Item3:+0;-0;+0}  #{rounds:00}", machine.Line(0));
        }
    }

    [Fact]
    public void ShowsWhatTheNotesSay()
    {
        var machine = new Machine(Or);
        string[] tries = ["neither 0  right", "only B  0  wrong", "only A  1  right", "both    1  right"];
        foreach (string line in tries) Assert.True(machine.RunUntil(() => machine.Line(1) == line, 3000), $"{line}, not {machine.Line(1)}");
        Assert.True(machine.RunUntil(() => machine.Light, 40_000));
        Assert.True(machine.RunUntil(() => machine.Line(1) == "only B  1  right", 5000));
        string note = ExampleCircuits.All.Single(e => e.Name == "Neural Net: A Neuron That Learns").Build().Components.OfType<Note>().Single().Text;
        Assert.Contains(machine.Line(0), note);
        Assert.Contains(machine.Line(1), note);
    }

    [Fact]
    public void LearnsAgainWhenTheSwitchesChange()
    {
        var machine = new Machine(Or);
        foreach (int wanted in new[] { Or, And, Or, 0b0000, 0b1111, And, 0b0111 })
        {
            machine.Wanted = wanted;
            machine.RunUntil(() => !machine.Light, 6000);
            Assert.True(machine.RunUntil(() => machine.Light, 60_000));
            var numbers = machine.Numbers;
            Assert.Equal(1, Learn(wanted, ref numbers)); // no mistakes with these
            Assert.InRange(int.Parse(machine.Line(0)[^2..]), 1, 9);
        }
    }

    [Fact]
    public void GoesRoundAndRoundOnXor()
    {
        var machine = new Machine(Or);
        Assert.True(machine.RunUntil(() => machine.Light, 40_000));
        machine.Wanted = Xor;
        Assert.True(machine.RunUntil(() => !machine.Light, 6000));
        for (int i = 0; i < 800_000; i++)
        {
            machine.Clock();
            Assert.False(machine.Light);
            var (a, b, t) = machine.Numbers;
            Assert.True(Math.Abs(a) <= 5 && Math.Abs(b) <= 5 && Math.Abs(t) <= 5); // so one digit is enough
        }
        Assert.EndsWith("#99", machine.Line(0)); // it stops counting there
        machine.Wanted = And;
        Assert.True(machine.RunUntil(() => machine.Light, 60_000));
    }
}
