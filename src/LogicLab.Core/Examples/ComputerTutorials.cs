using LogicLab.Core.Electronics;
using LogicLab.Core.Electronics.Computer;
using LogicLab.Core.Model;

namespace LogicLab.Core.Examples;

// ---- The 6502 course ----------------------------------------------------------------------------
//
// The computer of ComputerExamples.cs in ten steps, in the order in which Ben Eater builds his: a processor that is fed
// the same byte for ever, a clock to step it with, a ROM, a program, lights, loops, a display, RAM, a message and a button that
// interrupts. Every chip is in the same place in each lesson, so the machine grows as you go.

public static partial class ExampleCircuits
{
    private static Lesson[] ComputerLessons =>
    [
        new("A processor that does nothing", "A 6502, eight switches in place of a memory, and the address it asks for in lights.", LessonNothing, CheckNothing),
        new("One step at a time", "Give the clock's ticks yourself, and find out how a processor knows where to start.", LessonStep, CheckStep),
        new("Its first memory", "A ROM holds the program, and one gate decides when it may answer.", LessonRom, CheckRom),
        new("Your first program", "Write a sum in assembly language, and watch the processor do it.", LessonProgram, CheckProgram),
        new("Lights at an address", "A 65C22 gives the processor eight pins to switch on and off.", LessonPort, CheckPort),
        new("Going round in circles", "Loops and branches: make a light run, then count.", LessonLoop, CheckLoop),
        new("One letter", "What it takes to put an H on a display.", LessonLetter, CheckLetter),
        new("Finding the way back", "Subroutines need a place to remember where they came from: RAM, and its stack.", LessonStack, CheckStack),
        new("Hello, world!", "A whole message, with one short piece of program for all its letters.", LessonHello, CheckHello),
        new("Do not wait, interrupt", "A button that the processor notices whatever it is doing.", LessonInterrupt, CheckInterrupt),
    ];

    /// <summary>A lesson on the computer so far. The notes go to the right of the boards, which are taller than wide.</summary>
    private static (Builder, Page, Computer) ComputerPage(int number, ComputerPlan plan, string goal)
    {
        var b = new Builder(CircuitStyle.Breadboard);
        var p = new Page(b, ComputerLessons, number);
        p.Heading(goal, AboveBoard);
        var computer = BuildComputer(b, plan);
        p.X = 860;
        p.Y = 0;
        return (b, p, computer);
    }

    /// <summary>
    /// Eight switches that answer the processor, whatever it asks: D7 on the left. Each has 1 kΩ on the way, so that it does no harm
    /// if the processor should write.
    /// </summary>
    private static void SwitchesForMemory(Builder b, Computer computer, int value)
    {
        var (r, board) = (computer.Router, computer.Middle);
        for (int bit = 7; bit >= 0; bit--)
        {
            int column = SwitchColumn(bit);
            Switch(b, r, board, column, $"D{bit}");
            b.Circuit.Components.OfType<SlideSwitch>().Last().IsOn = (value >> bit & 1) != 0;
            b.Plug(new Resistor { Resistance = 1e3 }, board, $"H{column + 1}", spacing: 3);
            r.Join("Blue", computer.Cpu.PinNumber(CpuDataPins[bit]), board.Hole($"G{column + 4}")!);
        }
    }

    private static int SwitchColumn(int bit) => 3 + 6 * (7 - bit);

    /// <summary>The lowest eight address lines in lights, on the top half of the middle board. Bit <paramref name="missing"/> has no wire.</summary>
    private static void AddressLights(Builder b, Computer computer, Func<int, int> column, Func<int, Pin> address, int missing = -1)
    {
        for (int bit = 7; bit >= 0; bit--)
        {
            b.Plug(KitLed("Yellow"), computer.Middle, $"A{column(bit)}", rotation: 3, spacing: 2, label: $"A{bit}");
            if (bit != missing) computer.Router.Join("Green", address(bit), computer.Middle.Hole($"C{column(bit)}")!);
        }
    }

    // ---- The processor on its own ----

