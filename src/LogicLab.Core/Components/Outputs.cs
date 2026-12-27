using LogicLab.Core.Model;

namespace LogicLab.Core.Components;

/// <summary>Base for display components with a selectable colour. Displays read their input pins directly.</summary>
public abstract class ColoredDisplay : Component
{
    private static readonly PropertyDescriptor ColorProperty =
        new("Color", "Color", PropertyKind.Choice) { Choices = LedColors.Names };

    protected ColoredDisplay(string typeId, string defaultColor) : base(typeId) => Color = defaultColor;

    public string Color { get; set; }

    public override void Evaluate() { }

    public override IEnumerable<PropertyDescriptor> GetProperties()
    {
        foreach (var p in base.GetProperties()) yield return p;
        yield return ColorProperty;
    }

    public override string GetProperty(string name) =>
        name == ColorProperty.Name ? Color : base.GetProperty(name);

    public override void SetProperty(string name, string value)
    {
        if (name == ColorProperty.Name) Color = LedColors.Names.Contains(value) ? value : Color;
        else base.SetProperty(name, value);
    }
}

public sealed class Led : ColoredDisplay
{
    public Led() : base("LED", "Red")
    {
        Width = 40;
        Height = 40;
        AddInput("A", 0, 20);
    }

    public bool IsLit => In(0);
}

/// <summary>
/// Multi-digit readout showing the binary value on its inputs as decimal, hexadecimal or binary.
/// The wires are always binary; in hardware a decimal readout needs a binary-to-BCD converter plus one
/// BCD-to-7-segment decoder per digit. This display does that conversion internally, like a logic probe.
/// </summary>
public sealed class NumberDisplay : ColoredDisplay
{
    public const string Decimal = "Decimal";
    public const string Hexadecimal = "Hexadecimal";
    public const string Binary = "Binary";
    public const int MaxBits = 8;
    public static readonly IReadOnlyList<string> Bases = [Decimal, Hexadecimal, Binary];

    private static readonly PropertyDescriptor BitsProperty =
        new("Bits", "Bits", PropertyKind.Integer) { Min = 1, Max = MaxBits };

    private static readonly PropertyDescriptor BaseProperty =
        new("Base", "Show as", PropertyKind.Choice) { Choices = Bases };

    private static readonly PropertyDescriptor SignedProperty =
        new("Signed", "Signed (two's complement)", PropertyKind.Choice)
        {
            Choices = ["No", "Yes"],
            Hint = "The top bit becomes the sign: 4 bits show -8 to 7 instead of 0 to 15.",
        };

    private static readonly PropertyDescriptor InputSideProperty =
        new("InputSide", "Inputs on", PropertyKind.Choice)
        {
            Choices = Enum.GetNames<PinSide>(),
            Hint = "The side the wires come in; the digits stay upright. Input 0 is at the top, or on the right when the inputs are along the top or bottom.",
        };

    public NumberDisplay() : base("NUMBER_DISPLAY", "Green") => SetBits(4);

    public int Bits { get; private set; }
    public string Base { get; private set; } = Decimal;

    /// <summary>Two's complement interpretation; only meaningful in decimal (hex and binary show the raw bit pattern).</summary>
    public bool Signed { get; private set; }

    /// <summary>Which edge the inputs are on, before any rotation.</summary>
    public PinSide InputSide { get; private set; }

    public int RawValue => InBits(0, Bits);
    public int DigitCount => DigitsFor(Bits, Base, Signed);

    /// <summary>What the display shows, right-aligned and padded to <see cref="DigitCount"/>.</summary>
    public string Text => Format(RawValue, Bits, Base, Signed);

    /// <summary>The panel, which is everything but the strip the pins stick out into.</summary>
    public Rect2 Panel => InputSide switch
    {
        PinSide.Top => new(0, PinLength, Width, Height - PinLength),
        PinSide.Right => new(0, 0, Width - PinLength, Height),
        PinSide.Bottom => new(0, 0, Width, Height - PinLength),
        _ => new(PinLength, 0, Width - PinLength, Height),
    };

    /// <summary>The top left of the first digit.</summary>
    public Point2 DigitOrigin
    {
        get
        {
            // Beside the pins is a column (or row) with their numbers.
            double free = Width - PinLength - NumberColumn - Margin - DigitsWidth;
            return InputSide switch
            {
                PinSide.Top => new((Width - DigitsWidth) / 2, PinLength + NumberColumn),
                PinSide.Bottom => new((Width - DigitsWidth) / 2, Height - PinLength - NumberColumn - DigitHeight),
                PinSide.Right => new(Margin + free / 2, (Height - DigitHeight) / 2 + 5),
                _ => new(PinLength + NumberColumn + free / 2, (Height - DigitHeight) / 2 + 5),
            };
        }
    }

    private const double PinLength = 10, NumberColumn = 18, Margin = 14;

    private bool IsUpright => InputSide is PinSide.Left or PinSide.Right;
    private double DigitsWidth => DigitCount * (DigitWidth + DigitGap) - DigitGap;

    /// <summary>Digit size scales with the panel height.</summary>
    public double DigitHeight => IsUpright ? Math.Min(70, Height - 40) : 70;
    public double DigitWidth => Math.Round(DigitHeight * 0.52);
    public const double DigitGap = 6;

    public static string Format(int raw, int bits, string numberBase, bool signed)
    {
        raw &= (1 << bits) - 1;
        string text = numberBase switch
        {
            Hexadecimal => raw.ToString("X").PadLeft((bits + 3) / 4, '0'),
            Binary => Convert.ToString(raw, 2).PadLeft(bits, '0'),
            _ => Invariant(signed && (raw & (1 << (bits - 1))) != 0 ? raw - (1 << bits) : raw),
        };
        return text.PadLeft(DigitsFor(bits, numberBase, signed));
    }

