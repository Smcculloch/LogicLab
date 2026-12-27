using LogicLab.Core.Components;
using LogicLab.Core.Model;

namespace LogicLab.Core.Verilog;

/// <summary>
/// The ready-made chips in Verilog. Their ports are named after their pins: A0 to A3 are the bus A, and ~Q is Q_n. Those with
/// memory have <c>rst_n</c> besides, low when the power comes on.
/// </summary>
internal static class VerilogLibrary
{
    /// <param name="Name">The name of the module.</param>
    /// <param name="Body">What is between the ports and endmodule.</param>
    /// <param name="Bits">How many flip-flops or latches it has.</param>
    /// <param name="Through">Which outputs follow an input without waiting for a clock; null for all, from every input.</param>
    internal sealed record Entry(string Name, string Body, int Bits = 0, Func<int, int, bool>? Through = null);

    private static readonly Func<int, int, bool> Nothing = (_, _) => false;

    /// <summary>A register: what it takes at the rising edge of CLK, and 0 whenever CLR is on.</summary>
    private static string Clocked(int bits, string next, string after) =>
        $"""
          reg {(bits > 1 ? $"[{bits - 1}:0] " : "")}value;
          wire clear = CLR | ~rst_n;
          always @(posedge CLK or posedge clear)
            if (clear) value <= {bits}'d0;
            else {next}
          {after}
        """;

    private const string BothOutputs = "assign Q = value;\n  assign Q_n = ~value;";