    private static Circuit LessonNothing()
    {
        var (b, p, c) = ComputerPage(1, new ComputerPlan { Ram = false, Via = false, Rb = 47e3, Timing = 10e-6 },
            "In ten lessons you build a computer from its chips, as Ben Eater does in his videos. It begins with a processor and nothing for it to do.");
        SwitchesForMemory(b, c, 0xEA);
        AddressLights(b, c, SwitchColumn, bit => c.Cpu.PinNumber(CpuAddressPins[bit]), missing: 1);

        p.Columns(
        [
            "1. The processor. The long chip is a 65C02, of the same family as the ones in the Apple II and the Nintendo. All it ever does is this: " +
            "it puts an address on its 16 address pins, takes the byte that comes back on its 8 data pins, and does what that byte says. The 555 on the right sets the pace.",
            "2. There is no memory yet. Eight switches play its part, and give the same byte whatever the address: 1110 1010. That is a long word, so people write it with two digits, " +
            "EA: one for each four switches, counting on after 9 with A, B, C, D, E and F.\n\nTo a 6502, EA means NOP, no operation: do nothing, and go on to the next.",
            "3. Hold Reset down for a second, let go, and watch the yellow lights: they are the lowest eight bits of the address. After eight ticks it starts to count up in binary, one further for every two ticks. " +
            "It reads one instruction after another, and each of them says: do nothing.",
        ],
        [
            "4. Click the processor. The panel on the right shows what it is doing, and the bus monitor lists each tick: the address, r for read, and the byte. " +
            "An address has four of those digits, and a $ in front to say so.",
            "YOUR TURN. One yellow light is always dark: A1, the second from the right. It has no wire. A1 is pin 10 of the processor, the bottom of column 12. " +
            "Take it to the light, the top of column 39 on the lower board.",
            "Then turn switch D3 off. That makes E2, which also does nothing, but has a number after it, which is read and thrown away. What will the lights do now? " +
            "Guess first.",
        ]);
        p.Answer("I12 on the upper board to C39 on the lower one. With E2 it goes on one address for every tick, twice as fast.");
        return b.Circuit;
    }

    private static Circuit LessonStep()
    {
        var (b, p, c) = ComputerPage(2, new ComputerPlan { Ram = false, Via = false, Rb = 47e3, Timing = 10e-6, StepByHand = true },
            "A processor does one thing for each tick of its clock. Give the ticks yourself, and you can see every one of them.");
        SwitchesForMemory(b, c, 0xEA);
        AddressLights(b, c, SwitchColumn, bit => c.Cpu.PinNumber(CpuAddressPins[bit]));

        p.Columns(
        [
            "1. Now you are the clock. There is a second 555, which gives one clean pulse for every press of the button Step. The white wire takes it to the processor. " +
            "Click the processor, so that you see the bus monitor, and press Step a few times: each press is one line.",
            "2. Start again. Reset is a switch here, since you need the mouse for Step. Turn it on, press Step twice, and turn it off: a processor only notices when its clock ticks.",
            "3. Now count. The first six steps are the processor getting itself ready, and mean nothing to us. The seventh and eighth read FFFC and FFFD. " +
            "Every 6502 does that: it wants to know where the program is, and those two places hold its address, the low half first.",
        ],
        [
            "4. The switches answer EA both times, so it believes that the program is at EAEA, and goes there. Press on, and see it read its first instruction (the line with the ▸).",
            "YOUR TURN. The byte 4C means JMP, jump: go to the address in the next two bytes. Set the switches to 0100 1100, for every byte there is.\n\n" +
            "Before you reset it: where will it start? And which addresses will it read after that? Write them down, then step.",
            "When you have had enough of pressing, take away the white wire, and run one from the blinking 555 (the bottom of column 48) to the processor's clock, pin 37 (the top of column 6).",
        ]);
        p.Answer("switches D7, D5 and D1 off, D2 on. It starts at 4C4C, reads 4C4D and 4C4E for the address to jump to, which is 4C4C, and so goes round these three for ever.");
        return b.Circuit;
    }

    // ---- With a memory ----

    /// <summary>The lights of lessons 3 and 4 sit where the RAM will be.</summary>
    private static void AddressLightsByRom(Builder b, Computer c) =>
        AddressLights(b, c, bit => 18 + 3 * (7 - bit), bit => c.Rom!.PinNumber(MemoryAddressPins[bit]));

