using System.Windows;
using System.Windows.Controls;

namespace ModManager.App.Views;

/// <summary>
/// Lays out a list pane and a details pane side by side at fixed widths, centred.
/// Children marked Span stack above both panes at their combined width; the first two other children are the left and right panes.
/// Inside a ScrollViewer the panes fill its height but never get shorter than MinPaneHeight; the viewer scrolls the rest.
/// </summary>
public sealed class TwoPanes : Panel
{
    public TwoPanes()
    {
        Loaded += (_, _) =>
        {
            if (Parent is ScrollViewer scroller)
                scroller.SizeChanged += (_, _) => InvalidateMeasure();
        };
    }

    public static readonly DependencyProperty SpanProperty = DependencyProperty.RegisterAttached(
        "Span", typeof(bool), typeof(TwoPanes),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    public static bool GetSpan(UIElement element) => (bool)element.GetValue(SpanProperty);
    public static void SetSpan(UIElement element, bool value) => element.SetValue(SpanProperty, value);

    public double WideLeft { get; set; } = 600;
    public double WideRight { get; set; } = 600;
    public double NarrowLeft { get; set; } = 420;
    public double NarrowRight { get; set; } = 340;
    public double Gap { get; set; } = 16;
    public double MinPaneHeight { get; set; }

    private double _left, _right;

    private void ChooseWidths(double available)
    {
        if (available >= WideLeft + Gap + WideRight)
        {
            (_left, _right) = (WideLeft, WideRight);
            return;
        }
        double narrow = NarrowLeft + Gap + NarrowRight;
        double scale = double.IsInfinity(available) || available >= narrow ? 1 : Math.Max(0, available - Gap) / (NarrowLeft + NarrowRight);
        (_left, _right) = (NarrowLeft * scale, NarrowRight * scale);
    }

    private double Total => _left + Gap + _right;

    private (List<UIElement> Spans, UIElement? Left, UIElement? Right) Split()
    {
        var spans = new List<UIElement>();
        var panes = new List<UIElement>();
        foreach (UIElement child in InternalChildren)
            (GetSpan(child) ? spans : panes).Add(child);
        return (spans, panes.ElementAtOrDefault(0), panes.ElementAtOrDefault(1));
    }

    protected override Size MeasureOverride(Size available)
    {
        ChooseWidths(available.Width);
        var (spans, left, right) = Split();
        double top = 0;
        foreach (var span in spans)
        {
            span.Measure(new Size(Total, double.PositiveInfinity));
            top += span.DesiredSize.Height;
        }
        double height = available.Height;
        if (double.IsInfinity(height) && Parent is ScrollViewer scroller)
            height = scroller.ViewportHeight > 0 ? scroller.ViewportHeight : scroller.ActualHeight;
        if (double.IsInfinity(height))
        {
            left?.Measure(new Size(_left, height));
            right?.Measure(new Size(_right, height));
            return new Size(Total, top + Math.Max(left?.DesiredSize.Height ?? 0, right?.DesiredSize.Height ?? 0));
        }
        double rest = Math.Max(MinPaneHeight, height - top);
        left?.Measure(new Size(_left, rest));
        right?.Measure(new Size(_right, rest));
        return new Size(Total, top + rest);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (spans, left, right) = Split();
        double x = Math.Max(0, (final.Width - Total) / 2);
        double top = 0;
        foreach (var span in spans)
        {
            span.Arrange(new Rect(x, top, Total, span.DesiredSize.Height));
            top += span.DesiredSize.Height;
        }
        double rest = Math.Max(MinPaneHeight, final.Height - top);
        left?.Arrange(new Rect(x, top, _left, rest));
        right?.Arrange(new Rect(x + _left + Gap, top, _right, rest));
        return final;
    }
}
