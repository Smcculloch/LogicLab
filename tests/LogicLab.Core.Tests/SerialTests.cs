using System.Diagnostics;
using System.Text;
using LogicLab.Core.Electronics;
using LogicLab.Core.Electronics.Computer;
using LogicLab.Core.Examples;
using LogicLab.Core.Model;
using LogicLab.Core.Serialization;
using LogicLab.Core.Simulation;

namespace LogicLab.Core.Tests;

/// <summary>The serial port: the line itself, the W65C51N, the terminal, and the programs that use them.</summary>
public class SerialTests
{
    // ---- The line ---------------------------------------------------------------------------

    /// <summary>Sends characters from one end to the other, with steps of a given part of a bit.</summary>
    private static (string Text, int Errors) Transfer(string text, double sendBaud, double receiveBaud, double step, int dataBits = 8)
    {
        var sender = new SerialSender { Baud = sendBaud };
        var receiver = new SerialReceiver { Baud = receiveBaud, DataBits = dataBits };
        var got = new StringBuilder();
        int errors = 0;
        var waiting = new Queue<char>(text);
        double dt = step / sendBaud;
        for (int i = 0; i < (text.Length + 3) * 12 / step; i++)
        {
            bool level = sender.Level;
            if (i > 5 && !sender.IsBusy && waiting.TryDequeue(out char c)) sender.Start(c, dataBits);
            else sender.Elapse(dt);
            if (!receiver.Elapse(dt, level, out int character, out bool error)) continue;
            got.Append((char)character);
            if (error) errors++;
        }
        return (got.ToString(), errors);
    }

    [Theory]
    [InlineData(0.01)]
    [InlineData(0.125)]
    [InlineData(0.11)]
    public void CharactersArriveAsTheyWereSent(double step)
    {
        const string text = "Hello, U\0\u007F\u00FF!";
        Assert.Equal((text, 0), Transfer(text, 300, 300, step));
        Assert.Equal((text, 0), Transfer(text, 300, 306, step)); // two per cent is close enough
        Assert.Equal(("Hello", 0), Transfer("Hello", 1200, 1200, step, dataBits: 7));
    }

    [Fact]
    public void AnotherSpeedMakesNonsense()
    {
        var (text, errors) = Transfer("Hello", 300, 600, 0.05);
        Assert.NotEqual("Hello", text);
        Assert.True(errors > 0 || text.Length != 5);
    }

    // ---- The chip's registers -----------------------------------------------------------------

    /// <summary>300 baud, by the chip's own clock, 8 bits, 1 stop bit.</summary>
    private const byte Baud300 = 0b0001_0110;

    [Fact]
    public void TheRegistersDoWhatTheDatasheetSays()
    {
        var acia = new W65C51();
        Assert.Equal((0x10, 0, 0), (acia.Peek(1), acia.Command, acia.Control)); // after a reset: only "transmitter empty"
        Assert.True(acia.TxD && acia.RtsPin && acia.DtrPin);
        acia.Write(W65C51.RegControl, 0x1E);
        Assert.Equal(9600, acia.Baud);
        acia.Write(W65C51.RegCommand, 0xEB);
        Assert.False(acia.RtsPin || acia.DtrPin);
        acia.Write(W65C51.RegStatus, 0x55); // the programmed reset: the low five bits of the command, and not the control
        Assert.Equal((0xE0, 0x1E), (acia.Command, acia.Control));
        acia.Write(W65C51.RegCommand, 0x0C); // a break
        Assert.False(acia.TxD);
        acia.Reset();
        Assert.Equal((0, 0), (acia.Command, acia.Control));
        acia.Crystal = W65C51.StandardCrystal / 2;
        acia.Write(W65C51.RegControl, Baud300);
        Assert.Equal(150, acia.Baud);
    }

    private static void Receive(W65C51 acia, int value, bool stopBit = true)
    {
        const double dt = 1 / 3000.0;
        for (int i = 0; i < 5; i++) acia.Elapse(dt, true);
        for (int i = 0; i < 100; i++) acia.Elapse(dt, i / 10 is var bit && bit == 9 ? stopBit : bit > 0 && (value >> (bit - 1) & 1) != 0);
        for (int i = 0; i < 5; i++) acia.Elapse(dt, true);
    }