    private static Circuit LessonRom()
    {
        var (b, p, c) = ComputerPage(3, new ComputerPlan { Program = LoadProgram, Ram = false, Via = false, Rb = 47e3, Timing = 10e-6, RomSelected = false },
            "Switches can only say one thing. A memory has a different byte for each address, and so it can hold a program.");
        AddressLightsByRom(b, c);

        p.Columns(
        [
            "1. The memory. This chip holds 32,768 bytes. Give it an address on its 15 address pins, and it answers with the byte that is there. " +
            "It keeps them without power, and the processor cannot change them: a ROM, read-only memory. (To be exact, an EEPROM: with the right tool it can be written again.)",
            "2. Who answers? The processor's 16 address lines can name 65,536 places, twice as many as the ROM has. So the highest line, A15, decides: the ROM has the upper half, " +
            "8000 to FFFF, where A15 is on.",
            "3. The ROM listens only while its pin CE is low. (A line over a pin's name means that low is on.) So A15 has to be turned round. " +
            "The small chip has four NAND gates, and a NAND with its inputs joined is a NOT.",
        ],
        [
            "4. The program is three instructions: put 42 in A, do nothing, jump back to the start. Click the ROM to see it.\n\n" +
            "And at FFFC and FFFD is the address to start from. That is why the ROM must have the upper half.",
            "YOUR TURN. Nobody answers: click the processor, and see that it reads nothing but 00. The red wire at the ROM's CE (pin 20, the top of column 11) holds it high, so it never listens.\n\n" +
            "Take that wire away. Then join the answer of the NOT, pin 3 of the decoder (the bottom of column 44), to CE, and hold Reset down for a second.",
            "Look for this in the bus monitor: FFFC gives 00, FFFD gives 80, and so the next address is 8000. Soon after that, A is 42.",
        ]);
        p.Answer("click the red wire at the top of column 11 on the lower board and press Delete, then run a wire from I44 to C11.");
        return b.Circuit;
    }

    /// <summary>The smallest program there is to see at work.</summary>
    private const string LoadProgram = """
          .org $8000        ; the ROM begins here

        start:
          lda #$42          ; put 42 in A
          nop               ; do nothing
          jmp start         ; and again

          .org $fffc        ; the processor looks here for the start
          .word start
          .word $0000
        """;

    private static Circuit LessonProgram()
    {
        var (b, p, c) = ComputerPage(4, new ComputerPlan { Program = AddProgram, Ram = false, Via = false, Rb = 47e3, Timing = 1e-6 },
            "A processor wants bytes, and people want words. Assembly language has a short word for each instruction, and a program to turn them into bytes: the assembler.");
        AddressLightsByRom(b, c);

        p.Columns(
        [
            "1. Double-click the ROM. On the left is a program that adds 2 and 3. What comes after a ; is only for people to read.",
            "2. A is the accumulator, the place in the processor where it does its sums.\n" +
            "• lda #2: load A with the number 2\n" +
            "• clc: clear the carry. Adding also adds what was carried from the sum before, and there was none.\n" +
            "• adc #3: add 3 to A, with the carry\n" +
            "• jmp done: jump to the place called done, which is this same instruction. A processor cannot stop, so this is how it waits.",
            "3. Close the editor, click the processor and then hold Reset for a moment. Watch A in the panel: 02, and a moment later 05.",
        ],
        [
            "4. The lines with a dot are for the assembler. .org says at which address the next bytes go, and .word puts an address there. " +
            "A name with a : after it is a label: it stands for the address of what follows, so you never have to count bytes.",
            "YOUR TURN. Make it count: A should go 0, 1, 2, 3 and so on, without end. Change the program, click Program chip, and then Reset.\n\n" +
            "Hint: begin with 0, add 1, and do not jump to the jump, but back to the adding.",
        ]);
        p.Answer("three things change: lda #0, adc #1, and jmp add, which is where the label before clc is. Then A counts, twice a second.");
        return b.Circuit;
    }

