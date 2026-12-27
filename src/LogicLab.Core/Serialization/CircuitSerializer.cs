using System.Text.Json;
using System.Text.Json.Serialization;
using LogicLab.Core.Components;
using LogicLab.Core.Model;

namespace LogicLab.Core.Serialization;

public sealed class CircuitDocument
{
    public const string FormatName = "LogicLab";
    public const int CurrentVersion = 1;

    public string Format { get; set; } = FormatName;
    public int Version { get; set; } = CurrentVersion;
    public List<ComponentDto> Components { get; set; } = [];
    public List<WireDto> Wires { get; set; } = [];

    /// <summary>Wires between breadboard terminals. Absent (null) when the circuit has none.</summary>
    public List<LinkDto>? Links { get; set; }

    /// <summary>The oscilloscope's probes. Absent when there are none.</summary>
    public List<ProbeDto>? Probes { get; set; }

    public ViewDto? View { get; set; }

    /// <summary>The user-made chips in the circuit, and those inside them. Absent when there are none.</summary>
    public List<ChipDto>? Chips { get; set; }

    /// <summary>Set when this circuit is the inside of a user-made chip: its id, name and description only.</summary>
    public ChipDto? Chip { get; set; }

    /// <summary>"breadboard" for a breadboard project; absent for a schematic, so older files read as schematics.</summary>
    public string? Style { get; set; }
}

/// <summary>A user-made chip: the circuit inside it, and what it is called.</summary>
public sealed class ChipDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public List<ComponentDto>? Components { get; set; }
    public List<WireDto>? Wires { get; set; }
}

public sealed class ComponentDto
{
    public Guid Id { get; set; }
    public string Type { get; set; } = "";

    /// <summary>For a user-made chip, which one: an id in <see cref="CircuitDocument.Chips"/>.</summary>
    public Guid? Chip { get; set; }

    public double X { get; set; }
    public double Y { get; set; }
    public int Rotation { get; set; }
    public Dictionary<string, string> Properties { get; set; } = [];
    public Dictionary<string, string>? State { get; set; }

    /// <summary>Output levels as a bit string, so sequential logic resumes exactly where it was.</summary>
    public string? Outputs { get; set; }
}

public sealed class WireDto
{
    public Guid From { get; set; }
    public int FromPin { get; set; }
    public Guid To { get; set; }
    public int ToPin { get; set; }
}

/// <summary>A wire between two electrical terminals, identified by component id and terminal index.</summary>
public sealed class LinkDto
{
    public Guid A { get; set; }
    public int APin { get; set; }
    public Guid B { get; set; }
    public int BPin { get; set; }

    /// <summary>Jumper wire colour, when one was chosen.</summary>
    public string? Color { get; set; }

    /// <summary>Where the jumper is bent, as [x, y] pairs from A to B; absent for a straight wire.</summary>
    public List<double[]>? Bends { get; set; }
}

/// <summary>An oscilloscope probe: on a pin of a part, by number.</summary>
public sealed class ProbeDto
{
    public Guid Part { get; set; }

    /// <summary>"input", "output" or "terminal".</summary>
    public string Kind { get; set; } = "";

    public int Pin { get; set; }
    public int Channel { get; set; }
}

/// <summary>How the oscilloscope was set.</summary>
public sealed class ScopeDto
{
    public bool Open { get; set; }
    public double SecondsPerDivision { get; set; }

    /// <summary>The channel that holds the picture still, or absent for none.</summary>
    public int? Trigger { get; set; }
}

public sealed class ViewDto
{
    public double PanX { get; set; }
    public double PanY { get; set; }
    public double Zoom { get; set; } = 1;

    /// <summary>Absent when the oscilloscope was never used.</summary>
    public ScopeDto? Scope { get; set; }
}

public sealed record LoadResult(Circuit Circuit, ViewDto? View, IReadOnlyList<string> Warnings, IReadOnlyList<Component> Added);

/// <summary>Converts circuits to and from the JSON <c>.logic</c> file format.</summary>
public static class CircuitSerializer
{
    public const string FileExtension = ".logic";

    private const string BreadboardStyle = "breadboard";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly JsonSerializerOptions FingerprintOptions = new(Options) { NewLine = "\r\n" };

