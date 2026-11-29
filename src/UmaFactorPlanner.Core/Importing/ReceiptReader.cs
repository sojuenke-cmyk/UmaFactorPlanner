using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Farming;

namespace UmaFactorPlanner.Core.Importing;

/// <summary>読み取った因子 1 つ。</summary>
/// <param name="Text">枠の文字。文字が無ければ null。</param>
/// <param name="Candidates">似ている順の候補。</param>
public sealed record ReadFactor(FactorCell Cell, TextMask? Text, IReadOnlyList<FactorCandidate> Candidates)
{
    // 見本で、正しく読めた枠と間違えた枠を分けられる値。
    private const double MinScore = 0.5;
    private const double MinMargin = 0.03;

    public FactorDefinition? Best => Candidates.Count > 0 ? Candidates[0].Factor : null;

    /// <summary>確かめなくてよいほど、候補が絞れているか。</summary>
    public bool IsCertain => Candidates.Count > 0
        && Candidates[0].Score >= MinScore
        && (Candidates.Count == 1 || Candidates[0].Score - Candidates[1].Score >= MinMargin);
}

/// <summary>読み取った 1 人分。</summary>
/// <param name="CharacterCardId">緑因子から特定した育成ウマ娘。特定できなければ null。</param>
public sealed record ReadUma(IReadOnlyList<ReadFactor> Factors, int? CharacterCardId)
{
    /// <summary>名前の候補がある因子。</summary>
    public IReadOnlyList<Factor> ToFactors() =>
        [.. Factors.Where(f => f.Best is not null).Select(f => new Factor(f.Best!, f.Cell.Stars))];
}

/// <summary>レシート因子画像 1 枚の読み取り結果。</summary>
/// <param name="Self">本人。</param>
/// <param name="Parents">継承元。0〜2 人。</param>
public sealed record ReceiptReadResult(ReadUma Self, IReadOnlyList<ReadUma> Parents)
{
    /// <summary>所持のデータにする。画面で確かめ、直した後に使う。</summary>
    public OwnedUma ToOwned(int characterCardId, Guid id, DateTimeOffset now) => new()
    {
        Id = id,
        CharacterCardId = characterCardId,
        Factors = Self.ToFactors(),
        Parent1 = ToParent(0),
        Parent2 = ToParent(1),
        RegisteredAt = now,
    };

    private OwnedParent? ToParent(int index) =>
        index < Parents.Count ? new(Parents[index].CharacterCardId, Parents[index].ToFactors()) : null;
}

/// <summary>レシート因子メーカーで結合した画像(DMM 版の縦画面)を読み取る。</summary>
public sealed class ReceiptReader(FactorNameMatcher matcher, CardCatalog cards)
{
    /// <exception cref="InvalidDataException">因子の枠が見つからないか、1 枚に 3 人より多い。</exception>
    public ReceiptReadResult Read(PixelImage image, CancellationToken cancellationToken = default)
    {
        var layout = ReceiptLayout.Analyze(image);
        if (layout.Sections.Count is < 1 or > 3)
        {
            throw new InvalidDataException($"本人と継承元の区画が {layout.Sections.Count} 個見つかりました。");
        }

        ReadUma[] umas = [.. layout.Sections.Select(s => ReadSection(image, s, cancellationToken))];
        return new(umas[0], umas[1..]);
    }

    private ReadUma ReadSection(PixelImage image, IReadOnlyList<FactorCell> cells, CancellationToken cancellationToken)
    {
        ReadFactor[] factors = [.. cells
            .AsParallel().AsOrdered().WithCancellation(cancellationToken)
            .Select(cell =>
            {
                var text = TextMask.FromCell(image, cell);
                return new ReadFactor(cell, text, text is null ? [] : matcher.Match(text, cell.Color));
            })];
        var green = factors.FirstOrDefault(f => f.Cell.Color == FactorColor.Green)?.Best;
        return new(factors, green?.CharacterCardId is { } id ? cards.GetCharacter(id).Id : null);
    }
}
