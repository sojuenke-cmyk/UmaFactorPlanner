using System.Globalization;
using UmaTrainingPlanner.Core.Skills;

namespace UmaTrainingPlanner.Core.Evaluation;

/// <summary>発動できる順位。</summary>
/// <param name="Ranks">順位。小さい順。</param>
/// <param name="IsKept">その順位を保ち続ける必要があるか。</param>
public sealed record RankRange(IReadOnlyList<int> Ranks, bool IsKept);

/// <summary>順位の条件。</summary>
/// <param name="groups">コースで満たしうる条件。外側が「または」、内側が「かつ」。</param>
public sealed class RankCondition(IReadOnlyList<IReadOnlyList<ConditionTerm>> groups)
{
    /// <summary>チャンピオンズミーティングの人数。</summary>
    public const int ChampionsMeetingRunners = 9;

    /// <summary>リーグ オブ ヒーローズの人数。</summary>
    public const int LeagueOfHeroesRunners = 12;

    /// <summary>発動できる順位。順位を問わなければ null。</summary>
    /// <param name="runners">出走する人数。</param>
    public RankRange? Get(int runners)
    {
        var all = Enumerable.Range(1, runners).ToArray();
        int[] ranks = [.. all.Where(r => groups.Any(g => g.All(t => Matches(t, r, runners))))];
        var isKept = groups.Any(g => g.Any(IsKeep));
        return groups.Count == 0 || (ranks.Length == all.Length && !isKept) ? null : new(ranks, isKept);
    }

    /// <summary>割合を順位に直す。最も近い整数にし、ちょうど半分は大きい方にする。</summary>
    public static int ToRank(double rate, int runners) =>
        (int)decimal.Round((decimal)rate * runners / 100, MidpointRounding.AwayFromZero);

    private static bool Matches(ConditionTerm term, int rank, int runners)
    {
        if (term.Name == "order")
        {
            return SkillConditionMath.Compare(rank, term.Operator, term.Value);
        }

        if (term.Name == "order_rate")
        {
            return SkillConditionMath.Compare(rank, term.Operator, ToRank(term.Value, runners));
        }

        // 保ち続ける条件。in は割合以内、out は割合以降。
        return !IsKeep(term)
            || (GetKeptRate(term.Name, "order_rate_in") is { } inside ? rank <= ToRank(inside, runners)
                : rank >= ToRank(GetKeptRate(term.Name, "order_rate_out")!.Value, runners));
    }

    private static bool IsKeep(ConditionTerm term) =>
        term is { Operator: ConditionOperator.Equal, Value: 1 }
        && (GetKeptRate(term.Name, "order_rate_in") ?? GetKeptRate(term.Name, "order_rate_out")) is not null;

    private static int? GetKeptRate(string name, string prefix) =>
        name.StartsWith(prefix, StringComparison.Ordinal) && name.EndsWith("_continue", StringComparison.Ordinal)
        && int.TryParse(name.AsSpan(prefix.Length, name.Length - prefix.Length - "_continue".Length), CultureInfo.InvariantCulture, out var rate)
            ? rate : null;
}
