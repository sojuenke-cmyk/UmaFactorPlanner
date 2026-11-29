using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Importing;

namespace UmaFactorPlanner.Views;

/// <summary>画像のパスを画像にする。ファイルが無い・読めないときは何も出さない。</summary>
public sealed class PathToImageConverter : IValueConverter
{
    public int DecodeWidth { get; set; } = 128;

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string path || !File.Exists(path))
        {
            return null;
        }

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = DecodeWidth;
            image.UriSource = new(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>読み取った画像と枠の位置から、枠の画像を切り出す。</summary>
public sealed class CellToImageConverter : IMultiValueConverter
{
    public object? Convert(object?[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values is not [PixelImage image, FactorCell cell])
        {
            return null;
        }

        var (width, height) = ((int)(200 * cell.Unit), (int)(38 * cell.Unit));
        var pixels = image.Crop((int)cell.X, (int)cell.Y, width, height);
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>因子の色を背景の色にする。</summary>
public sealed class FactorColorConverter : IValueConverter
{
    private static readonly Brush Blue = Create(0x2F, 0xA4, 0xE0);
    private static readonly Brush Red = Create(0xE8, 0x62, 0x9B);
    private static readonly Brush Green = Create(0x6F, 0xB0, 0x1E);
    private static readonly Brush White = Create(0xE4, 0xE4, 0xE4);

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        FactorColor.Blue => Blue,
        FactorColor.Red => Red,
        FactorColor.Green => Green,
        _ => White,
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static SolidColorBrush Create(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}

/// <summary>星の数を「★★☆」にする。</summary>
public sealed class StarsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int stars ? new string('★', stars) + new string('☆', Math.Max(0, 3 - stars)) : "";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>null、空文字、0、false を隠す。</summary>
public sealed class HideEmptyConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is null or "" or 0 or false ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
