using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using LogicLab.App.Rendering;
using LogicLab.Core.Electronics.Computer;
using LogicLab.Core.Electronics.Programming;

namespace LogicLab.App.Controls;

/// <summary>
/// Read-only, syntax-coloured view of a chip program with line numbers. The line the chip is executing is
/// highlighted, and lines with compile errors are marked, like a debugger's source view.
/// </summary>
public sealed class ProgramListing : Control
{
    private const double FontSize = 11.5;
    private const double LineHeight = 16;
    private const double Gutter = 34;

    private string[] lines = [];
    private List<(int Column, string Text, IBrush Brush)>[] spans = [];
    private HashSet<int> errorLines = [];
    private double contentWidth;
    private int currentLine;

    /// <summary>True for 6502 assembly (comments after ';'), false for ChipBASIC. Set before <see cref="Source"/>.</summary>
    public bool IsAssembly { get; init; }

    /// <summary>The source text shown.</summary>
    public string Source
    {
        set
        {
            lines = value.Replace("\r\n", "\n").Replace("\t", "    ").Split('\n');
            spans = lines.Select(line => Colourize(line, IsAssembly)).ToArray();
            contentWidth = Gutter + 18 + lines.Max(l => l.Length) * CharWidth;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public IEnumerable<int> ErrorLines
    {
        set
        {
            errorLines = [..value];
            InvalidateVisual();
        }
    }

    /// <summary>The executing line (1-based); 0 for none.</summary>
    public int CurrentLine
    {
        get => currentLine;
        set
        {
            if (currentLine == value) return;
            currentLine = value;
            InvalidateVisual();
            if (value > 0) this.BringIntoView(new Rect(0, Math.Max(0, (value - 3) * LineHeight), 1, LineHeight * 6));
        }
    }

    protected override Size MeasureOverride(Size availableSize) => new(contentWidth, lines.Length * LineHeight + 8);

    public override void Render(DrawingContext ctx)
    {
        ctx.FillRectangle(Paint.CodeBackground, new Rect(Bounds.Size));
        for (int i = 0; i < lines.Length; i++)
        {
            int number = i + 1;
            double top = 4 + i * LineHeight;
            var row = new Rect(0, top, Math.Max(Bounds.Width, contentWidth), LineHeight);
            if (errorLines.Contains(number)) ctx.FillRectangle(Paint.CodeErrorLine, row);
            if (number == currentLine)
            {
                ctx.FillRectangle(Paint.CodeCurrentLine, row);
                TextCache.Draw(ctx, "▶", new Point(5, row.Center.Y), 8, Paint.HighBrush, TextAlign.Left);
            }
            TextCache.Draw(ctx, number.ToString(), new Point(Gutter - 6, row.Center.Y), FontSize - 1,
                number == currentLine ? Paint.HighBrush : Paint.CodeGutter, TextAlign.Right, mono: true);

            foreach (var (column, text, brush) in spans[i])
                TextCache.Draw(ctx, text, new Point(Gutter + 6 + column * CharWidth, row.Center.Y), FontSize, brush, TextAlign.Left, mono: true);
        }
    }

    private static double CharWidth => TextCache.Get("0", FontSize, Paint.TextBrush, mono: true).WidthIncludingTrailingWhitespace;

    /// <summary>Splits a line into coloured runs (by column): keywords, pin and port names, numbers and comments.</summary>
    private static List<(int, string, IBrush)> Colourize(string line, bool assembly)
    {
        var result = new List<(int, string, IBrush)>();
        int i = 0;
        int plainStart = 0;
        var plain = new System.Text.StringBuilder();
        void Add(int column, string text, IBrush brush)
        {
            // Draw runs without their leading spaces; the column keeps them aligned.
            int trimmed = text.Length - text.TrimStart().Length;
            if (text.Trim().Length > 0) result.Add((column + trimmed, text.TrimStart(), brush));
        }
        void Flush()
        {
            if (plain.Length > 0) Add(plainStart, plain.ToString(), Paint.TextBrush);
            plain.Clear();
        }
        void Plain(int at, string text)
        {
            if (plain.Length == 0) plainStart = at;
            plain.Append(text);
        }
        while (i < line.Length)
        {
            char c = line[i];
            bool comment = assembly ? c == ';' : c == '\'' || (c == '/' && i + 1 < line.Length && line[i + 1] == '/')
                || (IsWordAt(line, i, "rem") && (i + 3 == line.Length || !char.IsLetterOrDigit(line[i + 3])) && line[..i].Trim().Length == 0);
            if (assembly && c is '"' or '\'')
            {
                // A string or character: up to the matching quote.
                int end = line.IndexOf(c, i + 1);
                end = end < 0 ? line.Length : end + 1;
                Flush();
                Add(i, line[i..end], Paint.CodeNumber);
                i = end;
                continue;
            }
            if (comment)
            {
                Flush();
                Add(i, line[i..], Paint.CodeComment);
                return result;
            }
            if (char.IsLetter(c) || c == '_' || assembly && c == '.')
            {
                int start = i;
                i++;
                while (i < line.Length && (char.IsLetterOrDigit(line[i]) || line[i] == '_')) i++;
                string word = line[start..i];
                string lower = word.ToLowerInvariant();
                IBrush? brush = assembly
                    ? AssembledProgram.Mnemonics.Contains(lower) || AssembledProgram.Directives.Contains(lower) ? Paint.CodeKeyword : null
                    : ChipProgram.Keywords.Contains(lower) ? Paint.CodeKeyword
                    : ChipIo.PinIndex(word) >= 0 || ChipIo.PortIndex(word) >= 0 ? Paint.CodePin
                    : null;
                if (brush is null)
                {
                    Plain(start, word);
                }
                else
                {
                    Flush();
                    Add(start, word, brush);
                }
                continue;
            }
            if (char.IsDigit(c) || assembly && c is '$' or '%' && i + 1 < line.Length && char.IsAsciiHexDigit(line[i + 1]))
            {
                int start = i;
                i++;
                while (i < line.Length && char.IsLetterOrDigit(line[i])) i++;
                Flush();
                Add(start, line[start..i], Paint.CodeNumber);
                continue;
            }
            Plain(i, c.ToString());
            i++;
        }
        Flush();
        return result;
    }

    private static bool IsWordAt(string line, int i, string word) =>
        string.Compare(line, i, word, 0, word.Length, StringComparison.OrdinalIgnoreCase) == 0
        && (i == 0 || !char.IsLetterOrDigit(line[i - 1]));
}
