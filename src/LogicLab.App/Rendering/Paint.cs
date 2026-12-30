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

    /// <summary>
    /// The oscilloscope's channels, in this order: neighbours stay apart for colour-blind eyes too, and on this background.
    /// </summary>
    private static readonly ImmutableSolidColorBrush[] ChannelBrushes =
        [.. new[] { "#338CED", "#E76624", "#00A888", "#D28E05", "#E24D8B", "#0AAC23", "#9887EF", "#EB6263" }.Select(c => new ImmutableSolidColorBrush(Color.Parse(c)))];

    private static readonly IPen[] ChannelPens = [.. ChannelBrushes.Select(b => new ImmutablePen(b, 1.8, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round))];

    public static IImmutableSolidColorBrush ChannelBrush(int channel) => ChannelBrushes[channel % ChannelBrushes.Length];
    public static IPen ChannelPen(int channel) => ChannelPens[channel % ChannelPens.Length];

    public static Color CategoryColor(string? category) => category switch
    {
        ComponentRegistry.CategoryArithmetic => Color.Parse("#4C8DFF"),
        ComponentRegistry.CategoryRouting => Color.Parse("#B07CFF"),
        ComponentRegistry.CategoryMemory => Color.Parse("#FF8A4C"),
        ComponentRegistry.CategoryMyChips => Color.Parse("#3ED8C0"),
        ComponentRegistry.CategoryInputs => Color.Parse("#2EE58E"),
        ComponentRegistry.CategoryOutputs => Color.Parse("#FF5C7A"),
        ComponentRegistry.CategoryAnnotations => Color.Parse("#FFD166"),
        ComponentRegistry.CategoryBoards => Color.Parse("#E8E2D0"),
        ComponentRegistry.CategoryPower => Color.Parse("#FF6B5C"),
        ComponentRegistry.CategoryPassive => Color.Parse("#D9B77E"),
        ComponentRegistry.CategorySemiconductors => Color.Parse("#2EE6FF"),
        ComponentRegistry.CategorySwitches => Color.Parse("#2EE58E"),
        ComponentRegistry.CategoryLogicChips => Color.Parse("#B07CFF"),
        ComponentRegistry.CategoryMicrocontrollers => Color.Parse("#4C8DFF"),
        ComponentRegistry.CategoryComputer => Color.Parse("#FF8A4C"),
        ComponentRegistry.CategoryMeters => Color.Parse("#FFB547"),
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

    // ---- Inside the silicon -----------------------------------------------------------------

    public static readonly IBrush Electron = Radial(Color.Parse("#BDE8FF"), Color.Parse("#2FA8F5"));
    public static readonly IBrush BoundElectron = new ImmutableSolidColorBrush(Color.Parse("#6FA6CC"));
    public static readonly IPen HolePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#FFB26B")), 1.7);
    public static readonly IPen BondPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#66809C"), 0.6), 1);
    public static readonly ImmutableSolidColorBrush SiliconFill = new(Color.Parse("#2B3340"));
    public static readonly ImmutableSolidColorBrush NTypeFill = new(Color.Parse("#1D4468"));
    public static readonly ImmutableSolidColorBrush PTypeFill = new(Color.Parse("#5C3438"));
    public static readonly ImmutableSolidColorBrush CopperFill = new(Color.Parse("#5A3A28"));
    public static readonly ImmutableSolidColorBrush GlassFill = new(Color.Parse("#2C4A4C"));
    public static readonly ImmutableSolidColorBrush GlassSheet = new(Color.Parse("#A9DAD6"));
    public static readonly ImmutableSolidColorBrush EmptyZone = new(Color.Parse("#2B3340"));
    public static readonly ImmutableSolidColorBrush ContactMetal = new(Color.Parse("#B4BCC7"));
    public static readonly ImmutableSolidColorBrush InkBrush = new(Color.Parse("#1A2230"));
    public static readonly ImmutableSolidColorBrush AtomSilicon = new(Color.Parse("#566378"));
    public static readonly ImmutableSolidColorBrush AtomOxygen = new(Color.Parse("#8A4450"));
    public static readonly ImmutableSolidColorBrush AtomCopper = new(Color.Parse("#A4663C"));
    public static readonly ImmutableSolidColorBrush AtomPhosphorus = new(Color.Parse("#1787C9"));
    public static readonly ImmutableSolidColorBrush AtomBoron = new(Color.Parse("#C46A1E"));

    // ---- Breadboard -------------------------------------------------------------------------

    /// <summary>Wires and terminals at 0 V.</summary>
    public static readonly Color ZeroVolts = Color.Parse("#50607A");

    /// <summary>Wires below 0 V (only possible with a ground symbol on a battery's +).</summary>
    public static readonly Color NegativeVolts = Color.Parse("#FF5C7A");

    public static readonly Color Warning = Color.Parse("#FFB547");
    public static readonly ImmutableSolidColorBrush WarningBrush = new(Warning);
    public static readonly Color Overheated = Color.Parse("#FF6A1A");
    public static readonly Color Scorch = Color.Parse("#17110D");
    public static readonly Color Smoke = Color.Parse("#858B94");
    public static readonly ImmutableSolidColorBrush WarningTextBrush = new(Color.Parse("#1A1206"));
    public static readonly IBrush ResistorBody = Vertical("#E3CFA4", "#B79B6B");
    public static readonly IBrush PotBody = Vertical("#2F4A7A", "#1C2E50");
    public static readonly IBrush BatteryBody = Vertical("#2B2F38", "#14171D");
    public static readonly IBrush BatteryCap = Vertical("#D3A84A", "#8E6A22");
    public static readonly IBrush IcBody = Vertical("#25282F", "#15171C");
    public static readonly IBrush IcLeg = Vertical("#D9DEE6", "#8D96A5");
    public static readonly IBrush MeterFace = Vertical("#2A2F27", "#161A14");
    public static readonly ImmutableSolidColorBrush MeterText = new(Color.Parse("#C8F59A"));
    public static readonly ImmutableSolidColorBrush ProbePlus = new(Color.Parse("#E8434F"));
    public static readonly ImmutableSolidColorBrush ProbeCommon = new(Color.Parse("#1A1D22"));
    public static readonly IPen LeadPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#AEB8C7")), 2, lineCap: PenLineCap.Round);
    public static readonly IPen SymbolPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#C9D4E4")), 2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    public static readonly IPen ActiveSymbolPen = new ImmutablePen(HighBrush, 2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

    private const int VoltageLevels = 24;
    private static readonly Dictionary<int, IPen> VoltageWirePens = [];
    private static readonly Dictionary<int, IBrush> VoltageBrushes = [];

    /// <summary>Colour for a voltage: grey at 0 V, green at the supply voltage, red below 0 V.</summary>
    public static Color VoltageColor(double volts, double supply) => VoltageColor(VoltageLevel(volts, supply));

    private static int VoltageLevel(double volts, double supply)
    {
        double t = supply > 0.01 ? Math.Clamp(volts / supply, -1, 1) : 0;
        return (int)Math.Round(t * VoltageLevels);
    }

    private static Color VoltageColor(int level) => level >= 0
        ? Mix(ZeroVolts, High, Math.Sqrt(level / (double)VoltageLevels))
        : Mix(ZeroVolts, NegativeVolts, Math.Sqrt(-level / (double)VoltageLevels));

    public static IPen VoltageWirePen(double volts, double supply)
    {
        int level = VoltageLevel(volts, supply);
        if (!VoltageWirePens.TryGetValue(level, out var pen))
            VoltageWirePens[level] = pen = new ImmutablePen(new ImmutableSolidColorBrush(VoltageColor(level)), 2.6,
                lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        return pen;
    }

    public static IBrush VoltageBrush(double volts, double supply)
    {
        int level = VoltageLevel(volts, supply);
        if (!VoltageBrushes.TryGetValue(level, out var brush))
            VoltageBrushes[level] = brush = new ImmutableSolidColorBrush(VoltageColor(level));
        return brush;
    }

    // ---- Breadboard projects (parts drawn as the real thing) --------------------------------

    public static readonly IBrush BoardFill = Vertical("#F1EEE6", "#E1DDD2");
    public static readonly IPen BoardEdgePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#B8B2A4")), 1);
    public static readonly ImmutableSolidColorBrush BoardChannel = new(Color.Parse("#D5D0C4"));
    public static readonly ImmutableSolidColorBrush BoardHole = new(Color.Parse("#46433D"));
    public static readonly ImmutableSolidColorBrush BoardText = new(Color.Parse("#9C968A"));
    public static readonly IPen RailRedPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#D9473F")), 1.2);
    public static readonly IPen RailBluePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#3A6FD0")), 1.2);
    public static readonly ImmutableSolidColorBrush StripHighlight = new(Color.FromArgb(70, 28, 143, 255));
    public static readonly IPen StripHighlightPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(200, 28, 143, 255)), 1.2);
    public static readonly IPen LeadMetalPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#B9C0C9")), 1.5, lineCap: PenLineCap.Round);
    public static readonly ImmutableSolidColorBrush LegTip = new(Color.Parse("#7D858F"));
    public static readonly IBrush DarkBody = Vertical("#33363C", "#16181B");
    public static readonly IBrush PotBlue = Vertical("#3C6FC4", "#24498C");
    public static readonly IBrush KnobWhite = Radial(Color.Parse("#FFFFFF"), Color.Parse("#C8CDD4"));
    public static readonly IBrush ButtonCap = Radial(Color.Parse("#8A6250"), Color.Parse("#4E3328"));
    public static readonly IBrush ElectrolyticCan = Vertical("#2D4A86", "#172A52");
    public static readonly IBrush CeramicDisc = Vertical("#E3B04B", "#B9832A");
    public static readonly IBrush AaCell = Vertical("#3A3D44", "#1A1C20");
    public static readonly IBrush AaCellTop = Vertical("#E0B850", "#A8842A");
    public static readonly IBrush MeterYellow = Vertical("#F2C431", "#C99A14");
    public static readonly IBrush MeterLcd = Vertical("#B7C79F", "#93A57C");
    public static readonly ImmutableSolidColorBrush MeterLcdText = new(Color.Parse("#1F2A18"));
    // The multimeter with a dial.
    public static readonly IBrush MeterRed = Vertical("#D9342F", "#B3211F");
    public static readonly IBrush MeterPanel = Vertical("#565A61", "#44484E");
    public static readonly IBrush MeterKnob = new ImmutableSolidColorBrush(Color.Parse("#24262A"));
    public static readonly IBrush MeterGrip = new ImmutableSolidColorBrush(Color.Parse("#3A3D43"));
    public static readonly IBrush MeterSocketBlue = Vertical("#7FB6E6", "#5A93C8");
    public static readonly IBrush MeterSocketRing = new ImmutableSolidColorBrush(Color.Parse("#0E0F11"));
    public static readonly IBrush MeterPrint = new ImmutableSolidColorBrush(Color.Parse("#ECEEF1"));
    public static readonly IBrush MeterYellowPrint = new ImmutableSolidColorBrush(Color.Parse("#F0C04A"));
    public static readonly IBrush MeterShadow = new ImmutableSolidColorBrush(Color.FromArgb(90, 0, 0, 0));
    public static readonly IPen MeterEdgePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#5E1210")), 1.2);
    public static readonly IPen MeterPointerPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#F4F5F7")), 2.6, lineCap: PenLineCap.Round);
    public static readonly IPen MeterEmptyPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(110, 0, 0, 0)), 1.6);
    public static readonly ImmutableSolidColorBrush ChipPrint = new(Color.Parse("#D5D9DF"));

    // The 16x2 LCD module: green circuit board, metal bezel, yellow-green glass lit by the backlight, dark dots.
    public static readonly IBrush LcdBoard = Vertical("#2E7D4F", "#1D5A37");
    public static readonly ImmutableSolidColorBrush LcdPad = new(Color.Parse("#C9A64B"));
    public static readonly IBrush LcdBezel = Vertical("#5A5F66", "#33363B");
    public static readonly Color LcdGlassDark = Color.Parse("#4A5530");
    public static readonly Color LcdGlassLit = Color.Parse("#B9D84A");
    public static readonly Color LcdDot = Color.Parse("#17200C");
    public static readonly ImmutableSolidColorBrush TerminalText = new(Color.Parse("#7FE3A1"));

    /// <summary>Insulation colour of a jumper wire (see <see cref="LogicLab.Core.Model.JumperColors"/>).</summary>
    public static Color JumperColor(string? name) => name switch
    {
        "Red" => Color.Parse("#D93A35"),
        "Black" => Color.Parse("#26282C"),
        "Green" => Color.Parse("#2E9E4F"),
        "Yellow" => Color.Parse("#E9C330"),
        "Orange" => Color.Parse("#EE8327"),
        "White" => Color.Parse("#EEEEEE"),
        "Purple" => Color.Parse("#8A55C9"),
        _ => Color.Parse("#2F68D0"),
    };

    // ---- Program listings -------------------------------------------------------------------

    public static readonly ImmutableSolidColorBrush CodeBackground = new(Color.Parse("#0B0F16"));
    public static readonly ImmutableSolidColorBrush CodeKeyword = new(Color.Parse("#7FB2FF"));
    public static readonly ImmutableSolidColorBrush CodeNumber = new(Color.Parse("#FFB86B"));
    public static readonly ImmutableSolidColorBrush CodeComment = new(Color.Parse("#6A7E68"));
    public static readonly ImmutableSolidColorBrush CodePin = new(Color.Parse("#2EE6C0"));
    public static readonly ImmutableSolidColorBrush CodeGutter = new(Color.Parse("#4A5870"));
    public static readonly ImmutableSolidColorBrush CodeCurrentLine = new(Color.FromArgb(48, 46, 229, 142));
    public static readonly ImmutableSolidColorBrush CodeErrorLine = new(Color.FromArgb(48, 255, 92, 122));
    public static readonly ImmutableSolidColorBrush ErrorBrush = new(NegativeVolts);

    /// <summary>Resistor colour-code band colours.</summary>
    public static Color BandColor(string name) => name switch
    {
        "Black" => Color.Parse("#1B1B1B"),
        "Brown" => Color.Parse("#7A4521"),
        "Red" => Color.Parse("#D3302F"),
        "Orange" => Color.Parse("#F07F1A"),
        "Yellow" => Color.Parse("#F3D23A"),
        "Green" => Color.Parse("#2F9E44"),
        "Blue" => Color.Parse("#2F64D3"),
        "Violet" => Color.Parse("#8A4FCF"),
        "Grey" => Color.Parse("#8C8C8C"),
        "White" => Color.Parse("#F4F4F4"),
        "Gold" => Color.Parse("#C9A23C"),
        "Silver" => Color.Parse("#BFC4CC"),
        _ => Color.Parse("#B79B6B"),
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
