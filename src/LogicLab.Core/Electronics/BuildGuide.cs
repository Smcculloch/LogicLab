using System.Globalization;
using System.Net;
using System.Text;
using LogicLab.Core.Components;
using LogicLab.Core.Model;

namespace LogicLab.Core.Electronics;

/// <summary>Something to buy, or to look for in the box of parts.</summary>
public sealed record ShoppingItem(int Count, string Name, string? Note);

/// <summary>Jumper wires of one colour and length.</summary>
public sealed record WireItem(int Count, string Color, double Centimetres);

/// <summary>One thing to do. The key stays the same for as long as the part or wire is in the same place.</summary>
public sealed record BuildStep(string Key, string Text, string? Note, Component? Part, Wire? Wire);

public sealed record BuildStage(string Title, string Introduction, IReadOnlyList<BuildStep> Steps);

/// <summary>
/// How to build a breadboard project for real: what to buy, which wires to cut, and what to put in which hole, in the order that is easiest
/// on the bench (chips and flat things first, tall things later, the battery last).
/// </summary>
public sealed class BuildGuide
{
    /// <summary>What a wire needs besides the distance: 8 mm at each end, bared, to go into the hole.</summary>
    private const double EndsInCentimetres = 1.6;

    private readonly Circuit circuit;
    private readonly List<Breadboard> boards;

    private BuildGuide(Circuit circuit)
    {
        this.circuit = circuit;
        boards = [.. circuit.Components.OfType<Breadboard>().OrderBy(b => Math.Round(b.Y / 50)).ThenBy(b => b.X)];
        Shopping = [.. MakeShopping()];
        var jumpers = circuit.Wires.Where(IsJumper).ToList();
        Wires = [.. jumpers.GroupBy(w => (Colour(w), CutLength(w))).OrderBy(g => g.Key.Item1, StringComparer.Ordinal).ThenBy(g => g.Key.Item2)
            .Select(g => new WireItem(g.Count(), g.Key.Item1, g.Key.Item2))];
        Stages = [.. MakeStages(jumpers).Where(s => s.Steps.Count > 0)];
        Problems = [.. circuit.Components.OfType<ElectricalPart>().Where(p => p.PlugWarning is not null || p.PlugsIn && p.Legs.Any(l => HoleOf(p, l) is null))
            .Select(p => $"{Capital(NameOf(p))}: {p.PlugWarning ?? "not every leg is in a hole."}")];
        var advice = new List<string>();
        if (circuit.Components.OfType<DipPart>().Any(IsChip))
            advice.Add("Real chips like a 100 nF capacitor between + and − close to each of them. It keeps their supply steady. LogicLab's work without.");
        if (circuit.Components.Any(c => c is Transistor or Mosfet))
            advice.Add("Look up the order of a transistor's legs for the make you have: they differ.");
        Advice = advice;
    }

    /// <summary>The guide for a breadboard project.</summary>
    public static BuildGuide For(Circuit circuit) => new(circuit);

    public IReadOnlyList<ShoppingItem> Shopping { get; }
    public IReadOnlyList<WireItem> Wires { get; }
    public IReadOnlyList<BuildStage> Stages { get; }

    /// <summary>What is wrong with the circuit as it is: parts beside the board, two legs in a hole.</summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>Where a real board asks for more than the simulated one.</summary>
    public IReadOnlyList<string> Advice { get; }

    // ---- Parts ------------------------------------------------------------------------------

    private static bool IsChip(DipPart part) => part is not Lcd1602;

    private IEnumerable<ShoppingItem> MakeShopping()
    {
        var parts = circuit.Components.OfType<ElectricalPart>().Select(p => (Order: OrderOf(p), Item: ItemOf(p)));
        foreach (var group in parts.GroupBy(p => (p.Order, p.Item)).OrderBy(g => g.Key.Order).ThenBy(g => g.Key.Item.Name, StringComparer.Ordinal))
            // One multimeter measures everything, one after the other.
            yield return new(group.Key.Item.Name == "Multimeter" ? 1 : group.Count(), group.Key.Item.Name, group.Key.Item.Note);
    }

