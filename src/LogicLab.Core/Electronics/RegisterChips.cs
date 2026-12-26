using LogicLab.Core.Model;

namespace LogicLab.Core.Electronics;

// The chips Ben Eater's 8-bit computer adds to the gates and the counter: JK flip-flops, a 4-bit adder, registers, and
// the bus transceiver that lets several of them take turns on the same eight wires.

/// <summary>
/// 7476: two JK flip-flops. On a falling clock edge J sets Q, K clears it, both together flip it, and neither leaves it
/// alone. PRE̅ (low) sets Q and CLR̅ (low) clears it at once; both low makes Q and Q̅ both high. The supply pins are not in
/// the corners: VCC is pin 5 and GND pin 13.
/// </summary>
public sealed class Ic7476() : LogicIc("IC7476", "76",
[
    Input("1CLK", "Flip-flop 1 clock (falling edge)", 1), Input(Bar("1PRE"), "Flip-flop 1 preset (active low)", 1),
    Input(Bar("1CLR"), "Flip-flop 1 clear (active low)", 1), Input("1J", "Flip-flop 1 J (set)", 1), Vcc,
    Input("2CLK", "Flip-flop 2 clock (falling edge)", 2), Input(Bar("2PRE"), "Flip-flop 2 preset (active low)", 2),
    Input(Bar("2CLR"), "Flip-flop 2 clear (active low)", 2),
    Input("2J", "Flip-flop 2 J (set)", 2), Output(Bar("2Q"), "Flip-flop 2 Q inverted", 2), Output("2Q", "Flip-flop 2 Q", 2),
    Input("2K", "Flip-flop 2 K (clear)", 2), Gnd,
    Output(Bar("1Q"), "Flip-flop 1 Q inverted", 1), Output("1Q", "Flip-flop 1 Q", 1), Input("1K", "Flip-flop 1 K (clear)", 1),
])
{
    private bool q1, q2;

    public bool Q1 => q1;
    public bool Q2 => q2;

    protected override void PowerOn() => q1 = q2 = false;

    protected override void Evaluate()
    {
        q1 = FlipFlop(q1, clock: 1, preset: 2, clear: 3, j: 4, k: 16, q: 15, notQ: 14);
        q2 = FlipFlop(q2, clock: 6, preset: 7, clear: 8, j: 9, k: 12, q: 11, notQ: 10);
    }

    private bool FlipFlop(bool state, int clock, int preset, int clear, int j, int k, int q, int notQ)
    {
        bool presetting = !In(preset), clearing = !In(clear);
        if (presetting && clearing)
        {
            Out(q, true);
            Out(notQ, true);
            return state;
        }
        if (presetting) state = true;
        else if (clearing) state = false;
        else if (Falling(clock)) state = state ? !In(k) : In(j);
        Out(q, state);
        Out(notQ, !state);
        return state;
    }

    protected override void SaveChipState(IDictionary<string, string> state) => state["q"] = FormatState((q1 ? 1 : 0) | (q2 ? 2 : 0));

    protected override void LoadChipState(IReadOnlyDictionary<string, string> state)
    {
        int q = ParseState(state, "q");
        q1 = (q & 1) != 0;
        q2 = (q & 2) != 0;
    }
}

/// <summary>
/// 74283: 4-bit adder. S = A + B + C0, with C4 the carry out, so two of them chained C4 to C0 add bytes. Its bits are
/// numbered from 1, as in the datasheet: A1 is bit 0.
/// </summary>
public sealed class Ic74283() : LogicIc("IC74283", "283",
[
    Output("S2", "Sum bit 1"), Input("B2", "B bit 1"), Input("A2", "A bit 1"), Output("S1", "Sum bit 0"),
    Input("A1", "A bit 0"), Input("B1", "B bit 0"), Input("C0", "Carry in"), Gnd,
    Output("C4", "Carry out"), Output("S4", "Sum bit 3"), Input("B4", "B bit 3"), Input("A4", "A bit 3"),
    Output("S3", "Sum bit 2"), Input("A3", "A bit 2"), Input("B3", "B bit 2"), Vcc,
])
{
    /// <summary>The pins of A, B and the sum, bit 0 first.</summary>
    public static readonly int[] A = [5, 3, 14, 12], B = [6, 2, 15, 11], Sum = [4, 1, 13, 10];

    protected override void Evaluate()
    {
        int sum = Read(A) + Read(B) + (In(7) ? 1 : 0);
        Write(sum, Sum);
        Out(9, sum > 15);
    }
}

