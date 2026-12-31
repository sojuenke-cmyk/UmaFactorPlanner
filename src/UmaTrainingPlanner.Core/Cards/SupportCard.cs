namespace UmaTrainingPlanner.Core.Cards;

/// <summary>サポートカードのレア度。</summary>
public enum SupportRarity { R, SR, SSR }

/// <summary>サポートカードのタイプ。</summary>
public enum SupportType { Speed, Stamina, Power, Guts, Wisdom, Friend, Group }

/// <summary>イベントの種類(連続・ランダム)。</summary>
public enum SupportEventKind { Chain, Random }

/// <summary>サポート効果。</summary>
/// <param name="Type">効果の種類。</param>
/// <param name="Label">効果の名前。</param>
/// <param name="ActiveLevel">効果が付く Lv。</param>
/// <param name="Values">Lv1 から 50 までの値。</param>
public sealed record SupportEffect(int Type, string Label, int ActiveLevel, IReadOnlyList<int> Values)
{
    public int GetValue(int level)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, Values.Count);
        return Values[level - 1];
    }
}

/// <summary>固有効果の 1 つ。</summary>
public sealed record UniqueEffectItem(int Type, string? Text, int? Value, string? Condition);

/// <summary>固有効果。</summary>
/// <param name="Parameters">計算に使う値。先頭は効果の種類で、100 以上は条件のあるもの。</param>
public sealed record SupportUniqueEffect(
    int Level, string? Title, string? Description, IReadOnlyList<UniqueEffectItem> Effects, IReadOnlyList<IReadOnlyList<int>> Parameters);

/// <summary>イベントの効果。</summary>
/// <param name="Type">効果の種類。</param>
/// <param name="Value">値。</param>
/// <param name="SkillId">得るスキルのヒント。</param>
/// <param name="Target">対象のウマ娘など。</param>
/// <param name="Note">文章でだけ表される効果や条件。</param>
public sealed record EventEffect(int Type, int Value, int? SkillId, int? Target, string? Note);

/// <summary>選択肢の結果。</summary>
public sealed record EventResult(int Pattern, IReadOnlyList<EventEffect> Effects);

public sealed record EventChoice(string Id, string Text, IReadOnlyList<EventResult> Results);

public sealed record SupportEvent(string Id, string Title, SupportEventKind Kind, IReadOnlyList<EventChoice> Choices)
{
    /// <summary>このイベントで得られるスキルのヒント。</summary>
    public IEnumerable<int> GetSkillIds() =>
        Choices.SelectMany(c => c.Results).SelectMany(r => r.Effects).Select(e => e.SkillId).OfType<int>().Distinct();
}

/// <summary>サポートカード。</summary>
public sealed record SupportCard
{
    public required int Id { get; init; }

    public required string Name { get; init; }

    public required string Title { get; init; }

    public required SupportRarity Rarity { get; init; }

    public required SupportType Type { get; init; }

    public required DateTimeOffset PublishedAt { get; init; }

    public required IReadOnlyList<int> CharacterIds { get; init; }

    public required IReadOnlyList<string> LinkScenarioIds { get; init; }

    public required IReadOnlyList<SupportEffect> Effects { get; init; }

    public SupportUniqueEffect? UniqueEffect { get; init; }

    /// <summary>トレーニングのヒントで得られるスキル。</summary>
    public required IReadOnlyList<int> HintSkillIds { get; init; }

    public required IReadOnlyList<SupportEvent> Events { get; init; }

    /// <summary>イベントで得られるスキル。</summary>
    public IEnumerable<int> GetEventSkillIds() => Events.SelectMany(e => e.GetSkillIds()).Distinct();
}
