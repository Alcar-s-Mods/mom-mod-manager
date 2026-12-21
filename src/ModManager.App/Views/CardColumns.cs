using System.Windows;
using System.Windows.Controls;

namespace ModManager.App.Views;

/// <summary>
/// Stacks cards in one column, or in two columns side by side when there is room for both.
/// Each child's Column (0 or 1) picks its side in two-column mode; one-column mode keeps the declared order.
/// </summary>
public sealed class CardColumns : Panel
{
    public static readonly DependencyProperty ColumnWidthProperty = DependencyProperty.Register(
        nameof(ColumnWidth), typeof(double), typeof(CardColumns),
        new FrameworkPropertyMetadata(600.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(
        nameof(Gap), typeof(double), typeof(CardColumns),
        new FrameworkPropertyMetadata(16.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty ColumnProperty = DependencyProperty.RegisterAttached(
        "Column", typeof(int), typeof(CardColumns),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    public double ColumnWidth
    {
        get => (double)GetValue(ColumnWidthProperty);
        set => SetValue(ColumnWidthProperty, value);
    }

    public double Gap
    {
        get => (double)GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    public static int GetColumn(UIElement element) => (int)element.GetValue(ColumnProperty);
    public static void SetColumn(UIElement element, int value) => element.SetValue(ColumnProperty, value);

    private bool _twoColumns;
    private double _width;

    protected override Size MeasureOverride(Size available)
    {
        _twoColumns = available.Width >= 2 * ColumnWidth + Gap;
        _width = _twoColumns ? ColumnWidth : Math.Min(ColumnWidth, available.Width);
        var heights = new double[2];
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(_width, double.PositiveInfinity));
            heights[Side(child)] += child.DesiredSize.Height;
        }
        double width = _twoColumns ? 2 * ColumnWidth + Gap : _width;
        return new Size(width, Math.Max(heights[0], heights[1]));
    }

    protected override Size ArrangeOverride(Size final)
    {
        var tops = new double[2];
        foreach (UIElement child in InternalChildren)
        {
            int side = Side(child);
            double height = child.DesiredSize.Height;
            child.Arrange(new Rect(side * (ColumnWidth + Gap), tops[side], _width, height));
            tops[side] += height;
        }
        return final;
    }

    private int Side(UIElement child) => _twoColumns && GetColumn(child) == 1 ? 1 : 0;
}
