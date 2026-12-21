using System.Windows;
using System.Windows.Controls;

namespace ModManager.App.Views;

/// <summary>
/// Lays out a card's text (first child) and its buttons (second child): buttons to the right of the text when the card is
/// at least MinSideWidth wide, otherwise under it.
/// </summary>
public sealed class SideActions : Panel
{
    public static readonly DependencyProperty MinSideWidthProperty = DependencyProperty.Register(
        nameof(MinSideWidth), typeof(double), typeof(SideActions),
        new FrameworkPropertyMetadata(800.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double MinSideWidth
    {
        get => (double)GetValue(MinSideWidthProperty);
        set => SetValue(MinSideWidthProperty, value);
    }

    private const double SideGap = 16, BelowGap = 12;
    private bool _side;

    private UIElement? Text => InternalChildren.Count > 0 ? InternalChildren[0] : null;
    private UIElement? Actions => InternalChildren.Count > 1 ? InternalChildren[1] : null;

    protected override Size MeasureOverride(Size available)
    {
        if (Text is not { } text || Actions is not { } actions) return new Size();
        _side = available.Width >= MinSideWidth;
        actions.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        if (_side)
        {
            text.Measure(new Size(Math.Max(0, available.Width - actions.DesiredSize.Width - SideGap), double.PositiveInfinity));
            return new Size(available.Width, Math.Max(text.DesiredSize.Height, actions.DesiredSize.Height));
        }
        text.Measure(new Size(available.Width, double.PositiveInfinity));
        return new Size(available.Width, text.DesiredSize.Height + BelowGap + actions.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        if (Text is not { } text || Actions is not { } actions) return final;
        Size a = actions.DesiredSize;
        if (_side)
        {
            text.Arrange(new Rect(0, 0, Math.Max(0, final.Width - a.Width - SideGap), final.Height));
            actions.Arrange(new Rect(final.Width - a.Width, (final.Height - a.Height) / 2, a.Width, a.Height));
        }
        else
        {
            text.Arrange(new Rect(0, 0, final.Width, text.DesiredSize.Height));
            actions.Arrange(new Rect(0, text.DesiredSize.Height + BelowGap, a.Width, a.Height));
        }
        return final;
    }
}
