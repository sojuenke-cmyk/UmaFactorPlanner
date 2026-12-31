using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace UmaTrainingPlanner.Views;

/// <summary>
/// 画像を裏で読み込んで出す添付プロパティ。一度読んだものは使い回す。
/// 多くの画像を並べても、読み込みで画面が止まらない。
/// </summary>
public static class AsyncImage
{
    /// <summary>画像のパス。ファイルが無い・読めないときは何も出さない。</summary>
    public static readonly DependencyProperty PathProperty = DependencyProperty.RegisterAttached(
        "Path", typeof(string), typeof(AsyncImage), new(null, OnPathChanged));

    // 最も大きく出す 96 の 1.5 倍まで、拡大表示の画面でも粗くならない大きさ。
    private const int DecodeWidth = 144;

    private static readonly ConcurrentDictionary<string, ImageSource> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static string? GetPath(DependencyObject element) => (string?)element.GetValue(PathProperty);

    public static void SetPath(DependencyObject element, string? value) => element.SetValue(PathProperty, value);

    private static async void OnPathChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Image image)
        {
            return;
        }

        if (e.NewValue is not string path)
        {
            image.Source = null;
            return;
        }

        if (Cache.TryGetValue(path, out var cached))
        {
            image.Source = cached;
            return;
        }

        image.Source = null;
        var loaded = await Task.Run(() => Load(path));

        // 読んでいる間に別の画像に変わっていれば、捨てる。
        if (GetPath(image) == path)
        {
            image.Source = loaded;
        }
    }

    private static ImageSource? Load(string path)
    {
        if (!File.Exists(path))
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

            // 無いものは覚えない。後で取得されたら出す。
            return Cache.GetOrAdd(path, image);
        }
        catch (Exception e) when (e is IOException or FileFormatException or NotSupportedException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
