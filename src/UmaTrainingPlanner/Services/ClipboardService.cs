using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using UmaTrainingPlanner.Core.Importing;

namespace UmaTrainingPlanner.Services;

/// <summary>クリップボードにある画像。</summary>
/// <param name="Files">コピーされたファイルのパス。</param>
/// <param name="Image">コピーされた画像。無ければ null。</param>
public sealed record ClipboardContent(IReadOnlyList<string> Files, PixelImage? Image);

/// <summary>クリップボードの読み取り。</summary>
public interface IClipboardService
{
    /// <exception cref="IOException">ほかのアプリが使っていて開けない。</exception>
    /// <exception cref="InvalidDataException">画像として読み込めない。</exception>
    ClipboardContent Read();
}

public sealed class WpfClipboardService : IClipboardService
{
    // ブラウザーなどが、元の画像のまま入れる形式。
    private const string PngFormat = "PNG";

    public ClipboardContent Read()
    {
        try
        {
            return Clipboard.GetDataObject() is { } data ? Read(data) : new([], null);
        }
        catch (ExternalException e)
        {
            throw new IOException("クリップボードを開けません。", e);
        }
    }

    /// <summary>ファイル、PNG、ビットマップの順に探す。</summary>
    public static ClipboardContent Read(IDataObject data)
    {
        if (data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
        {
            return new(files, null);
        }

        if (data.GetData(PngFormat) is Stream stream)
        {
            using (stream)
            {
                return new([], WpfImageLoader.Load(stream));
            }
        }

        // 透明度が 0 のまま入れるアプリがあるので、色だけを使う。
        return new([], data.GetData(DataFormats.Bitmap, true) is BitmapSource image
            ? WpfImageLoader.ToPixels(image, PixelFormats.Bgr32)
            : null);
    }
}
