using LogicLab.Core.Electronics;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;

namespace LogicLab.Core.Tests;

/// <summary>74-series logic chips driven through the analogue solver: switches with pull-downs in, voltages out.</summary>
public class LogicChipTests
{
    /// <summary>
    /// A 5 V battery, chips powered from it, and slide switches to drive their inputs, each with a 1 kΩ pull-down: small
    /// enough to pull a TTL input low, which pulls itself up.
    /// </summary>
    private sealed class Bench
    {
        public Breadboard B { get; } = new();
        public Battery Battery { get; }

        public Bench(double volts = 5) => Battery = B.Battery(volts);

        public T Chip<T>(T chip, LogicFamily family = LogicFamily.HC) where T : LogicIc
        {
            chip.Family = family;
            B.Add(chip);
            B.Wire(chip.Supply, Battery.Positive);
            B.Wire(chip.Ground, Battery.Negative);
            return chip;
        }

        /// <summary>A switch from + to the pin, with a pull-down to −: off reads low, on reads high.</summary>
        public SlideSwitch Switch(Pin pin)
        {
            var s = B.Add(new SlideSwitch());
            B.Wire(Battery.Positive, s.Terminals[0]);
            B.Wire(s.Terminals[1], pin);
            var pullDown = B.Resistor(1e3);
            B.Wire(pin, pullDown.Terminals[0]);
            B.Wire(pullDown.Terminals[1], Battery.Negative);
            return s;
        }

        public void Set(SlideSwitch s, bool on)
        {
            s.IsOn = on;
            B.Circuit.MarkDirty(s);
            B.Solve();
        }

        /// <summary>A rising and a falling edge from a switch, as a press and release would make.</summary>
        public void Pulse(SlideSwitch s)
        {
            Set(s, true);
            Set(s, false);
        }

        public void Tie(Pin pin, bool high) => B.Wire(pin, high ? Battery.Positive : Battery.Negative);

        public static bool High(Pin pin) => pin.Voltage > 3.5;
        public static bool Low(Pin pin) => pin.Voltage < 1;
    }

    public static TheoryData<string> Gates => ["NAND", "AND", "OR", "XOR"];

    [Theory]
    [MemberData(nameof(Gates))]
    public void QuadGateTruthTables(string gate)
    {
        Func<bool, bool, bool> expected = gate switch
        {
            "NAND" => (a, b) => !(a && b),
            "AND" => (a, b) => a && b,
            "OR" => (a, b) => a || b,
            _ => (a, b) => a != b,
        };
        var bench = new Bench();
        LogicIc chip = gate switch { "NAND" => new Ic7400(), "AND" => new Ic7408(), "OR" => new Ic7432(), _ => new Ic7486() };
        bench.Chip(chip);
        // Every gate gets its own switches: gate g has inputs A, B and output Y at these pins.
        (int A, int B, int Y)[] gates = [(1, 2, 3), (4, 5, 6), (9, 10, 8), (12, 13, 11)];
        var switches = gates.Select(g => (A: bench.Switch(chip.PinNumber(g.A)), B: bench.Switch(chip.PinNumber(g.B)))).ToArray();
        foreach (var (a, b) in new[] { (false, false), (false, true), (true, false), (true, true) })
        {
            foreach (var s in switches)
            {
                bench.Set(s.A, a);
                bench.Set(s.B, b);
            }
            foreach (var g in gates)
                Assert.True(expected(a, b) ? Bench.High(chip.PinNumber(g.Y)) : Bench.Low(chip.PinNumber(g.Y)),
                    $"{chip.PartNumber} pin {g.Y} with A={a} B={b}: {chip.PinNumber(g.Y).Voltage:0.00} V");
        }
        Assert.Null(chip.Warning);
    }

    [Fact]
    public void NorGatesHaveTheirOutputsFirst()
    {
        var bench = new Bench();
        var chip = bench.Chip(new Ic7402());
        var a = bench.Switch(chip.PinNumber(2));
        bench.Tie(chip.PinNumber(3), high: false);
        bench.B.Solve();
        Assert.True(Bench.High(chip.PinNumber(1))); // 0 NOR 0 = 1
        bench.Set(a, true);
        Assert.True(Bench.Low(chip.PinNumber(1)));
    }

