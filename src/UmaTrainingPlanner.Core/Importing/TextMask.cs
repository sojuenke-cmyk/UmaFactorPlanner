namespace UmaTrainingPlanner.Core.Importing;

/// <summary>1 行の文字の、周りとの濃さの差(-1〜1)。左右の余白は無い。高さは <see cref="Height"/> に揃える。</summary>
/// <param name="Cuts">文字の左端の位置と、最後に幅。画像から作ったものは空。</param>
public sealed record TextMask(float[] Data, int Width, IReadOnlyList<int> Cuts)
{
    /// <summary>基準の大きさの 1 に対する画素の数。</summary>
    public const int Scale = 3;

    public const int Height = 20 * Scale;

    /// <summary>描画するときの文字の大きさ(画素)。</summary>
    public const double FontSize = 13 * Scale;

    private const float InkThreshold = 0.45f;

    // 周りとみなす範囲(画素)。画数の多い字が塊になっても、線の向きの違いを残す。
    private const int SurroundRadius = 8;

    // 同じ枠とみなす、幅の差と一致の度合い。
    private const int MaxSameWidthDifference = 4;
    private const double MinSameScore = 0.93;

    // 枠の左上からの文字の位置。基準の大きさで、左は丸い印を、右は枠の端を避ける。
    private const double TextLeft = 25;
    private const double TextTop = 3;
    private const double TextWidth = 172;

    public float this[int x, int y] => x < 0 || x >= Width || y < 0 || y >= Height ? 0 : Data[y * Width + x];

    /// <summary>描画した文字から作る。左右の余白を除き、周りとの差にする。</summary>
    /// <param name="data">文字の濃さ。高さは <see cref="Height"/>。</param>
    /// <param name="characterLefts">文字ごとの左端。</param>
    public static TextMask? FromRendered(float[] data, int width, IReadOnlyList<int> characterLefts)
    {
        if (FindInk(data, width, 0, Height) is not { } ink)
        {
            return null;
        }

        // 周りとの差に影響する範囲だけを処理する。
        var margin = SurroundRadius * 2 + 2;
        var part = Crop(data, width, Math.Max(0, ink.Left - margin), Math.Min(width - 1, ink.Right + margin));
        var left = Math.Min(ink.Left, margin);
        var mask = Crop(Emphasize(part.Data, part.Width), part.Width, left, left + ink.Right - ink.Left);
        int[] cuts = [.. characterLefts.Select(c => Math.Clamp(c - ink.Left, 0, mask.Width)), mask.Width];
        cuts[0] = 0;
        return mask with { Cuts = cuts };
    }

