# LogicLab

A drag-and-drop logic and electronics sandbox. Build circuits from logic gates and chips (adders, ALU,
multiplexers, flip-flops, registers, counters, RAM), wire them up, and watch signals flow in real time.
Or build breadboard circuits from batteries, resistors, LEDs, transistors, 7400-series logic chips, a 555
timer, a programmable HT46R47 microcontroller, or a whole 6502 computer, and watch the voltages.

New to electronics or logic? Start with the courses in the Library, on the left: they begin with a single transistor and end with a computer.

Written in C# on .NET 10 with [Avalonia UI](https://avaloniaui.net/), so it runs on Windows, Linux and macOS.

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
  button, slide switch, two-way switch and voltmeter. A MOSFET or a diode can also be shown as its inside, with electrons and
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
  as you type, and the panel follows the line the processor is running. Select the processor to see its
  registers and a bus monitor (address, read or write, data) for the last clock cycles. The LCD draws its
  characters dot by dot from the controller's own font, with contrast and backlight.
- **Breadboard projects** (File > New Breadboard Project, Ctrl+Shift+N): lay a circuit out on real
  solderless breadboards and build it hole for hole on the bench. Boards come in the classic sizes (mini 170,
  starter 270, half 400 and full 830 holes, with power rails), and parts are drawn as the real thing at real
  size (one hole = 0.1 inch): resistors with colour bands, 5 mm LEDs that glow, TO-92 transistors, capacitors,
  trimmer pots, tactile buttons, slide switches, and the logic chips and HT46R47 as DIPs across the centre
  channel.
  A leg in a hole connects to every hole in that strip, just like the metal clips underneath, so moving a part
  re-wires it. Hover a hole to see its strip; drag from hole to hole for a jumper wire in the colour
  of your choice, and bend it to route it around parts or along the board's edge. The battery holder sits
  beside the board with red and black leads; turn it on its side and set its *Lead order* so the leads don't
  cross. Resistors, capacitors, diodes and LEDs have a *Lead spacing* and a *Lead offset*, so their legs can
  reach holes further apart or lean across to the next column, as bent leads do on a real build. Select a part
  to see which holes its legs are in.
  Two legs in one hole, or a part only half plugged in, get a warning. Moving a board takes its parts along.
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
- **Verilog** (File > Export Verilog): write a circuit of gates and chips in the language that FPGAs and chip factories
  take. Its switches, buttons and clocks become input pins, its LEDs and displays output pins, and each chip of your own a
  module. Flip-flops you made out of gates are recognised and written as real ones, since the tools that make chips cannot
  work with gates in a loop. All 6502 examples can be exported too.
