using LogicLab.Core.Components;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Simulation;

namespace LogicLab.Core.Tests;

public class ExampleTests
{
    /// <summary>Builds an example and powers it up the way the app does.</summary>
    private static (Circuit, Simulator) Load(string name)
    {
        var circuit = ExampleCircuits.All.Single(e => e.Name == name).Build();
        var sim = new Simulator(circuit);
        Assert.True(sim.Settle(), $"{name} did not settle");
        return (circuit, sim);
    }

    private static void Set(Circuit circuit, Simulator sim, params (string Label, bool On)[] switches)
    {
        foreach (var (label, on) in switches)
        {
            var s = circuit.Components.OfType<ToggleSwitch>().Single(x => x.Label == label);
            s.IsOn = on;
            circuit.MarkDirty(s);
        }
        Assert.True(sim.Propagate());
    }

    private static bool Lit(Circuit circuit, string label) =>
        circuit.Components.OfType<Led>().Single(l => l.Label == label).IsLit;

    private static bool Bit(int value, int bit) => ((value >> bit) & 1) != 0;

    [Fact]
    public void AllExamplesSettleWithUniqueNames()
    {
        Assert.Equal(ExampleCircuits.All.Count, ExampleCircuits.All.Select(e => e.Name).Distinct().Count());
        foreach (var example in ExampleCircuits.All) Load(example.Name);
    }

    [Fact]
    public void GatesTourMatchesTruthTables()
    {
        var (c, sim) = Load("Logic Gates Tour");
        for (int v = 0; v < 4; v++)
        {
            bool a = Bit(v, 0), b = Bit(v, 1);
            Set(c, sim, ("A", a), ("B", b));
            Assert.Equal(a & b, Lit(c, "A AND B"));
            Assert.Equal(a | b, Lit(c, "A OR B"));
            Assert.Equal(a ^ b, Lit(c, "A XOR B"));
            Assert.Equal(!(a & b), Lit(c, "A NAND B"));
            Assert.Equal(!(a | b), Lit(c, "A NOR B"));
            Assert.Equal(a == b, Lit(c, "A XNOR B"));
            Assert.Equal(!a, Lit(c, "NOT A"));
        }
    }

    [Fact]
    public void NandOnlyCircuitsMatchNotAndOr()
    {
        var (c, sim) = Load("NAND Is Universal");
        for (int v = 0; v < 4; v++)
        {
            bool a = Bit(v, 0), b = Bit(v, 1);
            Set(c, sim, ("A", a), ("B", b));
            Assert.Equal(!a, Lit(c, "NOT A"));
            Assert.Equal(a & b, Lit(c, "A AND B"));
            Assert.Equal(a | b, Lit(c, "A OR B"));
        }
    }

    [Fact]
    public void MajorityVoteNeedsTwoOfThree()
    {
        var (c, sim) = Load("Majority Vote");
        for (int v = 0; v < 8; v++)
        {
            Set(c, sim, ("A", Bit(v, 0)), ("B", Bit(v, 1)), ("C", Bit(v, 2)));
            Assert.Equal(int.PopCount(v) >= 2, Lit(c, "Majority"));
        }
    }

    [Fact]
    public void TwoBitAdderAddsEveryPair()
    {
        var (c, sim) = Load("2-bit Adder");
        for (int a = 0; a < 4; a++)
            for (int b = 0; b < 4; b++)
            {
                Set(c, sim, ("A0", Bit(a, 0)), ("A1", Bit(a, 1)), ("B0", Bit(b, 0)), ("B1", Bit(b, 1)));
                int sum = a + b;
                Assert.Equal(Bit(sum, 0), Lit(c, "S0"));
                Assert.Equal(Bit(sum, 1), Lit(c, "S1"));
                Assert.Equal(Bit(sum, 2), Lit(c, "Carry"));
            }
    }

    [Fact]
    public void RippleCarryAdderAddsEveryPairInHexAndDecimal()
    {
        var (c, sim) = Load("4-bit Ripple-Carry Adder");
        var dipA = c.Components.OfType<DipSwitch>().Single(d => d.Label == "A");
        var dipB = c.Components.OfType<DipSwitch>().Single(d => d.Label == "B");
        var hex = c.Components.OfType<NumberDisplay>().Single(d => d.Label == "Sum (hex digit)");
        var dec = c.Components.OfType<NumberDisplay>().Single(d => d.Label == "Sum (decimal)");

        Assert.Equal("1", hex.Text); // starts at 9 + 8 = 17 = 0x11
        Assert.Equal("17", dec.Text.Trim());
        Assert.True(Lit(c, "Carry out (16s)"));

        for (int cin = 0; cin < 2; cin++)
            for (int a = 0; a < 16; a++)
                for (int b = 0; b < 16; b++)
                {
                    dipA.Value = a;
                    dipB.Value = b;
                    c.MarkDirty(dipA);
                    c.MarkDirty(dipB);
                    Set(c, sim, ("Carry in", cin == 1));
                    int sum = a + b + cin;
                    Assert.Equal((sum & 0xF).ToString("X"), hex.Text);
                    Assert.Equal(sum > 15, Lit(c, "Carry out (16s)"));
                    Assert.Equal(sum.ToString(), dec.Text.Trim());
                }
    }

