using LogicLab.Core.Components;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;
using LogicLab.Core.Simulation;

namespace LogicLab.Core.Tests;

/// <summary>Chips the user makes out of circuits.</summary>
public class CustomChipTests
{
    // ---- Circuits to make chips of ----------------------------------------------------------

    /// <summary>Lays out switches and LEDs from the top, so the pins come in the order they are added.</summary>
    private sealed class Maker
    {
        private double y;

        public Maker(params ChipDefinition[] uses)
        {
            Circuit = new Circuit();
            Assert.Null(Circuit.UseChips(uses));
        }

        public Circuit Circuit { get; }

        public T Add<T>(T part, string label = "") where T : Component
        {
            part.Label = label;
            part.Y = y += 40;
            return Circuit.Add(part);
        }

        public Pin In(string label) => Add(new ToggleSwitch(), label).Outputs[0];
        public Pin Out(Pin from, string label)
        {
            var led = Add(new Led(), label);
            Circuit.Connect(from, led.Inputs[0]);
            return led.Inputs[0];
        }

        public Pin Gate(GateKind kind, params Pin?[] inputs)
        {
            var gate = Add(new Gate(kind));
            for (int i = 0; i < inputs.Length; i++)
                if (inputs[i] is { } pin) Circuit.Connect(pin, gate.Inputs[i]);
            return gate.Outputs[0];
        }

        public CustomChip Chip(ChipDefinition chip)
        {
            Assert.Null(Circuit.UseChips([chip]));
            return Add(new CustomChip(Circuit.Chips, chip.Id));
        }

        public ChipDefinition Make(string name, Guid? id = null) =>
            ChipDefinition.FromCircuit(Circuit, new ChipIdentity(id ?? Guid.NewGuid(), name));
    }

    private static ChipDefinition HalfAdder(Guid? id = null, bool carryFirst = false)
    {
        var m = new Maker();
        Pin a = m.In("A"), b = m.In("B");
        Pin sum = m.Gate(GateKind.Xor, a, b), carry = m.Gate(GateKind.And, a, b);
        if (carryFirst) m.Out(carry, "C");
        m.Out(sum, "S");
        if (!carryFirst) m.Out(carry, "C");
        return m.Make("HALF", id);
    }

    private static Circuit FullAdderCircuit(ChipDefinition half)
    {
        var m = new Maker();
        Pin a = m.In("A"), b = m.In("B"), cin = m.In("CIN");
        CustomChip first = m.Chip(half), second = m.Chip(half);
        m.Circuit.Connect(a, Pin(first, "A"));
        m.Circuit.Connect(b, Pin(first, "B"));
        m.Circuit.Connect(Pin(first, "S"), Pin(second, "A"));
        m.Circuit.Connect(cin, Pin(second, "B"));
        m.Out(Pin(second, "S"), "S");
        m.Out(m.Gate(GateKind.Or, Pin(first, "C"), Pin(second, "C")), "COUT");
        return m.Circuit;
    }

    /// <summary>One bit from NAND gates alone: a gated D latch pair, so it stores D on the rising edge.</summary>
    private static ChipDefinition FlipFlop()
    {
        var m = new Maker();
        Pin d = m.In("D"), clock = m.Add(new ClockSource()).Outputs[0];
        Pin notClock = m.Gate(GateKind.Not, clock);
        Pin master = Latch(m, d, notClock);
        m.Out(Latch(m, master, clock), "Q");
        return m.Make("DFF");
    }

    private static Pin Latch(Maker m, Pin d, Pin enable)
    {
        Pin set = m.Gate(GateKind.Nand, d, enable);
        Pin reset = m.Gate(GateKind.Nand, m.Gate(GateKind.Not, d), enable);
        Pin q = m.Gate(GateKind.Nand, set, null), notQ = m.Gate(GateKind.Nand, reset, q);
        m.Circuit.Connect(notQ, q.Owner.Inputs[1]);
        return q;
    }

