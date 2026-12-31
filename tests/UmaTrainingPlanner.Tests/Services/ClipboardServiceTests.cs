using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using UmaTrainingPlanner.Services;

namespace UmaTrainingPlanner.Tests.Services;

/// <summary>実際のクリップボードには触れず、同じ形のデータで確かめる。</summary>
public class ClipboardServiceTests
{
    // 青・緑・赤・透明度。透明度は、0 のまま入れるアプリがある。
    private static readonly byte[] Pixels = [10, 20, 30, 0, 40, 50, 60, 0];

    private static BitmapSource Image => BitmapSource.Create(2, 1, 96, 96, PixelFormats.Bgra32, null, Pixels, 8);

    [Fact]
    public void ビットマップは透明度によらず色を読む()
    {
        var data = new DataObject();
        data.SetImage(Image);

        AssertImage(WpfClipboardService.Read(data));
    }

    [Fact]
    public void PNGを読む()
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(Image, PixelFormats.Bgr24, null, 0)));
        var stream = new MemoryStream();
        encoder.Save(stream);
        stream.Position = 0;

        AssertImage(WpfClipboardService.Read(new DataObject("PNG", stream)));
        Assert.Throws<InvalidDataException>(() => WpfClipboardService.Read(new DataObject("PNG", new MemoryStream([1, 2, 3]))));
    }

    [Fact]
    public void ファイルはパスを返し画像が無ければ空()
    {
        var content = WpfClipboardService.Read(new DataObject(DataFormats.FileDrop, new[] { "a.png", "b.png" }));
        Assert.Equal(["a.png", "b.png"], content.Files);
        Assert.Null(content.Image);

        content = WpfClipboardService.Read(new DataObject(DataFormats.UnicodeText, "文字"));
        Assert.Empty(content.Files);
        Assert.Null(content.Image);
    }

    private static void AssertImage(ClipboardContent content)
    {
        Assert.Empty(content.Files);
        Assert.Equal((2, 1), (content.Image!.Width, content.Image.Height));
        Assert.Equal(((byte)30, (byte)20, (byte)10), content.Image.Get(0, 0));
        Assert.Equal(((byte)60, (byte)50, (byte)40), content.Image.Get(1, 0));
    }
}
