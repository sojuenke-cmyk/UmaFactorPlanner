using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using UmaTrainingPlanner.Core.Racing;
using UmaTrainingPlanner.ViewModels;

namespace UmaTrainingPlanner.Views;

/// <summary>現在速度の推移と、効果の働く区間を、コースの位置に揃えて描く。</summary>
public sealed class RaceChart : FrameworkElement
{
    private const double Gutter = 150;
    private const double RightMargin = 28;
    private const double LegendHeight = 22;
    private const double BandHeight = 18;
    private const double AxisHeight = 20;
    private const double BarHeight = 20;
    private const double MinimumPlotHeight = 120;

    /// <summary>速度の目盛りに含めない、スタート直後の割合。</summary>
    private const double StartRate = 0.1;

    private static readonly Typeface Face = new("BIZ UDPGothic, Meiryo");
    private static readonly Brush Ink = Freeze("#202020");
    private static readonly Brush Muted = Freeze("#707070");
    private static readonly Brush Grid = Freeze("#E4E4E4");
    private static readonly Brush Surface = Freeze("#FCFCFB");
    private static readonly Brush FullBrush = Freeze("#2A78D6");
    private static readonly Brush ComparedBrush = Freeze("#EB6834");
    private static readonly Brush BareBrush = Freeze("#8A8A86");
    private static readonly Brush BarBrush = Freeze("#86B6EF");
    private static readonly Brush[] PhaseBrushes = [Freeze("#EDF3FA"), Freeze("#EDF6EC"), Freeze("#FDF1E4"), Freeze("#FBE9EC")];
    private static readonly Brush CornerBrush = Freeze("#CFE3C8");
    private static readonly Brush StraightBrush = Freeze("#E6EFE2");
    private static readonly string[] PhaseNames = ["序盤", "中盤", "終盤", "最終盤"];

    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
        nameof(Data), typeof(RaceChartData), typeof(RaceChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));

    private double? _hover;

    public RaceChartData? Data
    {
        get => (RaceChartData?)GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    private double PixelsPerDip => VisualTreeHelper.GetDpi(this).PixelsPerDip;

    protected override Size MeasureOverride(Size availableSize) => new(
        double.IsInfinity(availableSize.Width) ? 600 : availableSize.Width,
        LegendHeight + BandHeight * 2 + AxisHeight + MinimumPlotHeight + (Data?.Bars.Count ?? 0) * BarHeight);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var x = e.GetPosition(this).X;
        _hover = x >= Gutter && x <= ActualWidth - RightMargin ? x : null;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        _hover = null;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        // 何も描かないところでも、マウスに反応させる。
        dc.DrawRectangle(Surface, null, new(RenderSize));
        var width = ActualWidth - Gutter - RightMargin;
        if (Data is not { } data || width < 50)
        {
            return;
        }

        var top = LegendHeight + BandHeight * 2;
        var bottom = ActualHeight - AxisHeight - data.Bars.Count * BarHeight;
        var plot = new Rect(Gutter, top, width, Math.Max(bottom - top, 10));
        var range = data.Range;
        double X(double position) => plot.Left + (position - range.Start) / range.Length * plot.Width;

        var visible = data.Series.Select(s => (Series: s, Samples: Trim(s.Samples, range))).ToArray();
        var (low, high) = GetSpeedRange(visible.SelectMany(v => v.Samples)
            .Where(s => s.Position >= data.Course.Distance * StartRate).Select(s => s.Speed), data.SpurtSpeed);
        double Y(double speed) => plot.Bottom - (speed - low) / (high - low) * plot.Height;

        DrawLegend(dc, data);
        DrawBands(dc, data, plot, X);
        DrawAxes(dc, data, plot, low, high, X, Y);

        dc.PushClip(new RectangleGeometry(plot));
        foreach (var (series, samples) in visible)
        {
            DrawLine(dc, samples, GetPen(series.Role), X, Y);
        }

        dc.Pop();
        DrawBars(dc, data, plot, X);
        if (_hover is { } x)
        {
            DrawHover(dc, data, visible.Select(v => v.Series), plot, x, X, Y);
        }
    }

    private static List<RaceSample> Trim(IReadOnlyList<RaceSample> samples, Segment range)
    {
        // 端まで線が届くように、範囲の外の 1 点も含める。
        var first = 0;
        while (first + 1 < samples.Count && samples[first + 1].Position <= range.Start)
        {
            first++;
        }

        var result = new List<RaceSample>();
        for (var i = first; i < samples.Count; i++)
        {
            result.Add(samples[i]);
            if (samples[i].Position > range.End)
            {
                break;
            }
        }

        return result;
    }

    private static (double Low, double High) GetSpeedRange(IEnumerable<double> speeds, double spurt)
    {
        var all = speeds.Append(spurt).ToArray();
        return (Math.Floor(all.Min() * 2) / 2, Math.Ceiling(all.Max() * 2 + 0.2) / 2);
    }

    private void DrawLegend(DrawingContext dc, RaceChartData data)
    {
        var x = Gutter;
        foreach (var series in data.Series.Reverse())
        {
            dc.DrawLine(GetPen(series.Role), new(x, LegendHeight / 2), new(x + 22, LegendHeight / 2));
            var text = Text(series.Name, Ink);
            dc.DrawText(text, new(x + 28, (LegendHeight - text.Height) / 2));
            x += 28 + text.Width + 20;
        }

        var unit = Text("現在速度 (m/s)", Muted);
        dc.DrawText(unit, new(Gutter - unit.Width - 8, (LegendHeight - unit.Height) / 2));
    }

    private void DrawBands(DrawingContext dc, RaceChartData data, Rect plot, Func<double, double> x)
    {
        foreach (var phase in Enum.GetValues<RacePhase>())
        {
            var (start, end) = Limit(data.Course.GetPhase(phase), data.Range);
            if (end > start)
            {
                var band = new Rect(new Point(x(start), LegendHeight), new Point(x(end), LegendHeight + BandHeight));
                dc.DrawRectangle(PhaseBrushes[(int)phase], null, band);
                dc.DrawRectangle(PhaseBrushes[(int)phase], null, new(band.Left, plot.Top, band.Width, plot.Height));
                DrawCentered(dc, PhaseNames[(int)phase], band);
            }
        }

        DrawFeature(data.Course.Straights, "直線", StraightBrush);
        DrawFeature(data.Course.Corners, "コーナー", CornerBrush);
        foreach (var slope in data.Course.Slopes)
        {
            var (start, end) = Limit(slope.Segment, data.Range);
            if (end > start)
            {
                var band = new Rect(x(start), plot.Bottom - 16, x(end) - x(start), 16);
                dc.DrawRectangle(null, new Pen(Muted, 1) { DashStyle = DashStyles.Dot }, band);
                DrawCentered(dc, $"{(slope.Grade > 0 ? "上り" : "下り")} {Math.Abs(slope.Grade):0.#}%", band);
            }
        }

        void DrawFeature(IEnumerable<Segment> segments, string name, Brush brush)
        {
            foreach (var segment in segments)
            {
                var (start, end) = Limit(segment, data.Range);
                if (end > start)
                {
                    var band = new Rect(x(start), LegendHeight + BandHeight, x(end) - x(start), BandHeight);
                    dc.DrawRectangle(brush, new(Brushes.White, 1), band);
                    DrawCentered(dc, name, band);
                }
            }
        }
    }

    private void DrawAxes(
        DrawingContext dc, RaceChartData data, Rect plot, double low, double high, Func<double, double> x, Func<double, double> y)
    {
        var grid = new Pen(Grid, 1);
        var step = GetStep(high - low, Math.Max(2, plot.Height / 32));
        for (var speed = Math.Ceiling(low / step) * step; speed <= high + 1e-9; speed += step)
        {
            dc.DrawLine(grid, new(plot.Left, y(speed)), new(plot.Right, y(speed)));
            var text = Text(speed.ToString("0.0", CultureInfo.CurrentCulture), Muted);
            dc.DrawText(text, new(plot.Left - text.Width - 6, y(speed) - text.Height / 2));
        }

        var distance = GetStep(data.Range.Length, Math.Max(2, plot.Width / 80));
        for (var position = Math.Ceiling(data.Range.Start / distance) * distance; position <= data.Range.End + 1e-9; position += distance)
        {
            dc.DrawLine(grid, new(x(position), plot.Top), new(x(position), plot.Bottom));
            var text = Text($"{position:F0}m", Muted);
            dc.DrawText(text, new(x(position) - text.Width / 2, plot.Bottom + 3));
        }

        // スパート目標速度
        var spurt = new Pen(Muted, 1) { DashStyle = DashStyles.Dash };
        dc.DrawLine(spurt, new(plot.Left, y(data.SpurtSpeed)), new(plot.Right, y(data.SpurtSpeed)));
        var label = Text($"スパート目標速度 {data.SpurtSpeed:F2}", Muted);
        dc.DrawText(label, new(
            plot.Left + 4, y(data.SpurtSpeed) - label.Height - 1 >= plot.Top ? y(data.SpurtSpeed) - label.Height - 1 : y(data.SpurtSpeed) + 2));
    }

    private void DrawBars(DrawingContext dc, RaceChartData data, Rect plot, Func<double, double> x)
    {
        for (var i = 0; i < data.Bars.Count; i++)
        {
            var bar = data.Bars[i];
            var y = plot.Bottom + AxisHeight + i * BarHeight;
            dc.DrawLine(new(Grid, 1), new(0, y), new(plot.Right, y));
            var name = Text(bar.Name, Ink);
            name.MaxTextWidth = Gutter - 12;
            name.MaxLineCount = 1;
            name.Trimming = TextTrimming.CharacterEllipsis;
            dc.DrawText(name, new(4, y + (BarHeight - name.Height) / 2));
            var label = string.Join("、", bar.Segments.Select(s => $"{s.Start:F0}～{s.End:F0}m"));
            var shown = bar.Segments.Select(s => Limit(s, data.Range)).Where(s => s.End > s.Start).ToArray();
            foreach (var (start, end) in shown)
            {
                dc.DrawRoundedRectangle(
                    bar.IsSelected ? ComparedBrush : BarBrush, null, new(x(start), y + 5, Math.Max(x(end) - x(start), 4), BarHeight - 10), 4, 4);
            }

            // 区間は棒の右に書く。入りきらなければ左に書く。
            var text = Text(label, Muted);
            var right = shown.Length == 0 ? plot.Left : x(shown[^1].End);
            var left = shown.Length == 0 ? plot.Left : x(shown[0].Start);
            dc.DrawText(text, new(
                right + 6 + text.Width <= plot.Right ? right + 6 : Math.Max(left - 6 - text.Width, plot.Left),
                y + (BarHeight - text.Height) / 2));
        }
    }

    private void DrawHover(
        DrawingContext dc, RaceChartData data, IEnumerable<RaceChartSeries> series, Rect plot, double mouse,
        Func<double, double> x, Func<double, double> y)
    {
        var position = data.Range.Start + (mouse - plot.Left) / plot.Width * data.Range.Length;
        dc.DrawLine(new(Muted, 1), new(mouse, plot.Top), new(mouse, ActualHeight));
        var lines = new List<(Brush? Brush, FormattedText Text)> { (null, Text($"{position:F0}m", Ink)) };
        foreach (var item in series.Reverse())
        {
            if (GetSpeed(item.Samples, position) is { } speed)
            {
                dc.DrawEllipse(GetBrush(item.Role), new(Surface, 2), new(mouse, y(speed)), 5, 5);
                lines.Add((GetBrush(item.Role), Text($"{item.Name} {speed:F2}", Ink)));
            }
        }

        var size = new Size(lines.Max(l => l.Text.Width) + 30, lines.Sum(l => l.Text.Height + 2) + 8);
        var left = mouse + 12 + size.Width <= ActualWidth ? mouse + 12 : mouse - 12 - size.Width;
        var box = new Rect(new(left, Math.Max(plot.Bottom - size.Height - 20, plot.Top)), size);
        dc.DrawRoundedRectangle(Brushes.White, new(Muted, 1), box, 4, 4);
        var top = box.Top + 4;
        foreach (var (brush, text) in lines)
        {
            if (brush is not null)
            {
                dc.DrawRectangle(brush, null, new(box.Left + 6, top + text.Height / 2 - 2, 12, 4));
            }

            dc.DrawText(text, new(box.Left + 24, top));
            top += text.Height + 2;
        }
    }

    private static double? GetSpeed(IReadOnlyList<RaceSample> samples, double position)
    {
        for (var i = 1; i < samples.Count; i++)
        {
            if (samples[i].Position >= position)
            {
                var (a, b) = (samples[i - 1], samples[i]);
                return a.Speed + (b.Speed - a.Speed) * Math.Clamp((position - a.Position) / (b.Position - a.Position), 0, 1);
            }
        }

        return null;
    }

    private static void DrawLine(DrawingContext dc, List<RaceSample> samples, Pen pen, Func<double, double> x, Func<double, double> y)
    {
        if (samples.Count < 2)
        {
            return;
        }

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(new(x(samples[0].Position), y(samples[0].Speed)), false, false);
            context.PolyLineTo([.. samples.Skip(1).Select(s => new Point(x(s.Position), y(s.Speed)))], true, true);
        }

        geometry.Freeze();
        dc.DrawGeometry(null, pen, geometry);
    }

    private void DrawCentered(DrawingContext dc, string value, Rect band)
    {
        var text = Text(value, Muted);
        if (text.Width + 4 <= band.Width)
        {
            dc.DrawText(text, new(band.Left + (band.Width - text.Width) / 2, band.Top + (band.Height - text.Height) / 2));
        }
    }

    private static (double Start, double End) Limit(Segment segment, Segment range) =>
        (Math.Max(segment.Start, range.Start), Math.Min(segment.End, range.End));

    /// <summary>目盛りの間隔。1・2・5 の 10 倍ごとから選ぶ。</summary>
    private static double GetStep(double length, double count)
    {
        var raw = length / count;
        var unit = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        return new[] { 1.0, 2, 5, 10 }.First(m => m * unit >= raw - 1e-9) * unit;
    }

    private static Brush GetBrush(RaceChartRole role) => role switch
    {
        RaceChartRole.Full => FullBrush,
        RaceChartRole.Compared => ComparedBrush,
        _ => BareBrush,
    };

    private static Pen GetPen(RaceChartRole role) => new(GetBrush(role), 2) { LineJoin = PenLineJoin.Round };

    private static Brush Freeze(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }

    private FormattedText Text(string value, Brush brush) => new(
        value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, 12.5, brush, PixelsPerDip);
}