    /// <summary>A chip whose memory is a built-in register.</summary>
    private static ChipDefinition Register()
    {
        var m = new Maker();
        var data = m.Add(new DipSwitch(), "D");
        var load = m.In("LD");
        var clock = m.In("CLK");
        var register = m.Add(new Register4());
        for (int i = 0; i < 4; i++) m.Circuit.Connect(data.Outputs[i], register.Inputs.First(p => p.Name == $"D{i}"));
        m.Circuit.Connect(load, register.Inputs.First(p => p.Name == "LD"));
        m.Circuit.Connect(clock, register.Inputs.First(p => p.Name == "CLK"));
        var display = m.Add(new NumberDisplay(), "Q");
        for (int i = 0; i < 4; i++) m.Circuit.Connect(register.Outputs[i], display.Inputs[i]);
        return m.Make("REG");
    }

    private static Pin Pin(Component c, string name) => c.Pins.First(p => p.Name == name);

    /// <summary>A circuit with one copy of a chip and a switch on every input.</summary>
    private sealed class Rig
    {
        public Rig(params ChipDefinition[] chips)
        {
            Circuit = new Circuit();
            Assert.Null(Circuit.UseChips(chips));
            Chip = Circuit.Add(new CustomChip(Circuit.Chips, chips[^1].Id));
            foreach (var pin in Chip.Inputs)
                Circuit.Connect(Circuit.Add(new ToggleSwitch { Label = pin.Name }).Outputs[0], pin);
            Sim = new Simulator(Circuit);
            Assert.True(Sim.Settle());
        }

        private Rig(Circuit circuit)
        {
            Circuit = circuit;
            Chip = circuit.Components.OfType<CustomChip>().Single();
            Sim = new Simulator(circuit);
            Assert.True(Sim.Settle());
        }

        public Circuit Circuit { get; }
        public CustomChip Chip { get; }
        public Simulator Sim { get; }

        public void Set(string input, bool on)
        {
            var s = Circuit.Components.OfType<ToggleSwitch>().First(c => c.Label == input);
            s.IsOn = on;
            Circuit.MarkDirty(s);
            Assert.True(Sim.Propagate());
        }

        public void Pulse(string input)
        {
            Set(input, true);
            Set(input, false);
        }

        public bool this[string output] => Chip.Outputs.First(p => p.Name == output).Value;
        public int Value => Bench.Read(Chip.Outputs);

        public Rig Reload() => new(CircuitSerializer.Load(CircuitSerializer.FromJson(Json())).Circuit);
        public string Json() => CircuitSerializer.ToJson(CircuitSerializer.ToDocument(Circuit));
    }

    // ---- Pins -------------------------------------------------------------------------------

    [Fact]
    public void SwitchesAndLedsBecomePinsFromTheTopDown()
    {
        var chip = HalfAdder();
        Assert.Equal(["A", "B"], chip.InputNames);
        Assert.Equal(["S", "C"], chip.OutputNames);
        Assert.Equal(["C", "S"], HalfAdder(carryFirst: true).OutputNames);
    }

    [Fact]
    public void PinsWithoutLabelsGetNamesAndDuplicatesANumber()
    {
        var m = new Maker();
        Pin a = m.In(""), b = m.In("X"), c = m.In("X"), clock = m.Add(new ClockSource()).Outputs[0];
        m.In("NOT WIRED");
        m.Out(m.Gate(GateKind.And, a, b), "");
        m.Out(m.Gate(GateKind.And, c, clock), "");
        m.Add(new Led(), "NOT WIRED");
        var chip = m.Make("X");
        Assert.Equal(["IN1", "X", "X_2", "CLK"], chip.InputNames);
        Assert.Equal(["OUT1", "OUT2"], chip.OutputNames);
        Assert.True(new Rig(chip).Chip.Inputs[3].IsClock);
    }

    [Fact]
    public void BanksOfSwitchesAndDisplaysAreBuses()
    {
        var chip = Register();
        Assert.Equal(["D0", "D1", "D2", "D3", "LD", "CLK"], chip.InputNames);
        Assert.Equal(["Q0", "Q1", "Q2", "Q3"], chip.OutputNames);
    }

