using System.Globalization;
using LogicLab.Core.Model;

namespace LogicLab.Core.Components;

/// <summary>Single-bit memory element with Q / ~Q outputs.</summary>
public abstract class BitStorageChip(string typeId, string title, IReadOnlyList<string> inputNames)
    : SequentialChip(typeId, title, inputNames, ["Q", "~Q"])
{
    public bool Q { get; protected set; }

    protected void Emit()
    {
        Out(0, Q);
        Out(1, !Q);
    }

    protected override void ResetState() => Q = false;
    protected override void SaveMemory(IDictionary<string, string> state) => state["q"] = Flag(Q);
    protected override void LoadMemory(IReadOnlyDictionary<string, string> state) => Q = ReadFlag(state, "q");
}

/// <summary>Set/reset latch. S and R both high is the forbidden state: both outputs go low, like a NOR latch.</summary>
public sealed class SrLatch() : BitStorageChip("SR_LATCH", "SR LATCH", ["S", "R"])
{
    public override void Evaluate()
    {
        bool s = In(0), r = In(1);
        if (s && r)
        {
            Out(0, false);
            Out(1, false);
            return;
        }
        if (s) Q = true;
        else if (r) Q = false;
        Emit();
    }
}

/// <summary>Transparent latch: Q follows D while EN is high.</summary>
public sealed class DLatch() : BitStorageChip("D_LATCH", "D LATCH", ["D", "EN"])
{
    public override void Evaluate()
    {
        if (In(1)) Q = In(0);
        Emit();
    }
}

/// <summary>Rising-edge D flip-flop with asynchronous clear.</summary>
public sealed class DFlipFlop() : BitStorageChip("D_FF", "D FLIP-FLOP", ["D", "CLK", "CLR"])
{
    public override void Evaluate()
    {
        bool edge = RisingEdge();
        if (In(2)) Q = false;
        else if (edge) Q = In(0);
        Emit();
    }
}

public sealed class JkFlipFlop() : BitStorageChip("JK_FF", "JK FLIP-FLOP", ["J", "K", "CLK", "CLR"])
{
    public override void Evaluate()
    {
        bool edge = RisingEdge();
        if (In(3)) Q = false;
        else if (edge)
        {
            bool j = In(0), k = In(1);
            if (j && k) Q = !Q;
            else if (j) Q = true;
            else if (k) Q = false;
        }
        Emit();
    }
}

public sealed class TFlipFlop() : BitStorageChip("T_FF", "T FLIP-FLOP", ["T", "CLK", "CLR"])
{
    public override void Evaluate()
    {
        bool edge = RisingEdge();
        if (In(2)) Q = false;
        else if (edge && In(0)) Q = !Q;
        Emit();
    }
}

/// <summary>Multi-bit value held in a sequential chip.</summary>
public abstract class WordStorageChip(string typeId, string title, IReadOnlyList<string> inputNames, IReadOnlyList<string> outputNames)
    : SequentialChip(typeId, title, inputNames, outputNames)
{
    public int Value { get; protected set; }

    protected override double ExtraWidth => 20;

    protected override void ResetState() => Value = 0;
    protected override void SaveMemory(IDictionary<string, string> state) => state["value"] = Value.ToString(CultureInfo.InvariantCulture);

    protected override void LoadMemory(IReadOnlyDictionary<string, string> state) =>
        Value = state.TryGetValue("value", out var v) ? ParseInt(v, 0, 0, 0xFFFF) : 0;
}

/// <summary>4-bit register: loads D on the rising clock edge when LD is high. CLR is asynchronous.</summary>
public sealed class Register4() : WordStorageChip("REGISTER4", "REGISTER", Concat(Bus("D", 4), ["LD", "CLK", "CLR"]), Bus("Q", 4))
{
    public override void Evaluate()
    {
        bool edge = RisingEdge();
        if (In(6)) Value = 0;
        else if (edge && In(4)) Value = InBits(0, 4);
        OutBits(0, 4, Value);
    }
}

/// <summary>
/// 4-bit synchronous counter (like the 74161). On a rising edge: LD loads D, otherwise EN counts up.
/// CO is high while counting is enabled and the count is 15. CLR is asynchronous.
/// </summary>
public sealed class Counter4() : WordStorageChip("COUNTER4", "COUNTER", Concat(Bus("D", 4), ["LD", "EN", "CLK", "CLR"]), [.. Bus("Q", 4), "CO"])
{
    public override void Evaluate()
    {
        bool edge = RisingEdge();
        if (In(7)) Value = 0;
        else if (edge)
        {
            if (In(4)) Value = InBits(0, 4);
            else if (In(5)) Value = (Value + 1) & 0xF;
        }
        OutBits(0, 4, Value);
        Out(4, In(5) && Value == 15);
    }
}

/// <summary>4-bit serial-in parallel-out shift register. On a rising edge with EN: Q0 &lt;- SIN, Qn &lt;- Qn-1.</summary>
public sealed class ShiftRegister4() : WordStorageChip("SHIFT4", "SHIFT REG", ["SIN", "EN", "CLK", "CLR"], Bus("Q", 4))
{
    public override void Evaluate()
    {
        bool edge = RisingEdge();
        if (In(3)) Value = 0;
        else if (edge && In(1)) Value = ((Value << 1) | (In(0) ? 1 : 0)) & 0xF;
        OutBits(0, 4, Value);
    }
}