    private static int OrderOf(ElectricalPart part) => part switch
    {
        Breadboard => 0,
        Battery => 1,
        Lcd1602 => 3,
        DipPart => 2,
        Resistor => 4,
        Potentiometer => 5,
        Capacitor => 6,
        LightEmittingDiode => 7,
        Diode => 8,
        Transistor or Mosfet => 9,
        Voltmeter or Multimeter or SerialTerminal => 11,
        _ => 10,
    };

    private (string Name, string? Note) ItemOf(ElectricalPart part) => part switch
    {
        Breadboard b => ($"{Describe(b)}", $"{b.Terminals.Count} holes"),
        Battery b => BatteryItem(b.Voltage),
        Lcd1602 => ("16x2 LCD with an HD44780 controller", "with a 16-pin header soldered on"),
        DipPart d => (d.PartNumber, $"{Describe(d)}, {d.PinCount}-pin DIP"),
        Resistor r => ($"Resistor {Units.Format(r.Resistance, "Ω")}", "¼ W: " + string.Join(", ", r.ColorBands).ToLowerInvariant()),
        Potentiometer p => ($"Potentiometer {Units.Format(p.Resistance, "Ω")}", "with three legs in a row"),
        Capacitor { IsElectrolytic: true } c => ($"Electrolytic capacitor {Units.Format(c.Capacitance, "F")}", "for 16 V or more"),
        Capacitor c => ($"Ceramic capacitor {Units.Format(c.Capacitance, "F")}", null),
        LightEmittingDiode l => ($"LED, {l.Color.ToLowerInvariant()}", l.BuiltInResistance > 0 ? $"with a {Units.Format(l.BuiltInResistance, "Ω")} resistor inside" : "5 mm"),
        Diode => ("Diode 1N4148", null),
        Transistor t => ($"{(t.IsPnp ? "PNP" : "NPN")} transistor {t.Model}", null),
        Mosfet m => (m.IsPChannel ? "P-channel MOSFET BS250" : "N-channel MOSFET 2N7000", null),
        TactileButton => ("Push button", "the kind with four legs"),
        SlideSwitch or TwoWaySwitch => ("Slide switch", "small, with three legs in a row"),
        Crystal c => ($"Crystal {c.FrequencyText}", null),
        SerialTerminal t => ("USB serial adapter for 5 V", $"with a terminal program on your computer, set to {t.Baud} baud, 8 bits, no parity, 1 stop bit"),
        Voltmeter or Multimeter => ("Multimeter", "one is enough: measure one place at a time"),
        _ => (Describe(part), null),
    };

    private static (string, string?) BatteryItem(double volts)
    {
        double cells = volts / 1.5;
        if (volts == 9) return ("9 V battery", "with a clip that has bare leads");
        if (cells is >= 1 and <= 8 && cells == Math.Floor(cells)) return ($"Battery holder for {cells:0} AA {(cells == 1 ? "cell" : "cells")}", $"{Number(volts)} V, with bare leads");
        return ($"{Number(volts)} V supply", volts == 5 ? "a USB supply with bare leads, or a breadboard power supply" : "with bare leads");
    }

    private static string Describe(Component part) => ComponentRegistry.Describe(part)?.DisplayName ?? part.TypeId;

    /// <summary>What a step calls a part: by its value, and by its label if it has one.</summary>
    private string NameOf(ElectricalPart part)
    {
        string name = part switch
        {
            Breadboard b => boards.Count > 1 ? $"board {boards.IndexOf(b) + 1}" : "the breadboard",
            Battery => "battery",
            Voltmeter or Multimeter => "multimeter",
            SerialTerminal => "serial adapter",
            LightEmittingDiode l => $"{l.Color.ToLowerInvariant()} LED",
            DipPart d when IsChip(d) => d.PartNumber,
            Lcd1602 => "LCD",
            TwoWaySwitch or SlideSwitch or TactileButton => ItemOf(part).Name.ToLowerInvariant(),
            _ => ItemOf(part).Name is var item && char.IsUpper(item[0]) && !char.IsUpper(item[1]) && item[1] != '-' ? char.ToLowerInvariant(item[0]) + item[1..] : ItemOf(part).Name,
        };
        return string.IsNullOrWhiteSpace(part.Label) ? name : $"{name} “{part.Label.Trim()}”";
    }

    // ---- Places -----------------------------------------------------------------------------