    [Fact]
    public void SaysWhyACircuitCannotBeAChip()
    {
        var empty = new Maker();
        empty.In("A");
        Assert.Contains("at least one output", ChipDefinition.ProblemWith(empty.Circuit));

        var electric = new Maker();
        electric.Out(electric.In("A"), "Q");
        Assert.Null(ChipDefinition.ProblemWith(electric.Circuit));
        electric.Add(new LogicLab.Core.Electronics.Resistor());
        Assert.Contains("breadboard", ChipDefinition.ProblemWith(electric.Circuit));
    }

    // ---- Running ----------------------------------------------------------------------------

    [Fact]
    public void HalfAdderTruthTable()
    {
        var rig = new Rig(HalfAdder());
        for (int i = 0; i < 4; i++)
        {
            rig.Set("A", (i & 1) != 0);
            rig.Set("B", (i & 2) != 0);
            Assert.Equal(i == 3, rig["C"]);
            Assert.Equal(i is 1 or 2, rig["S"]);
        }
    }

    [Fact]
    public void ChipsWorkInsideChips()
    {
        var circuit = FullAdderCircuit(HalfAdder());
        var full = ChipDefinition.FromCircuit(circuit, new ChipIdentity(Guid.NewGuid(), "FULL"));
        var rig = new Rig([.. circuit.Chips.All, full]);
        for (int i = 0; i < 8; i++)
        {
            rig.Set("A", (i & 1) != 0);
            rig.Set("B", (i & 2) != 0);
            rig.Set("CIN", (i & 4) != 0);
            Assert.Equal(System.Numerics.BitOperations.PopCount((uint)i), rig.Value);
        }
        // 2 half adders of 6 parts, plus 3 switches, 2 LEDs and an OR gate.
        Assert.Equal(18, rig.Circuit.Chips.CountParts(full.Id));
    }

    [Fact]
    public void AFlipFlopOfGatesStoresOnTheRisingEdge()
    {
        var rig = new Rig(FlipFlop());
        rig.Set("D", false);
        rig.Pulse("CLK");
        Assert.False(rig["Q"]);
        rig.Set("D", true);
        Assert.False(rig["Q"]);
        rig.Set("CLK", true);
        Assert.True(rig["Q"]);
        rig.Set("D", false);
        Assert.True(rig["Q"]);
        rig.Set("CLK", false);
        Assert.True(rig["Q"]);
        rig.Set("CLK", true);
        Assert.False(rig["Q"]);
    }

    [Fact]
    public void AProbeFollowsItsPinWhenTheChipChanges()
    {
        var before = HalfAdder();
        var after = HalfAdder(before.Id, carryFirst: true);
        var circuit = new Circuit();
        Assert.Null(circuit.UseChips([before]));
        var chip = circuit.Add(new CustomChip(circuit.Chips, before.Id));
        var probe = circuit.AddProbe(chip.Outputs[1])!;
        string name = chip.Outputs[1].Name;
        Assert.Null(circuit.UseChips([after]));
        Assert.NotEqual(name, chip.Outputs[1].Name);
        Assert.Equal(name, probe.Pin!.Name);
        Assert.Same(probe, Assert.Single(circuit.Probes));
    }

    [Fact]
    public void EachCopyHasItsOwnMemoryAndTheyShiftTogether()
    {
        // A shift register of three copies: each clock edge moves every bit along by exactly one.
        var flipFlop = FlipFlop();
        var circuit = new Circuit();
        circuit.UseChips([flipFlop]);
        var data = circuit.Add(new ToggleSwitch());
        var clock = circuit.Add(new ToggleSwitch());
        var chain = Enumerable.Range(0, 3).Select(_ => circuit.Add(new CustomChip(circuit.Chips, flipFlop.Id))).ToList();
        circuit.Connect(data.Outputs[0], Pin(chain[0], "D"));
        for (int i = 0; i < 3; i++)
        {
            circuit.Connect(clock.Outputs[0], Pin(chain[i], "CLK"));
            if (i > 0) circuit.Connect(Pin(chain[i - 1], "Q"), Pin(chain[i], "D"));
        }
        var sim = new Simulator(circuit);
        sim.Settle();
        void Flip(ToggleSwitch s, bool on)
        {
            s.IsOn = on;
            circuit.MarkDirty(s);
            Assert.True(sim.Propagate());
        }
        void Shift(bool bit)
        {
            Flip(data, bit);
            Flip(clock, true);
            Flip(clock, false);
        }
        string Bits() => string.Concat(chain.Select(c => Pin(c, "Q").Value ? '1' : '0'));

        for (int i = 0; i < 3; i++) Shift(false);
        Shift(true);
        Assert.Equal("100", Bits());
        Shift(false);
        Assert.Equal("010", Bits());
        Shift(true);
        Assert.Equal("101", Bits());
    }

