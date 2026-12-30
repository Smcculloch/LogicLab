# AGENTS.md

Guidance for AI coding agents working on **LogicLab**, a drag-and-drop digital logic and breadboard electronics simulator
(C# / .NET 10 / Avalonia 12, Windows + Linux + macOS). `README.md` describes features and controls for
users; this file covers how the code fits together and the rules that keep it working.

## Commands

```sh
dotnet build LogicLab.slnx
dotnet test LogicLab.slnx                 # all tests (a few minutes); CI runs this on Windows and Linux
dotnet test tests/LogicLab.Core.Tests     # engine only; use --filter for one class
dotnet run --project src/LogicLab.App [-- path/to/circuit.logic]
```

Set `LOGICLAB_SCREENSHOTS=<folder>` when running the UI tests to save PNGs of the window (`Ui.Snapshot`).
That is the way to check visual changes without a display. The README's pictures (`docs`) are taken the same way, by `ReadmePictures`.

The tests that run the Arduino program of the EEPROM writer on this computer need a C++ compiler: `g++` or `clang++` on the path, or the one
`LOGICLAB_CXX` names. Without it they are skipped.

The tests that compare exported Verilog with the simulator need [Icarus Verilog](https://github.com/steveicarus/iverilog): on the path, or in
the folder `LOGICLAB_IVERILOG` names. Without it they are skipped; CI has it on Linux.

## Layout

| Path | Role |
| --- | --- |
| `src/LogicLab.Core` | Engine. **No UI dependencies.** Model, simulator, components, serializer, undo, examples. |
| `src/LogicLab.App` | Avalonia desktop app. Code-behind, no MVVM; most UI is built in C#, not XAML. |
| `tests/LogicLab.Core.Tests` | xUnit **v2**. Truth tables, sequential logic, save/load, undo, examples. |
| `tests/LogicLab.App.Tests` | xUnit **v3** + `Avalonia.Headless.XUnit`. Drives the real `MainWindow` with simulated mouse/keyboard. |
| `installer/LogicLab.iss` | Inno Setup script (per-user install, `.logic` file association). |
| `.github/workflows` | `ci.yml` (test matrix), `release.yml` (tag `v*` → installer, zip, tarball). See `RELEASING.md`. |

The two test projects use different xUnit majors on purpose: the headless Avalonia runner needs v3.
Don't "unify" them.

### Core (`src/LogicLab.Core`)

- `Model/Component.cs`: base class for everything placeable. Pins, properties, state and rotation live here.
- `Model/Circuit.cs`: components, wires and the dirty set. `Connect` / `Disconnect` / `SetProperty` / `Remove`.
- `Model/ChipDefinition.cs`: `ChipDefinition` (the circuit inside a user-made chip) and `ChipSet` (the ones a project can use).
  `Components/CustomChip.cs` is the component.
- `Model/Pin.cs`, `Wire.cs`, `Geometry.cs` (`Point2`, `Rect2`, `PinSide`), `PropertyDescriptor.cs`.
- `Simulation/Simulator.cs`: event-driven, unit-delay simulator; `IClockSource`. `Trace.cs` is what an oscilloscope probe (`Model/Probe.cs`) has seen.
- `Components/`: `Gate`, `Inputs` (switch, button, clock, constant, DIP), `Outputs` (LED, number/7-seg
  displays, note), `Chip` + `SequentialChip` bases, `ArithmeticChips`, `RoutingChips`, `MemoryChips`.
- `Components/ComponentRegistry.cs`: the catalogue. Registration order is palette order.
- `Serialization/CircuitSerializer.cs`: the JSON `.logic` format (also used for undo snapshots and the clipboard).
- `Logic/`: `TruthTable`, `CircuitTable` (the table of a circuit or selection, tried out on a copy; memory shows because the answers then depend on
  the order), `GateMaker` + `Minimizer` (gates from a table).
- `Verilog/`: File > Export Verilog. `VerilogWriter` (a module per user-made chip), `VerilogLibrary` (the ready-made chips in
  Verilog) and `StorageFinder` (recognises flip-flops and latches made of gates). `TinyTapeout` writes the files of a Tiny Tapeout project around it.
- `Editing/UndoHistory.cs`: snapshot-based undo/redo of serialized strings.
- `Examples/ExampleCircuits.cs`: the circuits in the Library, built in code with a small `Builder`
  (`BreadboardExamples.cs` holds the breadboard ones, `BenEaterExamples.cs` the clock module and latches,
  `EightBitExamples.cs` the modules of the 8-bit computer,
  `NeuronExamples.cs` the neural networks (op-amps, and one that learns on the 6502 computer),
  `ComputerExamples.cs` the 6502 computer,
  `ProcessorExamples.cs` the 8-bit processor made of gates, with its little assembler,
  `Processor6502Examples.cs` the 6502 made of gates, with `Microcode6502.cs` and `Decoders6502.cs`; the class is `partial`). `Tutorials.cs` (page layout: `Lesson`, `Page`; `Courses`, in the order to take them),
  `TransistorTutorials.cs` (from atoms to gates, with the parts drawn as their insides),
  `GateTutorials.cs`, `BreadboardTutorials.cs`, `BlockTutorials.cs` (adders, muxes, registers and so on from gate chips, then as one chip) and
  `ComputerTutorials.cs` (the 6502 computer in ten steps) hold the five beginners' courses.
  `Exercises.cs` (`PrepareCheck`, `Attempt`) and `ExerciseChecks.cs` are Check my work: one check for each lesson's exercise.
  `ExampleShelves.cs` sorts them into the Library's shelves (`Shelves`) and picks the `NextLesson`.
- `Electronics/`: the analogue breadboard side. `ElectricalPart` (base) + `Stamper`; `Breadboard` (the boards); `ElectricalNetwork` (the solver) + `SparseSolver`;
  `BuildGuide` (what to buy and what to do to build a project for real: a new part needs its name in `ItemOf` and, if its legs matter, a sentence in `PartStep`);
  parts in `PowerParts`, `PassiveParts`, `Semiconductors`, `Mosfets` (also `MaterialSample`, and `IInsideView` + `ChargePicture`: see below), `SwitchesAndMeters`, `Multimeter` (see below); `DipPart` (base of every DIP chip:
  pin numbering, real-size layout, `Supply`/`Ground`, `PinStates`); `LogicChips` (`LogicIc` and the 74xx chips), `RegisterChips` (the 74xx of the 8-bit computer), `SelectorChips` (multiplexer, decoder);
  `Timer555`; `OpAmp` (`Lm324`); `Ht46r47` (microcontroller); `Units` (parse/format "4.7k", "100n", "13.2 mA"). The 6502 computer's
  chips are `LogicIc`s too: `ComputerChips` (`W65C02Chip`, `W65C22Chip`), `MemoryChips` (`Eeprom28C256`,
  `Sram62256`) and `LcdModule` (`Lcd1602`, a 16-pin header rather than a DIP);
  `SerialParts` has the serial port (`W65C51Chip`), its `Crystal` and the `SerialTerminal` at the other end.
- `Electronics/Computer/`: the pure logic inside them, with no breadboard knowledge: `W65C02` (the CPU, one bus cycle
  per `Clock`), `W65C22` (VIA), `W65C51` (serial port) + `SerialLine` (bits on a wire, for both ends), `Hd44780` + `LcdFont` (LCD controller and its A00 character ROM),
  `Assembler6502` (`AssembledProgram.Assemble`: vasm-style 6502 assembly for the EEPROM), `ExampleRoms`, `RomFile` (.bin and Intel HEX) and
  `EepromProgrammer` + `LogicLabEepromWriter.ino` (writing real chips through an Arduino, see below),
  `Disassembler6502` (a ROM back into assembly that gives exactly the same bytes: the EEPROM keeps source, so a loaded file becomes source).
- `Electronics/Programming/`: the chip language ("ChipBASIC"). `ProgramCompiler` (lexer + recursive-descent parser →
  stack-machine `Instruction`s), `ChipProgram` (result + errors, `ChipIo` pin numbering), `ChipCpu` (interpreter,
  1 µs per instruction, 6-level call stack), `ExamplePrograms`.

### App (`src/LogicLab.App`)

- `MainWindow.axaml(.cs)`: menus, toolbar, tabs, keyboard shortcuts, the simulation timer (15 ms `DispatcherTimer`; only the **active** tab simulates; each tick
  simulates for at most 10 ms of real time, so a heavy circuit runs slower than real time instead of freezing the window), file dialogs.
- `Workspace.cs`: one open circuit with its simulator, undo history, file path and dirty flag. `Example` is the lesson or example it is, until
  saved: those have no file, so Save asks for a copy and `StartAgain` puts the original back (undoable). `Document.cs` is a tab (workspace + saved view).
- `Controls/CircuitCanvas.cs`: the editor surface. Pan/zoom, hit testing, selection, wiring, drag, placement ghost, scroll bars, context menu, copy/paste, PNG export.
- `Controls/ScopePanel.cs` + `ScopeView.cs` (the screen), `MainWindow.Scope.cs`, `ScopeSettings.cs` (one per `Document`) and
  `Controls/CircuitCanvas.Probes.cs`: the oscilloscope.
- `Controls/PaletteView.cs` + `ComponentPreview.cs`: the Gates/Chips/Breadboard sidebar with search.
- `Controls/LibraryView.cs` + `MainWindow.Library.cs`: the sidebar's other page, with the courses and examples, and the sidebar itself (page, width,
  hidden). `OpenFromLibrary` goes to the tab of an example that is open, and puts a new one in the place of an unchanged one (`Document.IsUnchangedExample`).
  `LessonView.cs` shows an open lesson's notes there, as text from `ExampleCircuits.NotesOf`: a note's line that ends in a space goes on in the next one.
- `Controls/PropertiesPanel.cs`: property editors generated from `PropertyDescriptor`s, live pin values, and the workspace help card.
  Breadboard parts get warning/measurement/terminal cards; the HT46R47 gets program (a `ProgramListing`), pins and
  variables cards; the EEPROM a program card that follows the 6502, and the 6502 registers and a bus monitor. Live values refresh through `RefreshLiveValues()` (every 100 ms from `MainWindow.OnTick`).
- `ProgramEditorWindow.cs`: the chip program editor (live compile, errors, examples, language reference). One per chip,
  owned by `MainWindow.OpenProgramEditor`; it finds its chip again by `Id`, since undo replaces the circuit's objects.
  The chip keeps its source in a "Program" property; `ChipLanguage.cs` says how to compile it, its examples and its
  reference card (ChipBASIC for the HT46R47, 6502 assembly for the EEPROM).
- `MainWindow.TruthTable.cs`, `TruthTableWindow.cs` (one window shows a circuit's table, one makes gates from a table you fill in), `Controls/TruthTableView.cs`.
- `MainWindow.BuildGuide.cs`, `BuildGuideWindow.cs`: File > Build Guide. The steps ticked off belong to the `Document`, by key: a part that moves loses its tick.
- `MainWindow.Rom.cs`: the EEPROM's program from and to files, and real chips: `EepromWriterWindow.cs`, with `SerialWriterPort.cs` for the USB port
  (`MainWindow.WriterPorts` puts something else in its place for tests).
- `TerminalWindow.cs` + `MainWindow.Terminal.cs`: the screen and keyboard of a `SerialTerminal`, one window for each; a `Companion` of its `Document`,
  which closes with the tab. Typing goes straight to the part, outside undo, like pressing a button.
- `MainWindow.Verilog.cs`: the export's summary and file dialog. `TinyTapeoutDialog.cs` shows the pins and asks whose design it is.
- `MainWindow.Chips.cs`, `MakeChipDialog.cs`, `ChipLibrary.cs`: the user's own chips. The library is a folder of `.logic` files
  (`chips`, beside the recent files), each the inside of one chip.
- `Controls/DocumentTabStrip.cs`: tab strip, shown only when 2+ documents are open.
- `Rendering/ComponentRenderer.cs`: draws every component type (breadboard parts in `PartRenderer.cs`; in breadboard projects, boards and real-size parts in `PhysicalRenderer.cs`; the insides of silicon in `InsideRenderer.cs`). `WireRouting.cs` routes curved/orthogonal wires and loops feedback wires around parts. `BurnRenderer.cs` draws overheated and burnt LEDs and their smoke (last, over everything). `Paint.cs` holds colours and brushes; `TextCache.cs` caches text.
- `Recovery.cs` + `MainWindow.Recovery.cs`: copies of unsaved tabs (every 10 s, only after an edit: `Document.Revision`), in a folder per running
  LogicLab with a lock file it keeps open. A folder whose lock is free was left by a crash, and its circuits are offered at the next start. Best effort too.
- `RecentFiles.cs`: MRU list in `%APPDATA%\LogicLab` / `~/.config/LogicLab`. Best effort: it never throws at the user.
- `Preferences.cs`: settings remembered between sessions (Simulation > Parts Can Burn Out, the sidebar, the lessons done, which are known by course and title without the number: renaming one loses its tick, adding one before it does not), stored the same way.
- `ScreenFit.cs`: keeps the main window and the program editor within the screen, title bar included, whatever its size and scaling.
- `Dialogs.cs`: minimal message boxes built in code.

## Core concepts and invariants

**Signals.** Every pin and wire carries **one bit**. Multi-bit values are buses of individual pins, little-endian
(bit 0 first, at the top). An output can drive many inputs; an input has **at most one** driver, and
`Circuit.Connect` replaces any existing wire into that input. An unconnected input reads `false`.

**Simulation.** `Simulator.Propagate` evaluates dirty components in waves. Each wave calls `ReadInputs()` and
`Evaluate()` on every component, *then* commits all outputs, so every component has one unit of gate delay and
feedback loops behave like hardware. Past `MaxWaves/2` it commits one component at a time to break symmetric
oscillation. Past `MaxWaves` it sets `IsUnstable` (shown as "UNSTABLE" in the status bar).
- `Evaluate()` must be a function of the inputs (`In`, `InBits`) and internal state only, and must write outputs only through `Out` / `OutBits` (which set `Pin.Next`). Never set `Pin.Value` directly.
- After changing a component's state outside evaluation (UI interaction, tests), call `Circuit.MarkDirty(component)`.
- `SequentialChip.RisingEdge()` must be called **exactly once per `Evaluate()`**, because it updates the remembered clock level. It persists that level (`"clk"` in state) so reloading never fabricates an edge.
- `Simulator.Settle()` is "power-on": all components re-evaluate with edge detection suppressed. `Reset()` clears memory and then settles. `Run(dt)` stops at every clock edge, so each comes exactly on time and propagates before the next one. `StepClock()` gives one full pulse.
- Time-dependent sources implement `IClockSource`.

**Oscilloscope.** `Circuit.Probes` holds up to eight `Probe`s, each on a pin by kind and index (like a wire in a file; a
user-made chip's follow the name). They are saved in the file's `probes`, so they undo, but are not copied and pasted. The
`Simulator` records a `Trace` per probe: logic pins after every `Propagate`, terminals after every solution of the network
(`ElectricalNetwork.Solved`). Within `Run` the logic goes first, so terminals have their own time (`electricalTime`). A
trace stores only changes, belongs to the simulator, and so starts again after an undo or `Reset`. How the
oscilloscope is set (open, time scale, trigger) is in the file's `view`, outside undo.

**User-made chips.** A `CustomChip` (type `CUSTOM`) holds its own inner `Circuit` and `Simulator`. `Evaluate()` copies its
inputs in, settles the inside completely and copies the outputs out, so from outside it has one unit of gate delay.
- What it is made of is a `ChipDefinition`, immutable: the serialized circuit, without state. Its switches, buttons, clocks
  and DIP switches are its input pins and its LEDs and displays the outputs (only wired ones), ordered by Y then X, named by label.
- `Circuit.Chips` is an immutable `ChipSet` with **one version of each chip** (by id), including the chips inside chips.
  It is saved in the file's `chips` list (only those in use) and so travels with undo, copy/paste and files; a component says which
  it is by `chip` (the id). Before adding a `CustomChip` to a circuit, call `Circuit.UseChips` with the chip and everything inside it
  (`ChipSet.WithInner`). It returns the problem, if any: a chip inside itself, or more than `ChipSet.MaxParts` parts.
- Wires are saved by pin index, but when a chip changes version they follow the pin's **name** (`Rewire`), inside other chips too.
  Pasting into a project that has the chip in another version keeps the project's.
- `Circuit.Chip` is set when the circuit is the inside of a chip (the file's `chip` header). Saving such a tab puts it in the library and
  updates every open project that uses it, as an undoable edit.
- State is a flat dictionary with a prefix per part ("3.q", "3.0.clk"), kept only if the chip's `Fingerprint` still matches.
- `Reset()` puts a chip back to how it was when new, so latches made of gates inside it clear too. Which way such a latch falls at
  power-on depends on the order of its gates; the processor's flip-flop is ordered to give 0 (`ProcessorTests`).
- An unstable inside makes the simulator report `IsUnstable`. Clocks inside a chip are pins, so only top-level clocks tick.
- Look up a component's name and category with `ComponentRegistry.Describe(component)`, which knows user-made chips; `Find(typeId)` does not.

**Verilog.** The circuit is taken as a `ChipDefinition`, so what is a pin, and its name, is the same as for Make Chip.
- Tools for real chips cannot work with loops of gates. `StorageFinder` takes any chip of two or three inputs with a loop of its own through
  every state it can reach, one input change at a time, and if it does what a D flip-flop, D latch or set-reset latch does in all of them (either clock edge,
  with or without a set or clear, inputs active high or low, outputs inverted or not) it is written as one. Any other loop is reported as a warning.
- `rst_n` is added to whatever has memory, and gives the state LogicLab starts in: a real flip-flop starts with anything at all.
- A chip's Verilog in `VerilogLibrary` must do exactly what its `Evaluate` does. Change the two together; `VerilogTests` runs both side by side.
- `TinyTapeout.Make` follows the template TinyTapeout/ttihp-verilog-template (pins, `info.yaml` with `yaml_version` 6, cocotb 2). Its `test.py` holds
  1,000 clock ticks recorded in LogicLab, which their tools also run on the finished layout. In each, either buses or one single input change, never
  both, since a button may be a clock. Designs with RAM get no recording: RAM starts with anything at all.

**Breadboard electronics.** Breadboard parts derive from `ElectricalPart` and have **terminals** (`PinKind.Terminal`,
`AddTerminal`) instead of inputs/outputs. Terminal wires (`Wire.IsElectrical`) have no direction: a terminal takes any
number of wires and connects only to terminals (`Circuit.CanConnect`). In the file they are saved as `links`, separate
from logic `wires`, so older files load unchanged.
- `ElectricalNetwork` (owned by `Simulator`, exposed as `Simulator.Electrical`) groups joined terminals into nodes,
  joins all `Ground` symbols and all `SupplyRail` symbols, and solves `G·v = i` (modified nodal analysis, as in SPICE)
  with Newton-Raphson for diodes and transistors (parts with `IsNonlinear`). Newton has converged when the voltages
  at the nonlinear parts' nodes stop moving, since only their stamps read the guess (`Stamper.V`); a part that reads
  it otherwise, such as the LCD backlight (piecewise linear), sets `Stamper.Limited` when its piece changes, which
  forces another iteration. When Newton fails, `Iterate` falls back on Gmin stepping (every node tied to ground through
  a large conductance, relaxed a decade at a time): a flasher's regenerative switch-over needs it, because the new
  solution lies volts from the old one. A step that still does not converge is retried as two half steps.
  `DidNotConverge` covers every step of the last `Advance`, so tests catch a failure anywhere in a tick.
  Results go to `Pin.Voltage`; each part's `Accept` reads its currents and sets `Warning`.
- `SparseSolver` does the linear algebra. Entries are found by node pair, so parts stamp straight into them
  (`Pin.NetworkNode` is the node number). When the set of entries changes it picks a minimum-degree elimination order and
  lays out the factors once; each Newton iteration then only refactors the numbers. Pivots stay on the diagonal (nodal
  matrices are diagonally dominant); a pivot that comes out too small falls back to dense elimination with scaled partial
  pivoting (scaled so that a loose transistor gate is not rounding noise), which is also used outright for networks of 24 nodes or fewer. Keep stamps within a part's own terminals.
- A part stamps itself in `Stamp(Stamper)` with `Conductance` / `Current` / `Junction`. Parts that depend on time return
  `IsDynamic` and use `BeginStep(dt)` (before the solve) and `Accept(dt)` (after it). With dt = 0 (`SolveStatic`) time
  stands still: capacitors keep their charge and the microcontroller does not run.
- `Propagate()` re-solves statically when `Circuit` reports an electrical change (`MarkDirty` on a part with terminals,
  any topology change). `Run(seconds)` advances dynamic parts in adaptive steps: they start at 100 µs (`MaxStep`) after
  any edit or logic output switching, lengthen up to 5 ms while capacitors move less than 10 mV per step
  (`LastStepChange`), and never go below 100 µs. A part can cap them with `MaxTimeStep`: the HT46R47 (pins change only
  between steps) and transistors (a flasher's regenerative switch-over needs short steps for Newton to land) keep 100 µs,
  so circuits with either run exactly as with fixed steps. `Reset()` discharges and restarts.
- **Serial lines** need steps far shorter than a bit, but only while bits go by: a part says so with `StepLimitNow`, asked before every step, which may
  go below 100 µs. `Crystal`s are not simulated ringing: the W65C51 looks for one on its pins in `NetworkBuilt`. That chip's transmitter is not buffered
  and its "empty" bit is always 1 (as in WDC's datasheet), so programs wait by counting; `Acia.Spoiled` counts the characters that did not.
- After a time step, `Commit` calls `Accept(dt)` and then `Wear(dt, PartsBurnOut)`, where a part may suffer from being
  overloaded. An LED above `MaxCurrent` gains `Heat` and at 1 is `IsBurnt`: an open circuit, saved with the part, that
  `Reset()` does not mend, only `Replace()` (or undo). Everything about it runs on simulated time, the smoke included. No
  example may overload its LEDs (`BurnOutTests` presses everything).
- The `Multimeter` follows the manual of a real one, the UNI-T UT33A: change its ranges, positions or sockets only to match that better. What the dial
  says decides what it stamps between its sockets (10 MΩ, a small source, or a shunt), so wrong use has its real consequences: the fuse behind
  VΩmA blows in `Wear` (`IsFuseBlown`, saved, mended by `ReplaceFuse()`), and 10A is always joined to COM. `Guide` is the panel's how-to for the dial's position.
  `MultimeterRenderer` draws it, the same in both styles, from the places in the part (`AngleOf`, `SelectButton`), which `Interact` uses too.
- The `Ht46r47` runs its `ChipCpu` inside `BeginStep`, so pins change at step boundaries. Inputs read the
  voltages of the previous solve. When the program changes a pin's drive and then reads an input, the CPU ends its
  time slice early (`IChipIo.IsStale`) and catches up afterwards, so reads always see the hardware's response.
- **Logic chips** (`LogicIc`, `Timer555`) are digital inside, analogue at the pins. `ElectricalNetwork.Solve` runs a
  settling loop: solve, publish the voltages, then call `UpdateLogic` on every part with `HasLogic`. Each reads its
  input levels (with hysteresis between the family's thresholds), computes its outputs, and returns true if any
  output changed, which triggers another solve, up to `MaxLogicRounds`. From halfway on, a part changes only one
  output per round (as the schematic simulator does) to break symmetric races; a part still changing at the end is
  `Unsettled` and warns. Outputs are stamped as a voltage source behind a resistance, so an LED on a pin draws a
  real current. Capacitors commit their charge once per step, after the loop, so re-solving costs no time.
- **Inside views.** A part with `IInsideView` can be drawn as its silicon with moving electrons and holes (`InsideRenderer`; the "Show as" property,
  schematics only). It is a cartoon that follows the solved circuit through its `ChargePicture`, stepped in `Accept`, and never feeds back into it.
  Such a part is `IsDynamic` while it shows its inside, since the window redraws only when time matters. The gathering of charges is slowed down to be seen.
- The op-amp (`Lm324`) is analogue: each output is on one of three pieces (low limit, linear at a gain of 100 000, high
  limit), chosen in `Stamp` from the last guess. An output leaves a limit only by way of the linear piece, one output at a
  time, and goes to the opposite limit if the linear piece sends it back: that settles followers, comparators, Schmitt
  triggers and latches alike. It is `IsNonlinear`, so a solve is checked again after its inputs move.
- A logic chip must compute only from its input levels and its own state, detect edges with `Rising(pin)` (which
  remembers the last level for every input, every round, so power-on and reloading never fabricate an edge), and
  keep state through `SaveChipState`/`LoadChipState`. A chip without enough supply is off: outputs released,
  nothing evaluated, and the next power-up runs `PowerOn`.
- Chips with their own datasheet (memories, the 65xx parts, the LCD) override `Spec` (supply, thresholds, outputs),
  `HasFamily => false` and `PartNumber`; wide packages return `RowSpan => 6`. Data buses use
  `IcPinKind.Bidirectional` pins: read like inputs, driven with `Out`/`Write` only while the chip outputs, otherwise
  `Release`d. Chips act on clock edges with `Rising`/`Falling`, so every chip sees the same instant: when PHI2 falls,
  the 6502 latches the data bus in the same round as the memories still drive it, which is the bus's hold time.
- The 6502 (`W65C02`) and the other models in `Electronics/Computer` must survive save/load at any cycle, mid
  instruction included: their `SaveState`/`LoadState` round-trip exactly. Memory contents are saved deflated
  (`MemoryIc.Pack`).
- Breadboard parts and the schematic logic parts (gates, `Chip`) do not interact; there is no bridge between the
  two worlds (yet). Logic chips on the breadboard are breadboard parts.

**Breadboard projects.** `Circuit.Style` is `Schematic` (the default) or `Breadboard`, saved as `"style": "breadboard"`
(files without it load as schematics). `Circuit.Add` and the setter call `Component.ApplyStyle`, so in a breadboard
project every `ElectricalPart` is `IsPhysical` and lays itself out at real size in `LayOut()`: one hole (0.1 inch) is
`ElectricalPart.Pitch` = 10 units, the canvas snap. Previews use `Circuit.Shape(component, style)`.
- A `Breadboard` (`Electronics/Breadboard.cs`) is an `ElectricalPart` whose holes are terminals named as printed
  ("C23"); `Strips` lists the holes joined underneath. `Breadboard.FindHole(circuit, world)` finds the hole at a point.
- A part's `Legs` are where it touches the board; several legs may share a terminal (a tactile button has 4 legs and
  2 terminals), and a leg may have none. `PlugsIn` is false for parts that sit beside the board (battery holder,
  multimeter) and for the boards: those connect by jumper wires only.
- Connection is **by position**: `ElectricalNetwork.Build` joins each strip and each leg to the hole beneath it. Moving
  a part is not a topology change, so the network also rebuilds when the placement fingerprint changes
  (`PlacementChanged`). It sets `PlugWarning` for two legs in one hole or a half-plugged part. To ask whether a
  terminal is attached to anything, use `Pin.IsJoined` (set by the network: joined to another part's terminal by
  wire or through a strip), not `Pin.IsConnected`, which only counts wires.
- Jumper wires are ordinary terminal wires with a `Wire.Color` (`JumperColors`) and `Wire.Bends` (world points from
  `From` to `To`), saved as the link's `color` and `bends`. Bends are drawing only; they never affect connectivity.
  Anything that moves both ends of a jumper (dragging, nudging, pasting with an offset) must move its bends too.
- `JumperCarrier` takes the jumpers of a part along when it is dragged or nudged to other strips. It is made before the move. A wire end belongs to
  a leg if it is in the leg's strip and no part that stays has a leg there; rails do not count. Rotating leaves the wires where they are.
- The canvas draws boards, then jumpers (straight), then parts (`PhysicalRenderer`), and hit-tests parts (shape-aware
  `Component.HitTest`) first, then jumpers where they can be seen, holes, and boards last. A hole a jumper ends in counts as a hole: a
  drag starts a new wire there and a click selects the jumper, whose ends then move by dragging (`Mode.Rewire`). Legs of plugged-in parts are not wire targets.
- `ComponentInfo.OnlyIn` limits a part to one style (boards: breadboard; ground and +V rail symbols: schematic). The
  palette shows only the Breadboard group in a breadboard project.

**Geometry.** A component defines pins in an **unrotated local frame** of `Width × Height`. `X`/`Y` is the top-left of
the *rotated* bounding box in world coordinates. `Rotation` counts quarter turns clockwise (0–3). Use
`LocalToWorld` / `WorldToLocal` / `Pin.WorldPosition` / `Pin.WorldSide`, and never redo the maths. The canvas snaps to
10 px, with a 20 px grid. `Chip` lays out pins automatically: 30 px header, first pin at y=40, 20 px spacing, width
estimated from the label lengths. A pin named `"CLK"` is drawn as a clock pin.

**Properties vs. state.** User-editable settings are `PropertyDescriptor`s exchanged as **invariant-culture strings**
(`GetProperties` / `GetProperty` / `SetProperty`; use the `ParseInt`/`ParseDouble`/`Format`/`Flag` helpers).
Anything else that must survive save/undo/copy (switch positions, memory contents) goes in `SaveState` / `LoadState`.
Output levels are saved too. A property that changes pin count rebuilds pins via `ClearPins()` + re-add; when the
component is in a circuit, always go through **`Circuit.SetProperty`**, which reconnects wires by pin index.
The App sets `InvariantGlobalization=true`, so always format and parse with `CultureInfo.InvariantCulture`.

**Edits and undo.** Every user-visible mutation must run inside `Workspace.Edit(() => ...)` (or
`BeginEdit`/`CommitEdit` for gestures such as drags). Undo restores a **full serialized snapshot**, so anything not
captured by the serializer (properties, state, outputs, wires, position, rotation, label) will not undo, will not
copy/paste, and will not save. If you add component data, make sure it round-trips through `CircuitSerializer`.

**File format compatibility.** The `.logic` JSON identifies components by **`TypeId`** and wires by **pin index**.
- Never rename an existing `TypeId` or reorder or remove existing pins. Old files would load wrong or drop wires. Add new pins at the end, or add a new type.
- A type that is dropped is replaced as files are read: see `CircuitSerializer.ReplaceHexDisplays` (the Hex Display became a
  `NumberDisplay`), tested with a file from before. The replacement must keep the pins, and chips must keep what they remember.
- Unknown types and out-of-range pins load as warnings, not errors.
- The pin order of a user-made chip follows from its definition, which every file carries: keep `ChipDefinition.FindPorts` stable.
- `CircuitDocument.CurrentVersion` is 1. Bump it only for a change older builds cannot read, and keep loading v1.

**Writing real EEPROMs.** `EepromProgrammer` talks to the Arduino in lines of text, a page of 64 bytes at a time with a checksum; the commands are in the
head of the `.ino`. It decides what to write and reads every written page back; the Arduino only knows pins and timing. Change the greeting's version
with the commands. `EepromProgrammer.Wires` is what the user builds, so it, the `.ino` and `tests/.../Files/ArduinoHost.cpp` change together. That last one
is an Uno, two 74HC595s and an AT28C256 with its datasheet's timing, and stops at any breach of it. It cannot know what the real compiler
makes of the code (`delayMicroseconds(1)` comes out as nothing): after a change to the pins, compile it with the Arduino IDE too, and try a real chip if there is one.

## Common tasks

**Add a chip.** Subclass `Chip` (or `SequentialChip` / `BitStorageChip` / `WordStorageChip` for memory) in
`Components/`, pass the pin names to the base constructor (helpers: `Bus("D", 4)`, `Concat(...)`), implement `Evaluate`,
and register it in `ComponentRegistry.Build()` with a display name and a one-line description. Add its Verilog to `VerilogLibrary`. Rendering, palette,
properties and save/load then work automatically. For a live readout inside the chip body, add a case to
`ComponentRenderer.DrawChipContents` (and override `ExtraWidth` if it needs room). Add truth-table or sequence tests in
`SimulationTests.cs` using the `Bench` helper.

**Add a non-chip component** (new gate shape, input, display): subclass `Component`, set `Width`/`Height`, add pins,
register it, then add a `case` to the `switch` in `ComponentRenderer.Draw` (and to `StubLength` if pin stubs differ).
Interactive parts override `IsInteractive` and `Interact` (return `true` only when state changed).

**Add a breadboard part.** Subclass `ElectricalPart` in `Electronics/`, add terminals on 10 px multiples, implement
`Stamp` (plus `IsDynamic`/`BeginStep`/`Accept` if it depends on time, with `LastStepChange` for stored voltage or
`MaxTimeStep` if it needs short steps), and expose `Readings` and `Warning` for the panel.
Values such as resistance are `Text` properties parsed with `Units`. Register it under `PaletteGroup.Breadboard`, and add
a `case` to `PartRenderer.Draw`. For breadboard projects, override `LayOut()` to place the terminals at real size
(`LayOutTwoLeads` for two-lead parts, `DefaultLeadSpacing` to offer the "Spacing" and "Offset" properties), override
`PhysicalBody` (centred on `Height / 2`, since an offset makes the part taller),
and `Legs` if legs and terminals differ, then add a `case` to `PhysicalRenderer.DrawPart`. Test it in
`ElectronicsTests.cs` with the `Breadboard` helper against hand-calculated values (and in `BreadboardModeTests.cs` once
plugged in; the test helper class is also called `Breadboard`, so alias the board type there). The chip program language lives in `Electronics/Programming`. A new statement or function needs the parser
(`ProgramCompiler`), an `OpCode` and its case in `ChipCpu.Step`, a `ChipTests` test, and a line in the editor's
reference (`ChipLanguage`'s ChipBASIC `BuildReference`).

**Add a breadboard logic chip.** Subclass `LogicIc` in `LogicChips.cs`: pass the TypeId and the pins in DIP order
(`IcPin` with kind, description and gate section; `Bar("CLR")` for an active-low name), implement `Evaluate()` with
`In`/`Rising` and `Out`/`Release`, and register it in the Breadboard group with category `CategoryLogicChips`. The DIP
layout, drawing, pin table, families, warnings and save/load then come for free. Test it in `LogicChipTests.cs` with
its `Bench` (a 5 V battery, switches with pull-downs) and, for anything clocked, a save/load round trip.

**Add a palette category.** Add a `Category*` const in `ComponentRegistry` and a colour in `Paint.CategoryColor`.

**Add an example.** Add a builder method and an entry in `ExampleCircuits.All` (name, category, description, and
optionally a folder, where it is shown by its `ShortName`, the name after its "Prefix: "). `ExampleCircuits.Shelves` says which shelf
of the Library a folder or category is on; a new one gets a shelf of its own at the end until it is put in the plan.
Every breadboard project sits in a folder. `ExampleTests.AllExamplesSettleWithUniqueNames` checks it settles. Add a
behaviour test alongside the others. Breadboard builds with chips are easiest with the `Router` (in
`ComputerExamples.cs`), which lays each jumper between free holes and keeps it off the others, and the blocks in `BenEaterExamples.cs` (buttons,
switches, LEDs, 555s) and `EightBitExamples.cs` (number switches, rows of lights, registers, a bus). A strip has five
holes, so chain a bus from chip to chip rather than starting every wire at one point.

**Change the 8-bit processor.** `ProcessorTests` runs it tick by tick beside a small model, on its own programs and on random
bytes, and tests what its notes say (the number of gates, the changes to try). Change the model, the notes and the chips together.

**Change the 6502 made of gates.** `Microcode6502` is the table of what each instruction does in each cycle: `Cycles` (the
steps), `Operation` (the operation itself, on in the step with `Line.Do`) and `Free` (what does not matter, which keeps the decoders small).
`Decoders6502.cs` is worked out from it: after changing the table, run `Microcode6502Tests` with `LOGICLAB_DECODERS` set to that file's full
path, then build again. The chips are wired by name with `Net` (outputs and inputs of the same name are joined). `Processor6502Tests` runs it beside the
`W65C02` model on random bytes, comparing the bus in every cycle, so a change to one needs the same in the other. The Tiny 6502 is the same
processor behind shared pins: `Turns` counts four ticks to a step with one bit changing at a time, and its strobes come straight from flip-flops, so
nothing on a pin flickers. `TinyProcessorTests` checks the waveform of every step. Gates are slow in a
debug build (a few hundred cycles a second): keep the runs short.

**Check an exercise.** The fourth part of a `Lesson` is its check, which works a copy of the circuit (`Attempt`: set switches, press buttons, look at
lights) and ends with a sentence of praise or at the first `Expect` that fails, in plain words. It must go by what the circuit does, never by which holes are used, and
take seconds at most (the computer's clock is sped up). Hints about loose ends, moved parts and so on come by themselves (`LookForReasons`). `ExerciseTests` has the
printed answer of each lesson, and checks that the exercise is unsolved without it.

**Add or change a tutorial lesson.** A lesson is an entry in `TransistorLessons`, `GateLessons`, `BreadboardLessons`, `BlockLessons` or `ComputerLessons` (its number is its
position) and a builder that lays out its notes with `Page`: `Heading`, then `Step` (note left, circuit right) or
`Columns` (below a board, with `Pointer`s above it, or right of a tall one: `Page.X`), then `Answer`, which also names the next lesson. Notes are for someone
who has never done this: plain words, one idea at a time, and nothing the simulator doesn't show. Every lesson has a test in
`TransistorTutorialTests.cs`, `TutorialTests.cs`, `BlockTutorialTests.cs` or `ComputerTutorialTests.cs` that does what the notes ask, checks each number they promise, and solves the exercise with the printed
answer, hole for hole; change the two together. Chips made for a lesson or example (`Builder.Chip`) have fixed ids. Another test checks that no note covers anything.
The computer's lessons are made by `BuildComputer` from a `ComputerPlan`: what the machine has so far, how fast its clock is, and which chip select is
left for the reader to wire. The 6502 notices Reset only at a tick, so at a slow clock the notes say to hold it.

**Add a program for the 6502 computer.** Add it to `ExampleRoms` (the EEPROM's editor offers it too) and build its circuit with
`Computer6502`, whose `more` wires extra parts to the VIA's free pins. The full board runs only about a thousand cycles per real second, so
test the program on the bare `W65C02`, `W65C22` and `Hd44780` as `NeuronProgramTests` does, and on the board only its wiring.

**Add a shortcut or menu command.** The menu lives in `MainWindow.axaml` with handlers in `MainWindow.axaml.cs`, and keys are
handled in `OnWindowKeyDown` (canvas keys in `CircuitCanvas.OnKeyDown`). Keep the help text in sync: the README
**Controls** table, the Help > Keyboard & mouse dialog (`MainWindow.OnShortcuts`), and the shortcuts card in
`PropertiesPanel.ShowWorkspace`.

**User-visible feature changes** should also update the README **Features** list (and its Examples list).

## Testing conventions

- Electronics: `new Breadboard()` → `Battery()`/`Resistor()`/`Add(...)`/`Wire(...)` → `Solve()` (static) or `Run(seconds)`
  (in 15 ms ticks, as in the app) → assert on `Pin.Voltage`, part currents, `Warning`. Chip programs: `ChipTests` runs
  `ChipCpu` against a `FakeIo`.
- Core: `new Bench()` → `Switch()`/`Add(...)`/`Wire(...)`/`Set(...)`/`SetBits(...)` → `Settle()` (asserts the circuit settled) → assert on `Pin.Value` or `Bench.Read(pins)`.
- UI: `[AvaloniaFact]`, `var w = Ui.Open();`, then `w.Tile("AND")`, `w.At(x, y)` (world → window coordinates), `w.Click`, `w.Drag`, `w.Key`, `w.Search`, `w.Circuit()`. Call `Ui.Pump()` after poking state directly. Pass `new RecentFiles(Ui.TempStorePath())`, `new Preferences(Ui.TempStorePath())` and `new ChipLibrary(Ui.TempChipFolder())` (the defaults for `Ui.Open`) so tests never touch real user settings.
- `Ui.Open` turns `MainWindow.FollowsRealTime` off, so nothing simulates until the test runs the simulator (`Advance`). For a
  double-click use `w.CanvasClick(point, 2)`: two real clicks count as one only if the machine is fast enough.
- `MainWindow` exposes `internal` members for tests (`InternalsVisibleTo LogicLab.App.Tests`). Prefer that over reflection.
- New behaviour gets a test. Run the full `dotnet test LogicLab.slnx` before calling work done.

## Code style

- Modern C#: file-scoped namespaces, primary constructors, collection expressions (`[]`, `[..x]`), `is`/`switch` patterns, nullable enabled, implicit usings.
- `sealed` classes by default. `/// <summary>` on public types and non-obvious members. Long files are split with `// ---- Section ----...` banner comments.
- Comments explain *why* (hardware analogies are welcome), not what.
- User-facing text and docs use British spelling ("colour", "colouring"); code identifiers use the .NET API spelling (`Color`).
- Dark theme only. Brushes and icons are in `App.axaml`; drawing colours are in `Rendering/Paint.cs`. Reuse these and don't hard-code new colours inline.
- Keep Core free of Avalonia or any UI type. If the App needs something from Core, expose it from Core.

## Repo notes

- `.saves/` is git-ignored, for locally saved circuits.
- Releases: push a `vX.Y.Z` tag. The version comes from the tag (`RELEASE_TAG`, deliberately not `VERSION`, which MSBuild would pick up). `<Version>` in the App csproj is only the local default.
- License MIT. Not on winget for now: don't offer it in the README (`RELEASING.md` says how to start).