    private Pin? HoleOf(ElectricalPart part, Leg leg) => Breadboard.FindHole(circuit, part.LocalToWorld(leg.Local.X, leg.Local.Y));

    /// <summary>A hole as it is printed on the board: "C23", or "the top + rail, column 23".</summary>
    private string Name(Pin? hole)
    {
        if (hole?.Owner is not Breadboard board) return "no hole";
        string on = boards.Count > 1 ? $" on board {boards.IndexOf(board) + 1}" : "";
        var row = board.Rows.First(r => r.Y == hole.LocalY);
        if (!row.IsRail) return hole.Name + on;
        string column = hole.Name[row.Name.Length..];
        return row.Polarity == 0 ? $"{hole.Name}{on}"
            : $"the {(row.Y < board.Height / 2 ? "top" : "bottom")} {(row.Polarity > 0 ? "+" : "−")} rail{on} (column {column})";
    }

    /// <summary>The end of a wire that is not a jumper: a hole, or the lead of something beside the board.</summary>
    private string EndName(Pin end) => end.Owner is Breadboard ? Name(end) : $"the {end.Name} of the {NameOf((ElectricalPart)end.Owner)}";

    private static bool IsJumper(Wire wire) => wire.IsElectrical && wire.From.Owner is Breadboard && wire.To.Owner is Breadboard;

    private static string Colour(Wire wire) => wire.Color ?? JumperColors.Default;

    /// <summary>How long to cut a wire, in centimetres, to the next half.</summary>
    private static double CutLength(Wire wire)
    {
        double length = 0;
        var at = wire.From.WorldPosition;
        foreach (var next in wire.Bends.Append(wire.To.WorldPosition))
        {
            length += (next - at).Length;
            at = next;
        }
        return Math.Ceiling((length / ElectricalPart.Pitch * 0.254 + EndsInCentimetres) * 2 - 1e-6) / 2;
    }

    // ---- Steps ------------------------------------------------------------------------------

    private IEnumerable<BuildStage> MakeStages(List<Wire> jumpers)
    {
        var parts = circuit.Components.OfType<ElectricalPart>().Where(p => p.PlugsIn)
            .OrderBy(p => boards.IndexOf((HoleOf(p, p.Legs[0])?.Owner as Breadboard)!)).ThenBy(p => p.X).ThenBy(p => p.Y).ToList();

        yield return new(boards.Count == 1 ? "The breadboard" : "The breadboards",
            boards.Count == 1 ? "" : "Put them as in the picture. Many boards click together at the edges.",
            [.. boards.Select((b, i) => new BuildStep($"{b.Id}", boards.Count == 1
                ? $"Put the {Describe(b).ToLowerInvariant()} in front of you with {Facing(b)}."
                : $"Board {i + 1}: a {Describe(b).ToLowerInvariant()}, with {Facing(b)}.", null, b, null))]);

        yield return new("Chips", "Bend the legs straight first: new ones stand a little too wide. Press each chip down evenly.",
            [.. parts.OfType<DipPart>().Where(IsChip).Select(PartStep)]);

        yield return new("Wires", "Cut them, and bare 8 mm at each end. Those to the rails come first, then from left to right.",
            [.. jumpers.OrderBy(w => IsInRail(w.From) || IsInRail(w.To) ? 0 : 1).ThenBy(w => boards.IndexOf((Breadboard)First(w).Owner)).ThenBy(w => First(w).WorldPosition.X)
                .Select(w => new BuildStep(KeyOf(w), $"{Colour(w)} wire, {Number(CutLength(w))} cm: from {Name(First(w))} to {Name(First(w) == w.From ? w.To : w.From)}.", null, null, w))]);

        yield return new("Small parts", "These lie flat on the board.", [.. parts.Where(p => p is not DipPart && !IsTall(p)).Select(PartStep)]);
        yield return new("Tall parts", "", [.. parts.Where(p => IsTall(p) || p is Lcd1602).Select(PartStep)]);

        var leads = circuit.Wires.Where(w => w.IsElectrical && !IsJumper(w)).ToList();
        yield return new("Meters", "", [.. leads.Where(w => !IsBattery(w)).Select(LeadStep)]);

        var battery = leads.Where(IsBattery).Select(LeadStep).ToList();
        if (battery.Count > 0)
            battery.Insert(0, new("check", "Look everything over once more: the way the chips and LEDs face, and that no bare wires touch.", null, null, null));
        yield return new("Power", "The battery comes last. If anything gets warm or smells, take a lead out at once.", battery);

        static bool IsBattery(Wire w) => w.From.Owner is Battery || w.To.Owner is Battery;
        static bool IsTall(ElectricalPart p) => p is LightEmittingDiode or Transistor or Mosfet or Potentiometer or Capacitor { IsElectrolytic: true };
    }

