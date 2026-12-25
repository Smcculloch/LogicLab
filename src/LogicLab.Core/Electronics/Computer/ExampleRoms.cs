namespace LogicLab.Core.Electronics.Computer;

/// <summary>A 6502 program offered in the EEPROM's program editor.</summary>
public sealed record RomExample(string Name, string Description, string Source);

/// <summary>
/// Example programs for the breadboard 6502 computer, written for its memory map: RAM at $0000-$3FFF, the 65C22 VIA at
/// $6000-$600F, and the EEPROM at $8000-$FFFF (so the reset vector at $FFFC is in the EEPROM).
/// </summary>
public static class ExampleRoms
{
    public static RomExample Default => HelloWorld;

    public static IReadOnlyList<RomExample> All => [HelloWorld, Leds];

    public static readonly RomExample HelloWorld = new("Hello, world", "Prints a message on the 16x2 LCD, driven through the VIA.", """
        ; Hello, world on a 16x2 LCD.
        ; The LCD's data lines D0-D7 are on the VIA's port B, and its control lines on port A:
        ; PA7 = E (enable), PA6 = RW (read/write), PA5 = RS (register select).

        PORTB = $6000
        PORTA = $6001
        DDRB  = $6002
        DDRA  = $6003

        E  = %10000000
        RW = %01000000
        RS = %00100000

          .org $8000

        reset:
          ldx #$ff          ; the stack starts at the top of page 1
          txs

          lda #%11111111    ; port B: all eight pins are outputs
          sta DDRB
          lda #%11100000    ; port A: the top three pins are outputs
          sta DDRA

          lda #%00111000    ; function set: 8-bit interface, two lines, 5x8 dots
          jsr lcd_instruction
          lda #%00001110    ; display on, cursor on, no blinking
          jsr lcd_instruction
          lda #%00000110    ; entry mode: move the cursor right after each character
          jsr lcd_instruction
          lda #%00000001    ; clear the display
          jsr lcd_instruction

          ldx #0
        print:
          lda message,x     ; the next character, or 0 at the end
          beq loop
          jsr print_char
          inx
          jmp print

        loop:
          jmp loop          ; nothing more to do

        message: .asciiz "Hello, world!"

        ; Waits until the LCD has finished its last instruction: it says so by clearing D7 (the busy flag).
        lcd_wait:
          pha
          lda #%00000000    ; port B: inputs, so the LCD can answer on them
          sta DDRB
        lcd_busy:
          lda #RW
          sta PORTA
          lda #(RW | E)     ; read the busy flag and address
          sta PORTA
          lda PORTB
          and #%10000000
          bne lcd_busy

          lda #RW
          sta PORTA
          lda #%11111111    ; port B: outputs again
          sta DDRB
          pla
          rts

        ; Sends the instruction in A to the LCD.
        lcd_instruction:
          jsr lcd_wait
          sta PORTB
          lda #0            ; RS, RW and E low: an instruction, written
          sta PORTA
          lda #E            ; pulse E: the LCD takes the byte when E falls
          sta PORTA
          lda #0
          sta PORTA
          rts

        ; Shows the character in A at the cursor.
        print_char:
          jsr lcd_wait
          sta PORTB
          lda #RS           ; RS high: a character, not an instruction
          sta PORTA
          lda #(RS | E)
          sta PORTA
          lda #RS
          sta PORTA
          rts

          .org $fffc
          .word reset       ; where the 6502 starts after a reset
          .word $0000       ; where it goes on an interrupt (unused)
        """);

    public static readonly RomExample Leds = new("LED light chase", "Rotates a pattern of lights across eight LEDs on the VIA's port B.", """
        ; Eight LEDs on the VIA's port B (each through a resistor to ground).
        ; The 6502 rotates a pattern through the accumulator and writes it to the port, over and over.

        PORTB = $6000
        DDRB  = $6002

          .org $8000

        reset:
          lda #%11111111    ; port B: all eight pins are outputs
          sta DDRB
          lda #%01010000    ; the starting pattern

        loop:
          ror               ; rotate right, through the carry flag
          sta PORTB
          jmp loop

          .org $fffc
          .word reset
          .word $0000
        """);
}