    private const string AddProgram = """
        ; Adds two numbers.

          .org $8000

        start:
          lda #2            ; put 2 in A

        add:
          clc               ; nothing was carried
          adc #3            ; add 3 to A

        done:
          jmp done          ; that is all

          .org $fffc
          .word start
          .word $0000
        """;

    // ---- With something to see ----

    private static Circuit LessonPort()
    {
        var (b, p, c) = ComputerPage(5, new ComputerPlan { Program = PortProgram, Ram = false, Lcd = false, Rb = 47e3, Timing = 1e-6 },
            "The processor has no pins for a light. It can read an address and write to one, and that is all. So something has to listen at an address.");
        PortLights(b, c);

        p.Columns(
        [
            "1. The chip on the new board is a 65C22. It has two rows of eight pins to join to whatever you like: port A and port B. Eight lights are on port B.",
            "2. To the processor it is just another piece of memory. Write a byte to 6000, and it appears on the pins of port B: a 1 is a light that is on. " +
            "Address 6002 says for each pin which way it works: 1 for out, 0 for in. After a reset they are all in, so the program begins there.",
            "3. Its address. It listens when CS1 is high and CS2 is low. CS1 is on A13, and CS2 on a gate that looks at A15 and A14. " +
            "Together: A15 off, A14 on, A13 on. In binary that is 011, and an address that begins so is 6000 to 7FFF.",
        ],
        [
            "4. sta means store A: write what is in A to an address. Click the processor, hold Reset for a moment, and look for the two lines with a w in the bus monitor. Those are the two stores.\n\n" +
            "In the program, PORTB = $6000 gives the address a name. % is for binary: one digit for each light.",
            "YOUR TURN. Let the lights take turns: first every other one, 01010101, then the rest, 10101010, and so on without end.\n\n" +
            "You know all the instructions that it takes. Do not forget Program chip, and Reset.",
        ]);
        p.Answer("after sta PORTB, write lda #%10101010 and another sta PORTB, and then jmp lights. Put the label lights: before lda #%01010101. The label done and its jump can go.");
        return b.Circuit;
    }

    private static void PortLights(Builder b, Computer c) =>
        Lights(b, c.Router, c.Bottom!, "Red", [.. Enumerable.Range(10, 8).Select(c.Via!.PinNumber)]);

    private const string PortProgram = """
        ; Eight lights on port B of the 65C22.

        PORTB = $6000
        DDRB  = $6002

          .org $8000

        start:
          lda #%11111111    ; all eight pins of port B are outputs
          sta DDRB

          lda #%01010101    ; every other light
          sta PORTB

        done:
          jmp done

          .org $fffc
          .word start
          .word $0000
        """;

    private static Circuit LessonLoop()
    {
        var (b, p, c) = ComputerPage(6, new ComputerPlan { Program = RunProgram, Ram = false, Lcd = false, Rb = 47e3, Timing = 100e-9 },
            "A program would be over in no time if it did everything once. Loops do the work, and branches decide when a loop is done.");
        PortLights(b, c);

        p.Columns(
        [
            "1. A light that runs. The clock is ten times faster than before. rol moves all the bits in A one place to the left. " +
            "What falls off at the end is kept in the carry, and comes in again on the right the next time. That is why there is a moment without any light.",
            "2. Waiting. Even so it would be too fast to see, so the program wastes some time. X is another place in the processor for a number. ldx #5 puts 5 in it, and dex takes 1 off.",
            "3. The branch. bne means branch if not equal, and what it looks at is whether the last answer was 0. While X is not 0 it goes back to wait. At 0 it carries on with the next line. " +
            "This is the only way in which a processor decides anything: jump, or do not.",
        ],
        [
            "4. Try it: make the 5 a 20. Everything takes longer. Or write ror for rol: the light runs the other way.",
            "YOUR TURN. Make the lights count in binary: 1, 2, 3, 4 and so on, instead of one light that runs. Only the line with rol has to change.\n\n" +
            "Hint: there is a way to add 1 to A in lesson 4. The 65C02 also has a shorter one: inc.",
        ]);
        p.Answer("inc in the place of rol. Or two lines, clc and adc #1. The lights show 255, all on, and then start again from 0.");
        return b.Circuit;
    }

