# LogicLab

A drag-and-drop logic and electronics sandbox. Build circuits from logic gates and chips (adders, ALU,
multiplexers, flip-flops, registers, counters, RAM), wire them up, and watch signals flow in real time.
Or build breadboard circuits from batteries, resistors, LEDs, transistors, 7400-series logic chips, a 555
timer, a programmable HT46R47 microcontroller, or a whole 6502 computer, and watch the voltages.

New to electronics or logic? Start with the courses in the Library, on the left: they begin with a single transistor and end with a computer.

Written in C# on .NET 10 with [Avalonia UI](https://avaloniaui.net/), so it runs on Windows, Linux and macOS.

![A lesson from the Breadboard course: a 555 timer blinking an LED, with a multimeter on its capacitor](docs/readme-breadboard.png)

| See inside a transistor | Build a 6502 computer |
| --- | --- |
| ![A lesson that shows the electrons in a transistor making a bridge as its switch is turned on](docs/readme-transistor.png) | ![A 6502 computer on three breadboards, showing Hello, world! on its display](docs/readme-6502.png) |

## Features

- **Three parts menus** on the left: **Gates** (AND, OR, NOT, NAND, NOR, XOR, XNOR, Buffer, switches,
  buttons, clock, DIP switches, LEDs, number display, 7-segment display, text notes) and **Chips**
  (half/full adder, 4-bit adder, adder/subtractor, comparator, multiplier, ALU, multiplexers,
  demultiplexer, decoders, priority encoder, 7-segment decoder, SR/D latches, D/JK/T flip-flops,
  register, counter, shift register, 16x4 and 256x8 RAM, 256x8 ROM) and **Breadboard** (below). The search box
  filters them all.
- **Your own chips**: build a circuit from gates and chips, then *File > Make Chip* (Ctrl+M) turns it, or just the parts
  you selected, into a chip. Switches, buttons and clocks become its inputs, LEDs and displays its outputs, named by
  their labels. It appears under *My Chips* in the Chips menu, for every circuit, and can go inside other chips.
  Double-click a chip to open its inside in a tab; saving that tab changes the chip in every open circuit, with the
  wires kept on the pins of the same name. A circuit file carries copies of the chips it uses, so it opens anywhere.
  (My Chips are ordinary `.logic` files in a `chips` folder beside the recent files.)
- **ROM and RAM**: type a ROM's bytes in hexadecimal in its properties. Both show the bytes around the current address.
- **Breadboard electronics**: battery, +V rail and ground symbols, resistor (with colour bands; type
  values like `4.7k`), potentiometer, capacitor, LED, diode, NPN/PNP transistors (S8050/S8550), N- and P-channel MOSFETs, push
  button, slide switch, two-way switch, voltmeter and multimeter. A MOSFET or a diode can also be shown as its inside, with electrons and
  holes that move with the current (*Show as* in its properties, in schematics). These are real analogue parts, solved like SPICE (modified nodal
  analysis with Newton-Raphson). Wires are coloured by voltage, terminals show their voltage on hover,
  capacitors charge over time, and parts warn about mistakes such as an LED with no resistor, a short
  circuit or a reversed supply. Select a part to see its voltages, currents and power. An LED can have a
  *Built-in resistor* (1 kΩ), like the LEDs in many kits, so it can go straight onto a battery or a chip pin.
- **HT46R47 microcontroller**: the Holtek 8-bit OTP chip in an 18-pin DIP, modelled on its datasheet:
  13 I/O pins with Schmitt-trigger inputs and pull-ups, a 4-channel A/D converter on PB0-PB3, PWM on PD0,
  RES pin, a six-level call stack and a 2.2-5.5 V supply. Unlike the real one-time-programmable chip, it
  can be reprogrammed as often as you like, in a small BASIC (`high PA0`, `wait 500`, `adc(0)`, `pwm`,
  `if`/`for`/`while`, subroutines, tables). Select the chip to see its program on the right, with the line
  it is running highlighted, its pins and its variables. Double-click it (or press *Edit program…*) to open
  the program editor, which checks your program as you type and includes example programs and a language
  reference. *Program chip* writes the program into the chip, and can be undone.
