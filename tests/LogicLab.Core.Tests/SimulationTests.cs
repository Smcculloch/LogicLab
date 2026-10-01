using LogicLab.Core.Components;

namespace LogicLab.Core.Tests;

public class SimulationTests
{
    [Theory]
    [InlineData(GateKind.And, new[] { false, false, false, true })]
    [InlineData(GateKind.Or, new[] { false, true, true, true })]
    [InlineData(GateKind.Nand, new[] { true, true, true, false })]
    [InlineData(GateKind.Nor, new[] { true, false, false, false })]
    [InlineData(GateKind.Xor, new[] { false, true, true, false })]
    [InlineData(GateKind.Xnor, new[] { true, false, false, true })]
    public void TwoInputGatesMatchTruthTable(GateKind kind, bool[] expected)
    {
        var b = new Bench();
        var (x, y) = (b.Switch(), b.Switch());
        var gate = b.Add(new Gate(kind));
        b.Wire(x.Outputs[0], gate.Inputs[0]);
        b.Wire(y.Outputs[0], gate.Inputs[1]);

        for (int row = 0; row < 4; row++)
        {
            b.Set(x, (row & 1) != 0);
            b.Set(y, (row & 2) != 0);
            b.Settle();
            Assert.Equal(expected[row], gate.Outputs[0].Value);
        }
    }

    [Fact]
    public void NotAndBufferGates()
    {
        var b = new Bench();
        var s = b.Switch();
        var not = b.Add(new Gate(GateKind.Not));
        var buf = b.Add(new Gate(GateKind.Buffer));
        b.Wire(s.Outputs[0], not.Inputs[0]);
        b.Wire(s.Outputs[0], buf.Inputs[0]);
        b.Settle();
        Assert.True(not.Outputs[0].Value);
        Assert.False(buf.Outputs[0].Value);
        b.Set(s, true);
        b.Settle();
        Assert.False(not.Outputs[0].Value);
        Assert.True(buf.Outputs[0].Value);
    }

    [Fact]
    public void ThreeInputXorIsParity()
    {
        var b = new Bench();
        var gate = b.Add(new Gate(GateKind.Xor));
        gate.SetProperty("Inputs", "3");
        var s = b.Switches(3);
        for (int i = 0; i < 3; i++) b.Wire(s[i].Outputs[0], gate.Inputs[i]);
        for (int v = 0; v < 8; v++)
        {
            b.SetBits(s, v);
            b.Settle();
            Assert.Equal(int.PopCount(v) % 2 == 1, gate.Outputs[0].Value);
        }
    }

    [Fact]
    public void HalfAdderFromGates()
    {
        var b = new Bench();
        var (x, y) = (b.Switch(), b.Switch());
        var xor = b.Add(new Gate(GateKind.Xor));
        var and = b.Add(new Gate(GateKind.And));
        b.Wire(x.Outputs[0], xor.Inputs[0]);
        b.Wire(y.Outputs[0], xor.Inputs[1]);
        b.Wire(x.Outputs[0], and.Inputs[0]);
        b.Wire(y.Outputs[0], and.Inputs[1]);
        for (int v = 0; v < 4; v++)
        {
            b.Set(x, (v & 1) != 0);
            b.Set(y, (v & 2) != 0);
            b.Settle();
            int sum = (v & 1) + (v >> 1);
            Assert.Equal((sum & 1) != 0, xor.Outputs[0].Value);
            Assert.Equal(sum >= 2, and.Outputs[0].Value);
        }
    }

    [Fact]
    public void Adder4IsExhaustivelyCorrect()
    {
        var b = new Bench();
        var adder = b.Add(new Adder4());
        var s = b.Switches(9);
        for (int i = 0; i < 9; i++) b.Wire(s[i].Outputs[0], adder.Inputs[i]);
        for (int v = 0; v < 512; v++)
        {
            b.SetBits(s, v);
            b.Settle();
            int expected = (v & 0xF) + ((v >> 4) & 0xF) + (v >> 8);
            Assert.Equal(expected, Bench.Read(adder.Outputs));
        }
    }

