using System.Windows;
using System.Windows.Controls;

namespace ModManager.App.Views;

/// <summary>
/// Stacks cards at one fixed width: WideWidth when there is room for it, NarrowWidth (or less, if even that doesn't fit) otherwise.
/// </summary>
public sealed class CardStack : Panel
{
    public static readonly DependencyProperty WideWidthProperty = DependencyProperty.Register(
        nameof(WideWidth), typeof(double), typeof(CardStack),
        new FrameworkPropertyMetadata(1000.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty NarrowWidthProperty = DependencyProperty.Register(
        nameof(NarrowWidth), typeof(double), typeof(CardStack),
        new FrameworkPropertyMetadata(600.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double WideWidth
    {
        get => (double)GetValue(WideWidthProperty);
        set => SetValue(WideWidthProperty, value);
    }

    public double NarrowWidth
    {
        get => (double)GetValue(NarrowWidthProperty);
        set => SetValue(NarrowWidthProperty, value);
    }

    private double _width;

    protected override Size MeasureOverride(Size available)
    {
        _width = available.Width >= WideWidth ? WideWidth : Math.Min(NarrowWidth, available.Width);
        double height = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(_width, double.PositiveInfinity));
            height += child.DesiredSize.Height;
        }
        return new Size(_width, height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double top = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Arrange(new Rect(0, top, _width, child.DesiredSize.Height));
            top += child.DesiredSize.Height;
        }
        return final;
    }
}
