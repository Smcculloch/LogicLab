using LogicLab.Core.Model;

namespace LogicLab.Core.Electronics;

/// <summary>
/// LM324 quad operational amplifier in a 14-pin DIP. Each amplifier's output is the difference between its + and −
/// inputs times 100 000, as far as the supply allows: from GND up to about 1.5 V below V+. With nothing fed back it is a
/// comparator (which input is higher?); with the output fed back to the − input it amplifies.
/// Figures from the LM324 datasheet: 3-32 V single supply, gain 100 dB, about 45 nA out of each input, 20 mA or so from
/// an output. Simplified: the output reaches GND whatever it sinks (a real one stays about 0.7 V above it beyond
/// 50 µA), and it moves at once (a real one takes about 2 µs per volt).
/// </summary>
public sealed class Lm324 : DipPart
{
    public const int AmplifierCount = 4;
    public const double MinVoltage = 3;
    public const double MaxVoltage = 32;
    public const double Gain = 1e5;

    /// <summary>How far below V+ an output stops.</summary>
    public const double HighDrop = 1.5;

    private const double OutputConductance = 1 / 40.0;
    private const double InputLeak = 1 / 100e6;       // about 45 nA from the supply: an open input drifts high
    private const double QuiescentResistance = 7e3;   // about 0.7 mA at 5 V
    private const double MaxOutputCurrent = 0.025;
    // So that rounding never flips a piece: 1 mV at the output is 10 nV at the inputs, well above the solver's noise.
    private const double VoltageTolerance = 1e-3;
    private const double CurrentTolerance = 1e-6;

    private static readonly string[] Names =
        ["1OUT", "1IN−", "1IN+", "V+", "2IN+", "2IN−", "2OUT", "3OUT", "3IN−", "3IN+", "GND", "4IN+", "4IN−", "4OUT"];

    private static readonly (int Out, int Minus, int Plus)[] Amplifiers = [(1, 2, 3), (7, 6, 5), (8, 9, 10), (14, 13, 12)];

    /// <summary>Which piece of its characteristic an amplifier is on: against one of its limits, or in between.</summary>
    private enum Piece { Low, Linear, High }

    private readonly Piece[] piece = new Piece[AmplifierCount];
    private readonly Piece[] cameFrom = new Piece[AmplifierCount]; // the limit it just left (Linear: none)
    private readonly bool[] sourcing = new bool[AmplifierCount];
    private bool powered;

    public Lm324() : base("LM324", Names) => Array.Fill(cameFrom, Piece.Linear);

    public override string PartNumber => "LM324";
    public override Pin Supply => Terminals[3];
    public override Pin Ground => Terminals[10];

    /// <summary>The output of amplifier <paramref name="n"/> (1 to 4).</summary>
    public Pin Output(int n) => PinNumber(Amplifiers[n - 1].Out);

    /// <summary>The inverting (−) input of amplifier <paramref name="n"/> (1 to 4).</summary>
    public Pin Minus(int n) => PinNumber(Amplifiers[n - 1].Minus);

    /// <summary>The non-inverting (+) input of amplifier <paramref name="n"/> (1 to 4).</summary>
    public Pin Plus(int n) => PinNumber(Amplifiers[n - 1].Plus);

    // ---- Electrical behaviour ---------------------------------------------------------------

    internal override bool IsNonlinear => true;

