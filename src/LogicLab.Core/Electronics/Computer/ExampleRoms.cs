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

    public static IReadOnlyList<RomExample> All => [HelloWorld, Leds, Echo, Monitor, Neuron];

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

    public static readonly RomExample Echo = new("Serial: say it back", "Greets you on a serial terminal, and sends back what you type.", """
        ; Says hello on a serial terminal, and then sends back every character that you type.
        ; Lights on the VIA's port B show the code of the last one.
        ;
        ; The serial port is a 65C51 at $5000. Its four registers:
        DATA    = $5000     ; read: the character that came in. write: send a character
        STATUS  = $5001     ; bit 3 is 1 when a character has come in. write anything: reset the port
        COMMAND = $5002
        CONTROL = $5003

        PORTB = $6000
        DDRB  = $6002

          .org $8000

        reset:
          ldx #$ff          ; the stack starts at the top of page 1
          txs
          sta STATUS        ; reset the serial port: any value will do
          lda #%00010110    ; 300 baud, by its own crystal, 8 bits, 1 stop bit
          sta CONTROL
          lda #%00001011    ; ready, no interrupts, no parity
          sta COMMAND

          lda #%11111111    ; port B: all eight pins are outputs
          sta DDRB
          stz PORTB

          ldx #0
        print:
          lda hello,x       ; the next character, or 0 at the end
          beq loop
          jsr send
          inx
          jmp print

        loop:
          jsr receive
          sta PORTB
          jsr send          ; the terminal shows only what comes back
          cmp #$0d          ; Enter goes to the start of the line...
          bne loop
          lda #$0a          ; ...and this to the next one
          jsr send
          jmp loop

        hello: .byte "Hello! Type something.", $0d, $0a, 0

        ; Sends the character in A, and waits until it has gone. This chip cannot tell when that is, so count:
        ; ten bits at 300 baud take 33 ms, which is 33 cycles of a 1 kHz clock. A faster clock needs a longer wait.
        send:
          sta DATA
          ldy #8            ; 8 times round, 5 cycles each
        wait:
          dey
          bne wait
          rts

        ; Waits for a character, and returns with it in A.
        receive:
          lda STATUS
          and #%00001000
          beq receive
          lda DATA
          rts

          .org $fffc
          .word reset
          .word $0000
        """);

    public static readonly RomExample Monitor = new("Serial: memory monitor", "Looks at memory, changes it and runs programs, by commands typed on a serial terminal.", """
        ; A monitor: the program that early computers started with, before there was anything else to run.
        ; Type a command and Enter. Numbers are hexadecimal.
        ;
        ;   r 8000         read eight bytes from $8000 on. Just r goes on from there
        ;   w 1000 a9 ff   write bytes from $1000 on
        ;   g 1000         go: run the program at $1000, until its rts
        ;
        ; The serial port is a 65C51 at $5000. Its four registers:
        DATA    = $5000     ; read: the character that came in. write: send a character
        STATUS  = $5001     ; bit 3 is 1 when a character has come in. write anything: reset the port
        COMMAND = $5002
        CONTROL = $5003

        value   = $00       ; a number that was typed, low byte first
        address = $02       ; where the next byte is read or written
        digits  = $04       ; how many digits the number had
        line    = $0200     ; the command

          .org $8000

        reset:
          ldx #$ff          ; the stack starts at the top of page 1
          txs
          sta STATUS        ; reset the serial port: any value will do
          lda #%00010110    ; 300 baud, by its own crystal, 8 bits, 1 stop bit
          sta CONTROL
          lda #%00001011    ; ready, no interrupts, no parity
          sta COMMAND
          stz address
          stz address+1

        ; ---- Reading a command ----

        prompt:
          jsr new_line
        ready:
          lda #'>'
          jsr send
          ldx #0

        key:
          jsr receive
          cmp #$0d          ; Enter
          beq enter
          cmp #$08          ; Backspace
          beq rub_out
          cmp #$7f          ; some terminals send this for it
          beq rub_out
          cpx #38           ; the line is full
          beq key
          sta line,x
          inx
          jsr send
          bra key

        rub_out:
          cpx #0
          beq key
          dex
          lda #$08          ; back, a space over the character, and back again
          jsr send
          lda #' '
          jsr send
          lda #$08
          jsr send
          bra key

        enter:
          stz line,x        ; 0 marks the end
          jsr new_line
          ldx #1            ; what follows the first letter
          lda line
          beq ready
          cmp #'r'
          beq read
          cmp #'w'
          beq write
          cmp #'g'
          bne unknown
          jmp go            ; too far away for a branch
        unknown:
          lda #'?'
          jsr send
          jmp prompt

        ; ---- The commands ----

        read:
          jsr number
          bcc show          ; no address: go on from the last one
          jsr use_as_address
        show:
          lda address+1
          jsr print_byte
          lda address
          jsr print_byte
          lda #':'
          jsr send
          ldx #8
        next:
          lda #' '
          jsr send
          lda (address)
          jsr print_byte
          jsr step
          dex
          bne next
          jmp prompt

        write:
          jsr number
          bcc unknown
          jsr use_as_address
        more:
          jsr number
          bcc written       ; no more bytes
          lda value
          sta (address)
          jsr step
          bra more
        written:
          jmp ready

        go:
          jsr number
          bcc unknown
          jsr call
          jmp prompt
        call:
          jmp (value)       ; its rts comes back to go

        use_as_address:
          lda value
          sta address
          lda value+1
          sta address+1
          rts

        step:
          inc address
          bne stepped
          inc address+1
        stepped:
          rts

        ; ---- Numbers ----

        ; Reads a number at position X of the line. The carry says whether there was one.
        number:
          stz value
          stz value+1
          stz digits
        blank:
          lda line,x
          cmp #' '
          bne digit
          inx
          bra blank
        digit:
          lda line,x
          cmp #'0'
          bcc number_done
          cmp #'9'+1
          bcc have_digit
          ora #%00100000    ; a capital letter becomes a small one
          cmp #'a'
          bcc number_done
          cmp #'f'+1
          bcs number_done
          adc #9            ; 'a' is $61: now the low half is ten
        have_digit:
          and #%00001111
          asl value         ; make room: four bits to the left
          rol value+1
          asl value
          rol value+1
          asl value
          rol value+1
          asl value
          rol value+1
          ora value
          sta value
          inc digits
          inx
          bra digit
        number_done:
          lda digits
          cmp #1            ; carry set if there was at least one digit
          rts

        ; Shows the byte in A as two digits.
        print_byte:
          pha
          lsr
          lsr
          lsr
          lsr
          jsr print_digit
          pla
          and #%00001111
        print_digit:
          cmp #10
          bcc below_ten
          adc #6            ; from after '9' to 'A': the carry is one more
        below_ten:
          adc #'0'
          jmp send

        ; ---- The serial port ----

        new_line:
          lda #$0d          ; to the start of the line
          jsr send
          lda #$0a          ; and one down
                            ; no rts: go on with send, which returns for both
        ; Sends the character in A, and waits until it has gone. This chip cannot tell when that is, so count:
        ; ten bits at 300 baud take 33 ms, which is 33 cycles of a 1 kHz clock. A faster clock needs a longer wait.
        send:
          sta DATA
          ldy #8            ; 8 times round, 5 cycles each
        wait:
          dey
          bne wait
          rts

        ; Waits for a character, and returns with it in A.
        receive:
          lda STATUS
          and #%00001000
          beq receive
          lda DATA
          rts

          .org $fffc
          .word reset
          .word $0000
        """);

    public static readonly RomExample Neuron = new("A neuron that learns", "Finds the weights of a neuron from the right answers, set on four switches, and shows them on the LCD.", """
        ; A neuron that learns.
        ; It has two inputs, A and B, and fires when  A * weight A + B * weight B  is more than its threshold.
        ; Four switches on port A say what it should do for each combination of A and B. It tries them in turn,
        ; and after every mistake it changes its numbers a little.
        ;
        ; The LCD is wired as for Hello, world. Port A has the switches too, and a light:
        ; PA0 neither, PA1 only B, PA2 only A, PA3 both, PA4 the light.

        PORTB = $6000
        PORTA = $6001
        DDRB  = $6002
        DDRA  = $6003

        E  = %10000000
        RW = %01000000
        RS = %00100000
        LIGHT = %00010000

        weight_a  = $00     ; what it learns: three small numbers, which may be negative
        weight_b  = $01
        threshold = $02

        example   = $03     ; the combination to try: bit 1 is A, bit 0 is B
        sum       = $04
        answer    = $05     ; 1 if it fired
        error     = $06     ; 0 if that was right, 1 if it should have fired, -1 if it should not
        mistakes  = $07     ; in this round
        rounds    = $08     ; how many rounds it took, counted in tens
        learned   = $09     ; LIGHT after a round without mistakes, or else 0

          .org $8000

        reset:
          ldx #$ff          ; the stack starts at the top of page 1
          txs
          stz weight_a      ; it knows nothing yet
          stz weight_b
          stz threshold
          stz rounds
          stz learned

          lda #%11111111    ; port B: all eight pins are outputs
          sta DDRB
          lda #%11110000    ; port A: the LCD and the light are outputs, the switches inputs
          sta DDRA
          lda #%00111000    ; function set: 8-bit interface, two lines, 5x8 dots
          jsr lcd_instruction
          lda #%00001100    ; display on, no cursor
          jsr lcd_instruction
          lda #%00000110    ; entry mode: move right after each character
          jsr lcd_instruction
          lda #%00000001    ; clear the display
          jsr lcd_instruction

        ; ---- A round: each of the four examples once ----

        round:
          stz mistakes
          stz example
          lda learned
          bne show          ; it knows this already: stop counting
          lda rounds
          cmp #$99
          beq show
          sed               ; one more round, in tens
          clc
          adc #1
          sta rounds
          cld
        show:
          jsr show_numbers

        try:
          ; Add up the weights of the inputs that are on.
          lda example
          and #%10          ; is A on? If not, this leaves 0
          beq a_is_off
          lda weight_a
        a_is_off:
          sta sum
          lda example
          and #%01          ; the same for B
          beq b_is_off
          lda weight_b
        b_is_off:
          clc
          adc sum
          sta sum

          ; Fire if the sum is more than the threshold.
          stz answer
          sec
          lda threshold
          sbc sum           ; negative if the sum is more
          bpl compare
          inc answer

          ; What should it have been?
        compare:
          ldx example
          lda PORTA
          and switch,x
          beq wanted        ; 0: it should not fire
          lda #1
        wanted:
          sec
          sbc answer
          sta error
          jsr show_try

          lda error
          beq next          ; right: change nothing

          ; Learn. If it should have fired, make that easier: a lower threshold, and more weight for the
          ; inputs that were on. If it should not have fired, the error is -1 and all goes the other way.
          sec
          lda threshold
          sbc error
          sta threshold
          lda example
          and #%10
          beq a_was_off     ; an input that was off had no part in it
          clc
          lda weight_a
          adc error
          sta weight_a
        a_was_off:
          lda example
          and #%01
          beq b_was_off
          clc
          lda weight_b
          adc error
          sta weight_b
        b_was_off:
          inc mistakes
          lda learned
          beq still_learning
          stz learned       ; the switches have changed: start counting again
          lda #1
          sta rounds
        still_learning:
          jsr show_numbers

        next:
          inc example
          lda example
          cmp #4
          bne try
          lda mistakes
          beq faultless
          jmp round
        faultless:
          lda #LIGHT        ; a whole round without a mistake
          sta learned
          sta PORTA
          jmp round

        switch: .byte %0001, %0010, %0100, %1000

        ; ---- The display ----

        ; The first line: "A+2 B+1 T+2  #06".
        show_numbers:
          lda #%10000000    ; go to the first line
          jsr lcd_instruction
          lda #"A"
          jsr print_char
          lda weight_a
          jsr print_number
          lda #"B"
          jsr print_char
          lda weight_b
          jsr print_number
          lda #"T"
          jsr print_char
          lda threshold
          jsr print_number
          lda #" "
          jsr print_char
          lda #"#"
          jsr print_char
          lda rounds
          lsr               ; the first digit is in the upper four bits
          lsr
          lsr
          lsr
          ora #"0"
          jsr print_char
          lda rounds
          and #%00001111
          ora #"0"
          jmp print_char    ; and return from there

        ; The second line: "only B  0  right".
        show_try:
          lda #%11000000    ; go to the second line
          jsr lcd_instruction
          ldx example
          lda names,x
          tax
          jsr print_text
          lda answer
          ora #"0"
          jsr print_char
          ldx #(is_right - texts)
          lda error
          beq print_text
          ldx #(is_wrong - texts)

        ; Shows the text that starts X characters into the texts, up to a 0.
        print_text:
          lda texts,x
          beq printed
          jsr print_char
          inx
          jmp print_text
        printed:
          rts

        texts:
        neither:  .asciiz "neither "
        only_b:   .asciiz "only B  "
        only_a:   .asciiz "only A  "
        both:     .asciiz "both    "
        is_right: .asciiz "  right"
        is_wrong: .asciiz "  wrong"

        names: .byte neither - texts, only_b - texts, only_a - texts, both - texts

        ; Shows the number in A, from -9 to 9, with its sign and a space.
        print_number:
          tay
          bmi negative
          lda #"+"
          jsr print_char
          tya
          jmp digit
        negative:
          lda #"-"
          jsr print_char
          tya
          eor #%11111111    ; the other way round: flip the bits and add 1
          inc
        digit:
          ora #"0"
          jsr print_char
          lda #" "

        ; Shows the character in A at the cursor. The LCD takes 37 microseconds for it, which is less than one
        ; tick of this clock, so there is no need to ask whether it is done.
        print_char:
          sta PORTB
          lda learned       ; keep the light as it is
          ora #RS           ; RS high: a character, not an instruction
          sta PORTA
          eor #E            ; pulse E: the LCD takes the byte when E falls
          sta PORTA
          eor #E
          sta PORTA
          rts

        ; Sends the instruction in A to the LCD, after waiting for it to finish the one before.
        lcd_instruction:
          pha
          stz DDRB          ; port B: inputs, so the LCD can answer on them
          lda learned
          ora #RW
          sta PORTA
          eor #E            ; read the busy flag, D7
          sta PORTA
        lcd_busy:
          lda PORTB
          bmi lcd_busy
          lda learned
          sta PORTA
          lda #%11111111    ; port B: outputs again
          sta DDRB
          pla
          sta PORTB
          lda learned       ; RS and RW low: an instruction, written
          eor #E
          sta PORTA
          eor #E
          sta PORTA
          rts

          .org $fffc
          .word reset       ; where the 6502 starts after a reset
          .word $0000       ; where it goes on an interrupt (unused)
        """);
}
