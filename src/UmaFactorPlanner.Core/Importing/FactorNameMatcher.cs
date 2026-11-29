using UmaFactorPlanner.Core.Factors;

namespace UmaFactorPlanner.Core.Importing;

/// <summary>因子名の候補。</summary>
/// <param name="Score">似ている度合い。1 が完全に一致。</param>
public sealed record FactorCandidate(FactorDefinition Factor, double Score);

/// <summary>枠の文字を、既知の因子名を描画したものと比べて読み取る。</summary>
public sealed class FactorNameMatcher(FactorCatalog factors, ITextRenderer renderer, GlyphStore glyphs)
{
    private const int ShortlistSize = 200;
    private const double MinWidthRatio = 0.86;
    private const double MaxWidthRatio = 1.16;
    private const int MaxVerticalShift = 8;
    private const int HorizontalCharacterShift = 5;
    private const int VerticalCharacterShift = 2;
    private const int Margin = 6;

    // 覚えた文字は、正しければこれより高い。低ければ別の字とみて、書体との比較だけを使う。
    private const double MinGlyphScore = 0.9;

    // 合計 1。1 文字だけ違う名前を区別するため、最も合わない文字を重く見る。
    private const double AverageWeight = 0.6;
    private const double WorstWeight = 0.25;
    private const double WholeWeight = 0.15;

    private readonly Lazy<IReadOnlyList<IReadOnlyList<TextMask>>> _masks =
        new(() => renderer.RenderAll([.. factors.Factors.Select(f => f.Name)]));

    /// <summary>似ている順の候補。色が違う因子は含まない。</summary>
    public IReadOnlyList<FactorCandidate> Match(TextMask target, FactorColor color)
    {
        var shortlist = factors.Factors
            .Select((f, i) => (Factor: f, Masks: _masks.Value[i]))
            .Where(x => x.Factor.Color == color)
            .SelectMany(x => x.Masks.Select(m => (x.Factor, Mask: m)))
            .Where(x => IsSimilarWidth(x.Mask, target))
            .Select(x => (x.Factor, x.Mask, Whole: FindVerticalShift(target, x.Mask)))
            .OrderByDescending(x => x.Whole.Score)
            .Take(ShortlistSize);

        return [.. shortlist
            .Select(x => new FactorCandidate(x.Factor, GetScore(target, x.Factor.Name, x.Mask, x.Whole)))
            .GroupBy(c => c.Factor)
            .Select(g => g.MaxBy(c => c.Score)!)
            .OrderByDescending(c => c.Score)];
    }

    /// <summary>名前が確定した枠から、文字の形を覚える。</summary>
    /// <param name="replace">すでに上限まで覚えた文字も、古いものと入れ替えるか。</param>
    public void Learn(TextMask target, FactorDefinition factor, bool replace = true)
    {
        var index = factors.Factors.Index().First(x => x.Item.Id == factor.Id).Index;
        var fitting = _masks.Value[index].Where(m => IsSimilarWidth(m, target)).ToArray();
        if (fitting.Length == 0)
        {
            return;
        }

        var best = fitting.MaxBy(m => GetScore(target, factor.Name, m, FindVerticalShift(target, m)))!;
        foreach (var (character, left, right) in GetCharacters(target, factor.Name, best))
        {
            if (replace || glyphs.Get(character).Count < GlyphStore.Capacity)
            {
                glyphs.Add(character, target.Slice(left, right));
            }
        }
    }

    private static bool IsSimilarWidth(TextMask mask, TextMask target) =>
        (double)mask.Width / target.Width is >= MinWidthRatio and <= MaxWidthRatio;

    private static (double Score, int Shift) FindVerticalShift(TextMask target, TextMask mask)
    {
        // 1 つおきに探してから、前後を調べる。
        var best = (Score: -1.0, Shift: 0);
        for (var shift = -MaxVerticalShift; shift <= MaxVerticalShift; shift += 2)
        {
            Try(shift);
        }

        var center = best.Shift;
        Try(center - 1);
        Try(center + 1);
        return best;

        void Try(int shift)
        {
            var score = Correlate(target, 0, target.Width, mask, 0, mask.Width, 0, shift);
            if (score > best.Score)
            {
                best = (score, shift);
            }
        }
    }

