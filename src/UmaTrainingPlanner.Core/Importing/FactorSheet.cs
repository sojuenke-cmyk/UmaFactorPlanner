namespace UmaTrainingPlanner.Core.Importing;

/// <summary>因子の色。</summary>
public enum FactorColor
{
    Blue,
    Red,
    Green,
    White,
}

/// <summary>因子 1 つの枠。位置は画像の画素。</summary>
/// <param name="Unit">基準の大きさ(幅 524 の画像)に対する倍率。</param>
public sealed record FactorCell(double X, double Y, double Unit, FactorColor Color, int Stars);

/// <summary>左の列の位置と倍率。同じ大きさのウィンドウなら変わらない。</summary>
public sealed record SheetGeometry(double Left, double Unit);

/// <summary>ウマ娘詳細の「継承」の画面にある因子の行。</summary>
/// <param name="Rows">上から順の行。1 行は 1 つか 2 つの枠。青因子で始まる行が、1 人分の始まり。</param>
public sealed record FactorSheet(SheetGeometry Geometry, IReadOnlyList<IReadOnlyList<FactorCell>> Rows)
{
    /// <summary>行の間隔(枠の幅を 200 としたとき)。</summary>
    public const double RowPitch = 44.1;

    // 以下は、枠の幅を 200 としたときの位置と大きさ。
    private const double CellWidth = 200;
    private const double ColumnPitch = 206;
    private const double RowTolerance = 4;
    private const double MinRowHeight = 25;
    private const double MaxRowHeight = 37;
    private const double StarY = 30;

    // 画面の端で切れた枠とみなす、他の枠との高さの差。
    private const double MaxClip = 1.5;

    // 圧縮の荒れで色が変わった画素を飛ばす数。
    private const int MaxGap = 2;

    private static readonly double[] EdgeX = [2, 3, 4, 5, 6];

    private static readonly double[] StarX = [82, 100, 117];

    /// <summary>画像から因子の枠を探す。</summary>
    /// <param name="geometry">分かっている位置。青因子が見えていない画面を読むときに使う。</param>
    /// <param name="isWindow">スクロールする画面か。上の端で切れた行を除く。</param>
    /// <returns>因子の枠が無ければ null。</returns>
    public static FactorSheet? Analyze(PixelImage image, SheetGeometry? geometry = null, bool isWindow = false)
    {
        geometry = FindBlueCell(image) ?? geometry;
        if (geometry is null)
        {
            return null;
        }

        var (left, unit) = geometry;

        // 一覧の外にも、枠と似た色と高さの部分がある。星のあるものだけを枠とみなす。
        var tops = FindRows(image, left, unit).Where(t => CountStars(image, left, t.Y, unit) > 0).ToArray();
        if (isWindow && tops.Length > 0)
        {
            var height = tops.Max(t => t.Height);
            tops = [.. tops.Where(t => t.Height >= height - MaxClip * unit)];
        }

        var rows = ReadRows(image, geometry, tops);
        return rows.Count == 0 ? null : new(geometry, rows);
    }

    /// <summary>見つけた枠の上端から下へ、星のある枠が続く限り読む。</summary>
    private static List<IReadOnlyList<FactorCell>> ReadRows(
        PixelImage image, SheetGeometry geometry, IReadOnlyList<(int Y, int Height, FactorColor Color)> tops)
    {
        var (left, unit) = geometry;
        var rows = new List<IReadOnlyList<FactorCell>>();
        var last = double.MinValue;
        foreach (var top in tops)
        {
            if (top.Y < last + RowTolerance * unit)
            {
                continue;
            }

            for (double y = top.Y; ReadRow(image, left, y, unit) is { Count: > 0 } cells;)
            {
                rows.Add(cells);
                last = y;

                // 枠の上端が分かればそこへ、分からなければ決まった間隔で次の行へ進む。
                var next = y + RowPitch * unit;
                var row = tops.FirstOrDefault(t => Math.Abs(t.Y - next) < RowTolerance * unit, (Y: -1, Height: 0, Color: FactorColor.White));
                y = row.Y >= 0 ? row.Y : next;
            }
        }

        return rows;
    }

    private static List<FactorCell> ReadRow(PixelImage image, double left, double y, double unit)
    {
        var cells = new List<FactorCell>();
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

        return cells;
    }

    /// <summary>左の列の位置と倍率を、最初の青因子の枠から求める。無ければ null。</summary>
    private static SheetGeometry? FindBlueCell(PixelImage image)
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
                    var unit = (right - left + 1) / CellWidth;
                    if (right - left > image.Width * 0.3 && CountStars(image, left, y, unit) > 0)
                    {
                        return new(left, unit);
                    }
                }
            }
        }

        return null;

        (int Left, int Right) Measure(int x, int y)
        {
            var (left, right) = (x, x);
            while (left > 0 && Classify(image.Get(left - 1, y)) == FactorColor.Blue)
            {
                left--;
            }

            while (right < image.Width - 1 && Classify(image.Get(right + 1, y)) == FactorColor.Blue)
            {
                right++;
            }

            return (left, right);
        }
    }

    /// <summary>左の列の、枠の上端・高さ・色。</summary>
    private static IEnumerable<(int Y, int Height, FactorColor Color)> FindRows(PixelImage image, double left, double unit)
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
                yield return (y, height, color);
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
        if (y + StarY * unit + radius >= image.Height)
        {
            // 下の端で星が切れている。
            return 0;
        }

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