    [Fact]
    public void PowerOnIsNotAClockEdgeAndResetClearsTheMemory()
    {
        var rig = new Rig(Register());
        rig.Set("D0", true);
        rig.Set("LD", true);
        rig.Set("CLK", true);
        Assert.Equal(1, rig.Value);
        rig.Sim.Reset();              // CLK is still high: settling must not load D again
        Assert.Equal(0, rig.Value);
        rig.Set("CLK", false);
        rig.Set("CLK", true);
        Assert.Equal(1, rig.Value);
    }

    [Fact]
    public void AnOscillatorInsideMakesTheCircuitUnstableUntilItStops()
    {
        var m = new Maker();
        Pin run = m.In("RUN");
        Pin loop = m.Gate(GateKind.Nand, run, null);
        m.Circuit.Connect(loop, loop.Owner.Inputs[1]);
        m.Out(loop, "Q");
        var circuit = new Circuit();
        var ring = m.Make("RING");
        circuit.UseChips([ring]);
        var chip = circuit.Add(new CustomChip(circuit.Chips, ring.Id));
        var s = circuit.Add(new ToggleSwitch());
        circuit.Connect(s.Outputs[0], chip.Inputs[0]);
        var sim = new Simulator(circuit);
        Assert.True(sim.Settle());
        s.IsOn = true;
        circuit.MarkDirty(s);
        Assert.False(sim.Propagate());
        Assert.True(sim.IsUnstable);
        Assert.False(sim.Propagate());
        s.IsOn = false;
        circuit.MarkDirty(s);
        Assert.True(sim.Propagate());
        Assert.True(chip.Outputs[0].Value);
    }

    // ---- Saving -----------------------------------------------------------------------------

    [Fact]
    public void AProjectCarriesItsChipsAndTheirMemory()
    {
        var rig = new Rig(Register());
        rig.Set("D0", true);
        rig.Set("D3", true);
        rig.Set("LD", true);
        rig.Set("CLK", true);
        Assert.Equal(9, rig.Value);
        rig.Set("D0", false);
        var again = rig.Reload();     // with CLK still high
        Assert.Equal(9, again.Value);
        Assert.Equal(rig.Json(), again.Json());
        again.Set("CLK", false);
        Assert.Equal(9, again.Value);
        again.Set("CLK", true);
        Assert.Equal(8, again.Value);
    }

    [Fact]
    public void ALatchOfGatesInsideNestedChipsSurvivesSaving()
    {
        var inner = FlipFlop();
        var m = new Maker(inner);
        var chip = m.Chip(inner);
        m.Circuit.Connect(m.In("D"), Pin(chip, "D"));
        m.Circuit.Connect(m.In("CLK"), Pin(chip, "CLK"));
        m.Out(Pin(chip, "Q"), "Q");
        var rig = new Rig(inner, m.Make("OUTER"));
        rig.Set("D", true);
        rig.Pulse("CLK");
        rig.Set("D", false);
        Assert.True(rig["Q"]);
        var again = rig.Reload();
        Assert.True(again["Q"]);
        Assert.Equal(rig.Json(), again.Json());
        again.Pulse("CLK");
        Assert.False(again["Q"]);
    }

    [Fact]
    public void OnlyTheChipsInUseAreSaved()
    {
        var circuit = FullAdderCircuit(HalfAdder());
        circuit.UseChips([FlipFlop()]);
        Assert.Equal(["HALF"], CircuitSerializer.ToDocument(circuit).Chips!.Select(c => c.Name));
        Assert.Null(CircuitSerializer.ToDocument(new Maker().Circuit).Chips);
    }