    private const string RunProgram = """
        ; A light that runs from right to left.

        PORTB = $6000
        DDRB  = $6002

          .org $8000

        start:
          lda #%11111111    ; port B: outputs
          sta DDRB
          clc               ; nothing in the carry yet
          lda #%00000001    ; one light

        loop:
          sta PORTB
          ldx #5            ; wait: count X down from 5
        wait:
          dex
          bne wait          ; not 0 yet: again
          rol               ; the next light
          jmp loop

          .org $fffc
          .word start
          .word $0000
        """;

    // ---- The display ----

    private static Circuit LessonLetter()
    {
        var (b, p, _) = ComputerPage(7, new ComputerPlan { Program = LetterProgram, Ram = false, Rb = 47e3, Timing = 100e-9 },
            "The display has a small computer of its own, which knows the shape of every letter. You only have to tell it which one.");

        p.Columns(
        [
            "1. The wires. Port B carries a byte to the display. Three pins of port A say what to do with it:\n" +
            "• RS: is it an instruction (0) or a letter (1)?\n" +
            "• RW: write to the display (0), or read from it (1)?\n" +
            "• E, enable: when it goes from 1 to 0, the display takes the byte.",
            "2. First four instructions, to set it up: 00111000 is eight wires and two lines, 00001110 turns it on with a cursor, 00000110 moves the cursor to the right after each letter, and 00000001 clears it, because Reset starts the processor again but not the display. " +
            "Each of them goes on port B, and then E goes on and off.",
            "3. Then the letter, with RS on. Every letter has a number, which nearly all computers agree on: H is 72. The assembler knows them, so you can write 'H'.",
        ],
        [
            "4. The program is long for one letter, and does the same thing five times over. In the next lesson that gets better. Click Reset, and see how long it takes with this slow clock.",
            "YOUR TURN. Make it say Hi.\n\nCopy the lines that send the H, put the copy below them, and change the letter. Then Program chip, and Reset.",
        ]);
        p.Answer("before done: come lda #'i', sta PORTB, lda #(RS | E), sta PORTA, lda #RS and sta PORTA. They are the same six lines as for the H.");
        return b.Circuit;
    }

    private const string DisplayNames = """
        PORTB = $6000       ; the byte for the display
        PORTA = $6001       ; its top three pins are E, RW and RS
        DDRB  = $6002
        DDRA  = $6003

        E  = %10000000      ; take it, when this goes off
        RW = %01000000      ; read from the display
        RS = %00100000      ; a letter, not an instruction
        """;

    private const string LetterProgram = $$"""
        ; One letter on the display.

        {{DisplayNames}}

          .org $8000

        start:
          lda #%11111111    ; port B: all outputs
          sta DDRB
          lda #%11100000    ; port A: the top three are outputs
          sta DDRA

          lda #%00111000    ; eight wires, two lines
          sta PORTB
          lda #E            ; E on
          sta PORTA
          lda #0            ; E off: the display takes it
          sta PORTA

          lda #%00001110    ; display on, cursor on
          sta PORTB
          lda #E
          sta PORTA
          lda #0
          sta PORTA

          lda #%00000110    ; move right after each letter
          sta PORTB
          lda #E
          sta PORTA
          lda #0
          sta PORTA

          lda #%00000001    ; clear it
          sta PORTB
          lda #E
          sta PORTA
          lda #0
          sta PORTA

          lda #'H'          ; the letter, with RS on
          sta PORTB
          lda #(RS | E)
          sta PORTA
          lda #RS
          sta PORTA

        done:
          jmp done

          .org $fffc
          .word start
          .word $0000
        """;

