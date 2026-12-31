using UmaTrainingPlanner.Core.Racing;

namespace UmaTrainingPlanner.Core.Cards;

/// <summary>5 つの基礎能力の値。</summary>
public sealed record StatValues(int Speed, int Stamina, int Power, int Guts, int Wisdom);

/// <summary>星ごとの初期能力。</summary>
public sealed record StarStats(int Star, int Speed, int Stamina, int Power, int Guts, int Wisdom);

/// <summary>バ場・距離・脚質の適性。</summary>
public sealed record CardAptitudes
{
    public required Aptitude Turf { get; init; }

    public required Aptitude Dirt { get; init; }

    public required Aptitude Short { get; init; }

    public required Aptitude Mile { get; init; }

    public required Aptitude Middle { get; init; }

    public required Aptitude Long { get; init; }

    /// <summary>逃げ。</summary>
    public required Aptitude Runner { get; init; }

    /// <summary>先行。</summary>
    public required Aptitude Leader { get; init; }

    /// <summary>差し。</summary>
    public required Aptitude Betweener { get; init; }

    /// <summary>追込。</summary>
    public required Aptitude Chaser { get; init; }

    public Aptitude Get(AptitudeKind kind) => kind switch
    {
        AptitudeKind.Turf => Turf,
        AptitudeKind.Dirt => Dirt,
        AptitudeKind.Runner => Runner,
        AptitudeKind.Leader => Leader,
        AptitudeKind.Betweener => Betweener,
        AptitudeKind.Chaser => Chaser,
        AptitudeKind.Short => Short,
        AptitudeKind.Mile => Mile,
        AptitudeKind.Middle => Middle,
        AptitudeKind.Long => Long,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public Aptitude Get(Surface surface) => surface == Surface.Turf ? Turf : Dirt;

    public Aptitude Get(DistanceCategory distance) => distance switch
    {
        DistanceCategory.Sprint => Short,
        DistanceCategory.Mile => Mile,
        DistanceCategory.Medium => Middle,
        _ => Long,
    };

    /// <summary>脚質の適性。大逃げは逃げの適性を使う。</summary>
    public Aptitude Get(Strategy strategy) => strategy switch
    {
        Strategy.Runaway or Strategy.FrontRunner => Runner,
        Strategy.PaceChaser => Leader,
        Strategy.LateSurger => Betweener,
        _ => Chaser,
    };
}

/// <summary>覚醒で得るスキル。覚醒 Lv は 2〜5 で、一部の育成ウマ娘だけ 6・7 もある。</summary>
public sealed record AwakeningSkill(int Level, int SkillId);

/// <summary>育成ウマ娘。</summary>
public sealed record CharacterCard
{
    public required int Id { get; init; }

    /// <summary>ウマ娘の ID。衣装違いで共通。</summary>
    public required int CharacterId { get; init; }

    public required string CharacterName { get; init; }

    /// <summary>二つ名。</summary>
    public required string Title { get; init; }

    /// <summary>通称。</summary>
    public string? CommonName { get; init; }

    /// <summary>勝負服の ID。画像の取得に使う。</summary>
    public required int DressId { get; init; }

    /// <summary>初期の星。</summary>
    public required int Rarity { get; init; }

    public required DateTimeOffset PublishedAt { get; init; }

    public required bool Limited { get; init; }

    /// <summary>成長率(%)。</summary>
    public required StatValues Growth { get; init; }

    public required CardAptitudes Aptitudes { get; init; }

    public required IReadOnlyList<StarStats> BaseStats { get; init; }

    /// <summary>固有スキル。星 1・2 の版がある場合は 2 つ。</summary>
    public required IReadOnlyList<int> UniqueSkillIds { get; init; }

    public required IReadOnlyList<int> InitialSkillIds { get; init; }

    public required IReadOnlyList<AwakeningSkill> AwakeningSkills { get; init; }
}