    public static CircuitDocument ToDocument(Circuit circuit, IEnumerable<Component>? subset = null, ViewDto? view = null)
    {
        var included = (subset ?? circuit.Components).ToHashSet();
        var doc = new CircuitDocument
        {
            View = view,
            Style = circuit.Style == CircuitStyle.Breadboard ? BreadboardStyle : null,
            Chip = subset is null && circuit.Chip is { } self ? new ChipDto { Id = self.Id, Name = self.Name, Description = self.Description } : null,
        };
        var chips = circuit.Chips.WithInner(circuit.Components.OfType<CustomChip>().Where(included.Contains).Select(c => c.Definition.Id));
        if (chips.Count > 0) doc.Chips = [.. chips.Select(c => c.Contents)];

        foreach (var c in circuit.Components.Where(included.Contains))
        {
            var dto = new ComponentDto
            {
                Id = c.Id,
                Type = c.TypeId,
                Chip = (c as CustomChip)?.Definition.Id,
                X = c.X,
                Y = c.Y,
                Rotation = c.Rotation,
                Outputs = c.Outputs.Count > 0 ? string.Concat(c.Outputs.Select(o => o.Value ? '1' : '0')) : null,
            };
            foreach (var p in c.GetProperties())
                dto.Properties[p.Name] = c.GetProperty(p.Name);
            var state = new Dictionary<string, string>();
            c.SaveState(state);
            if (state.Count > 0) dto.State = state;
            doc.Components.Add(dto);
        }

        foreach (var w in circuit.Wires)
        {
            if (!included.Contains(w.From.Owner) || !included.Contains(w.To.Owner)) continue;
            if (w.IsElectrical)
            {
                (doc.Links ??= []).Add(new LinkDto
                {
                    A = w.From.Owner.Id,
                    APin = w.From.Index,
                    B = w.To.Owner.Id,
                    BPin = w.To.Index,
                    Color = w.Color,
                    Bends = w.Bends.Count > 0 ? w.Bends.Select(p => new[] { p.X, p.Y }).ToList() : null,
                });
                continue;
            }
            doc.Wires.Add(new WireDto { From = w.From.Owner.Id, FromPin = w.From.Index, To = w.To.Owner.Id, ToPin = w.To.Index });
        }
        if (subset is null && circuit.Probes.Count > 0)
            doc.Probes = [.. circuit.Probes.Select(p => new ProbeDto { Part = p.Part.Id, Kind = p.Kind.ToString().ToLowerInvariant(), Pin = p.Index, Channel = p.Channel })];
        return doc;
    }

    /// <summary>
    /// Adds the document's components to <paramref name="target"/> (or a new circuit).
    /// With <paramref name="freshIds"/> every component gets a new id, which is what paste needs.
    /// </summary>
    public static LoadResult Load(CircuitDocument doc, Circuit? target = null, bool freshIds = false, Point2 offset = default)
    {
        var circuit = target ?? new Circuit { Style = doc.Style == BreadboardStyle ? CircuitStyle.Breadboard : CircuitStyle.Schematic };
        var warnings = new List<string>();
        var added = new List<Component>();
        var map = new Dictionary<Guid, Component>();
        if (target is null && doc.Chip is { } self) circuit.Chip = new ChipIdentity(self.Id, self.Name, self.Description ?? "");
        var wires = circuit.TakeChips(doc, warnings);

        foreach (var dto in doc.Components)
        {
            var c = Create(dto, circuit, warnings);
            if (c is null) continue;
            c.Id = freshIds || map.ContainsKey(dto.Id) || circuit.Find(dto.Id) is not null ? Guid.NewGuid() : dto.Id;
            // Take the circuit's shape first: a breadboard part has properties (lead spacing) a schematic one lacks.
            c.ApplyStyle(circuit.Style);
            // Pin-count properties must apply before state, and before wires are attached.
            foreach (var p in c.GetProperties())
                if (dto.Properties.TryGetValue(p.Name, out var value))
                    c.SetProperty(p.Name, value);
            c.X = dto.X + offset.X;
            c.Y = dto.Y + offset.Y;
            c.Rotation = dto.Rotation;
            if (dto.State is not null) c.LoadState(dto.State);
            if (dto.Outputs is not null)
            {
                for (int i = 0; i < Math.Min(dto.Outputs.Length, c.Outputs.Count); i++)
                    c.Outputs[i].Next = c.Outputs[i].Value = dto.Outputs[i] == '1';
            }
            circuit.Add(c);
            map[dto.Id] = c;
            added.Add(c);
        }

        foreach (var w in wires)
        {
            if (!map.TryGetValue(w.From, out var from) || !map.TryGetValue(w.To, out var to)) continue;
            if (w.FromPin < 0 || w.FromPin >= from.Outputs.Count || w.ToPin < 0 || w.ToPin >= to.Inputs.Count)
            {
                warnings.Add("Skipped a wire attached to a pin that no longer exists.");
                continue;
            }
            circuit.Connect(from.Outputs[w.FromPin], to.Inputs[w.ToPin]);
        }

        foreach (var l in doc.Links ?? [])
        {
            if (!map.TryGetValue(l.A, out var a) || !map.TryGetValue(l.B, out var b)) continue;
            if (l.APin < 0 || l.APin >= a.Terminals.Count || l.BPin < 0 || l.BPin >= b.Terminals.Count)
            {
                warnings.Add("Skipped a wire attached to a terminal that no longer exists.");
                continue;
            }
            if (!Circuit.CanConnect(a.Terminals[l.APin], b.Terminals[l.BPin])) continue;
            var link = circuit.Connect(a.Terminals[l.APin], b.Terminals[l.BPin]);
            link.Color = l.Color;
            // Bends move with the pasted parts, like the parts themselves.
            link.Bends = (l.Bends ?? []).Where(p => p is { Length: 2 }).Select(p => new Point2(p[0] + offset.X, p[1] + offset.Y)).ToList();
        }

        // Pasted parts come without probes: the originals keep theirs.
        foreach (var p in target is null ? doc.Probes ?? [] : [])
        {
            if (!map.TryGetValue(p.Part, out var part)) continue;
            var pins = p.Kind switch { "input" => part.Inputs, "output" => part.Outputs, "terminal" => part.Terminals, _ => [] };
            if (p.Pin >= 0 && p.Pin < pins.Count) circuit.AddProbe(pins[p.Pin], p.Channel);
        }

        return new LoadResult(circuit, doc.View, warnings, added);
    }