    [Fact]
    public void AChainOfGatesSettlesInOneSolve()
    {
        // Six inverters in a row: the input ripples through all of them at once, even with time standing still.
        var bench = new Bench();
        var chip = bench.Chip(new Ic7404());
        (int A, int Y)[] inverters = [(1, 2), (3, 4), (5, 6), (9, 8), (11, 10), (13, 12)];
        for (int i = 0; i + 1 < inverters.Length; i++)
            bench.B.Wire(chip.PinNumber(inverters[i].Y), chip.PinNumber(inverters[i + 1].A));
        var input = bench.Switch(chip.PinNumber(1));
        var last = chip.PinNumber(12);

        bench.B.Solve();
        Assert.True(Bench.Low(last)); // six inversions of low
        bench.Set(input, true);
        Assert.True(Bench.High(last));
        Assert.Null(chip.Warning);
    }

    [Fact]
    public void ALoopThatNeverSettlesIsReported()
    {
        // Three inverters in a ring: a ring oscillator, which in a real chip flips millions of times a second.
        var bench = new Bench();
        var chip = bench.Chip(new Ic7404());
        bench.B.Wire(chip.PinNumber(2), chip.PinNumber(3));
        bench.B.Wire(chip.PinNumber(4), chip.PinNumber(5));
        bench.B.Wire(chip.PinNumber(6), chip.PinNumber(1));
        bench.B.Solve();
        Assert.Contains("never settle", chip.Warning);
    }

    [Fact]
    public void TtlInputsLeftOpenReadHighButCmosInputsAreFlagged()
    {
        var ls = new Bench();
        var and = ls.Chip(new Ic7408(), LogicFamily.LS);
        var led = ls.B.Add(new LightEmittingDiode());
        ls.B.Wire(and.PinNumber(3), led.Anode);
        ls.B.Wire(led.Cathode, ls.Battery.Negative);
        ls.B.Solve();
        // Ben Eater's favourite: an LS output drives an LED with no resistor, and open inputs count as high.
        Assert.True(led.IsLit);
        Assert.InRange(led.Current, 0.005, 0.03);
        Assert.Null(and.Warning);

        // But a big pull-down cannot hold a TTL input low against its own pull-up: it sits in no man's land.
        var weak = ls.B.Resistor(10e3);
        ls.B.Wire(and.PinNumber(1), weak.Terminals[0]);
        ls.B.Wire(weak.Terminals[1], ls.Battery.Negative);
        ls.B.Solve();
        Assert.Contains("Pin 1 (1A) is at", and.Warning);

        var hc = new Bench();
        var hcAnd = hc.Chip(new Ic7408());
        var resistor = hc.B.Resistor(330);
        hc.B.Wire(hcAnd.PinNumber(3), resistor.Terminals[0]);
        hc.B.Wire(resistor.Terminals[1], hc.Battery.Negative);
        hc.B.Solve();
        Assert.Contains("Pin 1 (1A) is not connected", hcAnd.Warning);
        Assert.Contains(hcAnd.PinStates, p => p.Number == 1 && p.Function.EndsWith("floating"));

        // Unused gates with open inputs are fine: their outputs go nowhere.
        hc.Tie(hcAnd.PinNumber(1), high: true);
        hc.Tie(hcAnd.PinNumber(2), high: true);
        hc.B.Solve();
        Assert.Null(hcAnd.Warning);
        Assert.True(Bench.High(hcAnd.PinNumber(3)));
    }

    [Fact]
    public void AnOutputDrivingAnLedWithoutAResistorIsWarnedAbout()
    {
        var bench = new Bench();
        var chip = bench.Chip(new Ic7404());
        bench.Tie(chip.PinNumber(1), high: false);
        var led = bench.B.Add(new LightEmittingDiode());
        bench.B.Wire(chip.PinNumber(2), led.Anode);
        bench.B.Wire(led.Cathode, bench.Battery.Negative);
        bench.B.Solve();
        Assert.Contains("Pin 2 (1Y) is carrying", chip.Warning);

        // With 330 Ω it is a comfortable 9 mA or so.
        bench.B.Circuit.Disconnect(bench.B.Circuit.Wires.Single(w => w.From == led.Cathode || w.To == led.Cathode));
        var resistor = bench.B.Resistor(330);
        bench.B.Wire(led.Cathode, resistor.Terminals[0]);
        bench.B.Wire(resistor.Terminals[1], bench.Battery.Negative);
        bench.B.Solve();
        Assert.Null(chip.Warning);
        Assert.InRange(led.Current, 0.006, 0.012);
    }

