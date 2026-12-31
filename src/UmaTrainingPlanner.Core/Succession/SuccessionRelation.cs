namespace UmaTrainingPlanner.Core.Succession;

/// <summary>相性の元になる関係性グループ。</summary>
public sealed record SuccessionRelation
{
    public required int Type { get; init; }

    /// <summary>グループの名前。分からなければ null。</summary>
    public string? Name { get; init; }

    /// <summary>所属するウマ娘が揃ったときの点。</summary>
    public required int Point { get; init; }

    /// <summary>所属するウマ娘。</summary>
    public required IReadOnlyList<int> CharacterIds { get; init; }
}
