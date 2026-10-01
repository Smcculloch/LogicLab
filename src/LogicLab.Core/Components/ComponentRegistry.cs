using LogicLab.Core.Model;

namespace LogicLab.Core.Components;

/// <summary>The two sidebar menus.</summary>
public enum PaletteGroup { Gates, Chips }

public sealed record ComponentInfo(
    string TypeId,
    string DisplayName,
    PaletteGroup Group,
    string Category,
    string Description,
    Func<Component> Create);

/// <summary>Catalogue of every placeable component, in palette order.</summary>
public static class ComponentRegistry
{
    public const string CategoryGates = "Logic Gates";
    public const string CategoryInputs = "Inputs";
    public const string CategoryOutputs = "Outputs";
    public const string CategoryAnnotations = "Annotations";
    public const string CategoryArithmetic = "Arithmetic";
    public const string CategoryRouting = "Selectors & Decoders";
    public const string CategoryMemory = "Memory & Sequential";

    private static readonly List<ComponentInfo> all = Build();
    private static readonly Dictionary<string, ComponentInfo> byType = all.ToDictionary(i => i.TypeId);

    public static IReadOnlyList<ComponentInfo> All => all;

    public static ComponentInfo? Find(string typeId) => byType.GetValueOrDefault(typeId);

    public static Component Create(string typeId) =>
        byType.TryGetValue(typeId, out var info)
            ? info.Create()
            : throw new ArgumentException($"Unknown component type '{typeId}'.", nameof(typeId));

