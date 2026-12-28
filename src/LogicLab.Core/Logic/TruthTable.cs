using System.Text;

namespace LogicLab.Core.Logic;

/// <summary>
/// What every output is for every combination of inputs. Rows count up in binary with the first input as the highest bit, as tables
/// are written on paper. An output may be null: it does not matter.
/// </summary>
public sealed class TruthTable
{
    private readonly bool?[,] cells;

    public TruthTable(IReadOnlyList<string> inputs, IReadOnlyList<string> outputs)
    {
        Inputs = inputs;
        Outputs = outputs;
        cells = new bool?[1 << inputs.Count, outputs.Count];
        for (int row = 0; row < RowCount; row++)
            for (int output = 0; output < outputs.Count; output++) cells[row, output] = false;
    }

    public IReadOnlyList<string> Inputs { get; }
    public IReadOnlyList<string> Outputs { get; }
    public int RowCount => cells.GetLength(0);

    public bool? this[int row, int output]
    {
        get => cells[row, output];
        set => cells[row, output] = value;
    }

    /// <summary>The level of an input in a row.</summary>
    public bool Input(int row, int input) => (row >> (Inputs.Count - 1 - input) & 1) != 0;

    /// <summary>The row for these levels of the inputs.</summary>
    public static int RowOf(IEnumerable<bool> levels) => levels.Aggregate(0, (row, level) => row << 1 | (level ? 1 : 0));

    /// <summary>The table with other inputs and outputs. What the ones of the same name did stays: a new input makes no difference yet.</summary>
    public TruthTable With(IReadOnlyList<string> inputs, IReadOnlyList<string> outputs)
    {
        var table = new TruthTable(inputs, outputs);
        int[] inputAt = [.. Inputs.Select(name => IndexOf(inputs, name))], outputAt = [.. outputs.Select(name => IndexOf(Outputs, name))];
        for (int row = 0; row < table.RowCount; row++)
        {
            int from = RowOf(inputAt.Select(i => i >= 0 && table.Input(row, i)));
            for (int output = 0; output < outputs.Count; output++)
                table[row, output] = outputAt[output] < 0 ? false : cells[from, outputAt[output]];
        }
        return table;

        static int IndexOf(IReadOnlyList<string> names, string name)
        {
            for (int i = 0; i < names.Count; i++)
                if (names[i] == name) return i;
            return -1;
        }
    }

    /// <summary>The table as text with tabs, which spreadsheets take.</summary>
    public string ToText()
    {
        var text = new StringBuilder();
        text.AppendJoin('\t', Inputs.Concat(Outputs)).Append('\n');
        for (int row = 0; row < RowCount; row++)
        {
            int at = row;
            text.AppendJoin('\t', Inputs.Select((_, i) => Input(at, i) ? "1" : "0")
                .Concat(Outputs.Select((_, o) => cells[at, o] is { } level ? level ? "1" : "0" : "X"))).Append('\n');
        }
        return text.ToString();
    }
}