    private static Component? Create(ComponentDto dto, Circuit circuit, List<string> warnings)
    {
        if (dto.Chip is { } chip)
        {
            string? problem = circuit.Chips.Find(chip) is null
                ? "Skipped a chip whose contents are missing."
                : circuit.ProblemWithChips(circuit.Chips.WithInner([chip]).Select(c => c.Id));
            if (problem is null) return new CustomChip(circuit.Chips, chip);
            warnings.Add(problem);
            return null;
        }
        if (ComponentRegistry.Find(dto.Type) is { } info) return info.Create();
        warnings.Add($"Skipped unknown component type '{dto.Type}'.");
        return null;
    }

    public static string ToJson(CircuitDocument doc) => JsonSerializer.Serialize(doc, Options);

    /// <summary>For fingerprints, so the same on every system: line endings would otherwise differ.</summary>
    internal static string ToJson(ChipDto chip) => JsonSerializer.Serialize(chip, FingerprintOptions);

    public static CircuitDocument FromJson(string json)
    {
        var doc = JsonSerializer.Deserialize<CircuitDocument>(json, Options)
                  ?? throw new InvalidDataException("The file is empty.");
        if (doc.Format != CircuitDocument.FormatName)
            throw new InvalidDataException("This is not a LogicLab circuit file.");
        if (doc.Version > CircuitDocument.CurrentVersion)
            throw new InvalidDataException($"This file was saved by a newer version of LogicLab (format v{doc.Version}).");
        ReplaceHexDisplays(doc);
        return doc;
    }

    /// <summary>
    /// The Hex Display of older versions is now a <see cref="NumberDisplay"/> with 4 bits, shown as hexadecimal: its pins
    /// are the same and in the same places. It is replaced as the file is read, inside chips too.
    /// </summary>
    private static void ReplaceHexDisplays(CircuitDocument doc)
    {
        static bool Replace(IEnumerable<ComponentDto> components)
        {
            bool any = false;
            foreach (var dto in components.Where(c => c.Type == "HEX_DISPLAY"))
            {
                dto.Type = "NUMBER_DISPLAY";
                // In the order a display saves them, so a chip comes out the same as one saved since.
                dto.Properties["Bits"] = "4";
                dto.Properties["Base"] = NumberDisplay.Hexadecimal;
                dto.Properties["InputSide"] = nameof(PinSide.Left);
                any = true;
            }
            return any;
        }

        Replace(doc.Components);
        var fingerprints = new Dictionary<string, string>();
        foreach (var chip in doc.Chips ?? [])
        {
            string before = new ChipDefinition(chip).Fingerprint;
            if (Replace(chip.Components ?? [])) fingerprints[before] = new ChipDefinition(chip).Fingerprint;
        }
        if (fingerprints.Count == 0) return;

        // What a chip remembers goes with its fingerprint, and the parts inside are still the same ones.
        foreach (var state in doc.Components.Select(c => c.State).OfType<Dictionary<string, string>>())
            foreach (var (key, value) in state.ToList())
                if ((key == CustomChip.VersionKey || key.EndsWith("." + CustomChip.VersionKey, StringComparison.Ordinal)) && fingerprints.TryGetValue(value, out var now))
                    state[key] = now;
    }

    public static void Save(string path, Circuit circuit, ViewDto? view = null) =>
        File.WriteAllText(path, ToJson(ToDocument(circuit, view: view)));

    public static LoadResult Open(string path) => Load(FromJson(File.ReadAllText(path)));
}
