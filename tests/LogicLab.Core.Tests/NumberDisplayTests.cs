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
}