    [Fact]
    public void AReceivedCharacterWaitsUntilItIsRead()
    {
        var acia = new W65C51();
        acia.Write(W65C51.RegControl, Baud300);
        acia.Write(W65C51.RegCommand, 0x09); // ready, with receiver interrupts
        Receive(acia, 'k');
        Assert.True(acia.Irq);
        Assert.Equal(0x98, acia.Peek(1));       // interrupt, transmitter empty, receiver full
        acia.CompleteRead(W65C51.RegStatus);
        Assert.False(acia.Irq);
        Assert.Equal(0x18, acia.Peek(1));
        Receive(acia, 'l');                     // nobody read the k
        Assert.Equal(W65C51.Overrun, acia.Peek(1) & W65C51.Overrun);
        Assert.Equal((byte)'l', acia.Peek(0));
        acia.CompleteRead(W65C51.RegData);
        acia.CompleteRead(W65C51.RegStatus);
        Assert.Equal(0x10, acia.Peek(1));
        Receive(acia, 0, stopBit: false);
        Assert.Equal(W65C51.FramingError, acia.Peek(1) & W65C51.FramingError);
    }

    [Fact]
    public void TheTransmitterIsNotBuffered()
    {
        var acia = new W65C51();
        acia.Write(W65C51.RegControl, Baud300);
        acia.Write(W65C51.RegCommand, 0x0B);
        acia.Write(W65C51.RegData, (byte)'a');
        Assert.False(acia.TxD); // the start bit
        for (int i = 0; i < 90; i++) acia.Elapse(1 / 3000.0, true);
        Assert.Equal(0x10, acia.Peek(1)); // still busy, and it says it is empty all the same
        Assert.Equal(0, acia.Spoiled);
        acia.Write(W65C51.RegData, (byte)'b');
        Assert.Equal(1, acia.Spoiled);
        for (int i = 0; i < 105; i++) acia.Elapse(1 / 3000.0, true);
        acia.Write(W65C51.RegData, (byte)'c');
        Assert.Equal(1, acia.Spoiled);
    }

    [Fact]
    public void ItGoesOnInTheMiddleOfACharacterAfterLoading()
    {
        var acia = new W65C51();
        acia.Write(W65C51.RegControl, Baud300);
        acia.Write(W65C51.RegCommand, 0x0B);
        acia.Write(W65C51.RegData, 0x35);
        for (int i = 0; i < 2; i++) acia.Elapse(1 / 3000.0, true);
        for (int i = 0; i < 100; i++)
        {
            var copy = new W65C51();
            copy.LoadState(acia.SaveState());
            Assert.Equal(acia.SaveState(), copy.SaveState());
            Assert.Equal(acia.TxD, copy.TxD);
            acia = copy;
            acia.Elapse(1 / 3000.0, i / 10 % 2 == 0);
        }
        new W65C51().LoadState("nonsense;1,2;3"); // must not throw
        new W65C51().LoadState("");
    }

    // ---- The programs, on a bare processor ----------------------------------------------------

    /// <summary>A 6502 with a serial port and nothing around it, and the person at the other end.</summary>
    private sealed class Machine
    {
        private const double Cycle = 1 / 986.0;     // the 555's clock
        private const int StepsPerCycle = 3;

        private readonly W65C02 cpu = new();
        private readonly W65C51 acia = new();
        private readonly SerialSender keyboard = new();
        private readonly SerialReceiver screen = new();
        private readonly Queue<char> typed = [];
        private readonly StringBuilder shown = new();
        private double rest;

        public Machine(RomExample program)
        {
            var assembled = AssembledProgram.Assemble(program.Source);
            Assert.True(assembled.IsValid, string.Join("\n", assembled.Errors));
            Memory = assembled.Memory;
        }

        public byte[] Memory { get; }

        /// <summary>What a program put in the VIA.</summary>
        public byte[] Port { get; } = new byte[16];

        public string Shown => shown.ToString();

