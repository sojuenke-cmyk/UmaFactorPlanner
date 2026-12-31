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
        try
        {
            using var stream = File.OpenRead(path);
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var source = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[source.PixelWidth * source.PixelHeight * 4];
            source.CopyPixels(pixels, source.PixelWidth * 4, 0);
            return new(source.PixelWidth, source.PixelHeight, pixels);
        }
        catch (Exception e) when (e is NotSupportedException or FileFormatException)
        {
            throw new InvalidDataException("画像として読み込めません。", e);
        }
    }
}