    [Fact]
    public void NothingHappensWithoutPowerOrWithItBackwards()
    {
        var bench = new Bench();
        var chip = bench.B.Add(new Ic7404());
        bench.B.Wire(chip.Ground, bench.Battery.Negative);
        bench.Tie(chip.PinNumber(1), high: false);
        bench.B.Solve();
        Assert.False(chip.IsPowered);
        Assert.Contains(chip.PinStates, p => p.Number == 2 && p.Function.EndsWith("(chip off)"));

        var reversed = new Bench();
        var backwards = reversed.B.Add(new Ic7404());
        reversed.B.Wire(backwards.Supply, reversed.Battery.Negative);
        reversed.B.Wire(backwards.Ground, reversed.Battery.Positive);
        reversed.B.Solve();
        Assert.Contains("backwards", backwards.Warning);
    }

    [Fact]
    public void DFlipFlopTakesDOnTheRisingEdgeAndPresetAndClearActAtOnce()
    {
        var bench = new Bench();
        var ff = bench.Chip(new Ic7474());
        bench.Tie(ff.PinNumber(1), high: true); // CLR̅ inactive
        var preset = bench.B.Add(new SlideSwitch()); // PRE̅ held high through 10 kΩ; the switch pulls it low
        var pullUp = bench.B.Resistor(10e3);
        bench.B.Wire(ff.PinNumber(4), pullUp.Terminals[0]);
        bench.B.Wire(pullUp.Terminals[1], bench.Battery.Positive);
        bench.B.Wire(ff.PinNumber(4), preset.Terminals[0]);
        bench.B.Wire(preset.Terminals[1], bench.Battery.Negative);
        var d = bench.Switch(ff.PinNumber(2));
        var clock = bench.Switch(ff.PinNumber(3));
        bench.B.Solve();
        Assert.False(ff.Q1);

        bench.Set(d, true);
        Assert.False(ff.Q1); // D alone does nothing
        bench.Set(clock, true);
        Assert.True(ff.Q1);
        Assert.True(Bench.High(ff.PinNumber(5)));
        Assert.True(Bench.Low(ff.PinNumber(6)));

        bench.Set(d, false);
        bench.Set(clock, false); // a falling edge does nothing
        Assert.True(ff.Q1);
        bench.Set(clock, true);
        Assert.False(ff.Q1);

        bench.Set(preset, true); // PRE̅ low: Q goes high without a clock
        Assert.True(ff.Q1);
    }

    [Fact]
    public void CounterCountsLoadsClearsAndCarries()
    {
        var bench = new Bench();
        var counter = bench.Chip(new Ic74161());
        var clear = bench.Switch(counter.PinNumber(1)); // CLR̅: on = run
        var clock = bench.Switch(counter.PinNumber(2));
        var load = bench.Switch(counter.PinNumber(9));  // LOAD̅: on = count
        bench.Tie(counter.PinNumber(7), high: true);     // ENP
        bench.Tie(counter.PinNumber(10), high: true);    // ENT
        foreach (var (pin, high) in new[] { (3, true), (4, false), (5, true), (6, false) }) bench.Tie(counter.PinNumber(pin), high); // A-D = 5
        bench.Set(clear, true);
        bench.Set(load, true);

        for (int i = 0; i < 3; i++) bench.Pulse(clock);
        Assert.Equal(3, counter.Count);
        int[] q = [14, 13, 12, 11]; // QA-QD
        Assert.Equal([true, true, false, false], q.Select(p => Bench.High(counter.PinNumber(p))));

        bench.Set(load, false);
        bench.Pulse(clock);
        Assert.Equal(5, counter.Count);
        bench.Set(load, true);

        for (int i = 0; i < 10; i++) bench.Pulse(clock);
        Assert.Equal(15, counter.Count);
        Assert.True(Bench.High(counter.PinNumber(15))); // RCO
        bench.Pulse(clock);
        Assert.Equal(0, counter.Count); // wraps
        Assert.True(Bench.Low(counter.PinNumber(15)));

        bench.Pulse(clock);
        bench.Set(clear, false); // CLR̅ low: clears without a clock edge
        Assert.Equal(0, counter.Count);
        Assert.Null(counter.Warning);
    }