    /// <summary>描画した文字の区切りを、枠の文字に当てはめる。</summary>
    private static IEnumerable<(char Character, int Left, int Right)> GetCharacters(
        TextMask target, string name, TextMask mask)
    {
        var scale = (double)target.Width / mask.Width;
        for (var i = 0; i < name.Length && i + 1 < mask.Cuts.Count; i++)
        {
            var left = (int)Math.Round(mask.Cuts[i] * scale);
            var right = (int)Math.Round(mask.Cuts[i + 1] * scale);
            if (right - left > 3)
            {
                yield return (name[i], left, right);
            }
        }
    }

    private double GetScore(TextMask target, string name, TextMask mask, (double Score, int Shift) whole)
    {
        double sum = 0, weight = 0, worst = 1;
        foreach (var (character, left, right) in GetCharacters(target, name, mask))
        {
            var scale = (double)mask.Width / target.Width;
            var score = FindBest(target, left, right, mask, left * scale, right * scale, whole.Shift);
            foreach (var glyph in glyphs.Get(character))
            {
                var learned = FindBest(target, left, right, glyph, 0, glyph.Width, 0);
                if (learned >= MinGlyphScore)
                {
                    score = Math.Max(score, learned);
                }
            }

            sum += score * (right - left);
            weight += right - left;
            worst = Math.Min(worst, score);
        }

        return weight == 0
            ? whole.Score
            : AverageWeight * sum / weight + WorstWeight * worst + WholeWeight * whole.Score;
    }

    /// <summary>少しずらしながら、最も合うところを探す。</summary>
    private static double FindBest(
        TextMask target, int left, int right, TextMask mask, double maskLeft, double maskRight, int shift)
    {
        var best = -1.0;
        for (var dy = shift - VerticalCharacterShift; dy <= shift + VerticalCharacterShift; dy++)
        {
            for (var dx = -HorizontalCharacterShift; dx <= HorizontalCharacterShift; dx++)
            {
                best = Math.Max(best, Correlate(target, left, right, mask, maskLeft, maskRight, dx, dy));
            }
        }

        return best;
    }

    /// <summary>正規化相互相関。</summary>
    private static double Correlate(
        TextMask target, int left, int right, TextMask mask, double maskLeft, double maskRight, int dx, int dy)
    {
        double sumA = 0, sumB = 0, ab = 0, aa = 0, bb = 0;
        var scale = (maskRight - maskLeft) / (right - left);
        Span<int> maskColumns = stackalloc int[right - left];
        for (var i = 0; i < maskColumns.Length; i++)
        {
            maskColumns[i] = (int)(maskLeft + (i + 0.5) * scale);
        }

        // 範囲の外は 0 とみなす。
        var (targetData, targetWidth, maskData, maskWidth) = (target.Data, target.Width, mask.Data, mask.Width);
        for (var y = Margin; y < TextMask.Height - Margin; y++)
        {
            var targetRow = y * targetWidth;
            var maskRow = (y + dy) * maskWidth;
            for (var i = 0; i < maskColumns.Length; i++)
            {
                var x = left + i + dx;
                var maskX = maskColumns[i];
                var a = x < 0 || x >= targetWidth ? 0 : targetData[targetRow + x];
                var b = maskX < 0 || maskX >= maskWidth || y + dy < 0 || y + dy >= TextMask.Height ? 0 : maskData[maskRow + maskX];
                sumA += a;
                sumB += b;
                ab += a * b;
                aa += a * a;
                bb += b * b;
            }
        }

        var count = maskColumns.Length * (TextMask.Height - Margin * 2);
        return (ab - sumA * sumB / count)
            / Math.Sqrt((aa - sumA * sumA / count) * (bb - sumB * sumB / count) + 1e-6);
    }
}
