using LogicLab.Core.Electronics;
using LogicLab.Core.Model;

namespace LogicLab.Core.Components;

/// <summary>The sidebar menus.</summary>
public enum PaletteGroup { Gates, Chips, Breadboard }

public sealed record ComponentInfo(
    string TypeId,
    string DisplayName,
    PaletteGroup Group,
    string Category,
    string Description,
    Func<Component> Create,
    CircuitStyle? OnlyIn = null)
{
    /// <summary>Whether the part belongs in a project of this style (breadboards only in breadboard projects, and so on).</summary>
    public bool IsAvailableIn(CircuitStyle style) => OnlyIn is null || OnlyIn == style;
}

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
    public const string CategoryMyChips = "My Chips";
    public const string CategoryBoards = "Breadboards";
    public const string CategoryPower = "Power";
    public const string CategoryPassive = "Resistors & Capacitors";
    public const string CategorySemiconductors = "LEDs, Diodes & Transistors";
    public const string CategorySwitches = "Switches";
    public const string CategoryLogicChips = "Logic Chips";
    public const string CategoryMicrocontrollers = "Microcontrollers";
    public const string CategoryComputer = "6502 Computer";
    public const string CategoryMeters = "Meters";

    private static readonly List<ComponentInfo> all = Build();
    private static readonly Dictionary<string, ComponentInfo> byType = all.ToDictionary(i => i.TypeId);

    public static IReadOnlyList<ComponentInfo> All => all;

    public static ComponentInfo? Find(string typeId) => byType.GetValueOrDefault(typeId);

    /// <summary>What a component is called and does; for a user-made chip, in the user's words.</summary>
    public static ComponentInfo? Describe(Component component) => component is CustomChip chip ? chip.Info : Find(component.TypeId);

    public static Component Create(string typeId) =>
        byType.TryGetValue(typeId, out var info)
            ? info.Create()
            : throw new ArgumentException($"Unknown component type '{typeId}'.", nameof(typeId));

    private static List<ComponentInfo> Build()
    {
        var list = new List<ComponentInfo>();

        void Gate(GateKind kind, string name, string description) =>
            list.Add(new(Components.Gate.TypeIdFor(kind), name, PaletteGroup.Gates, CategoryGates, description, () => new Gate(kind)));

        void Add(string category, PaletteGroup group, string name, string description, Func<Component> create, CircuitStyle? onlyIn = null)
        {
            var sample = create();
            list.Add(new(sample.TypeId, name, group, category, description, create, onlyIn));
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
        Add(CategoryMemory, c, "RAM 256x8", "256 bytes. Writes D to address A on the clock edge when WE = 1; Q always shows the byte at address A.", () => new Ram256x8());
        Add(CategoryMemory, c, "ROM 256x8", "256 bytes that never change while the circuit runs: Q shows the byte at address A. Type the bytes in hexadecimal in its properties.", () => new Rom256x8());

        var bb = PaletteGroup.Breadboard;
        var board = CircuitStyle.Breadboard;
        Add(CategoryBoards, bb, "Starter Breadboard", "270 holes: 23 columns and one long rail along each edge (X and Y), like many starter kits. Each column of five holes is joined underneath.", () => new Breadboard(BreadboardSize.Starter), board);
        Add(CategoryBoards, bb, "Half Breadboard", "400 holes: 30 columns, with a red (+) and a blue (−) rail along each edge.", () => new Breadboard(BreadboardSize.Half), board);
        Add(CategoryBoards, bb, "Full Breadboard", "830 holes: 63 columns, with a red (+) and a blue (−) rail along each edge.", () => new Breadboard(BreadboardSize.Full), board);
        Add(CategoryBoards, bb, "Mini Breadboard", "170 holes: 17 columns and no power rails.", () => new Breadboard(BreadboardSize.Mini), board);
        Add(CategoryPower, bb, "Battery", "DC supply: + at the top, − at the bottom. Set the voltage (3 × AA = 4.5 V). On a breadboard it is a battery holder: wire its leads into the board.", () => new Battery());
        Add(CategoryPower, bb, "+V Rail", "Supply rail symbol. All +V rails are connected together: wire one to the battery's + and use the others to power parts.", () => new SupplyRail(), CircuitStyle.Schematic);
        Add(CategoryPower, bb, "Ground", "The 0 V reference. Every terminal wired to a ground symbol is connected together.", () => new Ground(), CircuitStyle.Schematic);
        Add(CategoryPassive, bb, "Resistor", "Limits current: V = I × R. Type values like 220, 4.7k or 10k; the colour bands follow.", () => new Resistor());
        Add(CategoryPassive, bb, "Potentiometer", "Variable resistor with a wiper (W) between A and B. Click its left or right half to turn it.", () => new Potentiometer());
        Add(CategoryPassive, bb, "Capacitor", "Stores charge. With a resistor it makes a delay (time ≈ R × C). Electrolytics (1 µF and up) have a + lead.", () => new Capacitor());
        Add(CategorySemiconductors, bb, "LED", "Light-emitting diode. Current flows from A (+, long leg) to K (−, flat side). Always use a series resistor.", () => new LightEmittingDiode());
        Add(CategorySemiconductors, bb, "Diode", "Lets current flow one way only, from A to K (the banded end). Drops about 0.65 V.", () => new Diode());
        Add(CategorySemiconductors, bb, "NPN Transistor", "S8050. A small current into B switches on a bigger current from C to E. On the real part, flat side facing you, the legs are E B C.", () => new Transistor(pnp: false));
        Add(CategorySemiconductors, bb, "PNP Transistor", "S8550. Pulling B below E switches on a current from E to C. On the real part, flat side facing you, the legs are E B C.", () => new Transistor(pnp: true));
        Add(CategorySemiconductors, bb, "N-Channel MOSFET", "The kind of transistor chips are made of (2N7000). It conducts from D to S while its gate G is high, about 2 V or more above S. Nothing flows into the gate. On the real part, flat side facing you, the legs are S G D.", () => new Mosfet(pChannel: false));
        Add(CategorySemiconductors, bb, "P-Channel MOSFET", "The opposite kind (BS250): it conducts from S to D while its gate G is low, about 2 V or more below S. On real ones the order of the legs differs between makers: look it up in the datasheet.", () => new Mosfet(pChannel: true));
        Add(CategorySemiconductors, bb, "Piece of Material", "A cube of copper, glass or silicon, a centimetre each way, with its atoms and electrons drawn large. See which ones let a current through.", () => new MaterialSample(), CircuitStyle.Schematic);
        Add(CategorySwitches, bb, "Push Button", "Tactile button: connects its two terminals only while held down.", () => new TactileButton());
        Add(CategorySwitches, bb, "Slide Switch", "On/off switch. Click to flip it.", () => new SlideSwitch());
        Add(CategorySwitches, bb, "Two-Way Switch", "Joins its middle contact C to 1 or to 0. Click to flip it. With 1 on + and 0 on −, C is always high or low, never loose.", () => new TwoWaySwitch());
        const string power14 = "VCC is pin 14, GND pin 7.";
        const string power16 = "VCC is pin 16, GND pin 8.";
        Add(CategoryLogicChips, bb, "7400 NAND", $"Four 2-input NAND gates (14-pin DIP): Y is low only when A and B are both high. {power14} Set the family to 74HC or 74LS.", () => new Ic7400());
        Add(CategoryLogicChips, bb, "7402 NOR", $"Four 2-input NOR gates (14-pin DIP): Y is high only when A and B are both low. Each gate's output comes first. {power14}", () => new Ic7402());
        Add(CategoryLogicChips, bb, "7404 NOT", $"Six inverters (14-pin DIP): Y is the opposite of A. {power14}", () => new Ic7404());
        Add(CategoryLogicChips, bb, "7408 AND", $"Four 2-input AND gates (14-pin DIP): Y is high when A and B are both high. {power14}", () => new Ic7408());
        Add(CategoryLogicChips, bb, "7432 OR", $"Four 2-input OR gates (14-pin DIP): Y is high when A or B (or both) is high. {power14}", () => new Ic7432());
        Add(CategoryLogicChips, bb, "7486 XOR", $"Four 2-input XOR gates (14-pin DIP): Y is high when A and B differ. {power14}", () => new Ic7486());
        Add(CategoryLogicChips, bb, "7474 D Flip-Flop", $"Two D flip-flops (14-pin DIP): on a rising clock edge Q takes D. PRE and CLR (active low) set and clear at once. {power14}", () => new Ic7474());
        Add(CategoryLogicChips, bb, "74161 Counter", $"4-bit binary counter (16-pin DIP): counts on each rising clock edge while ENP and ENT are high; LOAD (low) loads A-D, CLR (low) clears. {power16}", () => new Ic74161());
        Add(CategoryLogicChips, bb, "74595 Shift Register", $"8-bit shift register with output latch (16-pin DIP): SRCLK shifts SER in, RCLK shows the bits on QA-QH. Three pins drive eight LEDs. {power16}", () => new Ic74595());
        Add(CategoryLogicChips, bb, "7476 JK Flip-Flop", "Two JK flip-flops (16-pin DIP): on a falling clock edge J sets Q, K clears it, and both together flip it. PRE and CLR are active low. VCC is pin 5, GND pin 13 (not the corners).", () => new Ic7476());
        Add(CategoryLogicChips, bb, "74283 Adder", $"4-bit adder (16-pin DIP): S = A + B + C0, with the carry out on C4. Chain C4 to the next chip's C0 for more bits. {power16}", () => new Ic74283());
        Add(CategoryLogicChips, bb, "74157 Multiplexer", $"Four 2-to-1 multiplexers with one select (16-pin DIP): Y is A while SEL is low and B while it is high, so it picks one of two 4-bit numbers. G (low) enables it. {power16}", () => new Ic74157());
        Add(CategoryLogicChips, bb, "74139 Decoder", $"Two 2-to-4 decoders (16-pin DIP): the output whose number is on A and B goes low, the others stay high. G (low) enables each. {power16}", () => new Ic74139());
        Add(CategoryLogicChips, bb, "74173 Register", $"4-bit register with outputs that can let go of a bus (16-pin DIP): loads D on a rising clock edge while G1 and G2 are low; outputs on while M and N are low. {power16}", () => new Ic74173());
        Add(CategoryLogicChips, bb, "74273 Register", "8-bit register (20-pin DIP): takes D on every rising clock edge; CLR (low) clears it. VCC is pin 20, GND pin 10.", () => new Ic74273());
        Add(CategoryLogicChips, bb, "74245 Bus Transceiver", "Connects eight lines to a shared bus (20-pin DIP): while OE is low it copies A to B (DIR high) or B to A (DIR low), otherwise it lets go of both. VCC is pin 20, GND pin 10.", () => new Ic74245());
        Add(CategoryLogicChips, bb, "555 Timer", "NE555 timer (8-pin DIP). With two resistors and a capacitor it blinks: about 1.44 / ((RA + 2·RB)·C) times a second. VCC is pin 8, GND pin 1; tie RESET (pin 4) to +.", () => new Timer555());
        Add(CategoryLogicChips, bb, "LM324 Op-Amp", "Four operational amplifiers (14-pin DIP). An output goes high (about 1.5 V below V+) when its + input is above its − input, low when it is below; feed it back to the − input to amplify. V+ is pin 4, GND pin 11.", () => new Lm324());
        Add(CategoryMicrocontrollers, bb, "HT46R47", "Holtek 8-bit microcontroller (18-pin DIP). Click it to see its program; double-click to reprogram it. Needs 2.2-5.5 V on VDD (pin 12) and VSS (pin 9).", () => new Ht46r47());
        Add(CategoryComputer, bb, "W65C02S CPU", "The 6502 microprocessor (40-pin DIP), as in Ben Eater's computer. Each PHI2 clock cycle it reads or writes one byte: A0-A15 address, D0-D7 data, RWB high to read. RESB (low) resets it and it starts at the address in $FFFC. VDD is pin 8, VSS pin 21; tie RDY, IRQB, NMIB and BE high.", () => new W65C02Chip());
        Add(CategoryComputer, bb, "28C256 EEPROM", "32 KiB EEPROM (28-pin DIP) holding the program. Double-click it to write the program in 6502 assembly. CE, OE (low) read it. VCC is pin 28, GND pin 14.", () => new Eeprom28C256());
        Add(CategoryComputer, bb, "62256 RAM", "32 KiB static RAM (28-pin DIP): CS and WE low write, CS and OE low read. It forgets everything without power. VCC is pin 28, GND pin 14.", () => new Sram62256());
        Add(CategoryComputer, bb, "W65C22S VIA", "Versatile Interface Adapter (40-pin DIP): two 8-bit ports, timers and interrupts, as registers the 6502 reads and writes. Selected by CS1 high and CS2 low; RS0-RS3 pick the register. VDD is pin 20, VSS pin 1.", () => new W65C22Chip());
        Add(CategoryComputer, bb, "16x2 LCD", "Character display with an HD44780 controller and a 16-pin header: VSS, VDD, V0 (contrast: tie to −), RS, RW, E, D0-D7, and the backlight A (+) and K (−).", () => new Lcd1602());
        Add(CategoryComputer, bb, "W65C51N Serial Port", "Serial port (ACIA, 28-pin DIP): sends and receives characters one bit at a time, as registers the 6502 reads and writes. Selected by CS0 high and CS1 low; RS0-RS1 pick the register. It needs a 1.8432 MHz crystal on pins 6 and 7. VDD is pin 15, VSS pin 1.", () => new W65C51Chip());
        Add(CategoryComputer, bb, "Crystal", "Rings at one exact frequency, which a chip keeps time by. 1.8432 MHz is the one for serial ports.", () => new Crystal());
        Add(CategoryComputer, bb, "Serial Terminal", "Screen and keyboard at the end of a serial line: a computer with a USB serial adapter for 5 V. Double-click it to type. TXD goes to the chip's RxD, RXD to its TxD, GND to −.", () => new SerialTerminal());
        Add(CategoryMeters, bb, "Voltmeter", "Shows the voltage of its + probe relative to COM.", () => new Voltmeter());
        Add(CategoryMeters, bb, "Multimeter", "Volts, ohms, amps and a beeper, with a dial, sockets and a fuse like the real one (a UNI-T UT33A).", () => new Multimeter());

        return list;
    }
}