    [Fact]
    public void ShiftRegisterShiftsLatchesAndLetsGoOfItsOutputs()
    {
        var bench = new Bench();
        var sr = bench.Chip(new Ic74595());
        bench.Tie(sr.PinNumber(10), high: true); // SRCLR̅ inactive
        var enable = bench.Switch(sr.PinNumber(13)); // OE̅: off (low) = outputs on
        var data = bench.Switch(sr.PinNumber(14));
        var shift = bench.Switch(sr.PinNumber(11));
        var latch = bench.Switch(sr.PinNumber(12));
        bench.B.Solve();

        // Shift in 1, 0, 1, 1: the first bit in ends up furthest along (QD), the last in QA.
        foreach (var bit in new[] { true, false, true, true })
        {
            bench.Set(data, bit);
            bench.Pulse(shift);
        }
        Assert.Equal(0, sr.Latch); // nothing shows until RCLK
        bench.Pulse(latch);
        Assert.Equal(0b1011, sr.Latch);
        int[] outputs = [15, 1, 2, 3, 4, 5, 6, 7];
        Assert.Equal([true, true, false, true, false, false, false, false], outputs.Select(p => Bench.High(sr.PinNumber(p))));

        bench.Set(enable, true); // OE̅ high: outputs float
        Assert.Contains(sr.PinStates, p => p.Number == 15 && p.Function.EndsWith(": off"));

        for (int i = 0; i < 4; i++) bench.Pulse(shift);
        Assert.True(Bench.High(sr.PinNumber(9))); // QH' carries the first bit out to the next chip
    }

    [Fact]
    public void TimerBlinksAtTheRateItsFormulaPredicts()
    {
        // The astable circuit from the NE555 datasheet (and Ben Eater's clock): RA from + to DIS, RB from DIS to THR
        // and TRIG, C from there to −. High for 0.693·(RA + RB)·C, low for 0.693·RB·C.
        var b = new Breadboard();
        var battery = b.Battery(5);
        var timer = b.Add(new Timer555());
        b.Wire(timer.Supply, battery.Positive);
        b.Wire(timer.Ground, battery.Negative);
        b.Wire(timer.ResetPin, battery.Positive);
        var ra = b.Resistor(1e3);
        var rb = b.Resistor(10e3);
        var c = b.Add(new Capacitor { Capacitance = 10e-6 });
        b.Wire(battery.Positive, ra.Terminals[0]);
        b.Wire(ra.Terminals[1], timer.Discharge);
        b.Wire(timer.Discharge, rb.Terminals[0]);
        b.Wire(rb.Terminals[1], timer.Threshold);
        b.Wire(timer.Threshold, timer.Trigger);
        b.Wire(timer.Trigger, c.Terminals[0]);
        b.Wire(c.Terminals[1], battery.Negative);
        var led = b.Add(new LightEmittingDiode());
        var limit = b.Resistor(330);
        b.Wire(timer.Output, limit.Terminals[0]);
        b.Wire(limit.Terminals[1], led.Anode);
        b.Wire(led.Cathode, battery.Negative);
        b.Solve();

        var rises = new List<double>();
        double highTime = 0, t = 0;
        bool was = timer.IsOutputHigh;
        const double step = 0.0005;
        for (; t < 2; t += step)
        {
            b.Sim.Run(step);
            if (timer.IsOutputHigh && !was) rises.Add(t);
            if (timer.IsOutputHigh && rises.Count > 0) highTime += step;
            was = timer.IsOutputHigh;
        }
        Assert.True(rises.Count >= 10, $"only {rises.Count} rising edges in 2 s");
        double period = (rises[^1] - rises[0]) / (rises.Count - 1);
        Assert.InRange(period, 0.1455 * 0.9, 0.1455 * 1.1);
        double duty = highTime / (t - rises[0]);
        Assert.InRange(duty, 0.48, 0.58); // 11k / 21k = 52 %
        Assert.Null(timer.Warning);
        Assert.All(b.Circuit.Components.OfType<ElectricalPart>(), p => Assert.Null(p.Warning));
    }