    internal override void Stamp(Stamper s)
    {
        s.Conductance(Supply, Ground, 1 / QuiescentResistance);
        for (int n = 1; n <= AmplifierCount; n++)
        {
            s.Conductance(Supply, Plus(n), InputLeak);
            s.Conductance(Supply, Minus(n), InputLeak);
        }

        double vcc = s.V(Supply) - s.V(Ground);
        bool on = vcc > (powered ? MinVoltage - 0.7 : MinVoltage - 0.5);
        bool switchedOn = on && !powered;
        if (on != powered) s.Limited = true;
        powered = on;
        if (!powered) return; // outputs open

        // Judged from the last solve, which must have had the outputs where they are now: not so just after switching on
        // (or loading a file). And only one output leaves its limit at a time: two that hold each other, as in a latch,
        // would otherwise let go together and balance halfway, which real ones never do for long.
        int left = -1;
        for (int i = 0; i < AmplifierCount && !switchedOn; i++)
        {
            var next = NextPiece(i, Gain * (s.V(Plus(i + 1)) - s.V(Minus(i + 1))), vcc - HighDrop);
            if (next == piece[i]) continue;
            s.Limited = true;
            if (piece[i] != Piece.Linear)
            {
                if (left >= 0) continue;
                left = i;
                cameFrom[i] = piece[i];
            }
            piece[i] = next;
        }
        for (int n = 1; n <= AmplifierCount; n++) StampOutput(s, n, vcc - HighDrop, trial: n - 1 == left);
    }

    /// <summary>
    /// One output: a voltage source behind 40 Ω that is GND, V+ − 1.5 V, or the amplified difference in between. The
    /// current comes out of V+ when the output sources it and goes into GND when it sinks it. Not on trial, though, when
    /// it has only just left a limit: with nothing fed back it then aims for thousands of volts, on its way to the other
    /// limit, and the current for that would pull the supply down and switch the chip off.
    /// </summary>
    private void StampOutput(Stamper s, int n, double top, bool trial)
    {
        var (output, plus, minus) = (Output(n), Plus(n), Minus(n));
        var now = piece[n - 1];
        double source = now switch { Piece.Low => 0, Piece.High => top, _ => Gain * (s.V(plus) - s.V(minus)) };
        double current = OutputConductance * (s.V(Ground) + source - s.V(output));
        bool sources = current > (sourcing[n - 1] ? -CurrentTolerance : CurrentTolerance);
        if (sources != sourcing[n - 1]) s.Limited = true;
        sourcing[n - 1] = sources;
        var back = sources ? Supply : Ground;

        Term(output, 1);
        switch (now)
        {
            case Piece.Low:
                Term(Ground, -1);
                break;
            case Piece.High:
                Term(Supply, -1);
                s.Current(back, output, -OutputConductance * HighDrop); // never on trial
                break;
            default:
                Term(Ground, -1);
                Term(plus, -Gain);
                Term(minus, Gain);
                break;
        }

        // The current into the output pin, g·(Vout − source), term by term; it leaves again through the supply pin.
        void Term(Pin pin, double factor)
        {
            s.Add(output, pin, OutputConductance * factor);
            if (!trial) s.Add(back, pin, -OutputConductance * factor);
        }
    }

    /// <summary>
    /// The piece to try next, given where the inputs would put the output. An output leaves a limit by way of the linear
    /// piece, so an amplifier with feedback to its − input settles there instead of hopping from limit to limit. With
    /// feedback to its + input (a Schmitt trigger) the linear piece sends it back to the limit it came from, although it
    /// could not stay there: then nothing holds it in between, and it goes all the way over.
    /// </summary>
    private Piece NextPiece(int i, double ideal, double top)
    {
        switch (piece[i])
        {
            case Piece.Low when ideal > VoltageTolerance:
            case Piece.High when ideal < top - VoltageTolerance:
                return Piece.Linear;
            case Piece.Linear when ideal < -VoltageTolerance || ideal > top + VoltageTolerance:
                var limit = ideal < 0 ? Piece.Low : Piece.High;
                if (limit == cameFrom[i]) limit = limit == Piece.Low ? Piece.High : Piece.Low;
                cameFrom[i] = Piece.Linear;
                return limit;
            default:
                cameFrom[i] = Piece.Linear;
                return piece[i];
        }
    }

    /// <summary>The voltage amplifier <paramref name="n"/> aims for, before its output resistance.</summary>
    private double SourceVoltage(int n) => piece[n - 1] switch
    {
        Piece.Low => 0,
        Piece.High => SupplyVoltage - HighDrop,
        _ => Gain * Across(Plus(n), Minus(n)),
    };

