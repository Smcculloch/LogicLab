using System.Text;
using LogicLab.Core.Components;
using LogicLab.Core.Electronics;
using LogicLab.Core.Model;

namespace LogicLab.Core.Examples;

// ---- Tutorials ----------------------------------------------------------------------------------
//
// Five courses for someone new to all this, each building on the ones before: transistors, logic gates, breadboard electronics,
// building blocks and a computer. Every lesson is a working circuit with short notes beside the parts they explain, and ends in an exercise: a circuit with something missing. The answer
// is there too, in print small enough that it has to be looked for. The tests do what the answers say.

/// <summary>A lesson's notes as plain paragraphs: what it is about, its steps (indented lines are code) and the answer to its exercise.</summary>
public sealed record LessonNotes(string Goal, IReadOnlyList<string> Steps, string Answer);

public static partial class ExampleCircuits
{
    public const string Tutorials = "Tutorials";
    public const string TransistorCourse = "How a Transistor Works";
    public const string GateCourse = "Logic Gates";
    public const string BreadboardCourse = "Breadboard";
    public const string BlockCourse = "Building Blocks on a Breadboard";
    public const string ComputerCourse = "Build a 6502 Computer";

    /// <param name="Check">Tries the exercise out, and returns what to say when it is solved.</param>
    private sealed record Lesson(string Title, string Description, Func<Circuit> Build, Func<Attempt, string> Check);

    private sealed record Course(string Folder, string Prefix, Lesson[] Lessons)
    {
        /// <summary>The lessons as examples: "Breadboard Tutorial: 2. Lighting an LED", in the course's folder.</summary>
        public IEnumerable<Example> Examples =>
            Lessons.Select((l, i) => new Example($"{Prefix}: {i + 1}. {l.Title}", Tutorials, l.Description, l.Build, Folder) { Check = l.Check });
    }

    /// <summary>The courses in the order to take them. The Library shows them in this order too.</summary>
    private static Course[] Courses =>
    [
        new(TransistorCourse, "Transistor Tutorial", TransistorLessons),
        new(GateCourse, "Gates Tutorial", GateLessons),
        new(BreadboardCourse, "Breadboard Tutorial", BreadboardLessons),
        new(BlockCourse, "Blocks Tutorial", BlockLessons),
        new(ComputerCourse, "6502 Tutorial", ComputerLessons),
    ];

    // ---- Notes as text --------------------------------------------------------------------------

    private const string Next = "NEXT: ", AnswerMark = "Answer (try it first, then zoom in): ", PointerMark = " ▼";

    /// <summary>What a lesson says, for showing beside the circuit: without its title, the pointers to parts and where to go next.</summary>
    public static LessonNotes NotesOf(Example lesson)
    {
        var notes = lesson.Build().Components.OfType<Note>().Select(n => Unwrap(n.Text)).ToList();
        string answer = notes.Single(n => n.StartsWith(AnswerMark, StringComparison.Ordinal))[AnswerMark.Length..];
        var steps = notes.Skip(1).Where(n => !n.StartsWith(AnswerMark, StringComparison.Ordinal) && !n.StartsWith(Next, StringComparison.Ordinal)
            && !n.EndsWith(PointerMark, StringComparison.Ordinal)).ToList();
        return new LessonNotes(steps[0], steps[1..], char.ToUpperInvariant(answer[0]) + answer[1..]);
    }

    private static string Unwrap(string text) => text.Replace(" \n", " ");

    /// <summary>
    /// Breaks each paragraph into lines of at most <paramref name="width"/> characters. As in e-mail, a line that ends in a
    /// space goes on in the next one, so that the paragraph can be put together again. An indented one, which is code, stays as it is.
    /// </summary>
    private static string Wrap(string text, int width)
    {
        var result = new StringBuilder();
        foreach (var paragraph in text.Split('\n'))
        {
            if (result.Length > 0) result.Append('\n');
            if (paragraph.StartsWith(' '))
            {
                result.Append(paragraph);
                continue;
            }
            int column = 0;
            foreach (var word in paragraph.Split(' '))
            {
                if (column > 0 && column + 1 + word.Length > width)
                {
                    result.Append(" \n");
                    column = 0;
                }
                else if (column > 0)
                {
                    result.Append(' ');
                    column++;
                }
                result.Append(word);
                column += word.Length;
            }
        }
        return result.ToString();
    }

    /// <summary>Lays out a lesson's notes: a heading, steps with room for a circuit beside them, and the answer.</summary>
    private sealed class Page(Builder b, Lesson[] course, int number)
    {
        private const int TextSize = 12;
        private const int StepWidth = 46;

        /// <summary>Where circuits go, right of the steps.</summary>
        public const double CircuitX = 390;

        /// <summary>The left edge of the columns and of the answer: 0, or right of the boards.</summary>
        public double X { get; set; }

        /// <summary>The top of the next row.</summary>
        public double Y { get; set; }

        public Note Text(double x, double y, int width, string text, int size = TextSize) => b.Note(x, y, Wrap(text, width), size);

        /// <summary>The lesson's name and what it is about, ending at <paramref name="bottom"/> if given, else starting at 0.</summary>
        public void Heading(string goal, double? bottom = null)
        {
            var title = b.Note(0, 0, $"Lesson {number}: {course[number - 1].Title}", 20);
            var about = Text(0, title.Height + 6, 100, goal);
            double height = about.Y + about.Height;
            if (bottom is { } end)
            {
                title.Y += end - height;
                about.Y += end - height;
            }
            Y = height + 20;
        }

        /// <summary>A step on the left, with a circuit up to <paramref name="height"/> tall beside it. Returns the circuit's top.</summary>
        public double Step(string text, double height)
        {
            var note = Text(0, Y, StepWidth, text);
            double top = Y + 20;    // room for the labels above the parts
            Y += Math.Max(note.Height, height + 20) + 20;
            return top;
        }

        /// <summary>Notes in columns, starting at <see cref="X"/> and <see cref="Y"/>.</summary>
        public void Columns(params string[][] columns)
        {
            double bottom = Y;
            for (int i = 0; i < columns.Length; i++)
            {
                double y = Y;
                foreach (var text in columns[i])
                {
                    var note = Text(X + i * 360, y, StepWidth, text);
                    y += note.Height + 14;
                }
                bottom = Math.Max(bottom, y);
            }
            Y = bottom;
        }

        /// <summary>The answer, in small print, and where to go next.</summary>
        public void Answer(string text)
        {
            var next = Text(X, Y, 100, number < course.Length
                ? $"{Next}lesson {number + 1} in the Library, on the left: {course[number].Title}."
                : NextCourse is { } following
                    ? $"{Next}the course \"{following}\", in the Library on the left. That was the last lesson of this one. Well done!"
                    : "That was the last lesson of the last course. Well done! The other examples are yours to explore and change.");
            Text(X, next.Y + next.Height + 10, 150, AnswerMark + text, 8);
        }

        /// <summary>The course after this one, or null after the last.</summary>
        private string? NextCourse => Courses.SkipWhile(c => c.Lessons[0].Title != course[0].Title).Skip(1).FirstOrDefault()?.Folder;

        /// <summary>A pointer above the board, saying which note belongs to the parts below it.</summary>
        public void Pointer(Breadboard board, int column, string text)
        {
            var note = b.Note(0, 0, text + PointerMark, 9);
            note.X = Math.Floor((board.Hole($"A{column}")!.WorldPosition.X - note.Width / 2) / 10) * 10;
            note.Y = -40;
        }
    }

    private const double AboveBoard = -50, BelowBoard = 220;
}
