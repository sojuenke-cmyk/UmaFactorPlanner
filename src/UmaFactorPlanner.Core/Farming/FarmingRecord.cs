using UmaFactorPlanner.Core.Factors;

namespace UmaFactorPlanner.Core.Farming;

/// <summary>1 周の記録。</summary>
public sealed record FarmingRecord
{
    public required Guid Id { get; init; }

    /// <summary>周回の計画。計画なしの記録なら null。</summary>
    public Guid? PlanId { get; init; }

    public required DateTimeOffset RecordedAt { get; init; }

    public required int CharacterCardId { get; init; }

    /// <summary>育成シナリオの名前。</summary>
    public string Scenario { get; init; } = "";

    /// <summary>再獲得を行った回数。</summary>
    public int Redraws { get; init; }

    /// <summary>最後に選んだ因子。</summary>
    public required IReadOnlyList<Factor> Factors { get; init; }

    public string Note { get; init; } = "";
}

/// <summary>継承元 1 人の因子。</summary>
/// <param name="CharacterCardId">緑因子などから特定できなければ null。</param>
public sealed record OwnedParent(int? CharacterCardId, IReadOnlyList<Factor> Factors);

/// <summary>所持している継承ウマ娘。</summary>
public sealed record OwnedUma
{
    public required Guid Id { get; init; }

    public required int CharacterCardId { get; init; }

    public required IReadOnlyList<Factor> Factors { get; init; }

    public OwnedParent? Parent1 { get; init; }

    public OwnedParent? Parent2 { get; init; }

    public int? Score { get; init; }

    public string Note { get; init; } = "";

    /// <summary>周回の記録から登録したときの記録。</summary>
    public Guid? RecordId { get; init; }

    public required DateTimeOffset RegisteredAt { get; init; }

    /// <summary>周回の記録から作る。継承元は、計画の因子設計図の親。</summary>
    public static OwnedUma FromRecord(FarmingRecord record, FarmingPlan? plan, Guid id, DateTimeOffset now) => new()
    {
        Id = id,
        CharacterCardId = record.CharacterCardId,
        Factors = record.Factors,
        Parent1 = ToParent(plan?.Pedigree.Parent1),
        Parent2 = ToParent(plan?.Pedigree.Parent2),
        RecordId = record.Id,
        RegisteredAt = now,
    };

    private static OwnedParent? ToParent(Succession.PedigreeNode? node) =>
        node is null ? null : new(node.CharacterCardId, node.Factors);
}

/// <summary>計画の実績と試算。</summary>
/// <param name="Runs">周回数。</param>
/// <param name="Draws">再獲得を含む獲得の回数。</param>
/// <param name="Successes">目標を満たした周回数。</param>
/// <param name="ExpectedSuccesses">試算から期待される、目標を満たす周回数。</param>
public sealed record FarmingProgress(int Runs, int Draws, int Successes, double ExpectedSuccesses)
{
    /// <summary>1 周あたりの実績。記録が無ければ null。</summary>
    public double? ActualRate => Runs == 0 ? null : (double)Successes / Runs;

    /// <summary>計画の記録を集計する。試算は、決めた上限まで再獲得するとした値を使う。</summary>
    public static FarmingProgress Create(FarmingPlan plan, FarmingEstimate estimate, IEnumerable<FarmingRecord> records)
    {
        var own = records.Where(r => r.PlanId == plan.Id).ToArray();
        return new(
            own.Length,
            own.Sum(r => r.Redraws + 1),
            own.Count(r => plan.Goal.IsAchieved(r.Factors)),
            own.Length * estimate.RunRate);
    }
}
