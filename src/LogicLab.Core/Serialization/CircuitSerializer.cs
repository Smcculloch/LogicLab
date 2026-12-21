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

    public ViewDto? View { get; set; }
}

public sealed class ComponentDto
{
    public Guid Id { get; set; }
    public string Type { get; set; } = "";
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
}

public sealed class ViewDto
{
    public double PanX { get; set; }
    public double PanY { get; set; }
    public double Zoom { get; set; } = 1;
}

public sealed record LoadResult(Circuit Circuit, ViewDto? View, IReadOnlyList<string> Warnings, IReadOnlyList<Component> Added);

/// <summary>Converts circuits to and from the JSON <c>.logic</c> file format.</summary>
public static class CircuitSerializer
{
    public const string FileExtension = ".logic";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static CircuitDocument ToDocument(Circuit circuit, IEnumerable<Component>? subset = null, ViewDto? view = null)
    {
        var included = (subset ?? circuit.Components).ToHashSet();
        var doc = new CircuitDocument { View = view };

        foreach (var c in circuit.Components.Where(included.Contains))
        {
            var dto = new ComponentDto
            {
                Id = c.Id,
                Type = c.TypeId,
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
                (doc.Links ??= []).Add(new LinkDto { A = w.From.Owner.Id, APin = w.From.Index, B = w.To.Owner.Id, BPin = w.To.Index });
                continue;
            }
            doc.Wires.Add(new WireDto { From = w.From.Owner.Id, FromPin = w.From.Index, To = w.To.Owner.Id, ToPin = w.To.Index });
        }
        return doc;
    }

    /// <summary>
    /// Adds the document's components to <paramref name="target"/> (or a new circuit).
    /// With <paramref name="freshIds"/> every component gets a new id, which is what paste needs.
    /// </summary>
    public static LoadResult Load(CircuitDocument doc, Circuit? target = null, bool freshIds = false, Point2 offset = default)
    {
        var circuit = target ?? new Circuit();
        var warnings = new List<string>();
        var added = new List<Component>();
        var map = new Dictionary<Guid, Component>();

        foreach (var dto in doc.Components)
        {
            var info = ComponentRegistry.Find(dto.Type);
            if (info is null)
            {
                warnings.Add($"Skipped unknown component type '{dto.Type}'.");
                continue;
            }
            var c = info.Create();
            c.Id = freshIds || map.ContainsKey(dto.Id) || circuit.Find(dto.Id) is not null ? Guid.NewGuid() : dto.Id;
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

        foreach (var w in doc.Wires)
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
            if (Circuit.CanConnect(a.Terminals[l.APin], b.Terminals[l.BPin]))
                circuit.Connect(a.Terminals[l.APin], b.Terminals[l.BPin]);
        }

        return new LoadResult(circuit, doc.View, warnings, added);
    }

    public static string ToJson(CircuitDocument doc) => JsonSerializer.Serialize(doc, Options);

    public static CircuitDocument FromJson(string json)
    {
        var doc = JsonSerializer.Deserialize<CircuitDocument>(json, Options)
                  ?? throw new InvalidDataException("The file is empty.");
        if (doc.Format != CircuitDocument.FormatName)
            throw new InvalidDataException("This is not a LogicLab circuit file.");
        if (doc.Version > CircuitDocument.CurrentVersion)
            throw new InvalidDataException($"This file was saved by a newer version of LogicLab (format v{doc.Version}).");
        return doc;
    }

    public static void Save(string path, Circuit circuit, ViewDto? view = null) =>
        File.WriteAllText(path, ToJson(ToDocument(circuit, view: view)));

    public static LoadResult Open(string path) => Load(FromJson(File.ReadAllText(path)));
}
