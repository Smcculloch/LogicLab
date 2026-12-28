using System.Globalization;

namespace LogicLab.Core.Electronics.Computer;

/// <summary>
/// Sends characters down a wire one bit at a time, as serial ports do. The wire is high at rest. A character is a low
/// start bit, the data bits (bit 0 first) and a high stop bit or two, each held for 1/baud of a second.
/// </summary>
public sealed class SerialSender
{
    private int bits, left;
    private double time;

    /// <summary>Bits per second; 0 when there is no clock, and nothing moves.</summary>
    public double Baud { get; set; } = 300;

    /// <summary>The level on the wire.</summary>
    public bool Level => left == 0 || (bits & 1) != 0;

    public bool IsBusy => left > 0;

    /// <summary>Begins a character at once, whatever was still going out.</summary>
    public void Start(int value, int dataBits = 8, int stopBits = 1)
    {
        bits = (value & ((1 << dataBits) - 1) | -1 << dataBits) << 1; // start bit, data, then ones
        left = 1 + dataBits + stopBits;
        time = 0;
    }

    public void Stop() => left = 0;

    /// <summary>Lets time pass: <see cref="Level"/> is then the level at the end of it.</summary>
    public void Elapse(double dt)
    {
        if (left == 0 || Baud <= 0) return;
        time += dt;
        while (left > 0 && time >= 1 / Baud - 1e-9)
        {
            time -= 1 / Baud;
            bits >>= 1;
            left--;
        }
    }

    public string Save() => left == 0 ? "" : string.Create(CultureInfo.InvariantCulture, $"{bits},{left},{time:R}");

    public void Load(string? saved)
    {
        left = 0;
        if (saved?.Split(',') is not [var b, var l, var t]) return;
        if (!int.TryParse(b, NumberStyles.Integer, CultureInfo.InvariantCulture, out bits)) return;
        if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out time) || !double.IsFinite(time)) return;
        if (int.TryParse(l, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) left = Math.Clamp(n, 0, 12);
    }
}

/// <summary>
/// Listens to a serial wire. It waits for the wire to fall (a start bit), then looks at the middle of each bit. Both
/// ends must agree on the baud rate: there is no clock on the wire, so with the wrong one it reads nonsense.
/// </summary>
public sealed class SerialReceiver
{
    private bool active, high;
    private int count, value;
    private double wait;

    public double Baud { get; set; } = 300;
    public int DataBits { get; set; } = 8;

    /// <summary>The bit seen last, half a bit after it began.</summary>
    public bool Sampled { get; private set; } = true;

    public bool IsBusy => active;

    /// <summary>
    /// Looks at the wire now, and then lets <paramref name="dt"/> pass. Returns true when a character is complete:
    /// <paramref name="character"/>, and whether its stop bit was missing (a framing error).
    /// </summary>
    public bool Elapse(double dt, bool level, out int character, out bool framingError)
    {
        character = 0;
        framingError = false;
        if (Baud <= 0) return false;
        bool done = false;
        if (!active)
        {
            if (high && !level)
            {
                active = true;
                count = value = 0;
                wait = 0.5 / Baud;
            }
        }
        else if (wait <= 1e-9)
        {
            wait += 1 / Baud;
            Sampled = level;
            if (count == 0) active = !level;            // a glitch, not a start bit
            else if (count <= DataBits) value |= (level ? 1 : 0) << (count - 1);
            else
            {
                active = false;
                done = true;
                character = value;
                framingError = !level;
            }
            count++;
        }
        high = level; // after a missing stop bit the wire must go high before the next start bit
        if (active) wait -= dt;
        return done;
    }

    public void Stop()
    {
        active = high = false;
        Sampled = true;
    }

    public string Save() => string.Create(CultureInfo.InvariantCulture,
        $"{(active ? 1 : 0)},{(high ? 1 : 0)},{(Sampled ? 1 : 0)},{count},{value},{wait:R}");

    public void Load(string? saved)
    {
        Stop();
        if (saved?.Split(',') is not [var a, var h, var s, var c, var v, var w]) return;
        if (!int.TryParse(c, NumberStyles.Integer, CultureInfo.InvariantCulture, out count) || count is < 0 or > 12) return;
        if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) return;
        if (!double.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out wait) || !double.IsFinite(wait)) return;
        (active, high, Sampled) = (a == "1", h == "1", s == "1");
    }
}