    [Fact]
    public void ACircuitRemembersWhichChipItIsTheInsideOf()
    {
        var chip = HalfAdder();
        var circuit = chip.ToCircuit(ChipSet.Empty);
        Assert.Equal(chip.Identity, circuit.Chip);
        var again = CircuitSerializer.Load(CircuitSerializer.FromJson(CircuitSerializer.ToJson(CircuitSerializer.ToDocument(circuit)))).Circuit;
        Assert.Equal(chip.Identity, again.Chip);
        Assert.Equal(chip.Fingerprint, ChipDefinition.FromCircuit(again, again.Chip!).Fingerprint);
        // Copying parts out of it does not make the target that chip.
        Assert.Null(CircuitSerializer.ToDocument(circuit, circuit.Components).Chip);
    }

    [Fact]
    public void PastingBringsTheChipAlong()
    {
        var rig = new Rig(HalfAdder());
        var clip = CircuitSerializer.FromJson(CircuitSerializer.ToJson(CircuitSerializer.ToDocument(rig.Circuit, [rig.Chip])));
        var target = new Circuit();
        var result = CircuitSerializer.Load(clip, target, freshIds: true);
        Assert.Empty(result.Warnings);
        Assert.Equal("HALF", Assert.IsType<CustomChip>(Assert.Single(target.Components)).Title);
    }

    // ---- Versions ---------------------------------------------------------------------------

    [Fact]
    public void ANewVersionKeepsWiresOnThePinsOfTheSameName()
    {
        var id = Guid.NewGuid();
        var circuit = FullAdderCircuit(HalfAdder(id));
        Assert.Null(circuit.UseChips([HalfAdder(id, carryFirst: true)]));
        Assert.Equal("C", circuit.Components.OfType<CustomChip>().First().Outputs[0].Name);
        var rig = new Rig([.. circuit.Chips.All, ChipDefinition.FromCircuit(circuit, new ChipIdentity(Guid.NewGuid(), "FULL"))]);
        rig.Set("A", true);
        rig.Set("CIN", true);
        Assert.Equal(2, rig.Value);
    }

    [Fact]
    public void ANewVersionReachesTheCopiesInsideOtherChips()
    {
        var id = Guid.NewGuid();
        var inside = FullAdderCircuit(HalfAdder(id));
        var rig = new Rig([.. inside.Chips.All, ChipDefinition.FromCircuit(inside, new ChipIdentity(Guid.NewGuid(), "FULL"))]);
        Assert.Null(rig.Circuit.UseChips([HalfAdder(id, carryFirst: true)]));
        Assert.True(rig.Sim.Propagate());
        for (int i = 0; i < 8; i++)
        {
            rig.Set("A", (i & 1) != 0);
            rig.Set("B", (i & 2) != 0);
            rig.Set("CIN", (i & 4) != 0);
            Assert.Equal(System.Numerics.BitOperations.PopCount((uint)i), rig.Value);
        }
    }

    [Fact]
    public void PastingAnOlderVersionTakesTheProjectsOwn()
    {
        var id = Guid.NewGuid();
        var old = new Rig(HalfAdder(id));
        var led = old.Circuit.Add(new Led());
        old.Circuit.Connect(Pin(old.Chip, "C"), led.Inputs[0]);
        var clip = CircuitSerializer.ToDocument(old.Circuit);

        var target = new Circuit();
        target.UseChips([HalfAdder(id, carryFirst: true)]);
        CircuitSerializer.Load(clip, target, freshIds: true);
        Assert.Single(target.Chips.All);
        Assert.Equal("C", target.Components.OfType<Led>().Single().Inputs[0].Wires[0].From.Name);
        Assert.Equal(["A", "B"], target.Components.OfType<CustomChip>().Single().Inputs.Select(p => p.Wires[0].From.Owner.Label));
    }

    [Fact]
    public void AChipLosesOnlyTheWiresOfPinsThatAreGone()
    {
        var id = Guid.NewGuid();
        var rig = new Rig(HalfAdder(id));
        var m = new Maker();
        m.Out(m.Gate(GateKind.Not, m.In("B")), "S");
        Assert.Null(rig.Circuit.UseChips([m.Make("HALF", id)]));
        Assert.Equal("B", Assert.Single(rig.Circuit.Wires).From.Owner.Label);
    }

