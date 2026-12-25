using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using LogicLab.App.Rendering;
using LogicLab.Core.Electronics;
using LogicLab.Core.Electronics.Computer;
using LogicLab.Core.Electronics.Programming;
using LogicLab.Core.Model;

namespace LogicLab.App;

/// <summary>A compile error, whatever the language.</summary>
internal sealed record ProgramError(int Line, int Column, string Message);

/// <summary>The result of compiling a program in the editor: its errors and a one-line summary when it compiles.</summary>
internal sealed record ProgramCheck(IReadOnlyList<ProgramError> Errors, string Summary);

/// <summary>
/// What the program editor needs to know about a programmable chip's language: how to compile it, its example
/// programs and its reference card. The chip keeps its program in a "Program" property.
/// </summary>
internal abstract class ChipLanguage
{
    /// <summary>The language for a chip, or null if it has no program.</summary>
    public static ChipLanguage? For(Component chip) => chip switch
    {
        Ht46r47 => ChipBasic.Instance,
        Eeprom28C256 => Assembly6502.Instance,
        _ => null,
    };

    public abstract string ChipName { get; }
    public abstract string ProgramHint { get; }

    /// <summary>What happens when a program with errors is programmed anyway.</summary>
    public abstract string ErrorConsequence { get; }

    public abstract IReadOnlyList<(string Name, string Source)> Examples { get; }

    public abstract ProgramCheck Check(string source);

    public abstract Control BuildReference();

    /// <summary>The same program was programmed again.</summary>
    public virtual void Reprogrammed(ElectricalPart chip) { }