    private static Circuit LessonStack()
    {
        var (b, p, _) = ComputerPage(8, new ComputerPlan { Program = StackProgram, RamSelected = false },
            "Write a thing once and use it often: that is a subroutine. But when it is done, how does the processor know where it was?");

        p.Columns(
        [
            "1. The program. Its two subroutines are instruction and letter, each written once. jsr letter means jump to subroutine: go there. rts, return from subroutine, means go back. " +
            "The four lines above done are all it takes to say Hi.",
            "2. Back to where? jsr writes that down first: the address where it was, two bytes. rts reads them again. The place for this is the stack, at 0100 to 01FF. " +
            "Like a pile of plates, what went on last comes off first, so a subroutine can use another. SP, the stack pointer, says how high the pile is.",
            "3. A ROM cannot be written to, so this needs the new chip: a RAM, with the addresses 0000 to 3FFF. It listens while CS is low, and WE, on the processor's read/write pin, says which it is. " +
            "One more gate looks after CS: A15 off, and only while the clock is high, when address and data have settled.",
        ],
        [
            "YOUR TURN. The display stays empty. Click the processor, then Reset. The program begins well enough, but after its first jsr and rts it has lost its way.\n\n" +
            "The RAM is not listening, so what was written down is gone. A red wire holds its CS (pin 20, the top of column 30) high. Take that away, and join CS to pin 6 of the decoder, " +
            "the bottom of column 47. Then Reset.",
            "When it works, change the program: with subroutines, a longer word is only two lines for each letter.\n\nThe clock is now 1,000 ticks a second, too fast to follow. " +
            "Choose a lower Speed in the toolbar to see SP go down by two with each jsr, and up again.",
        ]);
        p.Answer("click the red wire at the top of column 30 on the middle board and press Delete, then run a wire from I47 to C30.");
        return b.Circuit;
    }

    /// <summary>Sets the display up without asking whether it is ready: at 1 kHz it always is.</summary>
    private const string StackProgram = $$"""
        ; Hi, with subroutines.

        {{DisplayNames}}

          .org $8000

        start:
          ldx #$ff          ; the stack begins at 01FF
          txs
          lda #%11111111    ; port B: all outputs
          sta DDRB
          lda #%11100000    ; port A: the top three are outputs
          sta DDRA

          lda #%00111000    ; eight wires, two lines
          jsr instruction
          lda #%00001110    ; display on, cursor on
          jsr instruction
          lda #%00000110    ; move right after each letter
          jsr instruction
          lda #%00000001    ; clear the display
          jsr instruction

          lda #'H'
          jsr letter
          lda #'i'
          jsr letter

        done:
          jmp done

        ; Sends the instruction in A to the display.
        instruction:
          sta PORTB
          lda #E            ; E on, then off
          sta PORTA
          lda #0
          sta PORTA
          rts

        ; Shows the letter in A.
        letter:
          sta PORTB
          lda #(RS | E)
          sta PORTA
          lda #RS
          sta PORTA
          rts

          .org $fffc
          .word start
          .word $0000
        """;

    private static Circuit LessonHello()
    {
        var (b, p, _) = ComputerPage(9, new ComputerPlan { Program = ExampleRoms.HelloWorld.Source },
            "The computer is complete. What is left is to use it well: one loop that shows a message of any length.");

        p.Columns(
        [
            "1. The message is in the ROM too, behind the program: .asciiz puts the letters there, one byte each, and a 0 after the last.",
            "2. The loop at print. lda message,x means: load A from the address of message, plus X. X starts at 0 and inx adds 1 to it, so A gets one letter after another.",
            "3. The end. Loading also tells the processor whether the byte was 0. beq, branch if equal, is the opposite of bne: at the 0 it goes to loop, and the message is over.",
        ],
        [
            "4. Are you ready? The display needs some time for each byte, and a faster processor would be too quick for it. So lcd_wait asks: it turns port B round to read, and as long as the top bit is 1, " +
            "the display is busy. pha and pla put A on the stack and take it back, so that the letter is still there afterwards.",
            "YOUR TURN. First change the message to anything you like, up to 16 letters.\n\nThen use the second line. The instruction 11000000 moves the cursor to its start. After that you need a second message, and a second loop to print it. " +
            "Mind the beq in the first loop: it must go to your new lines, not past them.",
        ]);
        p.Answer("change beq loop to beq second. Then, above loop:, write\n" + SecondLine + "\nand below message, name: .asciiz \"what you like\"");
        return b.Circuit;
    }

    /// <summary>The answer to the ninth lesson.</summary>
    internal const string SecondLine = """
          second:
            lda #%11000000
            jsr lcd_instruction
            ldx #0
          print2:
            lda name,x
            beq loop
            jsr print_char
            inx
            jmp print2
        """;