    /// <summary>画像の枠から文字を取り出す。文字が無ければ null。</summary>
    public static TextMask? FromCell(PixelImage image, FactorCell cell)
    {
        var width = (int)(TextWidth * Scale);
        var data = new float[width * Height];
        var step = cell.Unit / Scale;
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                data[y * width + x] = image.GetBrightness(
                    cell.X + TextLeft * cell.Unit + (x + 0.5) * step - 0.5,
                    cell.Y + TextTop * cell.Unit + (y + 0.5) * step - 0.5);
            }
        }

        // 白因子は明るい枠に暗い文字、他は濃い枠に白い文字。
        var sorted = data.Order().ToArray();
        var background = sorted[sorted.Length / 2];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = Math.Max(0, cell.Color == FactorColor.White ? background - 14 - data[i] : data[i] - background - 40);
        }

        var max = data.Max() * 0.9f;
        if (max <= 0)
        {
            return null;
        }

        for (var i = 0; i < data.Length; i++)
        {
            data[i] = Math.Min(1, data[i] / max);
        }

        return FindInk(data, width, 4 * Scale, 18 * Scale) is { } ink
            ? Crop(Emphasize(data, width), width, ink.Left, ink.Right)
            : null;
    }

    /// <summary>同じ枠を別のときに撮ったものか。</summary>
    public bool IsSameAs(TextMask other)
    {
        if (Math.Abs(Width - other.Width) > MaxSameWidthDifference)
        {
            return false;
        }

        // 小さい画面では、枠の上端が 1 画素ずれるだけで、文字が Scale だけずれる。
        for (var dy = -Scale - 1; dy <= Scale + 1; dy++)
        {
            for (var dx = -2; dx <= 2; dx++)
            {
                if (Correlate(other, dx, dy) >= MinSameScore)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private double Correlate(TextMask other, int dx, int dy)
    {
        double ab = 0, aa = 1e-6, bb = 1e-6;
        for (var y = 0; y < Height; y += 2)
        {
            for (var x = 0; x < Width; x++)
            {
                var (a, b) = (Data[y * Width + x], other[x + dx, y + dy]);
                ab += a * b;
                aa += a * a;
                bb += b * b;
            }
        }

        return ab / Math.Sqrt(aa * bb);
    }

    private static (int Left, int Right)? FindInk(float[] data, int width, int top, int bottom)
    {
        int? left = null;
        var right = 0;
        for (var x = 0; x < width; x++)
        {
            var count = 0;
            for (var y = top; y < bottom; y++)
            {
                if (data[y * width + x] > InkThreshold)
                {
                    count++;
                }
            }

            if (count > 1)
            {
                left ??= x;
                right = x;
            }
        }

        return left is { } l && right > l ? (l, right) : null;
    }

    private static TextMask Crop(float[] data, int width, int left, int right)
    {
        var newWidth = right - left + 1;
        var result = new float[newWidth * Height];
        for (var y = 0; y < Height; y++)
        {
            Array.Copy(data, y * width + left, result, y * newWidth, newWidth);
        }

        return new(result, newWidth, []);
    }

    private static float[] Emphasize(float[] data, int width)
    {
        var blurred = Blur(data, width);
        var surround = Average(Average(blurred, width), width);
        return [.. blurred.Zip(surround, (b, s) => b - s)];
    }

    /// <summary>周りの平均。</summary>
    private static float[] Average(float[] data, int width)
    {
        var horizontal = new float[data.Length];
        var result = new float[data.Length];
        for (var y = 0; y < Height; y++)
        {
            AverageLine(data, horizontal, y * width, 1, width);
        }

        for (var x = 0; x < width; x++)
        {
            AverageLine(horizontal, result, x, width, Height);
        }

        return result;
    }

    private static void AverageLine(float[] source, float[] target, int start, int step, int count)
    {
        var sum = 0f;
        for (var d = -SurroundRadius; d <= SurroundRadius; d++)
        {
            sum += At(d);
        }

        for (var i = 0; i < count; i++)
        {
            target[start + i * step] = sum / (SurroundRadius * 2 + 1);
            sum += At(i + SurroundRadius + 1) - At(i - SurroundRadius);
        }

        float At(int i) => source[start + Math.Clamp(i, 0, count - 1) * step];
    }

    private static float[] Blur(float[] data, int width)
    {
        var horizontal = new float[data.Length];
        var result = new float[data.Length];
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                horizontal[y * width + x] = (data[y * width + Math.Max(0, x - 1)] + data[y * width + x] * 2
                    + data[y * width + Math.Min(width - 1, x + 1)]) / 4;
            }
        }

        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                result[y * width + x] = (horizontal[Math.Max(0, y - 1) * width + x] + horizontal[y * width + x] * 2
                    + horizontal[Math.Min(Height - 1, y + 1) * width + x]) / 4;
            }
        }

        return result;
    }
}

/// <summary>文字を描画する。</summary>
public interface ITextRenderer
{
    /// <summary>それぞれの文字列を、使えるフォントごとに描画する。描画できないものは含まない。</summary>
    IReadOnlyList<IReadOnlyList<TextMask>> RenderAll(IReadOnlyList<string> texts);
}