- **Tiny Tapeout**: have your own design made as a real chip. If a circuit fits on the pins of
  [Tiny Tapeout](https://tinytapeout.com), the export can also write the whole project they ask for: the Verilog with their
  pins, the description, and a test that compares the finished layout with what LogicLab does.
- **Tabs**: open several projects at once; the tab strip appears as soon as a second one is open.
  Each tab keeps its own undo history and view; only the visible tab's clocks run.
- **Burnt-out LEDs**: give an LED too much current and it overheats, glowing hotter and hotter, then pops in a puff of
  smoke and stops working, as a real one does. Fix the circuit, then click *Replace LED* in the panel (or right-click
  the LED). Brief spikes do no harm. Untick Simulation > Parts Can Burn Out to get a warning only.
- **The Library** (Ctrl+L), beside the parts in the sidebar: every course and example by subject, with a search that looks
  through their descriptions too. Tick lessons off as you go, and it says which one is next, also the next time you start
  LogicLab. An open lesson's notes are shown there in full, with the answer kept back until you ask. Drag the sidebar's edge to make it wider, or hide it (Ctrl+B) to give the circuit more room.
- **Tutorials** (in the Library): five courses, 52 lessons in all, for a complete beginner, in the order to take them. Each lesson
  is a working circuit with notes beside the parts they explain, and ends in an exercise to finish yourself (the
  answer is there in small print).
  - *How a Transistor Works*: what a current is, why silicon is special, where N meets P, the transistor as a switch with no
    moving parts, its opposite twin, and how a few of them make NOT, NAND, NOR and AND. You see the electrons move, in a
    simplified picture that follows the circuit
  - *Logic Gates*: switches and lights, AND/OR/NOT, NAND/NOR/XOR, turning a sentence into gates, binary, adding,
    choosing (multiplexers and decoders), remembering (latches), clocks and flip-flops, counters and registers,
    an adding machine, and chips of your own
  - *Breadboard*: how the holes are joined, lighting an LED, volts, amps and ohms, buttons and switches, a dimmer,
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
- **Examples** (in the Library):
  - *Basic Gates*: logic gates tour, NAND is universal, majority vote
  - *Combinational Circuits*: half adder, full adder, 2-bit adder, 4-bit ripple-carry adder, 1-bit comparator,
    2-to-1 multiplexer, 2-to-4 decoder
  - *Memory & Counting*: SR latch, 3-bit ripple counter
  - *Using Chips*: 4-bit adder, counter, the bits of a counter on the oscilloscope, ALU playground, accumulator (a tiny CPU datapath), a ROM that spells
    a message
  - *Processor from Gates*: an 8-bit processor made of 579 gates in chips inside chips, down to the NANDs of each
    flip-flop, with a program counter, ALU, 256 bytes of data and 25 instructions. It runs three programs (Fibonacci
    numbers, multiplying, prime numbers) from a ROM you can change; notes beside it explain how it works. And a
    6502 made of 2286 gates, with every instruction of the 65C02, interrupts and decimal mode, that does the same as
    the breadboard's 6502 in every clock cycle: laid open with displays on its registers, counting Fibonacci numbers,
    and as one chip in a small computer that looks for prime numbers, another that throws dice, and a third around a version that shares its pins out
    so that it fits on a Tiny Tapeout chip
  - *Breadboard Electronics*: LED and resistor, kit exercise 1 (the HT46R47 kit's first circuit: a kit LED
    with 1 kΩ built in, a 100 kΩ resistor and a button that bypasses it) and a version with an ordinary LED,
    which needs 220 Ω in the button's path,
    transistor switch, capacitor fade-out, two-transistor
    flasher, HT46R47 light chaser (a select resistor on AN0 picks the pattern, as on a kit)
  - *Breadboard Projects*, in folders (HT46R47 Kit, Logic Chips, Ben Eater's First Videos, Ben Eater's 8-Bit
    Computer, Transistors vs Chip,
    6502 Computer, Neural Networks): kit exercise 1 laid out hole for hole as in the kit, on its 270-hole board, and the
    ordinary-LED version with a 220 Ω resistor in place of the B15-B19 jumper; and two games from the
    electronic games advent calendar, with the HT46R47 and its clock, reset and decoupling parts in the same
    holes as on the kit: *Heads or Tails* (a red and a green LED flicker until the button stops them on one
    colour) and *Slot Machine* (four LEDs spin like reels until the button stops them). The kit's chip comes
    with its games built in; here the chip runs a ChipBASIC program that plays the same game (select the chip
    to read it). In each, the 3 × AA holder lies on its side beside the board, its leads running straight to
    the + and − rows. Three logic chip projects on a 400 or 830-hole board, with power on the rails: an *AND
    gate* (a 74HC08 with two buttons and an LED) and a *binary counter* (a 555 ticking a 74LS161, its outputs
    counting 0 to 15 on four LEDs), and a *555 on the oscilloscope*, whose capacitor you see fill and empty. The circuits from *Ben Eater's first videos*: the 555 as an *astable*
    (blinking), a *monostable* (one pulse per button press) and a *bistable* (set and reset buttons), the
    complete *clock module* they make with a 74HC04, 74HC08 and 74HC32 (automatic or stepped by hand, with a
    halt switch), an *SR latch* from two NOR gates, a *D latch* and a *D flip-flop* (the latch with an RC
    edge detector on its clock button). The modules of *Ben Eater's 8-bit computer* so far: a *JK flip-flop*, a
    *4-bit adder* made of gates, two 8-bit *registers on a bus*, the *ALU* (it adds and subtracts, and can feed the
    result back to a register) and the *program counter*. And
    *Transistors vs Chip* for NOT, AND, OR, NAND and NOR: each gate built from transistors as in Ben Eater's
    early videos, beside the 74HC chip that does the same job, both driven by the same slide switches (click
    to flip; they stay put, so you can set both inputs at once), so their LEDs always agree. And the *6502
    computer* on three boards, printing "Hello, world!" on its LCD. And two *neural networks* built from an LM324:
    *One Neuron*, with a knob for each weight and one for the threshold, which you turn from an OR gate into an AND
    gate, and *XOR Network*, three neurons in two layers that do what one neuron cannot. And *A Neuron That Learns*,
    a program on the 6502 computer that finds the weights by itself: set the right answers on four switches and
    watch its attempts on the LCD. *Multiply and Add* does the sum of a neuron in hardware, one input a click: the
    circuit that graphics chips have thousands of

## Install

Download the latest installer (or a portable build for Windows or Linux) from the
[Releases page](https://github.com/Smcculloch/LogicLab/releases). Once the package is in winget:

```powershell
winget install StephenMcCulloch.LogicLab
```

See [RELEASING.md](RELEASING.md) for how releases and the winget package are published.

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
| Breadboard project | Ctrl+Shift+N. Drop parts onto a board (their legs plug into the holes); drag from hole to hole for a jumper; click a jumper to select it, then drag either end to another hole; right-click it to change its colour; drag a jumper to bend it, drag a bend to move it, double-click a bend to remove it; hover a hole to see its strip |
| Remove a wire | Drag its input end into empty space, or select it and press Del |
| Operate | Click switches, DIP switches and buttons. Click the left or right half of a potentiometer to turn it |
| Your own chips | Ctrl+M makes a chip of the circuit, or of the parts selected. Double-click a chip to open its inside, Ctrl+S there to change it. Right-click it in the Chips menu to edit or delete it |
| Program a chip | Select the HT46R47 or the 28C256 EEPROM to see its program; double-click it to edit. In the editor, Ctrl+S programs the chip |
| Select | Click, Ctrl+click, or drag a box on empty space |
| Scroll | Mouse wheel or two-finger touchpad swipe (Shift+wheel scrolls sideways); drag the scroll bars or click their track; right-drag, middle-drag or Space+drag; arrow keys when nothing is selected |
| Zoom | Ctrl+wheel or touchpad pinch |
| Edit | Del delete, R rotate, Ctrl+C/X/V/D, Ctrl+Z/Y, arrows nudge the selection, F fit |
| Oscilloscope | F8 opens it. Right-click a pin, a hole, a leg or a wire and choose *Probe*, or press *Add Probe* and click one. In the oscilloscope: the wheel changes the time scale, dragging looks back in time, pointing reads the values, clicking a name selects the part and × removes the probe |
| Library | Ctrl+L opens it to search; Enter opens the first example found, Esc goes back to the circuit. Click an example to open it: one you have not changed makes way for the next, and Ctrl+click opens a new tab. Click the circle beside a lesson to tick it off |
| Sidebar | Ctrl+B hides or shows it; drag its edge to change its width |
| Simulation | F5 run/pause clock, F10 step one pulse, Ctrl+R reset |
| Tabs | Ctrl+N new, Ctrl+Shift+N new breadboard project, Ctrl+W close, Ctrl+Tab / Ctrl+Shift+Tab switch, middle-click a tab to close it |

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
