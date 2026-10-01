using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using LogicLab.Core.Components;

namespace LogicLab.App.Rendering;

/// <summary>Colours, brushes and pens shared by every drawing routine.</summary>
public static class Paint
{
    public static readonly Color Background = Color.Parse("#0F141D");
    public static readonly Color GridDot = Color.Parse("#2A3547");
    public static readonly Color GridMajor = Color.Parse("#1C2533");

    public static readonly Color Accent = Color.Parse("#FFB547");
    public static readonly Color High = Color.Parse("#2EE58E");
    public static readonly Color Low = Color.Parse("#44526A");
    public static readonly Color Text = Color.Parse("#DCE4F0");
    public static readonly Color TextDim = Color.Parse("#8594AB");
    public static readonly Color Outline = Color.Parse("#90A6C4");

    public static readonly ImmutableSolidColorBrush BackgroundBrush = new ImmutableSolidColorBrush(Background);
    public static readonly ImmutableSolidColorBrush TextBrush = new ImmutableSolidColorBrush(Text);
    public static readonly ImmutableSolidColorBrush TextDimBrush = new ImmutableSolidColorBrush(TextDim);
    public static readonly ImmutableSolidColorBrush AccentBrush = new ImmutableSolidColorBrush(Accent);
    public static readonly ImmutableSolidColorBrush HighBrush = new ImmutableSolidColorBrush(High);
    public static readonly ImmutableSolidColorBrush LowBrush = new ImmutableSolidColorBrush(Low);
    public static readonly ImmutableSolidColorBrush PinLowFill = new ImmutableSolidColorBrush(Color.Parse("#1A2230"));

    public static readonly IPen OutlinePen = new ImmutablePen(new ImmutableSolidColorBrush(Outline), 1.6, lineJoin: PenLineJoin.Round);
    public static readonly IPen ThinOutlinePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#56667F")), 1);
    public static readonly IPen StubLowPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#7384A0")), 2, lineCap: PenLineCap.Round);
    public static readonly IPen StubHighPen = new ImmutablePen(HighBrush, 2.2, lineCap: PenLineCap.Round);
    public static readonly IPen PinLowPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#8C9DB8")), 1.4);
    public static readonly IPen PinHighPen = new ImmutablePen(HighBrush, 1.4);

    public static readonly IPen WireLowPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#50607A")), 2.4, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    public static readonly IPen WireHighPen = new ImmutablePen(HighBrush, 2.6, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    public static readonly IPen WireGlowPen = new ImmutablePen(new ImmutableSolidColorBrush(High, 0.22), 8, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    public static readonly IPen WireSelectedPen = new ImmutablePen(AccentBrush, 3.2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    public static readonly IPen WireSelectedGlowPen = new ImmutablePen(new ImmutableSolidColorBrush(Accent, 0.28), 10, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    public static readonly IPen WireHoverPen = new ImmutablePen(new ImmutableSolidColorBrush(Colors.White, 0.18), 9, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    public static readonly IPen WireDraftPen = new ImmutablePen(AccentBrush, 2.4, new ImmutableDashStyle([3, 2], 0), PenLineCap.Round);

    public static readonly IPen SelectionPen = new ImmutablePen(AccentBrush, 1.6, new ImmutableDashStyle([4, 3], 0));
    public static readonly IPen SelectionGlowPen = new ImmutablePen(new ImmutableSolidColorBrush(Accent, 0.25), 6, lineJoin: PenLineJoin.Round);
    public static readonly IPen HoverPen = new ImmutablePen(new ImmutableSolidColorBrush(Colors.White, 0.35), 1.2);
    public static readonly IPen PinTargetPen = new ImmutablePen(new ImmutableSolidColorBrush(Accent, 0.55), 1.5);

    public static readonly IBrush RubberBandFill = new ImmutableSolidColorBrush(Accent, 0.08);
    public static readonly IPen RubberBandPen = new ImmutablePen(new ImmutableSolidColorBrush(Accent, 0.8), 1, new ImmutableDashStyle([4, 3], 0));

    public static readonly IBrush GateFill = Vertical("#2C3A52", "#1B2436");
    public static readonly IBrush PlateFill = Vertical("#2A3345", "#1A2130");
    public static readonly IBrush ChipFill = Vertical("#262E3D", "#171C26");
    public static readonly IBrush DisplayFill = Vertical("#0B0F16", "#06090D");
    public static readonly IBrush TooltipFill = new ImmutableSolidColorBrush(Color.Parse("#EE1B2230"));
    public static readonly IPen TooltipPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#4A5B75")), 1);

    public static readonly BoxShadows ComponentShadow = new(new BoxShadow { OffsetX = 0, OffsetY = 3, Blur = 10, Color = Color.FromArgb(120, 0, 0, 0) });

    public static Color CategoryColor(string? category) => category switch
    {
        ComponentRegistry.CategoryArithmetic => Color.Parse("#4C8DFF"),
        ComponentRegistry.CategoryRouting => Color.Parse("#B07CFF"),
        ComponentRegistry.CategoryMemory => Color.Parse("#FF8A4C"),
        ComponentRegistry.CategoryInputs => Color.Parse("#2EE58E"),
        ComponentRegistry.CategoryOutputs => Color.Parse("#FF5C7A"),
        ComponentRegistry.CategoryAnnotations => Color.Parse("#FFD166"),
        _ => Color.Parse("#90A6C4"),
    };

    public static Color LedColor(string name) => name switch
    {
        "Green" => Color.Parse("#39FF7A"),
        "Blue" => Color.Parse("#3D8BFF"),
        "Yellow" => Color.Parse("#FFE14D"),
        "Orange" => Color.Parse("#FF9A2E"),
        "White" => Color.Parse("#F4F7FF"),
        "Purple" => Color.Parse("#C063FF"),
        "Cyan" => Color.Parse("#2EE6FF"),
        _ => Color.Parse("#FF3B4E"),
    };

    public static Color WithAlpha(Color c, double alpha) => Color.FromArgb((byte)(alpha * 255), c.R, c.G, c.B);

    public static Color Mix(Color a, Color b, double t) => Color.FromArgb(
        (byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t),
        (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    public static IBrush Vertical(string top, string bottom) => Vertical(Color.Parse(top), Color.Parse(bottom));

    public static IBrush Vertical(Color top, Color bottom) => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(top, 0), new GradientStop(bottom, 1) },
    }.ToImmutable();

    public static IBrush Radial(Color center, Color edge) => new RadialGradientBrush
    {
        GradientStops = { new GradientStop(center, 0), new GradientStop(edge, 1) },
    }.ToImmutable();
}