/// <summary>16 words x 4 bits. Reads are asynchronous; writes happen on the rising edge while WE is high.</summary>
public sealed class Ram16x4() : SequentialChip("RAM16X4", "RAM 16x4", Concat(Bus("A", 4), Bus("D", 4), ["WE", "CLK"]), Bus("Q", 4))
{
    private readonly int[] memory = new int[16];

    protected override double ExtraWidth => 80;

    public IReadOnlyList<int> Memory => memory;

    public override void Evaluate()
    {
        bool edge = RisingEdge();
        int address = InBits(0, 4);
        if (edge && In(8)) memory[address] = InBits(4, 4);
        OutBits(0, 4, memory[address]);
    }

    protected override void ResetState() => Array.Clear(memory);

    protected override void SaveMemory(IDictionary<string, string> state) =>
        state["memory"] = string.Concat(memory.Select(m => m.ToString("X1")));

    protected override void LoadMemory(IReadOnlyDictionary<string, string> state)
    {
        Array.Clear(memory);
        if (!state.TryGetValue("memory", out var hex)) return;
        for (int i = 0; i < Math.Min(16, hex.Length); i++)
            memory[i] = Uri.IsHexDigit(hex[i]) ? Convert.ToInt32(hex[i].ToString(), 16) : 0;
    }
}

/// <summary>256 bytes with synchronous write and asynchronous read.</summary>
public sealed class Ram256x8() : SequentialChip("RAM256X8", "RAM 256x8", Concat(Bus("A", 8), Bus("D", 8), ["WE", "CLK"]), Bus("Q", 8)), IByteMemory
{
    private readonly byte[] memory = new byte[256];

    protected override double ExtraWidth => 60;

    public int Address => InBits(0, 8);
    public IReadOnlyList<byte> Memory => memory;

    public override void Evaluate()
    {
        bool edge = RisingEdge();
        if (edge && In(16)) memory[Address] = (byte)InBits(8, 8);
        OutBits(0, 8, memory[Address]);
    }

    protected override void ResetState() => Array.Clear(memory);

    protected override void SaveMemory(IDictionary<string, string> state)
    {
        // Mostly empty as a rule: leave out the zeros at the end.
        string hex = Convert.ToHexString(memory, 0, Array.FindLastIndex(memory, b => b != 0) + 1);
        if (hex.Length > 0) state["memory"] = hex;
    }

    protected override void LoadMemory(IReadOnlyDictionary<string, string> state)
    {
        Array.Clear(memory);
        if (!state.TryGetValue("memory", out var hex)) return;
        for (int i = 0; i < Math.Min(256, hex.Length / 2); i++)
            if (byte.TryParse(hex.AsSpan(2 * i, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out byte b)) memory[i] = b;
    }
}

/// <summary>
/// 256 bytes typed in by the user. The contents are hexadecimal bytes in order; "20:" carries on from address 20, and
/// everything after a semicolon is a comment.
/// </summary>
public sealed class Rom256x8() : Chip("ROM256X8", "ROM 256x8", Bus("A", 8), Bus("Q", 8)), IByteMemory
{
    private static readonly PropertyDescriptor ContentsProperty = new("Contents", "Contents (hexadecimal)", PropertyKind.MultilineText)
    {
        Hint = "Bytes in order, such as 3E 05 FF. \"20:\" carries on from address 20; a semicolon starts a comment.",
    };

    private readonly byte[] memory = new byte[256];
    private string contents = "";

    protected override double ExtraWidth => 60;

    public int Address => InBits(0, 8);
    public IReadOnlyList<byte> Memory => memory;

    public string Contents
    {
        get => contents;
        set
        {
            contents = value;
            Array.Clear(memory);
            int address = 0;
            foreach (var line in value.Split('\n'))
            {
                foreach (var word in line.Split(';')[0].Split([' ', '\t', '\r', ','], StringSplitOptions.RemoveEmptyEntries))
                {
                    bool isAddress = word.EndsWith(':');
                    if (!byte.TryParse(isAddress ? word[..^1] : word, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out byte number)) continue;
                    if (isAddress) address = number;
                    else if (address < 256) memory[address++] = number;
                }
            }
        }
    }

    public override void Evaluate() => OutBits(0, 8, memory[Address]);

    public override IEnumerable<PropertyDescriptor> GetProperties() => base.GetProperties().Append(ContentsProperty);

    public override string GetProperty(string name) => name == ContentsProperty.Name ? Contents : base.GetProperty(name);

    public override void SetProperty(string name, string value)
    {
        if (name == ContentsProperty.Name) Contents = value;
        else base.SetProperty(name, value);
    }
}

/// <summary>A chip that holds bytes and shows the one its address pins point at.</summary>
public interface IByteMemory
{
    int Address { get; }
    IReadOnlyList<byte> Memory { get; }
}
