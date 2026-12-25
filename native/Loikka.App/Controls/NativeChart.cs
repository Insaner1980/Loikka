using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Loikka_App.Pages;

namespace Loikka_App.Controls;

public sealed record ChartPoint(string Label, double Value, string Description, string Flags = "");
public sealed partial class NativeChart : UserControl
{
    private readonly Canvas canvas = new()
    {
        Height = 260,
        MinWidth = 200
    };
    private readonly IReadOnlyList<ChartPoint> points;
    private readonly bool lowerIsBetter;
    private readonly bool bars;
    private readonly bool compact;
    private readonly double? reference;
    private readonly string unit;
    private double? goal;
    private double[] limits = [];
    public void Goal(double? value) { goal = value; Draw(); }
    public void Limits(double[] values) { limits = values; Draw(); }

    public NativeChart(IReadOnlyList<ChartPoint> values, bool lower, bool bar = false, double? personalBest = null, string unit = "", bool compact = false)
    {
        this.unit = unit;
        this.compact = compact;
        points = values;
        lowerIsBetter = lower;
        bars = bar;
        reference = personalBest;
        var panel = new StackPanel
        {
            Spacing = 8
        };
        panel.Children.Add(canvas);
        if (compact)
        {
            canvas.Height = 125;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this, string.Join(", ", values.Select(v => v.Description)));
        }
        else
        {
            var details = new ListView
            {
                ItemsSource = values.Select(p => p.Description).ToList(),
                MaxHeight = 180,
                SelectionMode = ListViewSelectionMode.Single
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(details, "Kaavion arvot aikajärjestyksessä");
            var valuesPanel = Ui.Expander("Kaavion arvot", details, bar ? "SeasonValues" : "ProgressValues");
            panel.Children.Add(valuesPanel);
        }
        Content = panel;
        canvas.SizeChanged += (_, args) =>
        {
            if (Math.Abs(args.NewSize.Width - args.PreviousSize.Width) > 0.001)
            {
                Draw();
            }
        };
        Loaded += (_, _) => Draw();
        ActualThemeChanged += (_, _) => Draw();
    }

    /// <summary>Vertical scale that holds every point and guide, with a margin of a tenth at both ends.</summary>
    private (double Min, double Max) ValueRange()
    {
        var values = points.Select(p => p.Value).Concat(limits).ToList();
        if (reference.HasValue) values.Add(reference.Value);
        if (goal.HasValue) values.Add(goal.Value);
        double min = values.Min(), max = values.Max(), spread = max - min;
        if (spread == 0) spread = Math.Max(1, Math.Abs(max) * .05);
        return (min - spread * .1, max + spread * .1);
    }

    private void Draw()
    {
        canvas.Children.Clear();
        if (points.Count == 0)
        {
            canvas.Children.Add(Ui.Text("Ei tuloksia valitulla ajanjaksolla."));
            return;
        }

        var (min, max) = ValueRange();
        var ticks = new List<(double Value, TextBlock Text)>();
        for (int tick = 0; !compact && tick < 3; tick++)
        {
            double value = min + (max - min) * tick / 2;
            ticks.Add((value, MeasuredLabel(value.ToString("0.##", Ui.Finnish) + " " + unit)));
        }

        double left = compact ? 4 : ticks.Max(t => t.Text.DesiredSize.Width) + 12;
        double top = compact ? 28 : ticks.Max(t => t.Text.DesiredSize.Height) / 2 + 8;
        double width = Math.Max(1, canvas.ActualWidth - left - 20), height = compact ? 58 : 190;
        double Y(double value) => top + (lowerIsBetter ? (value - min) : (max - value)) / (max - min) * height;
        var brush = Ui.Accent;
        var grid = Ui.Brush("LoikkaDivider");
        foreach (var tick in ticks)
        {
            Canvas.SetTop(tick.Text, Y(tick.Value) - tick.Text.DesiredSize.Height / 2);
            HorizontalLine(left, width, Y(tick.Value), grid);
        }

        if (reference.HasValue)
        {
            HorizontalLine(left, width, Y(reference.Value), Ui.Brush("LoikkaSecondary")).StrokeDashArray = new DoubleCollection { 4, 4 };
        }

        void Guide(double value, string name, Brush color)
        {
            var y = Y(value);
            var line = HorizontalLine(left, width, y, color);
            line.StrokeDashArray = new DoubleCollection { 2, 4 };
            line.StrokeThickness = 1.5;
            var label = Ui.Text(name, 12);
            label.Foreground = color;
            Canvas.SetLeft(label, left + width + 3);
            Canvas.SetTop(label, y - 9);
            canvas.Children.Add(label);
        }
        if (goal.HasValue) Guide(goal.Value, "T", brush);
        for (int i = 0; i < limits.Length; i++)
            Guide(limits[i], "ABC"[i].ToString(), Ui.Brush("LoikkaSecondary"));

        double labelHeight = DrawPoints(left, top, width, height, Y, brush);
        canvas.Height = Math.Max(compact ? 120 : 260, top + height + 12 + labelHeight + 12);
    }

