namespace UmaTrainingPlanner.Core.Importing;

/// <summary>読み取った因子 1 つ。</summary>
/// <param name="Image">枠の画像。</param>
/// <param name="Candidates">白因子の名前の、似ている順の候補。他の色では空。</param>
public sealed record ReadFactor(FactorColor Color, int Stars, PixelImage Image, IReadOnlyList<FactorCandidate> Candidates)
{
    // 見本で、正しく読めた枠と間違えた枠を分けられる値。
    private const double MinScore = 0.5;
    private const double MinMargin = 0.05;

    /// <summary>この枠を表すもの。星の数や候補が変わっても同じ。</summary>
    public object Key { get; } = new();

    public FactorName? Best => Candidates.Count > 0 ? Candidates[0].Factor : null;

    /// <summary>名前を確かめなくてよいほど、候補が絞れているか。</summary>
    public bool IsCertain => Color != FactorColor.White || (Candidates.Count > 0
        && Candidates[0].Score >= MinScore
        && (Candidates.Count == 1 || Candidates[0].Score - Candidates[1].Score >= MinMargin));
}

/// <summary>画面を加えた結果。</summary>
public enum ScanResult
{
    /// <summary>因子の画面ではない。</summary>
    NoFactors,

    /// <summary>それまでの画面と重なる行が無く、つなげられない。</summary>
    NotConnected,

    /// <summary>新しい因子は無い。</summary>
    Unchanged,

    /// <summary>新しい因子を加えた。</summary>
    Added,
}

/// <summary>
/// 結合した因子画像か、スクロールしながら撮った因子の画面を読み取る。
/// 画面は、重なる行の位置を合わせて 1 つの並びにする。1 つの読み取りを、同時に使わない。
/// </summary>
public sealed class FactorReader(FactorNameMatcher matcher)
{
    // つなげるのに要る、一致する行の数。
    private const int MinCommonRows = 2;

    private readonly List<Row> _rows = [];
    private SheetGeometry? _geometry;

    /// <summary>1 人分ごとの因子。本人、継承元 1、継承元 2 の順。</summary>
    /// <remarks>青因子が見えていない先頭の行は、<see cref="HasStart"/> が false の 1 人分になる。</remarks>
    public IReadOnlyList<IReadOnlyList<ReadFactor>> Sections
    {
        get
        {
            var sections = new List<List<ReadFactor>>();
            foreach (var row in _rows)
            {
                if (sections.Count == 0 || row.IsStart)
                {
                    sections.Add([]);
                }

                sections[^1].AddRange(row.Cells.Select(c => c.Factor));
            }

            return sections;
        }
    }

    /// <summary>先頭の 1 人分を、青因子から読めているか。</summary>
    public bool HasStart => _rows.Count > 0 && _rows[0].IsStart;

    public void Clear()
    {
        _rows.Clear();
        _geometry = null;
    }

    /// <summary>最初の画面を待たせないよう、読む準備を済ませる。</summary>
    public void Prepare() => matcher.Prepare();

    /// <summary>結合した画像 1 枚を読む。それまでの内容は捨てる。</summary>
    /// <exception cref="InvalidDataException">因子の枠が見つからない。</exception>
    public void ReadImage(PixelImage image, CancellationToken cancellationToken = default)
    {
        var sheet = FactorSheet.Analyze(image) ?? throw new InvalidDataException("因子の枠が見つかりません。");
        Row[] rows = [.. sheet.Rows.Select(r => Row.Create(image, r))];
        Recognize(rows, cancellationToken);
        Clear();
        _rows.AddRange(rows);
    }