        public void Clock()
        {
            var bus = cpu.Bus;
            byte data = 0;
            if (bus.Address is >= 0x5000 and < 0x6000)
            {
                if (bus.IsRead)
                {
                    data = acia.Peek(bus.Address & 3);
                    acia.CompleteRead(bus.Address & 3);
                }
                else acia.Write(bus.Address & 3, bus.Data);
            }
            else if (bus.Address is >= 0x6000 and < 0x8000)
            {
                if (!bus.IsRead) Port[bus.Address & 15] = bus.Data;
            }
            else if (bus.IsRead) data = Memory[bus.Address];
            else
            {
                Assert.True(bus.Address < 0x4000);
                Memory[bus.Address] = bus.Data;
            }
            cpu.Clock(data);

            for (int i = 0; i < StepsPerCycle; i++)
            {
                const double dt = Cycle / StepsPerCycle;
                bool toComputer = keyboard.Level, fromComputer = acia.TxD;
                bool wasBusy = keyboard.IsBusy;
                keyboard.Elapse(dt);
                rest = wasBusy && !keyboard.IsBusy ? 0.1 : rest - dt;
                if (!keyboard.IsBusy && rest <= 0 && typed.TryDequeue(out char c)) keyboard.Start(c);
                acia.Elapse(dt, toComputer);
                if (!screen.Elapse(dt, fromComputer, out int character, out bool error)) continue;
                Assert.False(error, $"A garbled character after: {shown}");
                shown.Append((char)character);
            }
            Assert.Equal(0, acia.Spoiled);
        }

        /// <summary>Waits until the computer ends its text so, and returns what it said since the last time.</summary>
        public string WaitFor(string end, int cycles = 40_000)
        {
            for (int i = 0; i < cycles; i++)
            {
                Clock();
                if (!shown.ToString().EndsWith(end, StringComparison.Ordinal) || typed.Count > 0 || keyboard.IsBusy) continue;
                string text = Shown;
                shown.Clear();
                return text;
            }
            Assert.Fail($"Waited for “{end}”, and saw “{shown}”.");
            return "";
        }

        public string Command(string line)
        {
            foreach (char c in line + "\r") typed.Enqueue(c);
            string answer = WaitFor(">");
            Assert.StartsWith(line.Contains('\b') ? "" : line + "\r\n", answer);
            return answer[(answer.IndexOf("\r\n", StringComparison.Ordinal) + 2)..].TrimEnd('>').Trim();
        }

        public void Type(string text)
        {
            foreach (char c in text) typed.Enqueue(c);
        }
    }

    [Fact]
    public void TheEchoProgramGreetsAndRepeats()
    {
        var m = new Machine(ExampleRoms.Echo);
        Assert.Equal("Hello! Type something.\r\n", m.WaitFor("\n"));
        Assert.Equal(0xFF, m.Port[2]);
        m.Type("hi there\r");
        Assert.Equal("hi there\r\n", m.WaitFor("\n"));
        m.Type("a");
        Assert.Equal("a", m.WaitFor("a"));
        Assert.Equal(0b0110_0001, m.Port[0]);
    }

    [Fact]
    public void TheMonitorDoesWhatItsNotesSay()
    {
        var m = new Machine(ExampleRoms.Monitor);
        Assert.Equal("\r\n>", m.WaitFor(">"));
        string Bytes(int from) => $"{from:X4}: " + string.Join(' ', m.Memory.Skip(from).Take(8).Select(b => b.ToString("X2")));
        Assert.Equal(Bytes(0x8000), m.Command("r 8000"));
        Assert.StartsWith("8000: A2 FF 9A", Bytes(0x8000));
        Assert.Equal(Bytes(0x8008), m.Command("r"));

        Assert.Equal("", m.Command("w 6002 ff"));
        Assert.Equal("", m.Command("w 6000 55"));
        Assert.Equal((0xFF, 0x55), (m.Port[2], m.Port[0]));

        Assert.Equal("", m.Command("w 1000 a9 0f 8d 00 60 60"));
        Assert.StartsWith("1000: A9 0F 8D 00 60 60", m.Command("r 1000"));
        Assert.Equal("", m.Command("g 1000"));
        Assert.Equal(0x0F, m.Port[0]);
    }