    protected static (StackPanel Panel, Action<string> Heading, Action<string> Text, Action<string> Code) ReferencePanel()
    {
        var panel = new StackPanel { Spacing = 6 };
        void Heading(string text) => panel.Children.Add(new TextBlock { Text = text, Classes = { "section" }, Margin = new Thickness(0, 8, 0, 0) });
        void Text(string text) => panel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#C4CEDD")) });
        void Code(string text) => panel.Children.Add(new Border
        {
            Background = Paint.CodeBackground,
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8, 5),
            Child = new TextBlock { Text = text, FontFamily = TextCache.MonoFont, FontSize = 11.5, Foreground = Paint.TextBrush },
        });
        return (panel, Heading, Text, Code);
    }

    // ---- ChipBASIC (HT46R47) ------------------------------------------------------------------

    private sealed class ChipBasic : ChipLanguage
    {
        public static readonly ChipBasic Instance = new();

        public override string ChipName => "HT46R47";
        public override string ProgramHint => "Write this program into the chip (Ctrl+S). The chip restarts from the first line.";
        public override string ErrorConsequence => "The chip can still be programmed, but it will not run until they are fixed.";
        public override IReadOnlyList<(string Name, string Source)> Examples => [.. ExamplePrograms.All.Select(e => (e.Name, e.Source))];

        public override ProgramCheck Check(string source)
        {
            var program = ChipProgram.Compile(source);
            return new([.. program.Errors.Select(e => new ProgramError(e.Line, e.Column, e.Message))],
                $"Compiles: {program.Code.Count} instructions, {program.Variables.Count(v => !v.StartsWith('('))} variables");
        }

        public override void Reprogrammed(ElectricalPart chip) => ((Ht46r47)chip).Restart();

        public override Control BuildReference()
        {
            var (panel, Heading, Text, Code) = ReferencePanel();
            panel.Children.Add(new TextBlock { Text = "ChipBASIC", FontSize = 16, FontWeight = FontWeight.SemiBold });
            Text("A small BASIC for the HT46R47. Each instruction takes 1 µs, like the real chip at 4 MHz. Upper and lower case are the same.");

            Heading("PINS AND PORTS");
            Text("Pins: PA0-PA7, PB0-PB3, PD0. Ports: PA (8 bits), PB (4 bits), PD (1 bit). Every pin starts as an input.");
            Code("high PA0         ' output 1 (VDD)\nlow PA0          ' output 0 (VSS)\ntoggle PA0\nPA = 0b00001111   ' write a whole port\ninput PB1        ' floating input\npullup PB1       ' input with pull-up\nif PB1 = 0 then …  ' read a pin (0/1)\nx = PA            ' read a port");

            Heading("TIME");
            Code("wait 500     ' milliseconds\nwaitus 50    ' microseconds\nt = millis() ' ms since start");

            Heading("ANALOG AND PWM");
            Text("adc(0)-adc(3) measure AN0-AN3 (PB0-PB3): 0 at VSS up to 511 at VDD. pwm sets the duty cycle on PD0.");
            Code("level = adc(0)\npwm 128      ' 50 % (0-255)\npwm 0        ' off");

            Heading("VARIABLES AND MATHS");
            Text("Variables are whole numbers and need no declaring. Operators: + - * / mod (or %), & | ^ ~ << >>, = <> < > <= >=, and or not.");
            Code("const SPEED = 100\ncount = count + 1\ntable steps = 1, 2, 4, 8\nPA = steps(i)\nx = random(10)  ' 0-9\nx = abs(y) : z = min(a, b)");

            Heading("DECISIONS AND LOOPS");
            Code("if x > 5 then\n  …\nelseif x = 0 then\n  …\nelse\n  …\nend if\n\nfor i = 0 to 7 step 1\n  …\nnext\n\nwhile x < 10\n  …\nwend\n\ndo\n  …\nloop until x = 0\n\nbreak   ' leave a loop");

            Heading("SUBROUTINES AND LABELS");
            Text("The chip's stack has six levels, so subroutines can call each other at most six deep.");
            Code("gosub flash\n…\nsub flash\n  high PA0 : wait 50 : low PA0\nend sub\n\nagain:\n  goto again\nhalt   ' stop here\nend    ' end of program");

            Heading("COMMENTS");
            Code("' comment\n// comment\nrem comment");
            return panel;
        }
    }

    // ---- 6502 assembly (28C256 EEPROM) --------------------------------------------------------

    private sealed class Assembly6502 : ChipLanguage
    {
        public static readonly Assembly6502 Instance = new();

        public override string ChipName => "28C256 EEPROM";
        public override string ProgramHint => "Assemble this program and burn it into the EEPROM (Ctrl+S). Press the computer's reset button to start it.";
        public override string ErrorConsequence => "Burning it anyway leaves the EEPROM blank.";
        public override IReadOnlyList<(string Name, string Source)> Examples => [.. ExampleRoms.All.Select(e => (e.Name, e.Source))];

        public override ProgramCheck Check(string source)
        {
            var program = AssembledProgram.Assemble(source);
            return new([.. program.Errors.Select(e => new ProgramError(e.Line, e.Column, e.Message))],
                $"Assembles: {program.ByteCount} bytes");
        }

        public override Control BuildReference()
        {
            var (panel, Heading, Text, Code) = ReferencePanel();
            panel.Children.Add(new TextBlock { Text = "6502 assembly", FontSize = 16, FontWeight = FontWeight.SemiBold });
            Text("The language of the W65C02S, as in Ben Eater's videos (vasm syntax). Each line holds a label, an instruction and a comment, all optional. Instructions take 2 to 7 clock cycles.");

            Heading("MEMORY MAP");
            Text("In the example computer: RAM at $0000-$3FFF (the stack is page 1, $0100-$01FF), the VIA at $6000-$600F, and this EEPROM at $8000-$FFFF. After a reset the 6502 starts at the address stored at $FFFC.");
            Code("  .org $8000      ; code goes here\nreset:\n  ...\n  .org $fffc\n  .word reset     ; reset vector\n  .word $0000     ; IRQ/BRK vector");

            Heading("NUMBERS AND NAMES");
            Code("$ff  %11111111  255  'A'\nPORTB = $6000      ; a constant\nlda #(E | RS)      ; expressions: + - * / & | ^ << >>\nlda #<message      ; low byte (> for high)\nloop:              ; a label\n.wait:             ; local label (after loop)");

            Heading("ADDRESSING MODES");
            Code("lda #$10       ; immediate: the value itself\nlda $10        ; zero page\nlda $6000      ; absolute\nlda message,x  ; indexed by X (or Y)\nlda ($20),y    ; indirect, indexed by Y\nlda ($20,x)    ; indexed, indirect\njmp ($fffc)    ; indirect jump\nasl            ; the accumulator");

            Heading("DATA");
            Code(".byte $01, 2, \"text\"\n.word reset\n.asciiz \"Hello\"   ; with a 0 at the end\n.blk 16          ; 16 bytes of 0");

            Heading("INSTRUCTIONS");
            Code("lda ldx ldy   load A, X, Y\nsta stx sty stz   store (stz: zero)\ntax tay txa tya tsx txs\nadc sbc       add, subtract with carry\ninc dec inx iny dex dey\nand ora eor bit\nasl lsr rol ror\ncmp cpx cpy   compare\nbeq bne bcs bcc bmi bpl bvs bvc bra\njmp jsr rts rti brk\npha pla php plp phx plx phy ply\nclc sec cli sei cld sed clv nop\ntsb trb rmb0-7 smb0-7 bbr0-7 bbs0-7\nwai stp");

            Heading("FLAGS");
            Text("N negative, V overflow, D decimal, I interrupts off, Z zero, C carry. Loads and arithmetic set N and Z; compares set C when the register is greater or equal.");
            return panel;
        }
    }
}