    [Fact]
    public void TimerResetHoldsTheOutputLow()
    {
        var b = new Breadboard();
        var battery = b.Battery(5);
        var timer = b.Add(new Timer555());
        b.Wire(timer.Supply, battery.Positive);
        b.Wire(timer.Ground, battery.Negative);
        b.Wire(timer.Trigger, battery.Negative); // trigger held low: output high
        b.Solve();
        Assert.True(timer.IsOutputHigh);
        Assert.Contains("RESET (pin 4) is not connected", timer.Warning);

        b.Wire(timer.ResetPin, battery.Negative);
        b.Solve();
        Assert.False(timer.IsOutputHigh);
        Assert.True(timer.Output.Voltage < 0.5);
    }

    [Fact]
    public void JkFlipFlopHoldsSetsClearsAndFlipsOnTheFallingEdge()
    {
        var bench = new Bench();
        var ff = bench.Chip(new Ic7476());
        Assert.Equal((5, 13), (ff.Supply.Index + 1, ff.Ground.Index + 1)); // unlike most chips, not the corners
        var clock = bench.Switch(ff.PinNumber(1));
        var preset = bench.Switch(ff.PinNumber(2));
        var clear = bench.Switch(ff.PinNumber(3));
        var j = bench.Switch(ff.PinNumber(4));
        var k = bench.Switch(ff.PinNumber(16));
        bench.Set(clear, true);
        bench.Set(preset, true);
        bench.Pulse(preset);        // ends with PRE̅ low: set at once, without a clock
        Assert.True(ff.Q1);
        bench.Set(clear, false);    // both low: both outputs high
        Assert.True(Bench.High(ff.PinNumber(15)) && Bench.High(ff.PinNumber(14)));
        bench.Set(preset, true);
        Assert.False(ff.Q1);        // CLR̅ alone
        bench.Set(clear, true);

        bool q = false;
        foreach (var (jOn, kOn) in new[] { (false, false), (true, false), (false, false), (true, false), (false, true), (false, true), (true, true), (true, true), (true, true) })
        {
            bench.Set(j, jOn);
            bench.Set(k, kOn);
            bench.Set(clock, true);
            Assert.Equal(q, ff.Q1); // the rising edge does nothing
            bench.Set(clock, false);
            q = (jOn, kOn) switch { (true, true) => !q, (true, false) => true, (false, true) => false, _ => q };
            Assert.Equal(q, ff.Q1);
            Assert.Equal(q, Bench.High(ff.PinNumber(15)));
            Assert.Equal(q, Bench.Low(ff.PinNumber(14)));
        }
        Assert.Null(ff.Warning);
    }

    [Fact]
    public void AdderAddsWithCarry()
    {
        var bench = new Bench();
        var adder = bench.Chip(new Ic74283());
        var a = Ic74283.A.Select(p => bench.Switch(adder.PinNumber(p))).ToArray();
        var b = Ic74283.B.Select(p => bench.Switch(adder.PinNumber(p))).ToArray();
        var carry = bench.Switch(adder.PinNumber(7));
        for (int n = 0; n < 512; n++)
        {
            for (int i = 0; i < 9; i++)
            {
                var s = i < 4 ? a[i] : i < 8 ? b[i - 4] : carry;
                s.IsOn = (n >> i & 1) != 0;
                bench.B.Circuit.MarkDirty(s);
            }
            bench.B.Solve();
            int sum = Ic74283.Sum.Append(9).Select((p, i) => Bench.High(adder.PinNumber(p)) ? 1 << i : 0).Sum();
            Assert.Equal((n & 15) + (n >> 4 & 15) + (n >> 8), sum);
        }
        Assert.Null(adder.Warning);
    }

    [Fact]
    public void MultiplexerPassesOneOfTwoNumbers()
    {
        var bench = new Bench();
        var mux = bench.Chip(new Ic74157());
        // From the datasheet, on purpose not from the chip's own lists.
        SlideSwitch[] a = [.. new[] { 2, 5, 11, 14 }.Select(p => bench.Switch(mux.PinNumber(p)))];
        SlideSwitch[] b = [.. new[] { 3, 6, 10, 13 }.Select(p => bench.Switch(mux.PinNumber(p)))];
        var select = bench.Switch(mux.PinNumber(1));
        var off = bench.Switch(mux.PinNumber(15));
        for (int n = 0; n < 1024; n++)
        {
            SlideSwitch[] all = [.. a, .. b, select, off];
            for (int i = 0; i < 10; i++)
            {
                all[i].IsOn = (n >> i & 1) != 0;
                bench.B.Circuit.MarkDirty(all[i]);
            }
            bench.B.Solve();
            int y = new[] { 4, 7, 9, 12 }.Select((p, i) => Bench.High(mux.PinNumber(p)) ? 1 << i : 0).Sum();
            Assert.Equal(off.IsOn ? 0 : select.IsOn ? n >> 4 & 15 : n & 15, y);
        }
        Assert.Null(mux.Warning);
    }