    private static List<ComponentInfo> Build()
    {
        var list = new List<ComponentInfo>();

        void Gate(GateKind kind, string name, string description) =>
            list.Add(new(Components.Gate.TypeIdFor(kind), name, PaletteGroup.Gates, CategoryGates, description, () => new Gate(kind)));

        void Add(string category, PaletteGroup group, string name, string description, Func<Component> create)
        {
            var sample = create();
            list.Add(new(sample.TypeId, name, group, category, description, create));
        }

        Gate(GateKind.And, "AND", "Output is 1 only when every input is 1.");
        Gate(GateKind.Or, "OR", "Output is 1 when any input is 1.");
        Gate(GateKind.Not, "NOT", "Inverter: output is the opposite of the input.");
        Gate(GateKind.Nand, "NAND", "NOT-AND: 0 only when every input is 1. Universal gate.");
        Gate(GateKind.Nor, "NOR", "NOT-OR: 1 only when every input is 0. Universal gate.");
        Gate(GateKind.Xor, "XOR", "Exclusive OR: 1 when an odd number of inputs are 1.");
        Gate(GateKind.Xnor, "XNOR", "Exclusive NOR: 1 when an even number of inputs are 1.");
        Gate(GateKind.Buffer, "Buffer", "Passes the input through unchanged.");

        var g = PaletteGroup.Gates;
        Add(CategoryInputs, g, "Switch", "Toggle switch. Click to flip between 0 and 1.", () => new ToggleSwitch());
        Add(CategoryInputs, g, "Button", "Momentary push button: 1 only while held.", () => new PushButton());
        Add(CategoryInputs, g, "Clock", "Square-wave clock. Runs while the simulation clock is running.", () => new ClockSource());
        Add(CategoryInputs, g, "Constant", "Fixed logic level (1 or 0).", () => new Constant());
        Add(CategoryInputs, g, "DIP Switch", "Bank of switches forming a binary number (bit 0 at the top).", () => new DipSwitch());
        Add(CategoryOutputs, g, "LED", "Lights up when its input is 1.", () => new Led());
        Add(CategoryOutputs, g, "Hex Display", "One hex digit 0-F: a built-in decoder turns its 4 binary inputs into segments.", () => new HexDisplay());
        Add(CategoryOutputs, g, "Number Display", "Shows 1-8 input bits as a decimal (optionally signed), hexadecimal or binary number.", () => new NumberDisplay());
        Add(CategoryOutputs, g, "7-Segment", "Raw seven-segment display, one input per segment (a-g, dp).", () => new SevenSegmentDisplay());
        Add(CategoryAnnotations, g, "Text Note", "Free text label for documenting your circuit.", () => new Note());

        var c = PaletteGroup.Chips;
        Add(CategoryArithmetic, c, "Half Adder", "Adds two bits. S = A xor B, C = A and B.", () => new HalfAdder());
        Add(CategoryArithmetic, c, "Full Adder", "Adds two bits plus a carry in.", () => new FullAdder());
        Add(CategoryArithmetic, c, "4-bit Adder", "Ripple-carry adder: S = A + B + Cin, with carry out.", () => new Adder4());
        Add(CategoryArithmetic, c, "Adder / Subtractor", "4-bit A + B, or A - B when SUB = 1. V = signed overflow.", () => new AddSub4());
        Add(CategoryArithmetic, c, "Comparator", "Compares two 4-bit numbers: A>B, A=B, A<B.", () => new Comparator4());
        Add(CategoryArithmetic, c, "Multiplier", "4 x 4 bit unsigned multiply, 8-bit product.", () => new Multiplier4());
        Add(CategoryArithmetic, c, "ALU", "4-bit ALU. OP: 0 ADD, 1 SUB, 2 AND, 3 OR, 4 XOR, 5 NOT A, 6 SHL, 7 SHR. Flags C Z N V.", () => new Alu4());

        Add(CategoryRouting, c, "MUX 2:1", "Selects I0 or I1 using S.", () => new Mux2());
        Add(CategoryRouting, c, "MUX 4:1", "Selects one of four inputs using S1 S0.", () => new Mux4());
        Add(CategoryRouting, c, "MUX 8:1", "Selects one of eight inputs using S2 S1 S0.", () => new Mux8());
        Add(CategoryRouting, c, "4-bit Bus MUX", "Chooses between 4-bit buses A (S=0) and B (S=1).", () => new BusMux2());
        Add(CategoryRouting, c, "DEMUX 1:4", "Routes D to one of four outputs.", () => new Demux4());
        Add(CategoryRouting, c, "Decoder 2:4", "Activates the output numbered by A1 A0 while EN = 1.", () => new Decoder2To4());
        Add(CategoryRouting, c, "Decoder 3:8", "Activates the output numbered by A2 A1 A0 while EN = 1.", () => new Decoder3To8());
        Add(CategoryRouting, c, "Priority Encoder", "Outputs the index of the highest active input; V = any active.", () => new PriorityEncoder8());
        Add(CategoryRouting, c, "7-Seg Decoder", "Converts a 4-bit value to segments a-g for a 7-segment display.", () => new SevenSegmentDecoder());

        Add(CategoryMemory, c, "SR Latch", "Set / reset latch. S and R together is invalid.", () => new SrLatch());
        Add(CategoryMemory, c, "D Latch", "Transparent latch: Q follows D while EN = 1.", () => new DLatch());
        Add(CategoryMemory, c, "D Flip-Flop", "Stores D on the rising clock edge. CLR resets.", () => new DFlipFlop());
        Add(CategoryMemory, c, "JK Flip-Flop", "J sets, K resets, both toggle, on the rising clock edge.", () => new JkFlipFlop());
        Add(CategoryMemory, c, "T Flip-Flop", "Toggles on the rising clock edge while T = 1.", () => new TFlipFlop());
        Add(CategoryMemory, c, "Register", "4-bit register: loads D on the clock edge when LD = 1.", () => new Register4());
        Add(CategoryMemory, c, "Counter", "4-bit counter: counts when EN = 1, loads D when LD = 1. CO on 15.", () => new Counter4());
        Add(CategoryMemory, c, "Shift Register", "4-bit shift register: shifts SIN into Q0 on each clock edge.", () => new ShiftRegister4());
        Add(CategoryMemory, c, "RAM 16x4", "16 words of 4 bits. Writes D to address A on the clock edge when WE = 1.", () => new Ram16x4());

        return list;
    }
}
