using LogicLab.Core.Components;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;

namespace LogicLab.Core.Tests;

public class NumberDisplayTests
{
    [Theory]
    [InlineData(13, 4, NumberDisplay.Decimal, false, "13")]
    [InlineData(5, 4, NumberDisplay.Decimal, false, " 5")]   // right-aligned, no leading zeros
    [InlineData(13, 4, NumberDisplay.Decimal, true, "-3")]   // 1101 in two's complement
    [InlineData(7, 4, NumberDisplay.Decimal, true, " 7")]
    [InlineData(128, 8, NumberDisplay.Decimal, true, "-128")]
    [InlineData(255, 8, NumberDisplay.Decimal, false, "255")]
    [InlineData(10, 8, NumberDisplay.Hexadecimal, false, "0A")] // hex and binary keep leading zeros
    [InlineData(5, 4, NumberDisplay.Binary, false, "0101")]
    [InlineData(17, 5, NumberDisplay.Decimal, false, "17")]
    [InlineData(17, 5, NumberDisplay.Hexadecimal, false, "11")]
    public void FormatsLikeACalculator(int raw, int bits, string numberBase, bool signed, string expected) =>
        Assert.Equal(expected, NumberDisplay.Format(raw, bits, numberBase, signed));

    [Fact]
    public void ReadsItsInputsAsABinaryNumber()
    {
        var bench = new Bench();
        var display = bench.Add(new NumberDisplay());
        display.SetProperty("Bits", "6");
        var switches = bench.Switches(6);
        for (int i = 0; i < 6; i++) bench.Wire(switches[i].Outputs[0], display.Inputs[i]);

        bench.SetBits(switches, 42);
        bench.Settle();
        Assert.Equal("42", display.Text.Trim());

        display.SetProperty("Base", NumberDisplay.Binary);
        Assert.Equal("101010", display.Text);
        display.SetProperty("Base", NumberDisplay.Hexadecimal);
        Assert.Equal("2A", display.Text);
    }

    [Fact]
    public void SignedOnlyAppliesToDecimalAndResizes()
    {
        var display = new NumberDisplay();
        double unsignedWidth = display.Width;
        display.SetProperty("Signed", "Yes");
        Assert.True(display.Signed);
        Assert.Contains(display.GetProperties(), p => p.Name == "Signed");

        display.SetProperty("Base", NumberDisplay.Binary);
        Assert.False(display.Signed);
        Assert.DoesNotContain(display.GetProperties(), p => p.Name == "Signed");
        Assert.True(display.Width > unsignedWidth); // 4 binary digits need more room than "15"
    }

    [Fact]
    public void BitsPropertyRebuildsInputsAndSurvivesSaveLoad()
    {
        var circuit = new Circuit();
        var display = circuit.Add(new NumberDisplay());
        circuit.SetProperty(display, "Bits", "8");
        circuit.SetProperty(display, "Signed", "Yes");
        Assert.Equal(8, display.Inputs.Count);

        var loaded = CircuitSerializer.Load(CircuitSerializer.FromJson(CircuitSerializer.ToJson(CircuitSerializer.ToDocument(circuit))));
        var copy = Assert.IsType<NumberDisplay>(Assert.Single(loaded.Circuit.Components));
        Assert.Equal(8, copy.Bits);
        Assert.True(copy.Signed);
        Assert.Equal(4, copy.DigitCount); // "-128"
    }

    [Fact]
    public void InputsAreOnTheLeftUnlessToldOtherwise()
    {
        var display = new NumberDisplay();
        Assert.Equal(PinSide.Left, display.InputSide);
        Assert.Equal((120.0, 110.0), (display.Width, display.Height));
        Assert.Equal([(0.0, 30.0), (0, 50), (0, 70), (0, 90)], display.Inputs.Select(p => (p.LocalX, p.LocalY)));
    }