    [Fact]
    public void ComparatorOrdersBits()
    {
        var (c, sim) = Load("1-bit Comparator");
        for (int v = 0; v < 4; v++)
        {
            bool a = Bit(v, 0), b = Bit(v, 1);
            Set(c, sim, ("A", a), ("B", b));
            Assert.Equal(a && !b, Lit(c, "A > B"));
            Assert.Equal(a == b, Lit(c, "A = B"));
            Assert.Equal(!a && b, Lit(c, "A < B"));
        }
    }

    [Fact]
    public void MultiplexerSelectsInput()
    {
        var (c, sim) = Load("2-to-1 Multiplexer");
        for (int v = 0; v < 8; v++)
        {
            bool a = Bit(v, 0), b = Bit(v, 1), s = Bit(v, 2);
            Set(c, sim, ("A", a), ("B", b), ("S (select)", s));
            Assert.Equal(s ? b : a, Lit(c, "Y"));
        }
    }

    [Fact]
    public void DecoderLightsExactlyOneOutput()
    {
        var (c, sim) = Load("2-to-4 Decoder");
        for (int v = 0; v < 4; v++)
        {
            Set(c, sim, ("A0", Bit(v, 0)), ("A1", Bit(v, 1)));
            for (int y = 0; y < 4; y++)
                Assert.Equal(y == v, Lit(c, $"Y{y} ({Convert.ToString(y, 2).PadLeft(2, '0')})"));
        }
    }

    [Fact]
    public void RippleCounterStartsAtZeroAndCountsPulses()
    {
        var (c, sim) = Load("3-bit Ripple Counter");
        int Count() => (Lit(c, "Q0 (1s)") ? 1 : 0) + (Lit(c, "Q1 (2s)") ? 2 : 0) + (Lit(c, "Q2 (4s)") ? 4 : 0);
        Assert.Equal(0, Count());
        for (int pulse = 1; pulse <= 10; pulse++)
        {
            sim.StepClock();
            Assert.Equal(pulse % 8, Count());
        }
        sim.Reset();
        Assert.Equal(0, Count());
    }

    [Fact]
    public void AccumulatorAddsInputOnEachPress()
    {
        var (circuit, sim) = Load("Accumulator");
        var add = circuit.Components.OfType<PushButton>().Single(b => b.Label == "Add");
        var input = circuit.Components.OfType<DipSwitch>().Single();
        var register = circuit.Components.OfType<Register4>().Single();
        input.Value = 3; // let the new input settle before clocking, as real hardware needs setup time
        circuit.MarkDirty(input);
        sim.Propagate();

        for (int press = 1; press <= 3; press++)
        {
            add.Interact(InteractionKind.Press, default);
            circuit.MarkDirty(add);
            sim.Propagate();
            add.Interact(InteractionKind.Release, default);
            circuit.MarkDirty(add);
            sim.Propagate();
            Assert.Equal(3 * press, register.Value);
        }
    }

    [Fact]
    public void CounterExampleCountsWithTheClock()
    {
        var (circuit, sim) = Load("Counter");
        for (int i = 0; i < 5; i++) sim.StepClock();
        Assert.Equal(5, circuit.Components.OfType<Counter4>().Single().Value);
    }

    [Fact]
    public void TheRomSpellsHello()
    {
        var circuit = ExampleCircuits.All.Single(e => e.Name == "ROM Message").Build();
        var sim = new Simulator(circuit);
        sim.Settle();
        var display = circuit.Components.OfType<SevenSegmentDisplay>().Single();
        var letters = new Dictionary<int, char> { [0x76] = 'H', [0x79] = 'E', [0x38] = 'L', [0x3F] = 'O', [0] = ' ' };
        string text = "";
        for (int i = 0; i < 16; i++)
        {
            text += letters[display.Segments];
            sim.StepClock();
        }
        Assert.Equal("HELLO   HELLO   ", text);
    }
}
