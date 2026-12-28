namespace LogicLab.Core.Electronics;

// ---- Chips that choose --------------------------------------------------------------------------

/// <summary>
/// 74157: four 2-to-1 multiplexers with one select, so it picks one of two 4-bit numbers. Select low passes the A
/// inputs, high the B inputs. While G̅ is high all outputs are low.
/// </summary>
public sealed class Ic74157() : LogicIc("IC74157", "157",
[
    Input("SEL", "Select (low: A, high: B)"),
    Input("1A", "Mux 1 input A", 1), Input("1B", "Mux 1 input B", 1), Output("1Y", "Mux 1 output", 1),
    Input("2A", "Mux 2 input A", 2), Input("2B", "Mux 2 input B", 2), Output("2Y", "Mux 2 output", 2), Gnd,
    Output("3Y", "Mux 3 output", 3), Input("3B", "Mux 3 input B", 3), Input("3A", "Mux 3 input A", 3),
    Output("4Y", "Mux 4 output", 4), Input("4B", "Mux 4 input B", 4), Input("4A", "Mux 4 input A", 4),
    Input(Bar("G"), "Enable (active low)"), Vcc,
])
{
    /// <summary>The pins of the two numbers and the one chosen, bit 0 first.</summary>
    public static readonly int[] A = [2, 5, 11, 14], B = [3, 6, 10, 13], Chosen = [4, 7, 9, 12];

    protected override void Evaluate() => Write(In(15) ? 0 : Read(In(1) ? B : A), Chosen);
}

/// <summary>
/// 74139: two 2-to-4 decoders. The output whose number is on A (worth 1) and B (worth 2) goes low, and the other three
/// stay high. While G̅ is high all four are high.
/// </summary>
public sealed class Ic74139() : LogicIc("IC74139", "139",
[
    Input(Bar("1G"), "Decoder 1 enable (active low)", 1), Input("1A", "Decoder 1 number, bit 0", 1), Input("1B", "Decoder 1 number, bit 1", 1),
    Output(Bar("1Y0"), "Decoder 1 output 0 (low when chosen)", 1), Output(Bar("1Y1"), "Decoder 1 output 1 (low when chosen)", 1),
    Output(Bar("1Y2"), "Decoder 1 output 2 (low when chosen)", 1), Output(Bar("1Y3"), "Decoder 1 output 3 (low when chosen)", 1), Gnd,
    Output(Bar("2Y3"), "Decoder 2 output 3 (low when chosen)", 2), Output(Bar("2Y2"), "Decoder 2 output 2 (low when chosen)", 2),
    Output(Bar("2Y1"), "Decoder 2 output 1 (low when chosen)", 2), Output(Bar("2Y0"), "Decoder 2 output 0 (low when chosen)", 2),
    Input("2B", "Decoder 2 number, bit 1", 2), Input("2A", "Decoder 2 number, bit 0", 2), Input(Bar("2G"), "Decoder 2 enable (active low)", 2), Vcc,
])
{
    /// <summary>The outputs of the two decoders, output 0 first.</summary>
    public static readonly int[] Y1 = [4, 5, 6, 7], Y2 = [12, 11, 10, 9];

    protected override void Evaluate()
    {
        Write(In(1) ? 15 : 15 & ~(1 << Read(2, 3)), Y1);
        Write(In(15) ? 15 : 15 & ~(1 << Read(14, 13)), Y2);
    }
}