    private static Circuit LessonInterrupt()
    {
        var (b, p, c) = ComputerPage(10, new ComputerPlan { Program = InterruptProgram, Interrupts = true },
            "A program that keeps asking whether a button is down has no time for anything else, and may still miss it. Better if the button can call.");
        c.Router.Join("Orange", Button(b, c.Router, c.Bottom!, 25, "Press me", activeLow: true), c.Via!.PinNumber(40));

        p.Columns(
        [
            "1. The program does nothing but show a number, over and over: look at the lines from loop on. They do not ask about the button anywhere.",
            "2. An interrupt. When the processor's pin IRQ goes low, it finishes its instruction, writes down on the stack where it was, and goes to the address at FFFE and FFFF. " +
            "There is a short program, irq, that adds 1 to the number. rti, return from interrupt, goes back, and the program never knows that it was away.",
            "3. The button is on pin CA1 of the 65C22, which watches it. In the program, storing 10000010 in IER asks it to call when that pin goes low, and cli lets the processor listen. " +
            "It goes on calling until it is told that it was heard: that is what storing in IFR is for, in irq.",
        ],
        [
            "YOUR TURN. Press the button: nothing. Click the 65C22 and look at Interrupts in the panel: the first number is 82 and no longer 00, so it has noticed, and is calling. But its pin IRQ (21, the top of column 22) goes nowhere.\n\n" +
            "Join it to the processor's IRQ, pin 4, the bottom of column 6 on the top board. A resistor to + keeps that pin high as long as nobody calls.",
            "A real button bounces: its contacts touch several times in a few thousandths of a second, and so it may count two or three for one press. The buttons here do not.",
            "What now? The example 6502 Computer: Hello, World is this same machine. The one that learns, under Neural Networks, has a longer program to read. Or write a game: you have a display, a button, and 16,384 bytes of memory.",
        ]);
        p.Answer("C22 on the bottom board to I6 on the top one. If you had pressed the button before, the number goes up as soon as the wire is in.");
        return b.Circuit;
    }

    private const string InterruptProgram = """
        ; Counts how often a button is pressed, by interrupt.

        PORTB = $6000       ; the byte for the display
        PORTA = $600f       ; port A again, without a word to CA1 (6001 would cancel its call)
        DDRB  = $6002
        DDRA  = $6003
        IFR   = $600d       ; what the 65C22 calls for
        IER   = $600e       ; and what it may call for

        E  = %10000000      ; take it, when this goes off
        RS = %00100000      ; a letter, not an instruction

        number = $0200      ; in the RAM

          .org $8000

        start:
          ldx #$ff          ; the stack begins at 01FF
          txs
          lda #%11111111    ; port B: all outputs
          sta DDRB
          lda #%11100000    ; port A: the top three are outputs
          sta DDRA
          lda #0
          sta number

          lda #%00111000    ; eight wires, two lines
          jsr instruction
          lda #%00001100    ; display on, no cursor
          jsr instruction
          lda #%00000110    ; move right after each letter
          jsr instruction
          lda #%00000001    ; clear the display
          jsr instruction

          lda #%10000010    ; call when CA1 goes low
          sta IER
          cli               ; and listen

        loop:
          lda #%10000000    ; back to the first place
          jsr instruction
          lda number
          ora #'0'          ; 0 to 9 as a letter
          jsr letter
          jmp loop

        ; The button was pressed.
        irq:
          pha               ; keep A for the program
          lda number
          inc
          cmp #10           ; after 9 comes 0
          bne keep
          lda #0
        keep:
          sta number
          lda #%00000010    ; heard: CA1 can stop calling
          sta IFR
          pla
          rti

        ; Sends the instruction in A to the display.
        instruction:
          sta PORTB
          lda #E            ; E on, then off
          sta PORTA
          lda #0
          sta PORTA
          rts

        ; Shows the letter in A.
        letter:
          sta PORTB
          lda #(RS | E)
          sta PORTA
          lda #RS
          sta PORTA
          rts

          .org $fffc
          .word start
          .word irq         ; where an interrupt goes
        """;
}
