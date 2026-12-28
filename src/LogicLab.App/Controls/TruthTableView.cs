using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using LogicLab.App.Rendering;
using LogicLab.Core.Logic;

namespace LogicLab.App.Controls;

/// <summary>Draws a truth table: inputs on the left, outputs on the right, a row for each combination. The names have a view of their own above it.</summary>
public sealed class TruthTableView : Control
{
    private const double RowHeight = 24, FontSize = 13, MinColumn = 38, Gap = 16, Margins = 10;

    private TruthTable? table;
    private int? currentRow;
    private int hoverRow = -1;
    private double[] lefts = [];

    /// <summary>Draws only the names of the columns, to stay in sight above the rows.</summary>
    public bool IsHeader { get; init; }

    /// <summary>What a click does: null for nothing, which also leaves the pointer as it is.</summary>
    public Action<int, int?>? Clicked { get; set; }

    /// <summary>Whether a click is for one output rather than a whole row.</summary>
    public bool PicksCells { get; init; }

    public TruthTable? Table
    {
        get => table;
        set
        {
            table = value;
            lefts = value is null ? [] : Columns(value);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>The row the circuit is in now.</summary>
    public int? CurrentRow
    {
        get => currentRow;
        set
        {
            if (currentRow == value) return;
            currentRow = value;
            InvalidateVisual();
        }
    }

    /// <summary>Where each column begins, and the last one ends.</summary>
    private static double[] Columns(TruthTable table)
    {
        var lefts = new List<double> { Margins };
        for (int i = 0; i < table.Inputs.Count + table.Outputs.Count; i++)
        {
            string name = i < table.Inputs.Count ? table.Inputs[i] : table.Outputs[i - table.Inputs.Count];
            double width = Math.Max(MinColumn, TextCache.Get(name, FontSize, Paint.TextBrush, FontWeight.SemiBold).Width + 16);
            double left = lefts[^1] + width;
            if (i == table.Inputs.Count - 1) left += Gap;
            lefts.Add(left);
        }
        return [.. lefts];
    }

    /// <summary>The middle of a column. The gap belongs to the last input.</summary>
    private double Middle(int column) => (lefts[column] + lefts[column + 1] - (column == table!.Inputs.Count - 1 ? Gap : 0)) / 2;

    /// <summary>Where a cell is, for tests.</summary>
    internal Point CellCenter(int row, int output) => new(Middle(table!.Inputs.Count + output), (row + 0.5) * RowHeight);

    protected override Size MeasureOverride(Size availableSize) =>
        table is null ? default : new(lefts[^1] + Margins, IsHeader ? RowHeight + 6 : table.RowCount * RowHeight + 4);

    public override void Render(DrawingContext ctx)
    {
        if (table is null) return;
        ctx.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size)); // so that the pointer is felt everywhere
        double line = lefts[table.Inputs.Count] - Gap / 2, width = Math.Max(Bounds.Width, lefts[^1] + Margins);
        if (IsHeader)
        {
            for (int i = 0; i < lefts.Length - 1; i++)
            {
                bool isInput = i < table.Inputs.Count;
                TextCache.Draw(ctx, isInput ? table.Inputs[i] : table.Outputs[i - table.Inputs.Count], new Point(Middle(i), RowHeight / 2), FontSize,
                    isInput ? Paint.TextBrush : Paint.AccentBrush, weight: FontWeight.SemiBold);
            }
            ctx.DrawLine(Paint.ThinOutlinePen, new Point(0, RowHeight + 3), new Point(width, RowHeight + 3));
        }
        else
        {
            var scroll = this.FindAncestorScroll();
            double top = scroll?.Offset.Y ?? 0, bottom = top + (scroll?.Viewport.Height ?? Bounds.Height);
            for (int row = Math.Max(0, (int)(top / RowHeight) - 1); row < table.RowCount && row * RowHeight < bottom + RowHeight; row++)
            {
                double y = (row + 0.5) * RowHeight;
                var band = new Rect(0, row * RowHeight, width, RowHeight);
                if (row == currentRow) ctx.FillRectangle(Paint.CodeCurrentLine, band);
                else if (row == hoverRow && Clicked is not null) ctx.FillRectangle(Paint.RubberBandFill, band);
                for (int i = 0; i < table.Inputs.Count; i++) Level(table.Input(row, i), i, false);
                for (int o = 0; o < table.Outputs.Count; o++) Level(table[row, o], table.Inputs.Count + o, true);
                // A thin line every four rows helps the eye across.
                if (row % 4 == 3 && row < table.RowCount - 1) ctx.DrawLine(Faint, new Point(0, band.Bottom), new Point(width, band.Bottom));

                void Level(bool? level, int column, bool isOutput) =>
                    TextCache.Draw(ctx, level is null ? "X" : level.Value ? "1" : "0", new Point(Middle(column), y), FontSize,
                        level is null ? Paint.AccentBrush : level.Value ? Paint.HighBrush : Paint.TextDimBrush, weight: isOutput ? FontWeight.SemiBold : FontWeight.Normal, mono: true);
            }
        }
        ctx.DrawLine(Paint.ThinOutlinePen, new Point(line, 0), new Point(line, Bounds.Height));
    }

    private static readonly Pen Faint = new(new SolidColorBrush(Paint.GridMajor), 1);

    private ScrollViewer? FindAncestorScroll()
    {
        for (var parent = Parent; parent is not null; parent = parent.Parent)
            if (parent is ScrollViewer scroll) return scroll;
        return null;
    }

    private (int Row, int? Output)? At(Point p)
    {
        if (IsHeader || table is null || Clicked is null) return null;
        int row = (int)Math.Floor(p.Y / RowHeight);
        if (row < 0 || row >= table.RowCount) return null;
        if (!PicksCells) return (row, null);
        for (int o = 0; o < table.Outputs.Count; o++)
            if (p.X >= lefts[table.Inputs.Count + o] && p.X < lefts[table.Inputs.Count + o + 1]) return (row, o);
        return null;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var at = At(e.GetPosition(this));
        Cursor = at is null ? Cursor.Default : new Cursor(StandardCursorType.Hand);
        Hover(at?.Row ?? -1);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        Hover(-1);
    }

    private void Hover(int row)
    {
        if (row == hoverRow) return;
        hoverRow = row;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || At(e.GetPosition(this)) is not { } at) return;
        Clicked!(at.Row, at.Output);
        e.Handled = true;
    }
}