    [Fact]
    public void TheMonitorForgivesMistakes()
    {
        var m = new Machine(ExampleRoms.Monitor);
        m.WaitFor(">");
        Assert.Equal("?", m.Command("help"));
        Assert.Equal("?", m.Command("w"));
        Assert.Equal("?", m.Command("g zz"));
        Assert.Equal("", m.Command(""));
        Assert.Equal("", m.Command("w  2FF  AB cD Ef")); // capitals, more spaces, on to the next page
        Assert.Equal((0xAB, 0xCD, 0xEF), (m.Memory[0x2FF], m.Memory[0x300], m.Memory[0x301]));
        m.Command("w 1200 11\b22\b\b33");               // rubbed out and typed again
        Assert.Equal(0x33, m.Memory[0x1200] & 0xFF);
    }

    // ---- On the breadboard --------------------------------------------------------------------

    private static (Circuit, Simulator, SerialTerminal) Load(string name)
    {
        var circuit = ExampleCircuits.All.Single(e => e.Name == name).Build();
        var sim = new Simulator(circuit);
        Assert.True(sim.Settle());
        return (circuit, sim, circuit.Components.OfType<SerialTerminal>().Single());
    }

    private static bool RunUntil(Simulator sim, Func<bool> done, double seconds)
    {
        for (double t = 0; t < seconds; t += 0.015)
        {
            if (done()) return true;
            sim.Run(0.015);
        }
        return done();
    }

    [Fact]
    public void YouCanTypeToTheComputer()
    {
        var (circuit, sim, terminal) = Load("6502 Computer: Serial Terminal");
        var clock = Stopwatch.StartNew();
        Assert.True(RunUntil(sim, () => terminal.Lines.Count > 1, 5), string.Join("|", terminal.Lines));
        Assert.Equal("Hello! Type something.", terminal.Lines[0]);
        Console.WriteLine($"Greeting after {circuit.Components.OfType<W65C02Chip>().Single().Cpu.Cycles} cycles, {clock.Elapsed.TotalSeconds:0.0} s of CPU");
        terminal.Type("ok");
        Assert.True(RunUntil(sim, () => terminal.Lines[^1].Length == 2, 2), string.Join("|", terminal.Lines));
        Assert.Equal("ok", terminal.Lines[^1]);
        Assert.Equal((0, 2), (terminal.Waiting, terminal.CursorColumn));
        Assert.All(circuit.Components.OfType<ElectricalPart>(), p => Assert.True(p.Warning is null, $"{p.TypeId} {p.Label}: {p.Warning}"));
        Assert.False(sim.Electrical.DidNotConverge);

        // The lights show the k, 01101011, once the o has faded.
        for (int i = 0; i < 20; i++) sim.Run(0.015);
        Assert.Equal("01101011", string.Concat(circuit.Components.OfType<LightEmittingDiode>().Where(l => l.X > 300 && l.Y > 400)
            .OrderBy(l => l.X).Select(l => l.Brightness > 0.05 ? '1' : '0')));
    }

    [Fact]
    public void TheMonitorAnswersOnTheBoardAlsoAfterLoading()
    {
        var (circuit, sim, terminal) = Load("6502 Computer: Memory Monitor");
        Assert.True(RunUntil(sim, () => terminal.Lines[^1] == ">", 3), string.Join("|", terminal.Lines));
        terminal.Type("xy\r");
        Assert.True(RunUntil(sim, () => terminal.Lines[^1] == ">x", 3), string.Join("|", terminal.Lines));
        sim.Run(0.004); // in the middle of a character

        var loaded = CircuitSerializer.Load(CircuitSerializer.FromJson(CircuitSerializer.ToJson(CircuitSerializer.ToDocument(circuit)))).Circuit;
        terminal = loaded.Components.OfType<SerialTerminal>().Single();
        sim = new Simulator(loaded);
        Assert.True(RunUntil(sim, () => terminal.Lines[^1] == ">" && terminal.Lines.Count > 3, 3), string.Join("|", terminal.Lines));
        Assert.Equal(["", ">xy", "?", ">"], terminal.Lines);
    }

    // ---- The terminal ---------------------------------------------------------------------------