    [Fact]
    public void DecoderPullsTheChosenOutputLow()
    {
        var bench = new Bench();
        var decoder = bench.Chip(new Ic74139());
        foreach (var (g, a, b, y) in new[] { (1, 2, 3, new[] { 4, 5, 6, 7 }), (15, 14, 13, new[] { 12, 11, 10, 9 }) })
        {
            var (enable, low, high) = (bench.Switch(decoder.PinNumber(g)), bench.Switch(decoder.PinNumber(a)), bench.Switch(decoder.PinNumber(b)));
            for (int n = 0; n < 8; n++)
            {
                bench.Set(low, (n & 1) != 0);
                bench.Set(high, (n & 2) != 0);
                bench.Set(enable, (n & 4) != 0);
                for (int i = 0; i < 4; i++)
                    Assert.True(n == i ? Bench.Low(decoder.PinNumber(y[i])) : Bench.High(decoder.PinNumber(y[i])), $"{n}: output {i}");
            }
        }
        Assert.Null(decoder.Warning);
    }

    [Fact]
    public void BusRegisterLoadsWhenEnabledAndLetsGoOfItsOutputs()
    {
        var bench = new Bench();
        var register = bench.Chip(new Ic74173());
        var data = Ic74173.D.Select(p => bench.Switch(register.PinNumber(p))).ToArray();
        var clock = bench.Switch(register.PinNumber(7));
        var g1 = bench.Switch(register.PinNumber(9));
        var g2 = bench.Switch(register.PinNumber(10));
        var n = bench.Switch(register.PinNumber(2));
        var clear = bench.Switch(register.PinNumber(15));
        bench.Tie(register.PinNumber(1), high: false);
        bench.Set(data[0], true);
        bench.Set(data[2], true);
        foreach (var gate in new[] { g1, g2 }) // either one high keeps the old value
        {
            bench.Set(gate, true);
            bench.Pulse(clock);
            Assert.Equal(0, register.Value);
            bench.Set(gate, false);
        }
        bench.Pulse(clock);
        Assert.Equal(5, register.Value);
        Assert.Equal([true, false, true, false], Ic74173.Q.Select(p => Bench.High(register.PinNumber(p))));

        bench.Set(n, true);
        Assert.Contains(register.PinStates, p => p.Number == 3 && p.Function.EndsWith(": off"));
        Assert.Equal(5, register.Value); // hidden, not lost
        bench.Set(n, false);
        Assert.True(Bench.High(register.PinNumber(3)));
        bench.Set(clear, true);          // active high on this chip
        Assert.Equal(0, register.Value);
        Assert.Null(register.Warning);
    }

    [Fact]
    public void OctalRegisterTakesEveryClockEdge()
    {
        var bench = new Bench();
        var register = bench.Chip(new Ic74273());
        var data = Ic74273.D.Select(p => bench.Switch(register.PinNumber(p))).ToArray();
        var clock = bench.Switch(register.PinNumber(11));
        var clear = bench.Switch(register.PinNumber(1)); // CLR̅: on = run
        bench.Set(clear, true);
        foreach (int value in new[] { 0x01, 0x80, 0xA6, 0xFF })
        {
            for (int i = 0; i < 8; i++) bench.Set(data[i], (value >> i & 1) != 0);
            Assert.NotEqual(value, register.Value);
            bench.Pulse(clock);
            Assert.Equal(value, register.Value);
            Assert.Equal(value, Ic74273.Q.Select((p, i) => Bench.High(register.PinNumber(p)) ? 1 << i : 0).Sum());
        }
        bench.Set(clear, false);
        Assert.Equal(0, register.Value);
        Assert.Null(register.Warning);
    }

