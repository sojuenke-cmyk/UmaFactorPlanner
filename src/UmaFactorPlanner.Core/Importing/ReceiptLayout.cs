using UmaFactorPlanner.Core.Factors;

namespace UmaFactorPlanner.Core.Importing;

/// <summary>因子 1 つの枠。位置は画像の画素。</summary>
/// <param name="Unit">基準の大きさ(幅 524 の画像)に対する倍率。</param>
public sealed record FactorCell(double X, double Y, double Unit, FactorColor Color, int Stars);

/// <summary>レシート因子画像の区画。1 区画が 1 人分で、本人、継承元 1、継承元 2 の順。</summary>
public sealed record ReceiptLayout(IReadOnlyList<IReadOnlyList<FactorCell>> Sections)
{
    // 以下は、枠の幅を 200 としたときの位置と大きさ。
    private const double CellWidth = 200;
    private const double ColumnPitch = 206;
    private const double RowPitch = 44.1;
    private const double RowTolerance = 4;
    private const double MinRowHeight = 25;
    private const double MaxRowHeight = 37;
    private const double StarY = 30;

    // 圧縮の荒れで色が変わった画素を飛ばす数。
    private const int MaxGap = 2;

    private static readonly double[] EdgeX = [2, 3, 4, 5, 6];

    private static readonly double[] StarX = [82, 100, 117];

    /// <summary>画像から区画と枠を探す。青因子の枠を 1 人分の始まりとする。</summary>
    /// <exception cref="InvalidDataException">因子の枠が見つからない。</exception>
    public static ReceiptLayout Analyze(PixelImage image)
    {
        var (left, unit) = FindBlueCell(image);
        var rows = FindRows(image, left, unit).ToArray();
        return new([.. rows.Where(r => r.Color == FactorColor.Blue)
            .Select(r => (IReadOnlyList<FactorCell>)ReadSection(image, left, unit, r.Y, rows))]);
    }

    /// <summary>青因子の枠から下へ、星のある枠が続く限り読む。</summary>
    private static List<FactorCell> ReadSection(
        PixelImage image, double left, double unit, int top, IReadOnlyList<(int Y, FactorColor Color)> rows)
    {
        var cells = new List<FactorCell>();
        double y = top;
        while (true)
        {
            var count = cells.Count;
            for (var column = 0; column < 2; column++)
            {
                var x = left + column * ColumnPitch * unit;
                var stars = CountStars(image, x, y, unit);
                if (stars == 0)
                {
                    break;
                }

                cells.Add(new(x, y, unit, GetCellColor(image, x, y, unit), stars));
            }

            // 枠の上端が分かればそこへ、分からなければ決まった間隔で次の行へ進む。
            var next = y + RowPitch * unit;
            var row = rows.FirstOrDefault(r => Math.Abs(r.Y - next) < RowTolerance * unit, (Y: -1, Color: FactorColor.White));
            if (cells.Count == count || row is { Y: >= 0, Color: FactorColor.Blue })
            {
                return cells;
            }

            y = row.Y >= 0 ? row.Y : next;
        }
    }

    /// <summary>左の列の位置と倍率を、最初の青因子の枠から求める。</summary>
    private static (double Left, double Unit) FindBlueCell(PixelImage image)
    {
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                var start = x;
                while (x < image.Width && Classify(image.Get(x, y)) == FactorColor.Blue)
                {
                    x++;
                }

                // 枠は画像の幅の 4 割弱。角が丸いので、少し下の行で幅を測る。
                if (x - start > image.Width * 0.3 && x - start < image.Width * 0.5)
                {
                    var (left, right) = Measure(start + (x - start) / 2, y + Math.Max(2, image.Width / 250));
                    return (left, (right - left + 1) / CellWidth);
                }
            }
        }

        throw new InvalidDataException("青因子の枠が見つかりません。");

        (int Left, int Right) Measure(int x, int y)
        {
            var (left, right) = (x, x);
            while (Classify(image.Get(left - 1, y)) == FactorColor.Blue && left > 0)
            {
                left--;
            }

            while (Classify(image.Get(right + 1, y)) == FactorColor.Blue && right < image.Width - 1)
            {
                right++;
            }

            return (left, right);
        }
    }

    /// <summary>左の列の、枠の上端と色。</summary>
    private static IEnumerable<(int Y, FactorColor Color)> FindRows(PixelImage image, double left, double unit)
    {
        for (var y = 0; y < image.Height; y++)
        {
            if (ClassifyEdge(y) is not { } color)
            {
                continue;
            }

            var bottom = y;
            for (var next = y + 1; next < image.Height && next - bottom <= MaxGap + 1; next++)
            {
                if (ClassifyEdge(next) == color)
                {
                    bottom = next;
                }
            }

            var height = bottom - y + 1;
            if (height >= MinRowHeight * unit && height <= MaxRowHeight * unit)
            {
                yield return (y, color);
                y = bottom;
            }
        }

        // 圧縮の荒れに備え、枠の左端の数か所の多数決で決める。
        FactorColor? ClassifyEdge(int y) => EdgeX
            .Select(x => Classify(image.Get((int)Math.Round(left + x * unit), y)))
            .GroupBy(c => c)
            .FirstOrDefault(g => g.Key is not null && g.Count() * 2 > EdgeX.Length)?.Key;
    }

    private static FactorColor GetCellColor(PixelImage image, double x, double y, double unit)
    {
        double[] columns = [2.5, 4, 30, 120, 170, 190];
        double[] rows = [5, 10, 22];
        return columns.SelectMany(dx => rows.Select(dy => Classify(image.Get((int)(x + dx * unit), (int)(y + dy * unit)))))
            .OfType<FactorColor>()
            .GroupBy(c => c)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault()?.Key ?? FactorColor.White;
    }

    private static int CountStars(PixelImage image, double x, double y, double unit)
    {
        var radius = (int)Math.Max(1, Math.Round(4 * unit));
        return StarX.Count(star =>
        {
            var (cx, cy) = ((int)Math.Round(x + star * unit), (int)Math.Round(y + StarY * unit));
            var count = 0;
            for (var dy = -radius; dy <= radius; dy++)
            {
                for (var dx = -radius; dx <= radius; dx++)
                {
                    var (r, g, b) = image.Get(cx + dx, cy + dy);
                    if (r > 210 && g > 150 && b < 150 && r - b > 80)
                    {
                        count++;
                    }
                }
            }

            return count > 0.4 * (radius * 2 + 1) * (radius * 2 + 1);
        });
    }

    private static FactorColor? Classify((byte R, byte G, byte B) p)
    {
        var (r, g, b) = p;
        return (r, g, b) switch
        {
            ( < 130, > 140, > 200) => FactorColor.Blue,
            ( > 220, > 70 and < 190, > 130) when r - g > 50 => FactorColor.Red,
            ( < 190, > 180, < 110) => FactorColor.Green,
            ( >= 196 and <= 237, >= 196 and <= 237, >= 196 and <= 237)
                when Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) < 24 => FactorColor.White,
            _ => null,
        };
    }
}