    [Fact]
    public void AFolderOfChipFilesUsesEachChipsOwnFile()
    {
        var id = Guid.NewGuid();
        var full = FullAdderCircuit(HalfAdder(id));
        full.Chip = new ChipIdentity(Guid.NewGuid(), "FULL");
        CircuitDocument fullFile = CircuitSerializer.ToDocument(full), halfFile = CircuitSerializer.ToDocument(HalfAdder(id, carryFirst: true).ToCircuit(ChipSet.Empty));
        foreach (var files in new[] { new[] { fullFile, halfFile }, [halfFile, fullFile] })
        {
            var chips = ChipSet.FromInsides([.. files, CircuitSerializer.ToDocument(new Maker().Circuit)]);
            Assert.Equal(2, chips.All.Count);
            Assert.Equal(["C", "S"], chips.Find(id)!.OutputNames);
            var rig = new Rig([.. chips.WithInner([full.Chip.Id])]);
            rig.Set("A", true);
            rig.Set("B", true);
            Assert.Equal(2, rig.Value);
            Assert.True(rig.Circuit.Chips.HasSame(full.Chip.Id, chips));
            Assert.False(full.Chips.HasSame(id, chips));
        }
    }

    [Fact]
    public void AChipFileThatIsInsideItselfIsLeftOut()
    {
        // By hand, two files that contain each other.
        var half = HalfAdder();
        var full = FullAdderCircuit(half);
        full.Chip = new ChipIdentity(Guid.NewGuid(), "FULL");
        var fullFile = CircuitSerializer.ToDocument(full);
        var halfFile = CircuitSerializer.ToDocument(half.ToCircuit(ChipSet.Empty));
        halfFile.Components.Add(new ComponentDto { Id = Guid.NewGuid(), Type = CustomChip.TypeIdentifier, Chip = full.Chip.Id });
        Assert.Equal(["FULL", "HALF"], ChipSet.FromInsides([fullFile, halfFile]).All.Select(c => c.Name).Order());
        Assert.Equal(["HALF"], ChipSet.FromInsides([halfFile, fullFile]).All.Select(c => c.Name));
    }

    // ---- Chips in themselves ----------------------------------------------------------------

    [Fact]
    public void AChipCannotContainItself()
    {
        var half = HalfAdder();
        var full = FullAdderCircuit(half);
        var fullChip = ChipDefinition.FromCircuit(full, new ChipIdentity(Guid.NewGuid(), "FULL"));
        // Editing the half adder: neither it nor anything made with it may go inside.
        var editing = half.ToCircuit(ChipSet.Empty);
        Assert.Contains("itself", editing.UseChips([half]));
        Assert.Contains("itself", editing.UseChips([half, fullChip]));
        Assert.Empty(editing.Chips.All);

        var rig = new Rig(half, fullChip);
        var clip = CircuitSerializer.ToDocument(rig.Circuit, [rig.Chip]);
        var result = CircuitSerializer.Load(clip, editing, freshIds: true);
        Assert.Contains("itself", Assert.Single(result.Warnings));
        Assert.Empty(result.Added);
    }

    [Fact]
    public void AFileWithAChipInsideItselfLoadsWithAWarning()
    {
        var half = HalfAdder();
        var rig = new Rig(half);
        var doc = CircuitSerializer.FromJson(rig.Json());
        doc.Chips![0].Components!.Add(new ComponentDto { Id = Guid.NewGuid(), Type = CustomChip.TypeIdentifier, Chip = half.Id });
        var result = CircuitSerializer.Load(doc);
        Assert.NotEmpty(result.Warnings);
        Assert.Empty(result.Circuit.Components.OfType<CustomChip>());
    }