    [Fact]
    public void TransceiverCopiesEitherWayOrLetsGo()
    {
        var bench = new Bench();
        var bus = bench.Chip(new Ic74245());
        var direction = bench.Switch(bus.PinNumber(1));
        var disable = bench.Switch(bus.PinNumber(19));
        // A1 and B2 are driven through 10 kΩ, so the chip can win when it drives them; everything else floats low.
        void Pull(int pin, bool high)
        {
            var resistor = bench.B.Resistor(10e3);
            bench.B.Wire(bus.PinNumber(pin), resistor.Terminals[0]);
            bench.B.Wire(resistor.Terminals[1], high ? bench.Battery.Positive : bench.Battery.Negative);
        }
        for (int i = 0; i < 8; i++)
        {
            Pull(Ic74245.A[i], i == 0);
            Pull(Ic74245.B[i], i == 1);
        }

        bench.Set(direction, true); // A to B
        Assert.Equal([true, false], new[] { 0, 1 }.Select(i => Bench.High(bus.PinNumber(Ic74245.B[i]))));
        bench.Set(direction, false); // B to A
        Assert.Equal([false, true], new[] { 0, 1 }.Select(i => Bench.High(bus.PinNumber(Ic74245.A[i]))));
        bench.Set(disable, true);
        Assert.True(Bench.High(bus.PinNumber(2)) && Bench.High(bus.PinNumber(17))); // back to their resistors
        Assert.True(Bench.Low(bus.PinNumber(3)) && Bench.Low(bus.PinNumber(18)));
        Assert.Null(bus.Warning);
    }

    [Fact]
    public void RegistersKeepTheirValuesThroughSaveAndLoad()
    {
        var bench = new Bench();
        var four = bench.Chip(new Ic74173());
        var eight = bench.Chip(new Ic74273());
        var jk = bench.Chip(new Ic7476());
        foreach (int pin in new[] { 1, 2, 9, 10, 15, 11, 13 }) bench.Tie(four.PinNumber(pin), high: false);
        foreach (int pin in new[] { 14, 12 }) bench.Tie(four.PinNumber(pin), high: true);     // 0101
        for (int i = 0; i < 8; i++) bench.Tie(eight.PinNumber(Ic74273.D[i]), high: i is 1 or 7); // 1000 0010
        bench.Tie(eight.PinNumber(1), high: true);
        foreach (int pin in new[] { 2, 3, 4, 7, 8, 16 }) bench.Tie(jk.PinNumber(pin), high: true);
        var clock = bench.Switch(four.PinNumber(7));
        bench.B.Wire(four.PinNumber(7), eight.PinNumber(11));
        bench.B.Wire(four.PinNumber(7), jk.PinNumber(1));
        bench.B.Solve();
        bench.Pulse(clock);
        Assert.Equal((5, 0x82, true), (four.Value, eight.Value, jk.Q1));

        var json = CircuitSerializer.ToJson(CircuitSerializer.ToDocument(bench.B.Circuit));
        var loaded = CircuitSerializer.Load(CircuitSerializer.FromJson(json)).Circuit;
        new Simulation.Simulator(loaded).Propagate();
        Assert.Equal(5, loaded.Components.OfType<Ic74173>().Single().Value);
        Assert.Equal(0x82, loaded.Components.OfType<Ic74273>().Single().Value);
        Assert.True(loaded.Components.OfType<Ic7476>().Single().Q1); // J = K = 1: a false edge would have flipped it
    }

    [Fact]
    public void ChipsKeepTheirStateThroughSaveAndLoadWithoutAFakeClockEdge()
    {
        var bench = new Bench();
        var counter = bench.Chip(new Ic74161(), LogicFamily.LS);
        foreach (var pin in new[] { 1, 7, 9, 10 }) bench.Tie(counter.PinNumber(pin), high: true);
        var clock = bench.Switch(counter.PinNumber(2));
        bench.B.Solve(); // power on with the clock low
        for (int i = 0; i < 5; i++) bench.Pulse(clock);
        bench.Set(clock, true); // left high: reloading must not count it again
        Assert.Equal(6, counter.Count);

        var json = CircuitSerializer.ToJson(CircuitSerializer.ToDocument(bench.B.Circuit));
        var loaded = CircuitSerializer.Load(CircuitSerializer.FromJson(json)).Circuit;
        var again = loaded.Components.OfType<Ic74161>().Single();
        Assert.Equal(LogicFamily.LS, again.Family);
        Assert.Equal("74LS161", again.PartNumber);
        new Simulation.Simulator(loaded).Propagate();
        Assert.Equal(6, again.Count);
    }
}
