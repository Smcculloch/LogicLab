namespace LogicLab.Core.Examples;

/// <summary>Some of a shelf's examples, under a heading of their own if the shelf has several such parts.</summary>
public sealed record ShelfPart(string? Heading, IReadOnlyList<Example> Examples);

/// <summary>A course, or examples about the same subject, as the Library shows them together.</summary>
public sealed record Shelf(string Title, bool IsCourse, IReadOnlyList<ShelfPart> Parts)
{
    public IEnumerable<Example> Examples => Parts.SelectMany(p => p.Examples);
}

public static partial class ExampleCircuits
{
    /// <summary>
    /// Every example once: the courses first, then the rest by subject, in the order in which the courses come to them. An
    /// example belongs where its folder does, or its category if it has no folder; one that is not mentioned here gets a shelf
    /// of its own at the end.
    /// </summary>
    public static IReadOnlyList<Shelf> Shelves => field ??= MakeShelves( // on first use: All must exist by then
        [
            .. Courses.Select(c => (c.Folder, new[] { c.Folder })),
            ("Gates, Adders & Memory", [BasicGates, Combinational, Sequential]),
            (UsingChips, [UsingChips]),
            (Breadboard, [Breadboard]),
            ("Gates on a Breadboard", [GatesFolder, ChipsFolder]),
            (KitFolder, [KitFolder]),
            ("Ben Eater's Builds", [BenEaterFolder, EightBitFolder]),
            ("6502 & Processors", [ComputerFolder, Processor]),
            (NeuronFolder, [NeuronFolder]),
        ]);

    /// <summary>
    /// The lesson to go on with after <paramref name="last"/>: that one until it is done, then the first one not done
    /// after it, and otherwise the first one missed anywhere. Null when every lesson is done.
    /// </summary>
    public static Example? NextLesson(Example? last, Func<Example, bool> isDone)
    {
        var lessons = All.Where(e => e.IsLesson).ToList();
        int start = last is null ? 0 : Math.Max(0, lessons.IndexOf(last));
        return lessons.Skip(start).Concat(lessons.Take(start)).FirstOrDefault(l => !isDone(l));
    }

    private static IReadOnlyList<Shelf> MakeShelves(params (string Title, string[] Places)[] plan)
    {
        var places = All.GroupBy(e => e.Folder ?? e.Category).ToDictionary(g => g.Key, g => g.ToList());
        var shelves = new List<Shelf>();
        foreach (var (title, names) in plan)
        {
            var parts = names.Where(places.ContainsKey).Select(n => new ShelfPart(names.Length > 1 ? n : null, places[n])).ToList();
            foreach (var name in names) places.Remove(name);
            if (parts.Count > 0) shelves.Add(new Shelf(title, parts[0].Examples[0].IsLesson, parts));
        }
        shelves.AddRange(places.Select(p => new Shelf(p.Key, p.Value[0].IsLesson, [new ShelfPart(null, p.Value)])));
        return shelves;
    }
}
