# LogicLab

A drag-and-drop digital logic sandbox. Build circuits from logic gates and chips (adders, ALU,
multiplexers, flip-flops, registers, counters, RAM), wire them up, and watch signals flow in real time.

Written in C# on .NET 10 with [Avalonia UI](https://avaloniaui.net/), so it runs on Windows, Linux and macOS.

## Features

- **Two parts menus** on the left: **Gates** (AND, OR, NOT, NAND, NOR, XOR, XNOR, Buffer, switches,
  buttons, clock, DIP switches, LEDs, hex digit, number display, 7-segment display, text notes) and **Chips**
  (half/full adder, 4-bit adder, adder/subtractor, comparator, multiplier, ALU, multiplexers,
  demultiplexer, decoders, priority encoder, 7-segment decoder, SR/D latches, D/JK/T flip-flops,
  register, counter, shift register, 16x4 RAM). Search box filters both.
- **Workspace**: drag parts in (or click a part, then click the workspace), drag between pins to wire,
  live green/grey signal colouring, curved or straight wires, feedback wires that route around parts,
  zoom, scrolling with scroll bars, box selection, copy/paste/duplicate, rotate, unlimited undo/redo.
- **Displays**: wires always carry binary. The *Hex Display* is one digit with a built-in hex decoder
  (4 bits = 0-F). The *Number Display* shows 1-8 bits as decimal (optionally signed two's complement),
  hexadecimal or binary, doing internally what a binary-to-BCD converter and digit decoders do in hardware.
- **Properties panel**: labels, gate input count (2-8), clock frequency, LED colour, DIP width,
  plus live pin values for the selection.
- **Simulation**: event-driven with gate delay, so latches and feedback loops behave like hardware.
  Run/pause the clock, step one pulse, reset memory, speed multiplier, oscillation detection.
- **Files**: circuits save to readable JSON (`.logic`), including switch positions and memory contents.
  Export the circuit as a PNG image. **File > Open Recent** lists the last 10 files (stored in
  `%APPDATA%\LogicLab` on Windows, `~/.config/LogicLab` on Linux).
- **Tabs**: open several projects at once; the tab strip appears as soon as a second one is open.
  Each tab keeps its own undo history and view; only the visible tab's clocks run.
- **Examples** (File > Open Example), grouped by category:
  - *Basic Gates*: logic gates tour, NAND is universal, majority vote
  - *Combinational Circuits*: half adder, full adder, 2-bit adder, 4-bit ripple-carry adder, 1-bit comparator,
    2-to-1 multiplexer, 2-to-4 decoder
  - *Memory & Counting*: SR latch, 3-bit ripple counter
  - *Using Chips*: 4-bit adder, counter, ALU playground, accumulator (a tiny CPU datapath)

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
| Wire | Drag from one pin to another |
| Remove a wire | Drag its input end into empty space, or select it and press Del |
| Operate | Click switches, DIP switches and buttons |
| Select | Click, Ctrl+click, or drag a box on empty space |
| Scroll | Mouse wheel or two-finger touchpad swipe (Shift+wheel scrolls sideways); drag the scroll bars or click their track; right-drag, middle-drag or Space+drag; arrow keys when nothing is selected |
| Zoom | Ctrl+wheel or touchpad pinch |
| Edit | Del delete, R rotate, Ctrl+C/X/V/D, Ctrl+Z/Y, arrows nudge the selection, F fit |
| Simulation | F5 run/pause clock, F10 step one pulse, Ctrl+R reset |
| Tabs | Ctrl+N new, Ctrl+W close, Ctrl+Tab / Ctrl+Shift+Tab switch, middle-click a tab to close it |

## Project layout

```
src/LogicLab.Core     Simulation engine, components, file format, examples (no UI dependencies)
src/LogicLab.App      Avalonia desktop app: canvas, palette, properties, rendering
tests/LogicLab.Core.Tests   Truth tables, sequential logic, save/load, undo
tests/LogicLab.App.Tests    Headless UI tests that drive the real window with mouse and keyboard
```

Run all tests with `dotnet test`. Set `LOGICLAB_SCREENSHOTS=<folder>` to have the UI tests save
screenshots of the window.

### Adding a chip

Subclass `Chip` (or `SequentialChip` for memory) in `src/LogicLab.Core/Components`, implement
`Evaluate()` using `In`/`InBits` and `Out`/`OutBits`, and register it in `ComponentRegistry`.
It then appears in the Chips menu, renders automatically and saves/loads with no further work.

## License

[MIT](LICENSE) © Stephen McCulloch
