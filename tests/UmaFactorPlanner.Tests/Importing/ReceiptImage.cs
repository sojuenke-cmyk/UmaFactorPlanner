using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Importing;

namespace UmaFactorPlanner.Tests.Importing;

/// <summary>レシート因子画像に似せた画像を作る。</summary>
internal static class ReceiptImage
{
    private static readonly Dictionary<FactorColor, Color> CellColors = new()
    {
        [FactorColor.Blue] = Color.FromRgb(58, 185, 244),
        [FactorColor.Red] = Color.FromRgb(255, 120, 175),
        [FactorColor.Green] = Color.FromRgb(140, 208, 45),
        [FactorColor.White] = Color.FromRgb(224, 224, 224),
    };

    /// <summary>人ごとに因子を並べた画像。</summary>
    public static PixelImage Create(IReadOnlyList<IReadOnlyList<Factor>> umas, double scale = 1, double left = 86)
    {
        PixelImage? image = null;
        var thread = new Thread(() => image = Draw(umas, scale, left));
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return image ?? throw new InvalidOperationException("画像を作れません。");
    }

    private static PixelImage Draw(IReadOnlyList<IReadOnlyList<Factor>> umas, double scale, double left)
    {
        var visual = new DrawingVisual();
        double y = 60;
        using (var context = visual.RenderOpen())
        {
            context.PushTransform(new ScaleTransform(scale, scale));
            context.DrawRectangle(new SolidColorBrush(Color.FromRgb(243, 243, 243)), null, new Rect(0, 0, 4000, 8000));
            foreach (var factors in umas)
            {
                for (var i = 0; i < factors.Count; i++)
                {
                    DrawCell(context, factors[i], left + i % 2 * 206, y + i / 2 * 44.1);
                }

                y += (factors.Count + 1) / 2 * 44.1 + 30;
            }
        }

        var (width, height) = ((int)((left + 438) * scale), (int)(y * scale));
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var pixels = new byte[width * height * 4];
        bitmap.CopyPixels(pixels, width * 4, 0);
        return new(width, height, pixels);
    }

    private static void DrawCell(DrawingContext context, Factor factor, double x, double y)
    {
        var color = factor.Definition.Color;
        context.DrawRectangle(new SolidColorBrush(CellColors[color]), null, new Rect(x, y, 200, 31));
        var text = new FormattedText(
            factor.Definition.Name,
            CultureInfo.GetCultureInfo("ja-JP"),
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("BIZ UDGothic, Meiryo"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            13,
            color == FactorColor.White ? Brushes.SaddleBrown : Brushes.White,
            1);
        context.DrawText(text, new Point(x + 28, y + 14 - text.Height / 2));
        for (var i = 0; i < 3; i++)
        {
            var brush = new SolidColorBrush(i < factor.Stars ? Color.FromRgb(250, 200, 60) : Color.FromRgb(210, 210, 210));
            context.DrawEllipse(brush, null, new Point(x + new[] { 82.5, 100.5, 117.5 }[i], y + 30.5), 6, 6);
        }
    }
}