    private Line HorizontalLine(double left, double width, double y, Brush stroke)
    {
        var line = new Line { X1 = left, X2 = left + width, Y1 = y, Y2 = y, Stroke = stroke };
        canvas.Children.Add(line);
        return line;
    }

    /// <summary>Text on the canvas with its size known, so that it can be placed or left out.</summary>
    private TextBlock MeasuredLabel(string text)
    {
        var label = Ui.Text(text, 12);
        canvas.Children.Add(label);
        label.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        return label;
    }

    private FrameworkElement Marker(double width, double top, double height, double y, Brush brush, double opacity)
    {
        if (bars) return new Rectangle
        {
            Width = Math.Max(4, width / points.Count * .6),
            Height = Math.Max(2, top + height - y),
            Fill = brush,
            Opacity = opacity
        };
        return new Ellipse
        {
            Width = 9,
            Height = 9,
            Fill = brush
        };
    }

    private double DrawPoints(double left, double top, double width, double height, Func<double, double> Y, Brush brush)
    {
        double? previousX = null, previousY = null;
        double lastLabelRight = double.NegativeInfinity, labelHeight = 0;
        for (int i = 0; i < points.Count; i++)
        {
            double x = left + width * (i + .5) / points.Count, y = Y(points[i].Value);
            if (!bars && previousX.HasValue)
            {
                canvas.Children.Add(new Line { X1 = previousX.Value, Y1 = previousY!.Value, X2 = x, Y2 = y, Stroke = brush, StrokeThickness = 2.5 });
            }

            var marker = Marker(width, top, height, y, brush, i == points.Count - 1 ? 1 : .55);
            Canvas.SetLeft(marker, x - (bars ? marker.Width / 2 : 4));
            Canvas.SetTop(marker, bars ? y : y - 4);
            ToolTipService.SetToolTip(marker, points[i].Description);
            canvas.Children.Add(marker);
            DrawFlags(points[i].Flags, x, y, width / points.Count);
            var label = MeasuredLabel(points[i].Label);
            double labelLeft = Math.Max(0, Math.Min(x - label.DesiredSize.Width / 2, canvas.ActualWidth - label.DesiredSize.Width));
            if (labelLeft >= lastLabelRight + 12 && label.DesiredSize.Width <= canvas.ActualWidth)
            {
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(label, "ChartXLabel" + i);
                Canvas.SetLeft(label, labelLeft);
                Canvas.SetTop(label, top + height + 12);
                lastLabelRight = labelLeft + label.DesiredSize.Width;
                labelHeight = Math.Max(labelHeight, label.DesiredSize.Height);
            }
            else
            {
                canvas.Children.Remove(label);
            }

            previousX = x;
            previousY = y;
        }
        return labelHeight;
    }

    private void DrawFlags(string text, double x, double y, double slot)
    {
        if (text.Length > 0)
        {
            var flags = MeasuredLabel(text);
            if (flags.DesiredSize.Width > slot - 4) { canvas.Children.Remove(flags); return; }
            Canvas.SetLeft(flags, Math.Max(0, Math.Min(x - flags.DesiredSize.Width / 2, canvas.ActualWidth - flags.DesiredSize.Width)));
            Canvas.SetTop(flags, Math.Max(0, y - flags.DesiredSize.Height - 6));
        }
    }
}