/// <summary>
/// 74173: 4-bit register that can share a bus. On a rising clock edge it takes 1D-4D while G̅1 and G̅2 are both low,
/// and otherwise keeps what it has. Its outputs are on while M and N are both low, and let go otherwise. CLR (high, for
/// once) clears it at once.
/// </summary>
public sealed class Ic74173() : LogicIc("IC74173", "173",
[
    Input("M", "Output control (low: on)"), Input("N", "Output control (low: on)"),
    Output("1Q", "Output bit 0"), Output("2Q", "Output bit 1"), Output("3Q", "Output bit 2"), Output("4Q", "Output bit 3"),
    Input("CLK", "Clock (rising edge)"), Gnd,
    Input(Bar("G1"), "Load enable (active low)"), Input(Bar("G2"), "Load enable (active low)"),
    Input("4D", "Data bit 3"), Input("3D", "Data bit 2"), Input("2D", "Data bit 1"), Input("1D", "Data bit 0"),
    Input("CLR", "Clear (active high)"), Vcc,
])
{
    /// <summary>The pins of the data inputs and the outputs, bit 0 first.</summary>
    public static readonly int[] D = [14, 13, 12, 11], Q = [3, 4, 5, 6];

    private int value;

    /// <summary>The value held, 0-15.</summary>
    public int Value => value;

    protected override void PowerOn() => value = 0;

    protected override void Evaluate()
    {
        if (In(15)) value = 0;
        else if (Rising(7) && !In(9) && !In(10)) value = Read(D);
        if (In(1) || In(2)) Release(Q);
        else Write(value, Q);
    }

    protected override void SaveChipState(IDictionary<string, string> state) => state["value"] = FormatState(value);

    protected override void LoadChipState(IReadOnlyDictionary<string, string> state) => value = ParseState(state, "value") & 15;
}

/// <summary>
/// 74273: 8-bit register. Every rising clock edge it takes 1D-8D, and its outputs always show what it holds. CLR̅ (low)
/// clears it at once.
/// </summary>
public sealed class Ic74273() : LogicIc("IC74273", "273",
[
    Input(Bar("CLR"), "Clear (active low)"),
    Output("1Q", "Output bit 0"), Input("1D", "Data bit 0"), Input("2D", "Data bit 1"), Output("2Q", "Output bit 1"),
    Output("3Q", "Output bit 2"), Input("3D", "Data bit 2"), Input("4D", "Data bit 3"), Output("4Q", "Output bit 3"), Gnd,
    Input("CLK", "Clock (rising edge)"),
    Output("5Q", "Output bit 4"), Input("5D", "Data bit 4"), Input("6D", "Data bit 5"), Output("6Q", "Output bit 5"),
    Output("7Q", "Output bit 6"), Input("7D", "Data bit 6"), Input("8D", "Data bit 7"), Output("8Q", "Output bit 7"), Vcc,
])
{
    /// <summary>The pins of the data inputs and the outputs, bit 0 first.</summary>
    public static readonly int[] D = [3, 4, 7, 8, 13, 14, 17, 18], Q = [2, 5, 6, 9, 12, 15, 16, 19];

    private int value;

    /// <summary>The value held, 0-255.</summary>
    public int Value => value;

    protected override void PowerOn() => value = 0;

    protected override void Evaluate()
    {
        if (!In(1)) value = 0;
        else if (Rising(11)) value = Read(D);
        Write(value, Q);
    }

    protected override void SaveChipState(IDictionary<string, string> state) => state["value"] = FormatState(value);

    protected override void LoadChipState(IReadOnlyDictionary<string, string> state) => value = ParseState(state, "value") & 0xFF;
}

/// <summary>
/// 74245: 8-bit bus transceiver, the gate between a chip and a shared bus. While OE̅ is low it copies A1-A8 to B1-B8
/// (DIR high) or B to A (DIR low); while OE̅ is high it lets go of both sides, so others can use the bus.
/// </summary>
public sealed class Ic74245() : LogicIc("IC74245", "245",
[
    Input("DIR", "A to B"),
    .. Enumerable.Range(1, 8).Select(n => Both($"A{n}", $"A bit {n - 1}")), Gnd,
    .. Enumerable.Range(1, 8).Reverse().Select(n => Both($"B{n}", $"B bit {n - 1}")),
    Input(Bar("OE"), "Output enable (active low)"), Vcc,
])
{
    /// <summary>The pins of the two sides, bit 0 first.</summary>
    public static readonly int[] A = [2, 3, 4, 5, 6, 7, 8, 9], B = [18, 17, 16, 15, 14, 13, 12, 11];

    protected override void Evaluate()
    {
        var (from, to) = In(1) ? (A, B) : (B, A);
        Release(from);
        if (In(19)) Release(to);
        else Write(Read(from), to);
    }
}
