using System.Globalization;

namespace LogicLab.Core.Electronics;

/// <summary>
/// Reads and writes values in engineering notation, the way they are printed on parts and in kit manuals:
/// "4.7k", "4k7", "100n", "10µ", "1M". Units after the number ("4.7 kΩ", "10uF", "2 ohm") are ignored.
/// </summary>
public static class Units
{
    private static readonly (char Prefix, double Scale)[] Prefixes =
    [
        ('p', 1e-12), ('n', 1e-9), ('u', 1e-6), ('µ', 1e-6), ('μ', 1e-6), ('m', 1e-3),
        ('k', 1e3), ('K', 1e3), ('M', 1e6), ('G', 1e9),
    ];

    /// <summary>Parses a value such as "4.7k", "4k7", "220", "100n" or "0.1 µF". Returns false if it is not a number.</summary>
    public static bool TryParse(string? text, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var s = text.Trim().Replace(" ", "").Replace(',', '.');

        int i = 0;
        while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || (i == 0 && (s[i] == '-' || s[i] == '+')))) i++;
        if (i == 0) return false;
        string number = s[..i];
        double scale = 1;

        if (i < s.Length && PrefixScale(s[i]) is { } prefix && !IsUnitWord(s[i..]))
        {
            scale = prefix;
            i++;
            // "4k7" style: the prefix letter stands for the decimal point.
            int digits = i;
            while (digits < s.Length && char.IsDigit(s[digits])) digits++;
            if (digits > i && !number.Contains('.'))
            {
                number += "." + s[i..digits];
                i = digits;
            }
        }

        if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || !double.IsFinite(v))
            return false;
        value = v * scale;
        return true;
    }

    /// <summary>Parses like <see cref="TryParse"/>, clamping to [min, max]; returns <paramref name="fallback"/> when unreadable.</summary>
    public static double Parse(string? text, double fallback, double min, double max) =>
        TryParse(text, out var v) ? Math.Clamp(v, min, max) : fallback;

    // "m" followed by "ohm" is a prefix; but an "M" alone means mega. A bare unit word ("ohm", "F") is not a prefix.
    private static bool IsUnitWord(string rest) =>
        rest.StartsWith("ohm", StringComparison.OrdinalIgnoreCase) && !rest.StartsWith("mohm", StringComparison.Ordinal);

    private static double? PrefixScale(char c)
    {
        foreach (var (prefix, scale) in Prefixes)
            if (prefix == c) return scale;
        return null;
    }

    /// <summary>Compact form for property values: 4700 becomes "4.7k", 0.0000001 becomes "100n".</summary>
    public static string Compact(double value)
    {
        if (value == 0) return "0";
        var (scaled, prefix) = Split(value);
        return Number(scaled, 3) + (prefix == 'µ' ? "u" : prefix == ' ' ? "" : prefix.ToString());
    }

    /// <summary>Display form with a unit: Format(0.0132, "A") is "13.2 mA", Format(4700, "Ω") is "4.7 kΩ".</summary>
    public static string Format(double value, string unit, int significant = 3)
    {
        if (!double.IsFinite(value)) return "—";
        if (Math.Abs(value) < 1e-13) return $"0 {unit}";
        var (scaled, prefix) = Split(value);
        return $"{Number(scaled, significant)} {(prefix == ' ' ? "" : prefix.ToString())}{unit}";
    }

    private static (double Scaled, char Prefix) Split(double value)
    {
        double abs = Math.Abs(value);
        (double, char)[] steps = [(1e9, 'G'), (1e6, 'M'), (1e3, 'k'), (1, ' '), (1e-3, 'm'), (1e-6, 'µ'), (1e-9, 'n'), (1e-12, 'p')];
        foreach (var (scale, prefix) in steps)
            if (abs >= scale * 0.9995) return (value / scale, prefix);
        return (value / 1e-12, 'p');
    }

    private static string Number(double v, int significant)
    {
        double abs = Math.Abs(v);
        int decimals = abs >= 100 ? 0 : abs >= 10 ? Math.Max(0, significant - 2) : Math.Max(0, significant - 1);
        var s = Math.Round(v, decimals).ToString("0." + new string('#', Math.Max(decimals, 0)), CultureInfo.InvariantCulture);
        return s == "-0" ? "0" : s;
    }
}