    [Theory]
    [InlineData(0, 7, 3, 10, false)]   // ADD
    [InlineData(0, 9, 9, 2, true)]     // ADD with carry
    [InlineData(1, 7, 3, 4, true)]     // SUB, no borrow
    [InlineData(1, 3, 7, 12, false)]   // SUB, borrow
    [InlineData(2, 12, 10, 8, false)]  // AND
    [InlineData(3, 12, 10, 14, false)] // OR
    [InlineData(4, 12, 10, 6, false)]  // XOR
    [InlineData(5, 5, 0, 10, false)]   // NOT A
    [InlineData(6, 9, 0, 2, true)]     // SHL
    [InlineData(7, 9, 0, 4, true)]     // SHR
    public void AluOperations(int op, int a, int bv, int result, bool carry)
    {
        var b = new Bench();
        var alu = b.Add(new Alu4());
        var s = b.Switches(11);
        for (int i = 0; i < 11; i++) b.Wire(s[i].Outputs[0], alu.Inputs[i]);
        b.SetBits(s, a | (bv << 4) | (op << 8));
        b.Settle();
        Assert.Equal(result, Bench.Read(alu.Outputs.Take(4)));
        Assert.Equal(carry, alu.Outputs[4].Value);
        Assert.Equal(result == 0, alu.Outputs[5].Value);
        Assert.Equal((result & 8) != 0, alu.Outputs[6].Value);
    }

    [Fact]
    public void AluFlagsSignedOverflow()
    {
        var b = new Bench();
        var alu = b.Add(new Alu4());
        var s = b.Switches(11);
        for (int i = 0; i < 11; i++) b.Wire(s[i].Outputs[0], alu.Inputs[i]);
        b.SetBits(s, 7 | (1 << 4)); // 7 + 1 overflows signed 4-bit
        b.Settle();
        Assert.True(alu.Outputs[7].Value);
    }

    [Fact]
    public void RoutingChips()
    {
        var b = new Bench();
        var mux = b.Add(new Mux4());
        var dec = b.Add(new Decoder3To8());
        var enc = b.Add(new PriorityEncoder8());
        var sm = b.Switches(6);
        var sd = b.Switches(4);
        var se = b.Switches(8);
        for (int i = 0; i < 6; i++) b.Wire(sm[i].Outputs[0], mux.Inputs[i]);
        for (int i = 0; i < 4; i++) b.Wire(sd[i].Outputs[0], dec.Inputs[i]);
        for (int i = 0; i < 8; i++) b.Wire(se[i].Outputs[0], enc.Inputs[i]);

        b.SetBits(sm, 0b10_0100); // select input 2, which is high
        b.SetBits(sd, 0b1_101);   // EN, address 5
        b.SetBits(se, 0b0010_0110);
        b.Settle();
        Assert.True(mux.Outputs[0].Value);
        Assert.Equal(1 << 5, Bench.Read(dec.Outputs));
        Assert.Equal(5, Bench.Read(enc.Outputs.Take(3)));
        Assert.True(enc.Outputs[3].Value);
    }

    [Fact]
    public void DFlipFlopCapturesOnlyOnRisingEdge()
    {
        var b = new Bench();
        var (d, clk) = (b.Switch(), b.Switch());
        var ff = b.Add(new DFlipFlop());
        b.Wire(d.Outputs[0], ff.Inputs[0]);
        b.Wire(clk.Outputs[0], ff.Inputs[1]);
        b.Settle();

        b.Set(d, true);
        b.Settle();
        Assert.False(ff.Outputs[0].Value);

        b.Set(clk, true);
        b.Settle();
        Assert.True(ff.Outputs[0].Value);
        Assert.False(ff.Outputs[1].Value);

        b.Set(d, false);
        b.Settle();
        Assert.True(ff.Outputs[0].Value);

        b.Set(clk, false);
        b.Settle();
        Assert.True(ff.Outputs[0].Value);
    }

    [Fact]
    public void CounterCountsClockPulsesAndCarries()
    {
        var b = new Bench();
        var clock = b.Add(new ClockSource());
        var en = b.Add(new Constant());
        var counter = b.Add(new Counter4());
        b.Wire(en.Outputs[0], counter.Inputs[5]);
        b.Wire(clock.Outputs[0], counter.Inputs[6]);
        b.Settle();

        for (int i = 1; i <= 15; i++)
        {
            b.Sim.StepClock();
            Assert.Equal(i, Bench.Read(counter.Outputs.Take(4)));
        }
        Assert.True(counter.Outputs[4].Value);
        b.Sim.StepClock();
        Assert.Equal(0, Bench.Read(counter.Outputs.Take(4)));
    }