    /// <summary>ウィンドウの画面を加える。</summary>
    /// <param name="isReopened">
    /// 因子の画面を開き直した直後か。先に読んだウマ娘の継承元だった人を開くと同じ並びになるので、
    /// 1 人分の始まりが先頭に見えていて、それまでの先頭と違うなら、つなげない。
    /// </param>
    public ScanResult AddScreen(PixelImage image, bool isReopened = false, CancellationToken cancellationToken = default)
    {
        if (FactorSheet.Analyze(image, _geometry, isWindow: true) is not { } sheet)
        {
            return ScanResult.NoFactors;
        }

        Row[] rows = [.. sheet.Rows.Select(r => Row.Create(image, r))];
        if (_rows.Count == 0)
        {
            // 青因子の行を含まない画面からは始めない。因子以外の画面を拾わないため。
            if (!rows.Any(r => r.IsStart) || rows.Length < MinCommonRows)
            {
                return ScanResult.NoFactors;
            }

            Recognize(rows, cancellationToken);
            _rows.AddRange(rows);
            _geometry = sheet.Geometry;
            return ScanResult.Added;
        }

        if (FindOffset(rows, sheet.Geometry.Unit) is not { } offset)
        {
            return ScanResult.NotConnected;
        }

        var tolerance = GetTolerance(sheet.Geometry.Unit);
        if (isReopened && rows[0].IsStart && rows[0].Y + offset > _rows[0].Y + tolerance)
        {
            return ScanResult.NotConnected;
        }

        var added = new List<Row>();
        var changed = false;
        foreach (var row in rows)
        {
            var index = _rows.FindIndex(r => Math.Abs(r.Y - row.Y - offset) < tolerance);
            if (index < 0)
            {
                added.Add(row with { Y = row.Y + offset });
            }
            else if (_rows[index].Merge(row) is { } merged)
            {
                _rows[index] = merged;
                changed = true;
            }
        }

        if (added.Count > 0)
        {
            Recognize(added, cancellationToken);
            _rows.AddRange(added);
            _rows.Sort((a, b) => a.Y.CompareTo(b.Y));
        }

        return added.Count > 0 || changed ? ScanResult.Added : ScanResult.Unchanged;
    }

    private static double GetTolerance(double unit) => FactorSheet.RowPitch * unit / 4;

    /// <summary>画面の行を、それまでの行のどこに重ねるか。食い違う行の無い位置のうち、一致する行の最も多いもの。</summary>
    private double? FindOffset(Row[] rows, double unit)
    {
        var tolerance = GetTolerance(unit);
        var same = new Dictionary<(int, int), bool>();
        (double Offset, int Count)? best = null;
        for (var i = 0; i < _rows.Count; i++)
        {
            for (var j = 0; j < rows.Length; j++)
            {
                if (!IsSame(i, j))
                {
                    continue;
                }

                var offset = _rows[i].Y - rows[j].Y;
                var count = Count(offset);
                if (count >= MinCommonRows && (best is null || count > best.Value.Count))
                {
                    best = (offset, count);
                }
            }
        }

        return best?.Offset;

        // 一致する行の数。食い違う行があれば 0。
        int Count(double offset)
        {
            var count = 0;
            for (var j = 0; j < rows.Length; j++)
            {
                var i = _rows.FindIndex(r => Math.Abs(r.Y - rows[j].Y - offset) < tolerance);
                if (i < 0)
                {
                    continue;
                }

                if (!IsSame(i, j))
                {
                    return 0;
                }

                count++;
            }

            return count;
        }

        bool IsSame(int i, int j) => same.TryGetValue((i, j), out var value) ? value : same[(i, j)] = _rows[i].IsSameAs(rows[j]);
    }

    private void Recognize(IReadOnlyList<Row> rows, CancellationToken cancellationToken)
    {
        rows.SelectMany(r => r.Cells)
            .Where(c => c.Text is not null && c.Factor.Color == FactorColor.White)
            .AsParallel().WithCancellation(cancellationToken)
            .ForAll(c => c.Factor = c.Factor with { Candidates = matcher.Match(c.Text!) });
    }

    private sealed class Cell(TextMask? text, ReadFactor factor)
    {
        public TextMask? Text { get; } = text;

        public ReadFactor Factor { get; set; } = factor;

        public bool IsSameAs(Cell other) => Factor.Color == other.Factor.Color
            && (Text is null ? other.Text is null : other.Text is not null && Text.IsSameAs(other.Text));
    }

    private sealed record Row(double Y, IReadOnlyList<Cell> Cells)
    {
        public bool IsStart => Cells[0].Factor.Color == FactorColor.Blue;

        public static Row Create(PixelImage image, IReadOnlyList<FactorCell> cells) => new(cells[0].Y, [.. cells.Select(c => new Cell(
            TextMask.FromCell(image, c),
            new(c.Color, c.Stars, image.Crop((int)c.X, (int)c.Y, (int)(200 * c.Unit), (int)(37 * c.Unit)), [])))]);

        public bool IsSameAs(Row other) =>
            Cells.Count == other.Cells.Count && Cells.Zip(other.Cells).All(p => p.First.IsSameAs(p.Second));

        /// <summary>画面の端で隠れていた星が見えていれば、それに直す。変わらなければ null。</summary>
        public Row? Merge(Row other)
        {
            var changed = false;
            foreach (var (cell, seen) in Cells.Zip(other.Cells))
            {
                if (seen.Factor.Stars > cell.Factor.Stars)
                {
                    cell.Factor = cell.Factor with { Stars = seen.Factor.Stars, Image = seen.Factor.Image };
                    changed = true;
                }
            }

            return changed ? this : null;
        }
    }
}