    [Fact]
    public void ChipsTooBigToRunAreRefused()
    {
        // Each chip holds ten of the one before: a million gates after six.
        var circuit = new Circuit();
        var m = new Maker();
        m.Out(m.Gate(GateKind.Not, m.In("A")), "Q");
        var chip = m.Make("X1");
        string? problem = null;
        var chips = new List<ChipDefinition> { chip };
        for (int level = 2; level < 8 && problem is null; level++)
        {
            // Put together by hand: making the circuit would run all of it.
            var dto = new ChipDto
            {
                Id = Guid.NewGuid(),
                Name = $"X{level}",
                Components = [.. Enumerable.Range(0, 10).Select(_ => new ComponentDto { Id = Guid.NewGuid(), Type = CustomChip.TypeIdentifier, Chip = chips[^1].Id })],
            };
            chips.Add(new ChipDefinition(dto));
            problem = circuit.UseChips(chips);
        }
        Assert.Contains("too big", problem);
    }

    [Fact]
    public void AMissingChipIsAWarning()
    {
        var doc = CircuitSerializer.FromJson(new Rig(HalfAdder()).Json());
        doc.Chips = null;
        var result = CircuitSerializer.Load(doc);
        Assert.Contains("missing", Assert.Single(result.Warnings));
        Assert.Equal(2, result.Circuit.Components.Count);
    }

    // ---- Larger memories --------------------------------------------------------------------

    [Fact]
    public void Ram256StoresBytes()
    {
        var bench = new Bench();
        var ram = bench.Add(new Ram256x8());
        var address = bench.Add(new DipSwitch());
        bench.Circuit.SetProperty(address, address.GetProperties().First(p => p.Kind == PropertyKind.Integer).Name, "8");
        var data = bench.Add(new DipSwitch());
        bench.Circuit.SetProperty(data, data.GetProperties().First(p => p.Kind == PropertyKind.Integer).Name, "8");
        for (int i = 0; i < 8; i++)
        {
            bench.Circuit.Connect(address.Outputs[i], ram.Inputs[i]);
            bench.Circuit.Connect(data.Outputs[i], ram.Inputs[8 + i]);
        }
        ToggleSwitch we = bench.Switch(), clock = bench.Switch();
        bench.Wire(we.Outputs[0], ram.Inputs[16]);
        bench.Wire(clock.Outputs[0], ram.Inputs[17]);
        bench.Settle();
        void Dial(DipSwitch dip, int value)
        {
            dip.Value = value;
            bench.Circuit.MarkDirty(dip);
            bench.Settle();
        }
        void Write(int at, int value)
        {
            Dial(address, at);
            Dial(data, value);
            bench.Set(clock, true);
            bench.Settle();
            bench.Set(clock, false);
            bench.Settle();
        }
        Write(3, 0x55);                // WE is off: nothing happens
        Assert.Equal(0, Bench.Read(ram.Outputs));
        bench.Set(we, true);
        Write(3, 0x55);
        Write(255, 0xA7);
        Assert.Equal(0xA7, Bench.Read(ram.Outputs));
        Dial(address, 3);
        Assert.Equal(0x55, Bench.Read(ram.Outputs));

        var state = new Dictionary<string, string>();
        ram.SaveState(state);
        var copy = new Ram256x8();
        copy.LoadState(state);
        Assert.Equal(ram.Memory, copy.Memory);
    }

    [Fact]
    public void RomHoldsTheBytesTyped()
    {
        var rom = new Rom256x8();
        rom.SetProperty("Contents", "3E 05, ff ; the first three\n20: 1 2\nFF: AA BB");
        Assert.Equal([0x3E, 0x05, 0xFF, 0], rom.Memory.Take(4));
        Assert.Equal([1, 2, 0], rom.Memory.Skip(0x20).Take(3));
        Assert.Equal(0xAA, rom.Memory[255]);
        rom.SetProperty("Contents", "7");
        Assert.Equal([7, 0, 0], rom.Memory.Take(3));
        Assert.Equal(0, rom.Memory[255]);
    }

    [Fact]
    public void ARomKeepsItsProgramInsideAChip()
    {
        var m = new Maker();
        var rom = m.Add(new Rom256x8 { Contents = "05 0A" });
        m.Circuit.Connect(m.In("A"), rom.Inputs[0]);
        for (int i = 0; i < 4; i++) m.Out(rom.Outputs[i], $"Q{i}");
        var rig = new Rig(m.Make("ROM"));
        Assert.Equal(5, rig.Value);
        rig.Set("A", true);
        Assert.Equal(10, rig.Value);
    }
}