    [Theory]
    [InlineData(PinSide.Left)]
    [InlineData(PinSide.Top)]
    [InlineData(PinSide.Right)]
    [InlineData(PinSide.Bottom)]
    public void InputsCanBeOnAnySide(PinSide side)
    {
        foreach (string numberBase in NumberDisplay.Bases)
            for (int bits = 1; bits <= NumberDisplay.MaxBits; bits++)
            {
                var display = new NumberDisplay();
                // In another order each time: the number of digits must not depend on it, nor where the pins are.
                display.SetProperty("InputSide", side.ToString());
                display.SetProperty("Bits", bits.ToString());
                display.SetProperty("Base", numberBase);

                Assert.Equal(bits, display.Inputs.Count);
                var body = new Rect2(0, 0, display.Width, display.Height);
                foreach (var pin in display.Inputs)
                {
                    Assert.Equal(side, pin.Side);
                    Assert.True(pin.LocalX % 10 == 0 && pin.LocalY % 10 == 0, "off the grid");
                    double edge = side switch { PinSide.Left => pin.LocalX, PinSide.Top => pin.LocalY, PinSide.Right => body.Right - pin.LocalX, _ => body.Bottom - pin.LocalY };
                    Assert.Equal(0, edge);
                    Assert.True(body.Contains(new Point2(pin.LocalX, pin.LocalY)));
                }
                // Bit 0 at the top, or on the right like the last digit of a number.
                if (side is PinSide.Left or PinSide.Right) Assert.Equal(display.Inputs.OrderBy(p => p.LocalY), display.Inputs);
                else Assert.Equal(display.Inputs.OrderByDescending(p => p.LocalX), display.Inputs);
                Assert.Equal(20 * (bits - 1), Math.Abs(display.Inputs[0].LocalX - display.Inputs[^1].LocalX) + Math.Abs(display.Inputs[0].LocalY - display.Inputs[^1].LocalY));

                double digits = display.DigitCount * (display.DigitWidth + NumberDisplay.DigitGap) - NumberDisplay.DigitGap;
                var (from, panel) = (display.DigitOrigin, display.Panel);
                Assert.True(from.X >= panel.X + 10 && from.X + digits <= panel.Right - 10 && from.Y >= panel.Y + 10 && from.Y + display.DigitHeight <= panel.Bottom - 10, "digits outside the panel");
            }
    }

    [Fact]
    public void MovingTheInputsKeepsTheWiresAndSurvivesSaveLoad()
    {
        var bench = new Bench();
        var display = bench.Add(new NumberDisplay());
        var switches = bench.Switches(4);
        for (int i = 0; i < 4; i++) bench.Wire(switches[i].Outputs[0], display.Inputs[i]);
        bench.SetBits(switches, 13);
        foreach (string side in new[] { "Top", "Right", "Bottom", "Left", "Bottom", "nowhere" })
        {
            bench.Circuit.SetProperty(display, "InputSide", side);
            bench.Settle();
            Assert.Equal("13", display.Text);
            for (int i = 0; i < 4; i++) Assert.Same(switches[i], display.Inputs[i].Wires.Single().From.Owner);
        }

        var loaded = CircuitSerializer.Load(CircuitSerializer.FromJson(CircuitSerializer.ToJson(CircuitSerializer.ToDocument(bench.Circuit)))).Circuit;
        var copy = loaded.Components.OfType<NumberDisplay>().Single();
        Assert.Equal((PinSide.Bottom, display.Width, display.Height), (copy.InputSide, copy.Width, copy.Height));
        Assert.Equal(display.Inputs.Select(p => (p.LocalX, p.LocalY)), copy.Inputs.Select(p => (p.LocalX, p.LocalY)));

        copy.Rotation = 1; // turned clockwise, the bottom is on the left
        Assert.All(copy.Inputs, p => Assert.Equal(PinSide.Left, p.WorldSide));
    }

    /// <summary>
    /// A file saved when there was still a separate Hex Display: one shows the switches, one what a chip remembers, and
    /// there is one inside that chip.
    /// </summary>
    [Fact]
    public void HexDisplaysInOldFilesBecomeNumberDisplays()
    {
        string old = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Files", "hex-displays.logic"));
        Assert.Contains("HEX_DISPLAY", old);

        var loaded = CircuitSerializer.Load(CircuitSerializer.FromJson(old));
        Assert.Empty(loaded.Warnings);
        var c = loaded.Circuit;
        NumberDisplay Display(string label) => c.Components.OfType<NumberDisplay>().Single(d => d.Label == label);
        NumberDisplay now = Display("Now"), kept = Display("Kept");

        Assert.Equal((NumberDisplay.Hexadecimal, 4, "Cyan", 460.0, 200.0), (now.Base, now.Bits, now.Color, now.X, now.Y));
        Assert.Equal("Red", kept.Color);
        Assert.All(now.Inputs.Concat(kept.Inputs), pin => Assert.True(pin.IsConnected));

        var sim = new LogicLab.Core.Simulation.Simulator(c);
        sim.Settle();
        Assert.Equal(("5", "B"), (now.Text, kept.Text)); // the chip still remembers 11

        // Saved again it is a present-day file, and the chip in it is the same version as when the old file is read again.
        string saved = CircuitSerializer.ToJson(CircuitSerializer.ToDocument(c));
        Assert.DoesNotContain("HEX_DISPLAY", saved);
        var again = CircuitSerializer.Load(CircuitSerializer.FromJson(saved)).Circuit;
        Assert.True(again.Chips.HasSame(c.Chips.All.Single().Id, c.Chips));
        var inside = c.Chips.All.Single().ToCircuit(c.Chips);
        Assert.Equal(c.Chips.All.Single().Fingerprint, ChipDefinition.FromCircuit(inside, inside.Chip!).Fingerprint);
    }
}
