using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using UmaTrainingPlanner.Core.Importing;

namespace UmaTrainingPlanner.Services;

/// <summary>WPF で文字を描画する。専用のスレッドを使うので、どのスレッドからも呼べる。</summary>
public sealed class WpfTextRenderer : ITextRenderer
{
    private const int CanvasWidth = 900;
    private const int Padding = 20;

    // ゲームの書体に近い順。等幅とプロポーショナルの両方を使う。
    private static readonly string[] PreferredFonts = ["BIZ UDGothic", "BIZ UDPGothic"];
    private static readonly string[] FallbackFonts = ["Meiryo", "Yu Gothic"];

    public IReadOnlyList<IReadOnlyList<TextMask>> RenderAll(IReadOnlyList<string> texts)
    {
        List<List<TextMask>>? result = null;
        ExceptionDispatchInfo? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var typefaces = GetTypefaces();
                var bitmap = new RenderTargetBitmap(CanvasWidth, TextMask.Height, 96, 96, PixelFormats.Pbgra32);
                result = [.. texts.Select(t => GetStyles(t, typefaces).Select(f => Render(bitmap, t, f.Main, f.Latin)).OfType<TextMask>().ToList())];
            }
            catch (Exception e)
            {
                error = ExceptionDispatchInfo.Capture(e);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        thread.Join();
        error?.Throw();
        return result!;
    }

    private static Typeface[] GetTypefaces()
    {
        var installed = Fonts.SystemFontFamilies.SelectMany(f => f.FamilyNames.Values).ToHashSet();
        var names = PreferredFonts.Where(installed.Contains).ToArray();
        if (names.Length == 0)
        {
            names = [.. FallbackFonts.Where(installed.Contains)];
        }

        return [.. names.Select(n => new Typeface(new FontFamily(n), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal))];
    }

    /// <summary>ゲームの書体は、かなは等幅、英字はプロポーショナルに近い。英字のある名前は、その組み合わせでも描く。</summary>
    private static IEnumerable<(Typeface Main, Typeface Latin)> GetStyles(string text, Typeface[] typefaces) =>
        typefaces.Length > 1 && text.Any(char.IsAsciiLetter)
            ? [.. typefaces.Select(t => (t, t)), (typefaces[0], typefaces[1])]
            : typefaces.Select(t => (t, t));

    private static TextMask? Render(RenderTargetBitmap bitmap, string text, Typeface typeface, Typeface latin)
    {
        var formatted = new FormattedText(
            text, CultureInfo.GetCultureInfo("ja-JP"), FlowDirection.LeftToRight, typeface, TextMask.FontSize, Brushes.White, 1);
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsAsciiLetter(text[i]))
            {
                formatted.SetFontTypeface(latin, i, 1);
            }
        }

        if (formatted.Width + Padding * 2 > CanvasWidth)
        {
            return null;
        }

        var origin = new Point(Padding, (TextMask.Height - formatted.Height) / 2);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawText(formatted, origin);
        }

        bitmap.Clear();
        bitmap.Render(visual);
        var pixels = new byte[CanvasWidth * TextMask.Height * 4];
        bitmap.CopyPixels(pixels, CanvasWidth * 4, 0);

        var data = new float[CanvasWidth * TextMask.Height];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = pixels[i * 4 + 3] / 255f;
        }

        return TextMask.FromRendered(
            data,
            CanvasWidth,
            [.. Enumerable.Range(0, text.Length).Select(i => (int)(formatted.BuildHighlightGeometry(origin, i, 1)?.Bounds.Left ?? 0))]);
    }
}
