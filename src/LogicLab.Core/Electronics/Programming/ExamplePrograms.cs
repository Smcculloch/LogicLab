namespace LogicLab.Core.Electronics.Programming;

public sealed record ExampleProgram(string Name, string Description, string Source);

/// <summary>Ready-made programs for the HT46R47, offered in the program editor.</summary>
public static class ExamplePrograms
{
    public static ExampleProgram Default => All[0];

    /// <summary>
    /// The advent calendar's "heads or tails" game. The kit's chip comes with its games already in ROM and the wiring
    /// picks one; this program does what that game does, so the same board behaves the same here.
    /// </summary>
    public static ExampleProgram HeadsOrTails { get; } = new("Heads or tails (kit game)",
        "A red and a green LED in series across the battery, PA0 between them. They flicker until the button on PB2 stops them on one colour.",
        """
        ' Heads or tails, as the games kit's chip plays it.
        ' The red and the green LED are in series across the battery, and
        ' PA0 (pin 4) is joined to the point between them. PA0 high lights
        ' the green LED (the red one has no voltage left); PA0 low lights the
        ' red one. Switching PA0 every 2 ms makes both flicker too fast to see.
        ' Hold the button (PB2, pin 6, to VSS) and the flicker stops on
        ' whichever colour was on: nobody can time that, so it is pure luck.
        pullup PB2
        low PA0
        do
          if PB2 = 1 then
            toggle PA0
          end if
          wait 2
        loop
        """);

    /// <summary>The advent calendar's slot machine with four LEDs, as <see cref="HeadsOrTails"/> describes.</summary>
    public static ExampleProgram SlotMachine { get; } = new("Slot machine (kit game)",
        "Four LEDs on PA0-PA3 spin like the reels of a slot machine. Hold the button on PB2 to stop them; all four off wins.",
        """
        ' Slot machine with four LEDs, as the games kit's chip plays it.
        ' LEDs on PA3, PA2, PA1 and PA0 (pins 1-4), each to the minus rail.
        ' A counter runs through 0-15 every 16 ms and PA shows it in binary,
        ' so each LED blinks at its own speed, like the reels of a slot
        ' machine, far too fast to follow.
        ' Hold the button (PB2, pin 6, to VSS) to stop the reels. The aim is
        ' to stop them with all four LEDs off (0000): one chance in 16.
        pullup PB2
        PA = 0
        reels = 0
        do
          if PB2 = 1 then
            reels = (reels + 1) & 15
            PA = reels
          end if
          wait 1
        loop
        """);

    public static IReadOnlyList<ExampleProgram> All { get; } =
    [
        new("Light chaser (resistor picks the pattern)",
            "Eight LEDs on PA0-PA7. The voltage on PB0/AN0 chooses one of four patterns, like a kit's program-select resistor.",
            """
            ' HT46R47 light chaser
            ' Eight LEDs on PA0-PA7, each through a 220 ohm resistor to VSS.
            ' Two resistors on PB0/AN0 make a voltage divider. The chip measures
            ' that voltage with its A/D converter and it picks the light pattern,
            ' just like the program-select resistor on a kit:
            '   AN0 near 0 V          -> running light
            '   AN0 about 1/3 of VDD  -> back and forth
            '   AN0 about 2/3 of VDD  -> fill up, then empty
            '   AN0 near VDD          -> all LEDs flash

            const SPEED = 120          ' milliseconds per step

            PA = 0                     ' all eight PA pins become outputs, LEDs off

            do
              mode = adc(0) * 4 / 512  ' 9-bit reading (0-511) becomes 0-3
              if mode = 0 then
                gosub running
              elseif mode = 1 then
                gosub bounce
              elseif mode = 2 then
                gosub fill
              else
                gosub flash
              end if
            loop

            sub running
              for i = 0 to 7
                PA = 1 << i
                wait SPEED
              next
            end sub

            sub bounce
              for i = 0 to 7
                PA = 1 << i
                wait SPEED
              next
              for i = 6 to 1 step -1
                PA = 1 << i
                wait SPEED
              next
            end sub

            sub fill
              for i = 1 to 8
                PA = (1 << i) - 1
                wait SPEED
              next
              for i = 7 to 0 step -1
                PA = (1 << i) - 1
                wait SPEED
              next
            end sub

            sub flash
              PA = 0xFF
              wait SPEED * 2
              PA = 0
              wait SPEED * 2
            end sub
            """),

        new("Blink",
            "The classic first program: an LED on PA0 blinks once a second.",
            """
            ' Blink an LED on PA0 (pin 4) once a second.
            do
              high PA0
              wait 500
              low PA0
              wait 500
            loop
            """),

        new("Button counter",
            "Counts presses of a button on PB1 and shows the count in binary on PA0-PA7.",
            """
            ' Count button presses and show the count in binary on PA0-PA7.
            ' Wire a push button from PB1 (pin 7) to VSS. The pull-up resistor
            ' holds PB1 high (1) until the button pulls it low (0).
            pullup PB1
            PA = 0
            count = 0
            do
              if PB1 = 0 then
                count = count + 1
                PA = count
                wait 30                 ' let the contacts stop bouncing
                while PB1 = 0           ' wait until the button is released
                wend
                wait 30
              end if
            loop
            """),

        new("Breathing LED (PWM)",
            "Fades an LED on PD0 up and down with the chip's PWM generator.",
            """
            ' Fade an LED on PD0/PWM (pin 10) up and down.
            ' PWM switches the pin on and off thousands of times a second;
            ' the longer it stays on, the brighter the LED looks.
            do
              for level = 0 to 255 step 5
                pwm level
                wait 12
              next
              for level = 255 to 0 step -5
                pwm level
                wait 12
              next
            loop
            """),

        new("Bar graph (A/D)",
            "Reads a voltage on PB0/AN0 (from a potentiometer) and lights PA0-PA7 like a bar graph.",
            """
            ' Turn a potentiometer wired to PB0/AN0 and watch the bar grow.
            do
              level = adc(0)            ' 0 (0 V) to 511 (VDD)
              bars = level * 9 / 512    ' 0 to 8 LEDs
              PA = (1 << bars) - 1
              wait 20
            loop
            """),

        new("Pattern table",
            "Plays a light pattern stored in a table, the way real firmware keeps data in ROM.",
            """
            ' A table is a list of constants stored in the chip's program ROM.
            table pattern = 0b10000001, 0b01000010, 0b00100100, 0b00011000,
                            0b00100100, 0b01000010
            do
              for i = 0 to 5
                PA = pattern(i)
                wait 150
              next
            loop
            """),

        HeadsOrTails,
        SlotMachine,
    ];
}