    /// <summary>Current out of an output into the circuit (negative when it sinks current).</summary>
    public double OutputCurrent(int n) => powered ? OutputConductance * (SourceVoltage(n) - Across(Output(n), Ground)) : 0;

    /// <summary>True while an output is as high as it goes: its + input is above its − input.</summary>
    public bool IsHigh(int n) => powered && piece[n - 1] == Piece.High;

    internal override void Accept(double dt)
    {
        double vcc = SupplyVoltage;
        if (!powered)
        {
            Array.Fill(piece, Piece.Low); // without power it forgets
            Array.Fill(cameFrom, Piece.Linear);
        }
        int overloaded = Enumerable.Range(1, AmplifierCount).FirstOrDefault(n => Math.Abs(OutputCurrent(n)) > MaxOutputCurrent);
        Warning = vcc < -0.3 ? "The supply is connected backwards: V+ (pin 4) must go to +, GND (pin 11) to −."
            : vcc > MaxVoltage ? $"{Units.Format(vcc, "V")} is too much: an LM324 runs on 3-32 V."
            : powered && vcc < MinVoltage - 0.1 ? $"An LM324 needs at least 3 V; on {Units.Format(vcc, "V")} it may not work reliably."
            : overloaded > 0 ? $"Output {overloaded} (pin {Amplifiers[overloaded - 1].Out}) is carrying {Units.Format(Math.Abs(OutputCurrent(overloaded)), "A")}; an LM324 manages about 20 mA. Add a resistor."
            : null;
    }

    public override void Reset()
    {
        base.Reset();
        Array.Fill(piece, Piece.Low);
        Array.Fill(cameFrom, Piece.Linear);
        Array.Clear(sourcing);
        powered = false;
    }

    // ---- Panel information ------------------------------------------------------------------

    private string Describe(int n) => !powered ? "off"
        : piece[n - 1] switch { Piece.High => "high", Piece.Low => "low", _ => "in between" };

    private string Compare(int n)
    {
        double difference = Across(Plus(n), Minus(n));
        return Math.Abs(difference) < 1e-3 ? "level with" : difference > 0 ? "above" : "below";
    }

    public override IEnumerable<ChipPinState> PinStates
    {
        get
        {
            for (int number = 1; number <= PinCount; number++)
            {
                int n = Array.FindIndex(Amplifiers, p => p.Out == number || p.Minus == number || p.Plus == number) + 1;
                string function = number == 4 ? "Supply (+)"
                    : number == 11 ? "Ground (−)"
                    : number == Amplifiers[n - 1].Out ? $"Output {n}: {Describe(n)}"
                    : number == Amplifiers[n - 1].Plus ? $"Input {n} +: {Compare(n)} −"
                    : $"Input {n} −";
                yield return new ChipPinState(number, Names[number - 1], function, Across(PinNumber(number), Ground));
            }
        }
    }

    public override IEnumerable<Reading> Readings =>
    [
        new("Supply (V+ − GND)", Units.Format(SupplyVoltage, "V")),
        .. Enumerable.Range(1, AmplifierCount).Where(n => Output(n).IsJoined)
            .Select(n => new Reading($"Output {n}", $"{Units.Format(Across(Output(n), Ground), "V")} ({Describe(n)})")),
    ];

    // The pieces are saved because a Schmitt trigger remembers which limit it is at.
    public override void SaveState(IDictionary<string, string> state)
    {
        state["amps"] = string.Concat(piece.Select(p => p switch { Piece.Low => 'L', Piece.High => 'H', _ => '-' }));
        state["power"] = Flag(powered);
    }

    public override void LoadState(IReadOnlyDictionary<string, string> state)
    {
        string saved = state.GetValueOrDefault("amps") ?? "";
        for (int i = 0; i < AmplifierCount; i++)
            piece[i] = i >= saved.Length ? Piece.Low : saved[i] switch { 'H' => Piece.High, '-' => Piece.Linear, _ => Piece.Low };
        powered = ReadFlag(state, "power");
    }
}
