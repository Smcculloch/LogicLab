using LogicLab.Core.Serialization;

namespace LogicLab.App;

/// <summary>How the oscilloscope of one open project is set. Saved with the file, but not part of undo.</summary>
public sealed class ScopeSettings
{
    /// <summary>The time one square of the screen can stand for, in seconds.</summary>
    public static readonly double[] TimeScales = [0.001, 0.002, 0.005, 0.01, 0.02, 0.05, 0.1, 0.2, 0.5, 1, 2, 5];

    private const double Usual = 0.2;

    public bool IsOpen { get; set; }
    public double SecondsPerDivision { get; set; } = Usual;

    /// <summary>The channel whose rising edge holds the picture still, or null to let it scroll by.</summary>
    public int? Trigger { get; set; }

    /// <summary>The time at the right of the screen when looking back, or null to follow the present.</summary>
    public double? End { get; set; }

    public static ScopeSettings From(ScopeDto? saved) => saved is null ? new() : new()
    {
        IsOpen = saved.Open,
        SecondsPerDivision = TimeScales.MinBy(s => Math.Abs(s - saved.SecondsPerDivision)),
        Trigger = saved.Trigger,
    };

    /// <summary>What to save, or null when it is as it would be anyway.</summary>
    public ScopeDto? ToSave() => !IsOpen && SecondsPerDivision == Usual && Trigger is null
        ? null
        : new() { Open = IsOpen, SecondsPerDivision = SecondsPerDivision, Trigger = Trigger };
}
