namespace LogicLab.Core.Components;

public sealed class HalfAdder() : Chip("HALF_ADDER", "HALF ADD", ["A", "B"], ["S", "C"])
{
    public override void Evaluate()
    {
        Out(0, In(0) ^ In(1));
        Out(1, In(0) & In(1));
    }
}

public sealed class FullAdder() : Chip("FULL_ADDER", "FULL ADD", ["A", "B", "Cin"], ["S", "Cout"])
{
    public override void Evaluate()
    {
        int sum = (In(0) ? 1 : 0) + (In(1) ? 1 : 0) + (In(2) ? 1 : 0);
        Out(0, (sum & 1) != 0);
        Out(1, sum >= 2);
    }
}

/// <summary>4-bit ripple-carry adder (like the 74283).</summary>
public sealed class Adder4() : Chip("ADDER4", "4-BIT ADDER", Concat(Bus("A", 4), Bus("B", 4), ["Cin"]), [.. Bus("S", 4), "Cout"])
{
    public override void Evaluate()
    {
        int sum = InBits(0, 4) + InBits(4, 4) + (In(8) ? 1 : 0);
        OutBits(0, 4, sum);
        Out(4, sum > 15);
    }
}

/// <summary>4-bit adder/subtractor. SUB=1 computes A - B as A + ~B + 1; V flags signed overflow.</summary>
public sealed class AddSub4() : Chip("ADDSUB4", "ADD / SUB", Concat(Bus("A", 4), Bus("B", 4), ["SUB"]), [.. Bus("S", 4), "Cout", "V"])
{
    public override void Evaluate()
    {
        int a = InBits(0, 4), b = InBits(4, 4);
        bool sub = In(8);
        int operand = sub ? (~b & 0xF) : b;
        int sum = a + operand + (sub ? 1 : 0);
        int result = sum & 0xF;
        OutBits(0, 4, result);
        Out(4, sum > 15);
        Out(5, Alu4.SignedOverflow(a, operand, result));
    }
}

/// <summary>4-bit magnitude comparator (like the 7485).</summary>
public sealed class Comparator4() : Chip("COMPARATOR4", "COMPARE", Concat(Bus("A", 4), Bus("B", 4)), ["A>B", "A=B", "A<B"])
{
    public override void Evaluate()
    {
        int a = InBits(0, 4), b = InBits(4, 4);
        Out(0, a > b);
        Out(1, a == b);
        Out(2, a < b);
    }
}

/// <summary>4 x 4 bit unsigned multiplier with 8-bit product.</summary>
public sealed class Multiplier4() : Chip("MULTIPLIER4", "MULTIPLY", Concat(Bus("A", 4), Bus("B", 4)), Bus("P", 8))
{
    public override void Evaluate() => OutBits(0, 8, InBits(0, 4) * InBits(4, 4));
}

/// <summary>
/// 4-bit ALU. OP (3 bits) selects: 0 ADD, 1 SUB, 2 AND, 3 OR, 4 XOR, 5 NOT A, 6 SHL A, 7 SHR A.
/// Flags: C carry/shifted-out bit, Z zero, N sign (F3), V signed overflow (ADD/SUB only).
/// </summary>
public sealed class Alu4() : Chip("ALU4", "ALU", Concat(Bus("A", 4), Bus("B", 4), Bus("OP", 3)), [.. Bus("F", 4), "C", "Z", "N", "V"])
{
    public static readonly string[] OperationNames = ["ADD", "SUB", "AND", "OR", "XOR", "NOT A", "SHL A", "SHR A"];

    public int Operation => InBits(8, 3);

    protected override double ExtraWidth => 60;

    public override void Evaluate()
    {
        int a = InBits(0, 4), b = InBits(4, 4);
        int result;
        bool carry = false, overflow = false;
        switch (Operation)
        {
            case 0:
                result = a + b;
                carry = result > 15;
                overflow = SignedOverflow(a, b, result & 0xF);
                break;
            case 1:
                int nb = ~b & 0xF;
                result = a + nb + 1;
                carry = result > 15; // 1 = no borrow, as in real hardware
                overflow = SignedOverflow(a, nb, result & 0xF);
                break;
            case 2: result = a & b; break;
            case 3: result = a | b; break;
            case 4: result = a ^ b; break;
            case 5: result = ~a; break;
            case 6:
                result = a << 1;
                carry = (a & 0x8) != 0;
                break;
            default:
                result = a >> 1;
                carry = (a & 0x1) != 0;
                break;
        }
        result &= 0xF;
        OutBits(0, 4, result);
        Out(4, carry);
        Out(5, result == 0);
        Out(6, (result & 0x8) != 0);
        Out(7, overflow);
    }

    /// <summary>Two's complement overflow: operands share a sign that differs from the result's.</summary>
    public static bool SignedOverflow(int a, int b, int result) =>
        ((a ^ result) & (b ^ result) & 0x8) != 0;
}
