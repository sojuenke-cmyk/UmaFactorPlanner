using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using UmaTrainingPlanner.Core.Importing;

namespace UmaTrainingPlanner.Services;

/// <summary>Windows が対応する形式(PNG、JPEG、WebP など)の画像を読み込む。</summary>
public sealed class WpfImageLoader : IImageLoader
{
    public PixelImage Load(string path)
    {
        using var stream = File.OpenRead(path);
        return Load(stream);
    }

    /// <exception cref="InvalidDataException">画像として読み込めない。</exception>
    public static PixelImage Load(Stream stream)
    {
        try
        {
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            return ToPixels(frame, PixelFormats.Bgra32);
        }
        catch (Exception e) when (e is NotSupportedException or FileFormatException)
        {
            throw new InvalidDataException("画像として読み込めません。", e);
        }
    }

    /// <param name="format">1 画素が 4 バイトの、青・緑・赤の順の形式。</param>
    public static PixelImage ToPixels(BitmapSource image, PixelFormat format)
    {
        var source = new FormatConvertedBitmap(image, format, null, 0);
        var pixels = new byte[source.PixelWidth * source.PixelHeight * 4];
        source.CopyPixels(pixels, source.PixelWidth * 4, 0);
        return new(source.PixelWidth, source.PixelHeight, pixels);
    }
}