    private static readonly Dictionary<string, Entry> Entries = new()
    {
        ["HALF_ADDER"] = new("logiclab_half_adder", "  assign S = A ^ B;\n  assign C = A & B;"),
        ["FULL_ADDER"] = new("logiclab_full_adder", "  assign {Cout, S} = A + B + Cin;"),
        ["ADDER4"] = new("logiclab_adder4", "  assign {Cout, S} = A + B + Cin;"),
        ["ADDSUB4"] = new("logiclab_add_sub4",
            """
              wire [3:0] operand = B ^ {4{SUB}};
              assign {Cout, S} = A + operand + SUB;
              assign V = (A[3] ^ S[3]) & (operand[3] ^ S[3]);
            """),
        ["COMPARATOR4"] = new("logiclab_comparator4", "  assign A_gt_B = A > B;\n  assign A_eq_B = A == B;\n  assign A_lt_B = A < B;"),
        ["MULTIPLIER4"] = new("logiclab_multiplier4", "  assign P = A * B;"),
        ["ALU4"] = new("logiclab_alu4",
            """
              wire [4:0] sum = A + B;
              wire [4:0] difference = {1'b0, A} + {1'b0, ~B} + 5'd1;
              reg [3:0] result;
              reg carry, overflow;
              always @(*) begin
                carry = 1'b0;
                overflow = 1'b0;
                case (OP)
                  3'd0: begin
                    {carry, result} = sum;
                    overflow = (A[3] ^ sum[3]) & (B[3] ^ sum[3]);
                  end
                  3'd1: begin
                    {carry, result} = difference;
                    overflow = (A[3] ^ difference[3]) & (~B[3] ^ difference[3]);
                  end
                  3'd2: result = A & B;
                  3'd3: result = A | B;
                  3'd4: result = A ^ B;
                  3'd5: result = ~A;
                  3'd6: {carry, result} = {A, 1'b0};
                  default: {result, carry} = {1'b0, A};
                endcase
              end
              assign F = result;
              assign C = carry;
              assign Z = result == 4'd0;
              assign N = result[3];
              assign V = overflow;
            """),
        ["MUX2"] = new("logiclab_mux2", "  assign Y = S ? I[1] : I[0];"),
        ["MUX4"] = new("logiclab_mux4", "  assign Y = I[S];"),
        ["MUX8"] = new("logiclab_mux8", "  assign Y = I[S];"),
        ["BUSMUX4"] = new("logiclab_bus_mux4", "  assign Y = S ? B : A;"),
        ["DEMUX4"] = new("logiclab_demux4", "  assign Y = {3'b000, D} << S;"),
        ["DECODER2"] = new("logiclab_decoder2", "  assign Y = {3'b000, EN} << A;"),
        ["DECODER3"] = new("logiclab_decoder3", "  assign Y = {7'b0000000, EN} << A;"),
        ["ENCODER8"] = new("logiclab_encoder8",
            """
              assign A = I[7] ? 3'd7 : I[6] ? 3'd6 : I[5] ? 3'd5 : I[4] ? 3'd4 : I[3] ? 3'd3 : I[2] ? 3'd2 : I[1] ? 3'd1 : 3'd0;
              assign V = |I;
            """),
        ["DECODER_7SEG"] = new("logiclab_decoder_7seg",
            "  reg [6:0] lit;\n  always @(*)\n    case (D)\n"
            + string.Concat(SevenSegmentDisplay.DigitPatterns.Select((p, i) => $"      {(i < 15 ? $"4'd{i}" : "default")}: lit = 7'h{p:x2};\n"))
            + "    endcase\n  assign {g, f, e, d, c, b, a} = lit;"),
        ["SR_LATCH"] = new("logiclab_sr_latch",
            """
              // With S and R both on, both outputs are off, and it remembers what it had.
              reg value;
              always @(*)
                if (!rst_n) value = 1'b0;
                else if (S ^ R) value = S;
              assign Q = value & ~(S & R);
              assign Q_n = ~value & ~(S & R);
            """, 1),
        ["D_LATCH"] = new("logiclab_d_latch",
            """
              reg value;
              always @(*)
                if (!rst_n) value = 1'b0;
                else if (EN) value = D;
              assign Q = value;
              assign Q_n = ~value;
            """, 1),
        ["D_FF"] = new("logiclab_d_flip_flop", Clocked(1, "value <= D;", BothOutputs), 1, Nothing),
        ["JK_FF"] = new("logiclab_jk_flip_flop", Clocked(1, "value <= value ? ~K : J;", BothOutputs), 1, Nothing),
        ["T_FF"] = new("logiclab_t_flip_flop", Clocked(1, "value <= value ^ T;", BothOutputs), 1, Nothing),
        ["REGISTER4"] = new("logiclab_register4", Clocked(4, "if (LD) value <= D;", "assign Q = value;"), 4, Nothing),
        ["COUNTER4"] = new("logiclab_counter4",
            Clocked(4, "if (LD) value <= D;\n    else if (EN) value <= value + 4'd1;", "assign Q = value;\n  assign CO = EN & (value == 4'd15);"), 4, (input, output) => input == 5 && output == 4),
        ["SHIFT4"] = new("logiclab_shift_register4", Clocked(4, "if (EN) value <= {value[2:0], SIN};", "assign Q = value;"), 4, Nothing),
        ["RAM16X4"] = new("logiclab_ram16x4", Memory(4, 4), 0, (input, _) => input < 4),
        ["RAM256X8"] = new("logiclab_ram256x8", Memory(8, 8), 0, (input, _) => input < 8),
    };

    private static string Memory(int address, int width) =>
        $"""
          reg [{width - 1}:0] memory [0:{(1 << address) - 1}];
          always @(posedge CLK)
            if (WE) memory[A] <= D;
          assign Q = memory[A];
        `ifndef SYNTHESIS
          // A simulation starts with zeros, as LogicLab does. A real memory starts with anything at all.
          integer i;
          initial for (i = 0; i < {1 << address}; i = i + 1) memory[i] = {width}'d0;
        `endif
        """;

    /// <summary>The module for a chip, or null for a part that is no ready-made chip.</summary>
    public static Entry? For(Component part)
    {
        if (part is not Rom256x8 rom) return Entries.GetValueOrDefault(part.TypeId);
        // Every program is a module of its own; the writer gives them different names.
        var lines = rom.Memory.Select((b, i) => (b, i)).Where(x => x.b != 0).Select(x => $"      8'h{x.i:x2}: value = 8'h{x.b:x2};\n");
        return new("logiclab_rom256x8", $"  reg [7:0] value;\n  always @(*)\n    case (A)\n{string.Concat(lines)}      default: value = 8'h00;\n    endcase\n  assign Q = value;");
    }

    /// <summary>How many bits of memory a RAM has.</summary>
    public static int MemoryBits(Component part) => part switch { Ram16x4 => 64, Ram256x8 => 2048, _ => 0 };
}
