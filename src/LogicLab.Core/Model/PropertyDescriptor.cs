namespace LogicLab.Core.Model;

public enum PropertyKind
{
    Text,
    MultilineText,
    Integer,
    Number,
    Choice,

    /// <summary>Program source code, edited in its own editor rather than in the properties list.</summary>
    Code,
}

/// <summary>Describes an editable component property. Values are exchanged as invariant strings.</summary>
public sealed record PropertyDescriptor(string Name, string DisplayName, PropertyKind Kind)
{
    public double Min { get; init; }
    public double Max { get; init; } = double.MaxValue;
    public IReadOnlyList<string> Choices { get; init; } = [];
    public string? Hint { get; init; }
}

public static class LedColors
{
    public static readonly IReadOnlyList<string> Names = ["Red", "Green", "Blue", "Yellow", "Orange", "White", "Purple", "Cyan"];
}
