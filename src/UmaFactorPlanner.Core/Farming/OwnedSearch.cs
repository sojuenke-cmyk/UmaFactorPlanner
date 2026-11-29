using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Factors;

namespace UmaFactorPlanner.Core.Farming;

/// <summary>
/// 所持の検索。空白で区切った語をすべて満たすものを探す。
/// 語はウマ娘の名前・二つ名・通称、メモ、因子名の一部。因子名に数字を続けると、その因子の星の合計の下限になる(例: ダート6)。
/// </summary>
public sealed class OwnedSearch(CardCatalog cards)
{
    /// <param name="includeParents">継承元の因子も含めるか。</param>
    public bool IsMatch(OwnedUma uma, string query, bool includeParents)
    {
        Factor[] factors = includeParents
            ? [.. uma.Factors, .. uma.Parent1?.Factors ?? [], .. uma.Parent2?.Factors ?? []]
            : [.. uma.Factors];
        var card = cards.GetCharacter(uma.CharacterCardId);
        return query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).All(term =>
            Contains(card.CharacterName, term)
            || Contains(card.Title, term)
            || Contains(card.CommonName, term)
            || Contains(uma.Note, term)
            || factors.Any(f => Contains(f.Definition.Name, term))
            || MatchesStars(factors, term));
    }

    private static bool Contains(string? text, string term) =>
        text?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;

    private static bool MatchesStars(Factor[] factors, string term)
    {
        var name = term.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        return name.Length > 0
            && name.Length < term.Length
            && int.TryParse(term[name.Length..], out var stars)
            && factors.Where(f => f.Definition.Name == name).Sum(f => f.Stars) >= stars;
    }
}