    [Fact]
    public void ClockRunsAtConfiguredFrequency()
    {
        var b = new Bench();
        var clock = b.Add(new ClockSource { Frequency = 10 });
        var en = b.Add(new Constant());
        var counter = b.Add(new Counter4());
        b.Wire(en.Outputs[0], counter.Inputs[5]);
        b.Wire(clock.Outputs[0], counter.Inputs[6]);
        b.Settle();

        for (int frame = 0; frame < 60; frame++) b.Sim.Run(1.0 / 60); // one second
        Assert.Equal(10, Bench.Read(counter.Outputs.Take(4)));
    }

    [Fact]
    public void SrLatchFromNorGatesHoldsState()
    {
        var b = new Bench();
        var (s, r) = (b.Switch(), b.Switch());
        var top = b.Add(new Gate(GateKind.Nor));
        var bottom = b.Add(new Gate(GateKind.Nor));
        b.Wire(r.Outputs[0], top.Inputs[0]);
        b.Wire(bottom.Outputs[0], top.Inputs[1]);
        b.Wire(s.Outputs[0], bottom.Inputs[1]);
        b.Wire(top.Outputs[0], bottom.Inputs[0]);
        var q = top.Outputs[0];

        b.Set(s, true);
        b.Settle();
        b.Set(s, false);
        b.Settle();
        Assert.True(q.Value);

        b.Set(r, true);
        b.Settle();
        b.Set(r, false);
        b.Settle();
        Assert.False(q.Value);
    }

    [Fact]
    public void SymmetricLatchPowerUpResolves()
    {
        var b = new Bench();
        var top = b.Add(new Gate(GateKind.Nor));
        var bottom = b.Add(new Gate(GateKind.Nor));
        b.Wire(bottom.Outputs[0], top.Inputs[1]);
        b.Wire(top.Outputs[0], bottom.Inputs[0]);
        b.Settle();
        Assert.NotEqual(top.Outputs[0].Value, bottom.Outputs[0].Value);
    }

    [Fact]
    public void RingOscillatorIsReportedUnstable()
    {
        var b = new Bench();
        var not = b.Add(new Gate(GateKind.Not));
        b.Wire(not.Outputs[0], not.Inputs[0]);
        Assert.False(b.Sim.Propagate());
        Assert.True(b.Sim.IsUnstable);
        Assert.True(b.Circuit.HasPendingChanges);
    }

    [Fact]
    public void RamWritesOnEdgeAndReadsAsynchronously()
    {
        var b = new Bench();
        var ram = b.Add(new Ram16x4());
        var s = b.Switches(10); // A0-3, D0-3, WE, CLK
        for (int i = 0; i < 10; i++) b.Wire(s[i].Outputs[0], ram.Inputs[i]);
        b.SetBits(s, 3 | (9 << 4) | (1 << 8));
        b.Settle();
        Assert.Equal(0, Bench.Read(ram.Outputs));
        b.Set(s[9], true);
        b.Settle();
        Assert.Equal(9, Bench.Read(ram.Outputs));
        b.SetBits(s, 4); // other address, WE off, CLK low
        b.Settle();
        Assert.Equal(0, Bench.Read(ram.Outputs));
        b.SetBits(s, 3);
        b.Settle();
        Assert.Equal(9, Bench.Read(ram.Outputs));
    }

    [Fact]
    public void ResetClearsMemoryWithoutFakingEdges()
    {
        var b = new Bench();
        var (d, clk) = (b.Switch(), b.Switch());
        var reg = b.Add(new Register4());
        var ld = b.Add(new Constant());
        b.Wire(d.Outputs[0], reg.Inputs[0]);
        b.Wire(ld.Outputs[0], reg.Inputs[4]);
        b.Wire(clk.Outputs[0], reg.Inputs[5]);
        b.Set(d, true);
        b.Set(clk, true);
        b.Settle();
        Assert.Equal(1, reg.Value);

        b.Sim.Reset();
        Assert.Equal(0, reg.Value); // clock still high: no new edge after reset
    }
}