    private static bool IsInRail(Pin hole) => ((Breadboard)hole.Owner).IsRail(hole);

    /// <summary>The end to begin with: the one in the rail, or else the left one.</summary>
    private static Pin First(Wire w) => IsInRail(w.From) != IsInRail(w.To)
        ? IsInRail(w.From) ? w.From : w.To
        : w.From.WorldPosition.X <= w.To.WorldPosition.X ? w.From : w.To;

    private static string Facing(Breadboard board) => board.Rotation switch
    {
        0 => "row A at the top and column 1 on the left",
        1 => "row A on the right and column 1 at the top",
        2 => "row A at the bottom and column 1 on the right",
        _ => "row A on the left and column 1 at the bottom",
    };

    private static string KeyOf(Wire w) => $"{w.From.Owner.Id}.{w.From.Name}-{w.To.Owner.Id}.{w.To.Name}";

    private BuildStep LeadStep(Wire w)
    {
        var (lead, other) = w.From.Owner is Battery || w.To.Owner is Breadboard ? (w.From, w.To) : (w.To, w.From);
        return new(KeyOf(w), $"{Capital(EndName(lead)["the ".Length..])} goes to {EndName(other)}.", null, lead.Owner, w);
    }

    private BuildStep PartStep(ElectricalPart part)
    {
        string At(int leg) => Name(HoleOf(part, part.Legs[leg]));
        string AtPin(Pin pin) => Name(HoleOf(part, part.Legs.First(l => l.Terminal == pin)));
        string name = Capital(NameOf(part));
        string text = part switch
        {
            Lcd1602 lcd => $"{name}: pin 1 (VSS) in {At(0)}, pin 16 (K) in {At(lcd.PinCount - 1)}.",
            DipPart chip => $"{name}, with its notch {Notch(chip)}: pin 1 in {At(0)}, pin {chip.PinCount} across from it in {At(chip.PinCount - 1)}.",
            LightEmittingDiode => $"{name}: long leg (+) in {At(0)}, short leg (−, by the flat side) in {At(1)}.",
            Diode => $"{name}: the end with the ring in {AtPin(part.Terminals[1])}, the other end in {AtPin(part.Terminals[0])}.",
            Capacitor { IsElectrolytic: true } => $"{name}: long leg (+) in {At(0)}, the leg by the stripe (−) in {At(1)}.",
            Resistor or Capacitor or Crystal => $"{name}: from {At(0)} to {At(1)}, either way round.",
            Transistor t => $"{name}: E in {AtPin(t.Emitter)}, B in {AtPin(t.Base)}, C in {AtPin(t.Collector)}.",
            Mosfet m => $"{name}: S in {AtPin(m.Source)}, G in {AtPin(m.Gate)}, D in {AtPin(m.Drain)}.",
            _ => $"{name}: legs in {Join([.. part.Legs.Select(l => (Leg: l, At: part.LocalToWorld(l.Local.X, l.Local.Y))).OrderBy(l => l.At.Y).ThenBy(l => l.At.X).Select(l => Name(HoleOf(part, l.Leg)))])}.",
        };
        string? note = part switch
        {
            Eeprom28C256 => "Write its program into it first, with an Arduino (select it and choose Write a real chip) or a chip programmer (Save file gives the file for it).",
            Ht46r47 => "Write its program into it first.",
            Resistor r => "Rings: " + string.Join(", ", r.ColorBands).ToLowerInvariant() + ".",
            Transistor or Mosfet => $"The flat side {Side(part.Rotation)}.",
            Potentiometer p => $"Turn it to {p.Position}%.",
            _ => null,
        };
        string key = $"{part.Id}@{string.Join(",", part.Legs.Select(l => HoleOf(part, l) is { } h ? $"{h.Owner.Id}.{h.Name}" : "-"))}";
        return new(key, text, note, part, null);
    }

