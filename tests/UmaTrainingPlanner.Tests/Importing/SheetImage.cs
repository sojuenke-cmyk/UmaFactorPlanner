using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using UmaTrainingPlanner.Core.Importing;

namespace UmaTrainingPlanner.Tests.Importing;

/// <summary>画像に描く因子。</summary>
internal sealed record DrawnFactor(FactorColor Color, string Name, int Stars);

/// <summary>「継承」の画面に似せた画像を作る。</summary>
internal static class SheetImage
{
    private static readonly Dictionary<FactorColor, Color> CellColors = new()
    {
        [FactorColor.Blue] = Color.FromRgb(58, 185, 244),
        [FactorColor.Red] = Color.FromRgb(255, 120, 175),
        [FactorColor.Green] = Color.FromRgb(140, 208, 45),
        [FactorColor.White] = Color.FromRgb(224, 224, 224),
    };

    /// <summary>人ごとに因子を縦に並べた画像。</summary>
    public static PixelImage Create(IReadOnlyList<IReadOnlyList<DrawnFactor>> people, double scale = 1, double left = 86)
    {
        PixelImage? image = null;
        var thread = new Thread(() => image = Draw(people, scale, left));
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return image ?? throw new InvalidOperationException("画像を作れません。");
    }

    private static PixelImage Draw(IReadOnlyList<IReadOnlyList<DrawnFactor>> people, double scale, double left)
    {
        var visual = new DrawingVisual();
        double y = 60;
        using (var context = visual.RenderOpen())
        {
            context.PushTransform(new ScaleTransform(scale, scale));
            context.DrawRectangle(new SolidColorBrush(Color.FromRgb(243, 243, 243)), null, new Rect(0, 0, 4000, 8000));
            foreach (var factors in people)
            {
                for (var i = 0; i < factors.Count; i++)
                {
                    DrawCell(context, factors[i], left + i % 2 * 206, y + i / 2 * FactorSheet.RowPitch);
                }

                y += (factors.Count + 1) / 2 * FactorSheet.RowPitch + 30;
            }
        }

        var (width, height) = ((int)((left + 438) * scale), (int)(y * scale));
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var pixels = new byte[width * height * 4];
        bitmap.CopyPixels(pixels, width * 4, 0);
        return new(width, height, pixels);
    }

    private static void DrawCell(DrawingContext context, DrawnFactor factor, double x, double y)
    {
        context.DrawRectangle(new SolidColorBrush(CellColors[factor.Color]), null, new Rect(x, y, 200, 31));
        var text = new FormattedText(
            factor.Name,
            CultureInfo.GetCultureInfo("ja-JP"),
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("BIZ UDGothic, Meiryo"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            13,
            factor.Color == FactorColor.White ? Brushes.SaddleBrown : Brushes.White,
            1);
        context.DrawText(text, new Point(x + 28, y + 14 - text.Height / 2));
        for (var i = 0; i < 3; i++)
        {
            var brush = new SolidColorBrush(i < factor.Stars ? Color.FromRgb(250, 200, 60) : Color.FromRgb(210, 210, 210));
            context.DrawEllipse(brush, null, new Point(x + new[] { 82.5, 100.5, 117.5 }[i], y + 30.5), 6, 6);
        }
    }
}