- **Logic chips on the breadboard**: the 7400 (NAND), 7402 (NOR), 7404 (NOT), 7408 (AND), 7432 (OR) and
  7486 (XOR) gate chips, the 7474 dual D and 7476 dual JK flip-flops, the 74161 4-bit counter, the 74283 4-bit
  adder, the 74157 multiplexer, the 74139 decoder, the 74173 and 74273 registers, the 74245 bus transceiver, the 74595 shift register and the NE555 timer, each a real DIP with the datasheet pinout. They need power on their VCC and GND pins and work
  from the voltages on their pins, so they share the breadboard with resistors, LEDs and transistors. Pick
  the *Logic family*: 74HC (CMOS, 2-6 V; an input left unconnected is flagged) or 74LS (TTL, as in Ben
  Eater's builds: 5 V, an open input reads high, and an output can only pull an LED up to about 2 V). The 555
  blinks at the rate its formula predicts. Select a chip to see what each pin does and whether it is high or
  low; chips warn about a missing or reversed supply, an output overloaded or shorted, an input stuck halfway,
  and gates wired into a loop that never settles.
- **An op-amp**, the LM324 (four amplifiers in a 14-pin DIP): a comparator on its own, an amplifier with feedback, a
  Schmitt trigger or an oscillator, and the artificial neurons of the *Neural Networks* examples.
- **A 6502 computer on breadboards**, as in Ben Eater's video series: the W65C02S processor, a 28C256 EEPROM, a
  62256 RAM, the W65C22S interface adapter (VIA) and a 16x2 character LCD with an HD44780 controller, plus the
  74HC00 that decodes the addresses. Every chip works from the voltages on its pins, one bus cycle per clock.
  Double-click the EEPROM to write its program in 6502 assembly (vasm syntax, as in the videos): it assembles
  as you type, and the panel follows the line the processor is running. *Save file* writes what is in the chip as
  a binary image or Intel HEX, the files a chip programmer takes, and *Load file* reads them, turning the bytes
  back into assembly you can read and change. Select the processor to see its
  registers and a bus monitor (address, read or write, data) for the last clock cycles. The LCD draws its
  characters dot by dot from the controller's own font, with contrast and backlight.
- **Real EEPROMs too**: *Write a real chip* puts the program into a 28C256 through an Arduino Uno or Nano and two
  74HC595s. LogicLab has the Arduino program, the shopping list and every wire. It writes only what differs, reads
  it all back to check, and can also bring what is in a chip onto the screen.
- **A serial port and a terminal** for it: the W65C51N with its crystal, and a screen and keyboard at the end of the
  line. Double-click the terminal and type to your computer. Every bit goes down the wire at the baud rate both
  ends are set to, so the oscilloscope shows it, and with different speeds you get nonsense, as on the bench.
- **Breadboard projects** (File > New Breadboard Project, Ctrl+Shift+N): lay a circuit out on real
  solderless breadboards and build it hole for hole on the bench. Boards come in the classic sizes (mini 170,
  starter 270, half 400 and full 830 holes, with power rails), and parts are drawn as the real thing at real
  size (one hole = 0.1 inch): resistors with colour bands, 5 mm LEDs that glow, TO-92 transistors, capacitors,
  trimmer pots, tactile buttons, slide switches, and the logic chips and HT46R47 as DIPs across the centre
  channel.
  A leg in a hole connects to every hole in that strip, just like the metal clips underneath, so moving a part
  re-wires it. Hover a hole to see its strip; drag from hole to hole for a jumper wire in the colour
  of your choice, bend it to route it around parts or along the board's edge, or drag its end to another hole. The battery holder sits
  beside the board with red and black leads; turn it on its side and set its *Lead order* so the leads don't
  cross. Resistors, capacitors, diodes and LEDs have a *Lead spacing* and a *Lead offset*, so their legs can
  reach holes further apart or lean across to the next column, as bent leads do on a real build. Select a part
  to see which holes its legs are in.
  Two legs in one hole, or a part only half plugged in, get a warning. Moving a board takes its parts along,
  and moving a part, a whole chip even, takes its jumper wires along to its new holes.
- **Workspace**: drag parts in (or click a part, then click the workspace), drag between pins to wire,
  live green/grey signal colouring, curved or straight wires, feedback wires that route around parts,
  zoom, scrolling with scroll bars, box selection, copy/paste/duplicate, rotate, unlimited undo/redo.
- **Displays**: wires always carry binary. The *Number Display* shows 1-8 bits as decimal (optionally signed two's complement),
  hexadecimal or binary, doing internally what a binary-to-BCD converter and digit decoders do in hardware.
  Its inputs can be on any side (*Inputs on*), with the digits upright.
- **Properties panel**: labels, gate input count (2-8), clock frequency, LED colour and built-in resistor,
  DIP width, lead spacing and offset, battery lead order, plus live pin values for the selection.
- **Simulation**: event-driven with gate delay, so latches and feedback loops behave like hardware.
  Breadboard circuits are solved like SPICE, with a sparse solver and time steps that lengthen while nothing changes
  fast, so a board full of logic chips (dozens of chips, hundreds of nodes) still runs in real time.
  Run/pause the clock, step one pulse, reset memory, speed multiplier, oscillation detection.
- **Files**: circuits save to readable JSON (`.logic`), including switch positions and memory contents.
  Export the circuit as a PNG image. **File > Open Recent** lists the last 10 files (stored in
  `%APPDATA%\LogicLab` on Windows, `~/.config/LogicLab` on Linux).
- **Truth tables, both ways**: Ctrl+T tries every combination of a circuit's switches (or of the inputs of the parts
  you selected) and lights up the row it is in now. File > New from Truth Table goes the other way: fill in what should
  come out, with an X where it does not matter, and get the formula and a circuit with as few gates as it can find, or
  one of nothing but NAND gates.
- **A build guide** (File > Build Guide) for any breadboard project, to build it for real: a shopping list with resistor
  colours, the wires to cut with their colours and lengths, and numbered steps that say what goes in which hole. Click a
  step to see it on the board and tick it off when it is done, or save the guide with a picture as a web page to print.
- **Nothing is lost**: LogicLab keeps a copy of unsaved work every few seconds. If it or the computer stops without
  warning, it offers to bring the work back when you start it again.
- **Verilog** (File > Export Verilog): write a circuit of gates and chips in the language that FPGAs and chip factories
  take. Its switches, buttons and clocks become input pins, its LEDs and displays output pins, and each chip of your own a
  module. Flip-flops you made out of gates are recognised and written as real ones, since the tools that make chips cannot
  work with gates in a loop. All 6502 examples can be exported too.
- **Tiny Tapeout**: have your own design made as a real chip. If a circuit fits on the pins of
  [Tiny Tapeout](https://tinytapeout.com), the export can also write the whole project they ask for: the Verilog with their
  pins, the description, and a test that compares the finished layout with what LogicLab does.
- **Tabs**: open several projects at once; the tab strip appears as soon as a second one is open.
  Each tab keeps its own undo history and view; only the visible tab's clocks run.
- **A multimeter like the one in your hand**: the UNI-T UT33A, with its dial, sockets, ranges and fuse. Turn the dial and
  the panel says how to measure: volts across a part, ohms with the power off, current through the meter. Put it across the
  battery on mA and its fuse blows, here at no cost.
- **Burnt-out LEDs**: give an LED too much current and it overheats, glowing hotter and hotter, then pops in a puff of
  smoke and stops working, as a real one does. Fix the circuit, then click *Replace LED* in the panel (or right-click
  the LED). Brief spikes do no harm. Untick Simulation > Parts Can Burn Out to get a warning only.
- **The Library** (Ctrl+L), beside the parts in the sidebar: every course and example by subject, with a search that looks
  through their descriptions too. Tick lessons off as you go, and it says which one is next, also the next time you start
  LogicLab. An open lesson's notes are shown there in full, with the answer kept back until you ask. Drag the sidebar's edge to make it wider, or hide it (Ctrl+B) to give the circuit more room.
- **Tutorials** (in the Library): five courses, 53 lessons in all, for a complete beginner, in the order to take them. Each lesson
  is a working circuit with notes beside the parts they explain, and ends in an exercise to finish yourself (the
  answer is there in small print). *Check my work* tries your circuit out and says what is right, or what is not right yet
  and where to look. It goes by what the circuit does, so any wiring that works will do.
  - *How a Transistor Works*: what a current is, why silicon is special, where N meets P, the transistor as a switch with no
    moving parts, its opposite twin, and how a few of them make NOT, NAND, NOR and AND. You see the electrons move, in a
    simplified picture that follows the circuit
  - *Logic Gates*: switches and lights, AND/OR/NOT, NAND/NOR/XOR, turning a sentence into gates, binary, adding,
    choosing (multiplexers and decoders), remembering (latches), clocks and flip-flops, counters and registers,
    an adding machine, and chips of your own
  - *Breadboard*: how the holes are joined, lighting an LED, volts, amps and ohms, using a real multimeter, buttons and switches, a dimmer,
    capacitors, the transistor, gates from transistors, gates on a chip, the 555 timer, and a counter you wire
    yourself
  - *Building Blocks on a Breadboard*: the parts of *Logic Gates* with real chips, first made of gates and then as the
    one chip that does the job: the gate chips, an adder, a multiplexer, a decoder, a latch, a flip-flop, a register, a
    counter and an adding machine
  - *Build a 6502 Computer*: Ben Eater's computer chip by chip. A processor that is fed the same byte for ever, stepping
    its clock by hand, a ROM, a first program in assembly language, lights, loops, a letter on a display, RAM and the
    stack, a whole message, and a button that interrupts
- Lessons and examples are yours to play with. The originals are part of the program, so nothing overwrites them:
  File > Start Lesson Again (or Start Example Again) puts one back as it was, and saving makes a copy of your own.
- **An oscilloscope** (View > Oscilloscope, F8) that draws up to eight signals over time, in both worlds: the 0s and 1s of
  gates and chips, and the voltages on a breadboard. Right-click a pin, a hole, a leg or a wire to put a probe on it. Each
  signal has its own numbered lane with its frequency and how much of the time it is high, or its lowest and highest
  voltage. A trigger holds a repeating signal still, and you can drag the picture back to see what happened earlier.
  Probes are saved with the circuit.
- **Examples**: about sixty more circuits to open and change, listed [below](#examples).

## Examples

They are on these shelves in the Library, under the courses.

**Gates, Adders & Memory**
- *Basic Gates*: a tour of the logic gates, NAND is universal, majority vote
- *Combinational Circuits*: half adder, full adder, 2-bit adder, 4-bit ripple-carry adder, 1-bit comparator, 2-to-1
  multiplexer, 2-to-4 decoder
- *Memory & Counting*: SR latch, 3-bit ripple counter

**Using Chips**
- 4-bit adder, counter, the bits of a counter on the oscilloscope, ALU playground
- *Accumulator*: the heart of a tiny processor
- *ROM Message*: a ROM that spells a word

**Breadboard Electronics** (drawn as schematics)
- LED and resistor, transistor switch, capacitor fade-out, two-transistor flasher
- *Kit Exercise 1*: the first circuit of an HT46R47 kit, where a button bypasses a resistor. One version has the kit's LED with
  1 kΩ built in, the other an ordinary LED, which needs 220 Ω in the button's path
- *HT46R47 Light Chaser*: a resistor on AN0 picks the pattern

**Gates on a Breadboard**
- *Transistors vs Chip*, for NOT, AND, OR, NAND and NOR: each gate built from transistors, beside the 74HC chip that does the
  same job. Both are driven by the same switches, so their LEDs always agree
- *AND Gate*: a 74HC08 with two buttons and an LED
- *Binary Counter*: a 555 ticking a 74LS161 that counts from 0 to 15 on four LEDs
- *555 on the Oscilloscope*: watch its capacitor fill and empty

**HT46R47 Kit** (laid out hole for hole as on the kit's 270-hole board)
- *Kit Exercise 1*, and the version with an ordinary LED
- *Heads or Tails*: a red and a green LED flicker until the button stops them on one colour
- *Slot Machine*: four LEDs spin like reels until the button stops them

The two games come from an electronic advent calendar, whose chip has them built in. Here it runs a ChipBASIC program that plays
the same game: select the chip to read it.

**Ben Eater's Builds**
- *Ben Eater's First Videos*: the 555 as an astable (blinking), a monostable (one pulse per press) and a bistable (set and
  reset buttons), the clock module they make together (automatic or stepped by hand), an SR latch, a D latch and a D flip-flop
- *Ben Eater's 8-Bit Computer*, so far: a JK flip-flop, a 4-bit adder made of gates, two registers on a bus, the ALU and the
  program counter

**6502 & Processors**
- *Hello, World*: the 6502 computer on three boards, printing to its LCD
- *Serial Terminal*: type to the 6502 computer over a serial line. It sends back what you type, and shows the bits of each character
- *Memory Monitor*: commands to look at the computer's memory, light its LEDs, and write and run a program byte by byte
- *8-Bit Processor*: made of 579 gates in chips inside chips, down to the NANDs of each flip-flop, with 25 instructions. It runs
  Fibonacci numbers, multiplying or prime numbers from a ROM you can change, and notes beside it explain how it works
- *6502 from Gates*: 2286 gates that do the same as the breadboard's 6502 in every clock cycle, with every instruction of the
  65C02, interrupts and decimal mode. It counts Fibonacci numbers laid open, with displays on its registers, and looks for prime
  numbers or throws dice as one chip in a small computer. A fourth version shares its pins out to fit on a Tiny Tapeout chip

**Neural Networks**
- *One Neuron*, from an LM324 op-amp: turn the knobs of its weights and threshold to make an OR gate into an AND gate
- *XOR Network*: three neurons in two layers do what one cannot
- *A Neuron That Learns*: a program on the 6502 computer. Set the right answers on four switches, and it finds the weights by itself
- *Multiply and Add*: the sum of a neuron in hardware, one input a click. Graphics chips have thousands of these

## Install

Download the latest installer (or a portable build for Windows or Linux) from the
[Releases page](https://github.com/Smcculloch/LogicLab/releases).

See [RELEASING.md](RELEASING.md) for how releases are published.

## Build and run

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```sh
dotnet run --project src/LogicLab.App
```

Open a file directly: `dotnet run --project src/LogicLab.App -- path/to/circuit.logic`

## Publish a standalone app

Self-contained single-file builds need no .NET install on the target machine:

```sh
# Windows
dotnet publish src/LogicLab.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/win-x64

# Linux
dotnet publish src/LogicLab.App -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/linux-x64
chmod +x publish/linux-x64/LogicLab
```

Use `linux-arm64`, `osx-arm64` or `osx-x64` for other platforms.

**Linux note:** desktop distributions already include everything needed. Minimal installs
(containers, WSL) may lack the X11 session libraries; on Debian/Ubuntu install them with
`sudo apt install libice6 libsm6` (Fedora: `sudo dnf install libICE libSM`).

## Controls

| Action | How |
| --- | --- |
| Place a part | Drag from the left panel, or click it then click the workspace (Shift+click places several) |
| Wire | Drag from one pin to another. Breadboard terminals connect only to terminals, and take any number of wires |
| Breadboard project | Ctrl+Shift+N. Drop parts onto a board (their legs plug into the holes); drag from hole to hole for a jumper; click a jumper to select it, then drag either end to another hole; right-click it to change its colour; drag a jumper to bend it, drag a bend to move it, double-click a bend to remove it; a part that moves takes its jumpers along, or hold Alt to move it alone; hover a hole to see its strip |
| Remove a wire | Select it and press Del. Between gates and chips you can also drag its input end into empty space |
| Operate | Click switches, DIP switches and buttons. Click the left or right half of a potentiometer to turn it, or a position on the multimeter's dial |
| Your own chips | Ctrl+M makes a chip of the circuit, or of the parts selected. Double-click a chip to open its inside, Ctrl+S there to change it. Right-click it in the Chips menu to edit or delete it |
| Truth table | Ctrl+T shows the one of the circuit, or of the gates and chips selected. Click a row to set the switches so |
| Type to a computer | Double-click a serial terminal to open its screen, and type there. Ctrl+V pastes; Ctrl with another letter sends that signal |
| Program a chip | Select the HT46R47 or the 28C256 EEPROM to see its program; double-click it to edit. In the editor, Ctrl+S programs the chip |
| Select | Click, Ctrl+click, or drag a box on empty space |
| Scroll | Mouse wheel or two-finger touchpad swipe (Shift+wheel scrolls sideways); drag the scroll bars or click their track; right-drag, middle-drag or Space+drag; arrow keys when nothing is selected |
| Zoom | Ctrl+wheel or touchpad pinch |
| Edit | Del delete, R rotate (Shift+R the other way), Ctrl+A select all, Ctrl+C/X/V/D copy, cut, paste and duplicate, Ctrl+Z/Y undo and redo, arrows nudge the selection, F fit |
| Oscilloscope | F8 opens it. Right-click a pin, a hole, a leg or a wire and choose *Probe*, or press *Add Probe* and click one. In the oscilloscope: the wheel changes the time scale, dragging looks back in time, pointing reads the values, clicking a name selects the part and × removes the probe |
| Library | Ctrl+L opens it to search; Enter opens the first example found, Esc goes back to the circuit. Click an example to open it: one you have not changed makes way for the next, and Ctrl+click opens a new tab. Click the circle beside a lesson to tick it off |
| Sidebar | Ctrl+B hides or shows it; drag its edge to change its width |
| Simulation | F5 run/pause clock, F10 step one pulse, Ctrl+R reset |
| Tabs | Ctrl+N new, Ctrl+Shift+N new breadboard project, Ctrl+W close, Ctrl+Tab / Ctrl+Shift+Tab switch, middle-click a tab to close it |
| Help | F1 lists the keys and what the mouse does |

## Project layout

```
src/LogicLab.Core     Simulation engine, components, file format, examples (no UI dependencies)
src/LogicLab.App      Avalonia desktop app: canvas, palette, properties, rendering
tests/LogicLab.Core.Tests   Truth tables, sequential logic, electronics, chip programs, save/load, undo
tests/LogicLab.App.Tests    Headless UI tests that drive the real window with mouse and keyboard
```

Run all tests with `dotnet test`. Set `LOGICLAB_SCREENSHOTS=<folder>` to have the UI tests save
screenshots of the window.

### Adding a chip

Subclass `Chip` (or `SequentialChip` for memory) in `src/LogicLab.Core/Components`, implement
`Evaluate()` using `In`/`InBits` and `Out`/`OutBits`, and register it in `ComponentRegistry`.
It then appears in the Chips menu, renders automatically and saves/loads with no further work.

A breadboard logic chip subclasses `LogicIc` in `src/LogicLab.Core/Electronics/LogicChips.cs`: list its pins
in DIP order and implement `Evaluate()` with `In`, `Rising` and `Out`. Register it in the Breadboard group.

## License

[MIT](LICENSE) © Stephen McCulloch. The LCD's character font is derived from wokwi-elements (MIT); see
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