    /// <summary>Which way a transistor's flat side looks. Not turned, it looks towards you.</summary>
    private static string Side(int rotation) => rotation switch { 0 => "towards you", 1 => "to the left", 2 => "away from you", _ => "to the right" };

    private static string Notch(DipPart chip) => chip.Rotation switch { 0 => "to the left", 1 => "at the top", 2 => "to the right", _ => "at the bottom" };

    private static string Join(string[] items) => items.Length < 2 ? string.Concat(items) : $"{string.Join(", ", items[..^1])} and {items[^1]}";
    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
    private static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>How a length is written, for those who show the list.</summary>
    public static string Length(WireItem wire) => $"{Number(wire.Centimetres)} cm";

    // ---- For on paper -----------------------------------------------------------------------

    /// <summary>The whole guide as one web page, to print or to have beside you on a phone.</summary>
    /// <param name="picture">A PNG of the boards.</param>
    public string ToHtml(string title, byte[]? picture)
    {
        static string E(string text) => WebUtility.HtmlEncode(text);
        var html = new StringBuilder();
        html.Append($$"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>{{E(title)}}</title>
            <style>
            body { font: 16px/1.45 system-ui, sans-serif; color: #1b2430; background: #fff; max-width: 860px; margin: 0 auto; padding: 24px 18px 60px; }
            h1 { font-size: 26px; margin: 0 0 16px; } h2 { font-size: 19px; margin: 30px 0 6px; }
            img { width: 100%; border-radius: 8px; } p { margin: 6px 0; } .note { color: #5b6675; font-size: 14px; }
            table { border-collapse: collapse; width: 100%; } td { padding: 5px 10px 5px 0; border-bottom: 1px solid #dde2e8; vertical-align: top; } td:first-child { width: 3em; text-align: right; }
            label { display: flex; gap: 10px; padding: 6px 0; border-bottom: 1px solid #eceff3; break-inside: avoid; } input { width: 18px; height: 18px; flex: none; margin-top: 3px; }
            input:checked + span { color: #8a94a1; } .warn { background: #fff4d6; border-radius: 8px; padding: 10px 14px; }
            @media print { body { padding: 0; font-size: 12px; } img { max-height: 45vh; width: auto; max-width: 100%; } h2 { break-after: avoid; } }
            </style>
            </head>
            <body>
            <h1>{{E(title)}}</h1>

            """);
        if (picture is not null) html.Append($"<img alt=\"The finished boards\" src=\"data:image/png;base64,{Convert.ToBase64String(picture)}\">\n");
        if (Problems.Count > 0) html.Append($"<div class=\"warn\">{string.Concat(Problems.Select(p => $"<p>{E(p)}</p>"))}</div>\n");
        html.Append("<h2>Parts</h2>\n<table>\n");
        foreach (var item in Shopping) html.Append($"<tr><td>{item.Count} ×</td><td>{E(item.Name)}{(item.Note is null ? "" : $" <span class=\"note\">{E(item.Note)}</span>")}</td></tr>\n");
        html.Append("</table>\n");
        if (Wires.Count > 0)
        {
            html.Append("<h2>Wires to cut</h2>\n<table>\n");
            foreach (var wire in Wires) html.Append($"<tr><td>{wire.Count} ×</td><td>{E(wire.Color)}, {Length(wire)}</td></tr>\n");
            html.Append("</table>\n<p class=\"note\">Lengths include 8 mm at each end to go into the holes.</p>\n");
        }
        int number = 0;
        foreach (var stage in Stages)
        {
            html.Append($"<h2>{E(stage.Title)}</h2>\n");
            if (stage.Introduction.Length > 0) html.Append($"<p class=\"note\">{E(stage.Introduction)}</p>\n");
            foreach (var step in stage.Steps)
                html.Append($"<label><input type=\"checkbox\"><span>{++number}. {E(step.Text)}{(step.Note is null ? "" : $" <span class=\"note\">{E(step.Note)}</span>")}</span></label>\n");
        }
        foreach (var advice in Advice) html.Append($"<p class=\"note\">{E(advice)}</p>\n");
        html.Append("</body>\n</html>\n");
        return html.ToString();
    }
}