    private static string Invariant(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static int DigitsFor(int bits, string numberBase, bool signed) => numberBase switch
    {
        Hexadecimal => (bits + 3) / 4,
        Binary => bits,
        _ when signed => Math.Max(Invariant(-(1 << (bits - 1))).Length, Invariant((1 << (bits - 1)) - 1).Length),
        _ => Invariant((1 << bits) - 1).Length,
    };

    private void SetBits(int bits)
    {
        ClearPins();
        Bits = bits;
        for (int i = 0; i < bits; i++) AddInput($"D{i}", 0, 0);
        LayOut();
    }

    /// <summary>Sizes the panel for its digits and puts the pins along their edge. The pins stay the same ones, so wires do too.</summary>
    private void LayOut()
    {
        if (IsUpright)
        {
            Height = Math.Max(90, 30 + Bits * 20);
            Width = Math.Ceiling((PinLength + NumberColumn + DigitsWidth + Margin) / 10) * 10;
            for (int i = 0; i < Bits; i++) PlacePin(Inputs[i], InputSide == PinSide.Left ? 0 : Width, 30 + 20 * i, InputSide);
            return;
        }
        Height = 120;
        Width = Math.Ceiling(Math.Max(2 * Margin + DigitsWidth, Bits * 20) / 20) * 20;
        // Bit 0 on the right, as in the number itself.
        double right = Width / 2 + (Bits - 1) * 10;
        for (int i = 0; i < Bits; i++) PlacePin(Inputs[i], right - 20 * i, InputSide == PinSide.Top ? 0 : Height, InputSide);
    }

    public override IEnumerable<PropertyDescriptor> GetProperties()
    {
        foreach (var p in base.GetProperties()) yield return p;
        yield return BitsProperty;
        yield return BaseProperty;
        if (Base == Decimal) yield return SignedProperty;
        yield return InputSideProperty;
    }

    public override string GetProperty(string name) => name switch
    {
        "Bits" => Bits.ToString(),
        "Base" => Base,
        "Signed" => Signed ? "Yes" : "No",
        "InputSide" => InputSide.ToString(),
        _ => base.GetProperty(name),
    };

    public override void SetProperty(string name, string value)
    {
        switch (name)
        {
            case "Bits":
                int bits = ParseInt(value, Bits, 1, MaxBits);
                if (bits != Bits) SetBits(bits);
                break;
            case "Base":
                if (Bases.Contains(value)) Base = value;
                if (Base != Decimal) Signed = false;
                LayOut();
                break;
            case "Signed":
                Signed = value == "Yes" && Base == Decimal;
                LayOut();
                break;
            case "InputSide":
                if (InputSideProperty.Choices.Contains(value)) InputSide = Enum.Parse<PinSide>(value);
                LayOut();
                break;
            default:
                base.SetProperty(name, value);
                break;
        }
    }
}

/// <summary>Raw seven-segment display: one input per segment plus decimal point.</summary>
public sealed class SevenSegmentDisplay : ColoredDisplay
{
    public static readonly string[] SegmentNames = ["a", "b", "c", "d", "e", "f", "g", "dp"];

    /// <summary>Segment bit masks (bit 0 = a ... bit 6 = g) for hex digits 0-F.</summary>
    public static readonly int[] DigitPatterns =
    [
        0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07,
        0x7F, 0x6F, 0x77, 0x7C, 0x39, 0x5E, 0x79, 0x71,
    ];

    public SevenSegmentDisplay() : base("SEVEN_SEG", "Red")
    {
        Width = 80;
        Height = 160;
        for (int i = 0; i < SegmentNames.Length; i++)
            AddInput(SegmentNames[i], 0, 10 + 20 * i);
    }

    public int Segments => InBits(0, 8);
}

/// <summary>Free text annotation. Has no pins.</summary>
public sealed class Note : Component
{
    private static readonly PropertyDescriptor TextProperty = new("Text", "Text", PropertyKind.MultilineText);

    private static readonly PropertyDescriptor SizeProperty =
        new("Size", "Font size", PropertyKind.Integer) { Min = 8, Max = 72 };

    private string text = "Note";
    private int fontSize = 14;

    public Note() : base("NOTE") => Measure();

    public string Text
    {
        get => text;
        set { text = value; Measure(); }
    }

    public int FontSize
    {
        get => fontSize;
        set { fontSize = value; Measure(); }
    }

    public IReadOnlyList<string> Lines => text.Replace("\r", "").Split('\n');

    private void Measure()
    {
        var lines = Lines;
        int longest = Math.Max(4, lines.Max(l => l.TrimEnd().Length));
        Width = Math.Ceiling((longest * fontSize * 0.58 + 20) / 10) * 10;
        Height = Math.Ceiling((lines.Count * fontSize * 1.35 + 14) / 10) * 10;
    }

    public override void Evaluate() { }

    public override IEnumerable<PropertyDescriptor> GetProperties()
    {
        yield return TextProperty;
        yield return SizeProperty;
    }

    public override string GetProperty(string name) => name switch
    {
        "Text" => Text,
        "Size" => FontSize.ToString(),
        _ => base.GetProperty(name),
    };

    public override void SetProperty(string name, string value)
    {
        switch (name)
        {
            case "Text": Text = value; break;
            case "Size": FontSize = ParseInt(value, FontSize, 8, 72); break;
            default: base.SetProperty(name, value); break;
        }
    }
}
