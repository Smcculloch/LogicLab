using LogicLab.Core.Examples;

namespace LogicLab.Core.Tests;

/// <summary>
/// The decoders of the 6502 made of gates. They are worked out from its table of instructions with <see cref="LogicMinimizer"/>,
/// which takes a while, so the answer is kept in the source. After changing the table, run these tests with LOGICLAB_DECODERS
/// set to the path of Decoders6502.cs to write it again.
/// </summary>
public class Microcode6502Tests
{
    private static readonly Line[] OperationLines = [.. Enumerable.Range(0, 256).SelectMany(Microcode6502.Operation).Distinct().Order()];
    private static readonly Line[] StepLines = [.. Enumerable.Range(0, 256).SelectMany(o => Microcode6502.Cycles(o).SelectMany(c => c)).Distinct().Order()];

    /// <summary>What each line of the operation decoder should be for each opcode; null where it does not matter.</summary>
    private static bool?[][] OperationTables()
    {
        var tables = OperationLines.Select(_ => new bool?[256]).ToArray();
        for (int op = 0; op < 256; op++)
        {
            var steps = Microcode6502.Cycles(op);
            var on = Microcode6502.Operation(op);
            for (int i = 0; i < steps.Count; i++)
            {
                if (!steps[i].Contains(Line.Do)) continue;
                var free = Microcode6502.Free(op)[i];
                for (int l = 0; l < OperationLines.Length; l++)
                    if (!free.Contains(OperationLines[l])) tables[l][op] = on.Contains(OperationLines[l]);
            }
        }
        return tables;
    }

    /// <summary>The same for the step decoder; the number of the step comes above the eight bits of the opcode.</summary>
    private static bool?[][] StepTables()
    {
        var tables = StepLines.Select(_ => new bool?[256 * Microcode6502.Steps]).ToArray();
        for (int op = 0; op < 256; op++)
        {
            var steps = Microcode6502.Cycles(op);
            var free = Microcode6502.Free(op);
            var operation = Microcode6502.Operation(op);
            for (int l = 0; l < StepLines.Length; l++)
            {
                var line = StepLines[l];
                // Step 0 is the fetch, where only the ALU may do as it likes.
                tables[l][op] = line is >= Line.PA and <= Line.Dec ? null : false;
                for (int i = 0; i < steps.Count; i++)
                    if (!free[i].Contains(line) && !(steps[i].Contains(Line.Do) && operation.Contains(line))) // the operation has it on already
                        tables[l][op | (i + 1) << 8] = steps[i].Contains(line);
            }
        }
        return tables;
    }

    [Fact]
    public async Task TheDecodersDoWhatTheTableSays()
    {
        if (Environment.GetEnvironmentVariable("LOGICLAB_DECODERS") is { Length: > 0 } path)
        {
            var operation = Task.Run(() => LogicMinimizer.Minimize(8, OperationTables()));
            var steps = Task.Run(() => LogicMinimizer.Minimize(11, StepTables()));
            await File.WriteAllTextAsync(path, $$""""
                namespace LogicLab.Core.Examples;

                /// <summary>
                /// The ANDs in the decoders of the 6502 made of gates, worked out from <see cref="Microcode6502"/> by the tests: do not edit
                /// (see Microcode6502Tests). Each line has the bits of the instruction, bit 7 first, for the steps with the number of the step
                /// before them, and the lines it switches on. A dash is a bit that does not matter.
                /// </summary>
                internal static class Decoders6502
                {
                    public const string Operation = """
                {{Write(OperationLines, await operation, 8)}}
                        """;

                    public const string Steps = """
                {{Write(StepLines, await steps, 11)}}
                        """;
                }

                """".ReplaceLineEndings("\r\n"));
            return;
        }
        Check(OperationLines, OperationTables(), Decoders6502.Operation, 8);
        Check(StepLines, StepTables(), Decoders6502.Steps, 11);
    }

    private static string Write(Line[] lines, IReadOnlyList<Term>[] terms, int inputs) =>
        string.Join('\n', lines.SelectMany((line, i) => terms[i].Select(t => (Term: t, Line: line))).GroupBy(x => x.Term)
            .Select(g => $"        {Pattern(g.Key, inputs)} {string.Join(' ', g.Select(x => x.Line))}").Order(StringComparer.Ordinal));

    private static string Pattern(Term term, int inputs) =>
        string.Concat(Enumerable.Range(0, inputs).Reverse().Select(i => (term.Mask >> i & 1) == 0 ? '-' : (term.Value >> i & 1) != 0 ? '1' : '0'));

    private static void Check(Line[] lines, bool?[][] tables, string decoder, int inputs)
    {
        var terms = decoder.Split('\n', StringSplitOptions.TrimEntries).Select(row => row.Split(' ')).ToList();
        for (int row = 0; row < 1 << inputs; row++)
        {
            string bits = Convert.ToString(row, 2).PadLeft(inputs, '0');
            var on = terms.Where(t => t[0].Zip(bits).All(p => p.First == '-' || p.First == p.Second)).SelectMany(t => t[1..]).ToHashSet();
            for (int l = 0; l < lines.Length; l++)
                if (tables[l][row] is { } wanted && wanted != on.Contains(lines[l].ToString()))
                    Assert.Fail($"{lines[l]} should be {(wanted ? "on" : "off")} for {bits}. Has the table changed? See the summary of this class.");
        }
    }
}