    /// <summary>A terminal whose own output comes back to it.</summary>
    private static (Simulator, SerialTerminal, Circuit) Loop()
    {
        var circuit = new Circuit();
        var terminal = circuit.Add(new SerialTerminal());
        circuit.Connect(terminal.TxD, terminal.RxD);
        return (new Simulator(circuit), terminal, circuit);
    }

    [Theory]
    [InlineData(300)]
    [InlineData(2400)]
    [InlineData(19200)]
    public void WhatIsTypedComesBackOverALoop(int baud)
    {
        var (sim, terminal, circuit) = Loop();
        circuit.SetProperty(terminal, "Baud", baud.ToString());
        circuit.SetProperty(terminal, "Pause", "0");
        sim.Run(0.015);
        terminal.Type("The quick\nbrown fox"); // the terminal's Enter goes to the start of the line only
        Assert.True(RunUntil(sim, () => terminal.Waiting == 0 && !terminal.IsSending && !terminal.IsReceiving, 3));
        Assert.Equal("brown fox", Assert.Single(terminal.Lines));
        Assert.Null(terminal.Warning);
    }

    [Fact]
    public void TheScreenFollowsControlCharacters()
    {
        var (sim, terminal, circuit) = Loop();
        circuit.SetProperty(terminal, "Baud", "19200");
        circuit.SetProperty(terminal, "Pause", "0");
        void Send(string text)
        {
            terminal.Type(text);
            Assert.True(RunUntil(sim, () => terminal.Waiting == 0 && !terminal.IsSending && !terminal.IsReceiving, 5));
        }
        sim.Run(0.015);
        Send("abc\b\bX");
        Assert.Equal("aXc", terminal.Lines[0]);
        Send("\r" + new string('-', SerialTerminal.Columns) + "+");
        Assert.Equal((2, "+"), (terminal.Lines.Count, terminal.Lines[1]));
        Send("\fnew");
        Assert.Equal(["new"], terminal.Lines);
        sim.Reset();
        Assert.Equal([""], terminal.Lines);
    }

    [Fact]
    public void TheTerminalSaysWhatIsWrong()
    {
        // Two terminals that talk to each other: first with the wires straight instead of crossed.
        var circuit = new Circuit();
        var a = circuit.Add(new SerialTerminal());
        var b = circuit.Add(new SerialTerminal { X = 400 });
        circuit.Connect(a.GroundPin, b.GroundPin);
        circuit.Connect(a.TxD, b.TxD);
        circuit.Connect(a.RxD, b.RxD);
        var sim = new Simulator(circuit);
        sim.Run(0.015);
        a.Type("\0");
        sim.Run(0.015);
        Assert.Contains("TXD is an output", a.Warning);

        circuit.Disconnect(circuit.Wires.Single(w => w.From == a.TxD || w.To == a.TxD));
        circuit.Disconnect(circuit.Wires.Single(w => w.From == a.RxD || w.To == a.RxD));
        circuit.Connect(a.TxD, b.RxD);
        circuit.Connect(b.TxD, a.RxD);
        sim.Reset();
        a.Type("hello");
        Assert.True(RunUntil(sim, () => b.Lines[^1] == "hello", 2), b.Lines[^1]);
        Assert.Null(b.Warning);
        circuit.SetProperty(b, "Baud", "1200");
        a.Type("hello");
        RunUntil(sim, () => b.Warning is not null, 2);
        Assert.Contains("same baud rate", b.Warning);
    }

    [Fact]
    public void TheChipAsksForItsCrystal()
    {
        var (circuit, sim, _) = Load("6502 Computer: Serial Terminal");
        var chip = circuit.Components.OfType<W65C51Chip>().Single();
        sim.Run(0.015);
        Assert.Null(chip.Warning);
        var crystal = circuit.Components.OfType<Crystal>().Single();
        circuit.SetProperty(crystal, "Frequency", "3.6864M");
        sim.Run(0.1);
        Assert.Equal(600, chip.Acia.Baud);
        Assert.Equal("3.6864M", crystal.GetProperty("Frequency"));
        circuit.Remove(crystal);
        sim.Run(0.015);
        Assert.Contains("no crystal", chip.Warning);
    }
}
