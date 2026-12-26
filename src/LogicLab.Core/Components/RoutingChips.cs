namespace LogicLab.Core.Components;

public sealed class Mux2() : Chip("MUX2", "MUX 2:1", ["I0", "I1", "S"], ["Y"])
{
    public override void Evaluate() => Out(0, In(2) ? In(1) : In(0));
}

public sealed class Mux4() : Chip("MUX4", "MUX 4:1", ["I0", "I1", "I2", "I3", "S0", "S1"], ["Y"])
{
    public override void Evaluate() => Out(0, In(InBits(4, 2)));
}

public sealed class Mux8() : Chip("MUX8", "MUX 8:1", Concat(Bus("I", 8), Bus("S", 3)), ["Y"])
{
    public override void Evaluate() => Out(0, In(InBits(8, 3)));
}

/// <summary>Selects between two 4-bit buses (like the 74157). S=0 passes A, S=1 passes B.</summary>
public sealed class BusMux2() : Chip("BUSMUX4", "4-BIT MUX 2:1", Concat(Bus("A", 4), Bus("B", 4), ["S"]), Bus("Y", 4))
{
    public override void Evaluate() => OutBits(0, 4, In(8) ? InBits(4, 4) : InBits(0, 4));
}

public sealed class Demux4() : Chip("DEMUX4", "DEMUX 1:4", ["D", "S0", "S1"], Bus("Y", 4))
{
    public override void Evaluate() => OutBits(0, 4, In(0) ? 1 << InBits(1, 2) : 0);
}

public sealed class Decoder2To4() : Chip("DECODER2", "DECODER 2:4", ["A0", "A1", "EN"], Bus("Y", 4))
{
    public override void Evaluate() => OutBits(0, 4, In(2) ? 1 << InBits(0, 2) : 0);
}

public sealed class Decoder3To8() : Chip("DECODER3", "DECODER 3:8", ["A0", "A1", "A2", "EN"], Bus("Y", 8))
{
    public override void Evaluate() => OutBits(0, 8, In(3) ? 1 << InBits(0, 3) : 0);
}

/// <summary>8-to-3 priority encoder: A = index of the highest active input, V = any input active.</summary>
public sealed class PriorityEncoder8() : Chip("ENCODER8", "PRIORITY ENC", Bus("I", 8), ["A0", "A1", "A2", "V"])
{
    public override void Evaluate()
    {
        int value = InBits(0, 8);
        int index = value == 0 ? 0 : 31 - int.LeadingZeroCount(value);
        OutBits(0, 3, index);
        Out(3, value != 0);
    }
}

/// <summary>Hex to seven-segment decoder: drives a raw 7-segment display (outputs a-g).</summary>
public sealed class SevenSegmentDecoder() : Chip("DECODER_7SEG", "HEX > 7SEG", Bus("D", 4), ["a", "b", "c", "d", "e", "f", "g"])
{
    public override void Evaluate() => OutBits(0, 7, SevenSegmentDisplay.DigitPatterns[InBits(0, 4)]);
}
