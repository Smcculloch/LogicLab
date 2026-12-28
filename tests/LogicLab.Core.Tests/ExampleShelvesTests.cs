using LogicLab.Core.Examples;

namespace LogicLab.Core.Tests;

/// <summary>How the Library sorts the examples, and which lesson it offers next.</summary>
public class ExampleShelvesTests
{
    private static Example Lesson(string start) => ExampleCircuits.All.Single(e => e.Name.StartsWith(start, StringComparison.Ordinal));

    [Fact]
    public void EveryExampleIsOnOneShelf()
    {
        var shelved = ExampleCircuits.Shelves.SelectMany(s => s.Examples).ToList();
        Assert.Equal(ExampleCircuits.All.Count, shelved.Count);
        Assert.Equal(ExampleCircuits.All.ToHashSet(), shelved.ToHashSet());
    }

    [Fact]
    public void CoursesComeFirstWithTheirLessonsInOrder()
    {
        var shelves = ExampleCircuits.Shelves;
        Assert.Equal(["How a Transistor Works", "Logic Gates", "Breadboard", "Building Blocks on a Breadboard", "Build a 6502 Computer"],
             shelves.TakeWhile(s => s.IsCourse).Select(s => s.Title));
        Assert.All(shelves.Skip(5), s => Assert.False(s.IsCourse));
        Assert.All(shelves.Take(5), s => Assert.All(s.Examples.Select((e, i) => (e, i)), x => Assert.StartsWith($"{x.i + 1}. ", x.e.ShortName)));
        // A place that is not in the plan would get a shelf of its own at the end.
        Assert.Equal(["Gates, Adders & Memory", "Using Chips", "Breadboard Electronics", "Gates on a Breadboard", "HT46R47 Kit",
            "Ben Eater's Builds", "6502 & Processors", "Neural Networks"], shelves.Skip(5).Select(s => s.Title));
    }

    [Fact]
    public void OnlyShelvesOfSeveralPartsHaveHeadings()
    {
        Assert.All(ExampleCircuits.Shelves, s => Assert.All(s.Parts, p => Assert.Equal(s.Parts.Count > 1, p.Heading is not null)));
        Assert.Equal(["Ben Eater's First Videos", "Ben Eater's 8-Bit Computer"],
            ExampleCircuits.Shelves.Single(s => s.Title == "Ben Eater's Builds").Parts.Select(p => p.Heading));
    }

    [Fact]
    public void TheNextLessonFollowsTheLast()
    {
        var done = new HashSet<Example>();
        Example? Next(Example? last) => ExampleCircuits.NextLesson(last, done.Contains);

        Assert.Equal(Lesson("Transistor Tutorial: 1."), Next(null));
        var fifth = Lesson("Gates Tutorial: 5.");
        Assert.Equal(fifth, Next(fifth));
        done.Add(fifth);
        done.Add(Lesson("Gates Tutorial: 6."));
        Assert.Equal(Lesson("Gates Tutorial: 7."), Next(fifth));

        // After the last lesson of a course comes the next course.
        var last = Lesson("Transistor Tutorial: 8.");
        done.Add(last);
        Assert.Equal(Lesson("Gates Tutorial: 1."), Next(last));

        last = Lesson("Gates Tutorial: 14.");
        done.Add(last);
        Assert.Equal(Lesson("Breadboard Tutorial: 1."), Next(last));

        last = Lesson("Breadboard Tutorial: 11.");
        done.Add(last);
        Assert.Equal(Lesson("Blocks Tutorial: 1."), Next(last));

        // After the very last, the first one that was missed; and nothing once all are done.
        var end = Lesson("6502 Tutorial: 10.");
        done.Add(end);
        Assert.Equal(Lesson("Transistor Tutorial: 1."), Next(end));
        done.UnionWith(ExampleCircuits.All.Where(e => e.IsLesson));
        Assert.Null(Next(end));
        Assert.Null(Next(null));
    }
}
