using UmaTrainingPlanner.Core.Cards;

namespace UmaTrainingPlanner.Core.Training;

/// <summary>サポート効果の番号。</summary>
public static class SupportEffectTypes
{
    public const int Friendship = 1;
    public const int Mood = 2;
    public const int Speed = 3;
    public const int Stamina = 4;
    public const int Power = 5;
    public const int Guts = 6;
    public const int Wisdom = 7;
    public const int Training = 8;
    public const int InitialBond = 14;
    public const int RaceBonus = 15;
    public const int FanBonus = 16;
    public const int HintLevel = 17;
    public const int HintRate = 18;
    public const int Specialty = 19;
    public const int FailureDown = 27;
    public const int EnergyDown = 28;
    public const int SkillPoint = 30;
    public const int WisdomRecovery = 31;
    public const int AllStats = 41;
}

/// <summary>固有効果の条件になる、育成の状況。</summary>
public sealed record TrainingSituation
{
    /// <summary>残りの体力。</summary>
    public int Energy { get; init; } = 100;

    public int MaxEnergy { get; init; } = 100;

    public int Fans { get; init; }

    public int SpeedSkills { get; init; }

    public int AccelerationSkills { get; init; }

    public int RecoverySkills { get; init; }

    /// <summary>そのカードと行った、友情トレーニングの回数。</summary>
    public int FriendshipTrainings { get; init; }

    /// <summary>編成のサポートカードの種類。</summary>
    public IReadOnlyList<SupportType> DeckTypes { get; init; } = [];

    /// <summary>編成の絆の合計。</summary>
    public int TotalBond { get; init; }

    /// <summary>5 つのトレーニングの Lv の合計。</summary>
    public int TotalTrainingLevel { get; init; }

    /// <summary>行うトレーニング。</summary>
    public TrainingType Training { get; init; }

    public int TrainingLevel { get; init; } = 1;

    /// <summary>一緒にトレーニングする、編成のサポートカードの数(自分を含む)。</summary>
    public int Participants { get; init; } = 1;

    public bool IsFriendship { get; init; }

    public int GetSkillCount(int kind) => kind switch
    {
        1 => SpeedSkills,
        2 => AccelerationSkills,
        3 => RecoverySkills,
        _ => 0,
    };
}

/// <summary>サポートカードの、性能解放の段階ごとの性能。</summary>
public static class SupportPerformance
{
    /// <summary>性能解放の段階の上限(完凸)。0 が無凸。</summary>
    public const int MaxStage = 4;

    /// <summary>段階ごとの、効果の表の Lv。</summary>
    public static int GetLevel(SupportRarity rarity, int stage)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(stage);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(stage, MaxStage);
        return rarity switch { SupportRarity.SSR => 30, SupportRarity.SR => 25, _ => 20 } + stage * 5;
    }

    /// <summary>サポート効果。固有効果は含まない。</summary>
    public static int GetEffect(SupportCard card, int stage, int type) =>
        card.Effects.Where(e => e.Type == type).Sum(e => e.GetValue(GetLevel(card.Rarity, stage)));

    /// <summary>条件の無い固有効果。</summary>
    public static int GetFixedUnique(SupportCard card, int type) =>
        card.UniqueEffect?.Parameters.Where(p => p[0] == type).Sum(p => p[1]) ?? 0;

    /// <summary>条件のある固有効果。</summary>
    public static int GetConditionalUnique(SupportCard card, int type, int bond, TrainingSituation situation) =>
        card.UniqueEffect?.Parameters.Sum(p => GetConditional(card, p, type, bond, situation)) ?? 0;

    /// <summary>サポート効果と固有効果の合計。友情ボーナスは、足さずに掛けるので <see cref="GetFriendship"/> を使う。</summary>
    public static int GetTotal(SupportCard card, int stage, int type, int bond, TrainingSituation situation) =>
        GetEffect(card, stage, type)
        + GetFixedUnique(card, type)
        + GetConditionalUnique(card, type, bond, situation)
        + (type is >= SupportEffectTypes.Speed and <= SupportEffectTypes.Wisdom ? GetFixedUnique(card, SupportEffectTypes.AllStats) : 0);

    /// <summary>友情トレーニングの倍率。サポート効果と固有効果は、別々に掛かる。</summary>
    public static double GetFriendship(SupportCard card, int stage, int bond, TrainingSituation situation) =>
        (1 + GetEffect(card, stage, SupportEffectTypes.Friendship) / 100.0)
        * (1 + GetFixedUnique(card, SupportEffectTypes.Friendship) / 100.0)
        * (1 + GetConditionalUnique(card, SupportEffectTypes.Friendship, bond, situation) / 100.0);

    private static int GetConditional(SupportCard card, IReadOnlyList<int> p, int type, int bond, TrainingSituation s)
    {
        int At(int index) => index < p.Count ? p[index] : 0;
        bool Gives(int index) => At(index) == type
            || (At(index) == SupportEffectTypes.AllStats && type is >= SupportEffectTypes.Speed and <= SupportEffectTypes.Wisdom);
        const int Training = SupportEffectTypes.Training;
        return p[0] switch
        {
            // 絆が一定以上。
            101 when bond >= At(1) => (Gives(2) ? At(3) : 0) + (Gives(4) ? At(5) : 0),

            // 絆が一定以上で、得意トレーニングでない。
            102 when type == Training && bond >= At(1) && card.Type.GetTraining() != s.Training => At(2),

            // 編成の種類の数。
            103 when type == Training && s.DeckTypes.Distinct().Count() >= At(1) => At(2),

            // ファン数。
            104 when type == Training => Math.Min(At(2), s.Fans / At(1)),

            // 友情トレーニングの回数。
            106 when Gives(2) => Math.Min(At(1), s.FriendshipTrainings) * At(3),

            // 体力が少ないほど大きい。
            107 when Gives(1) => Math.Max(0, At(4) - (int)((Math.Max(At(3), s.Energy) - At(3)) * At(4) / 100.0)),

            // 体力の最大値。
            108 when Gives(1) => Math.Min(At(5), (int)((s.MaxEnergy - At(2)) * At(3) / 100.0 + At(4))),

            // 絆の合計。
            109 when Gives(1) => s.TotalBond / At(2),

            // 一緒にトレーニングする人数。
            110 when Gives(1) => s.Participants * At(2),

            // トレーニングの Lv。
            111 when Gives(1) => Math.Min(5, s.TrainingLevel) * At(2),

            // 友情トレーニング。
            113 when Gives(1) && s.IsFriendship => At(2),

            // 体力が多いほど大きい。
            114 when Gives(1) => Math.Max(0, At(3) - Math.Max(0, (100 - s.Energy) / At(2))),

            // 持っているスキルの数。
            116 when Gives(2) => At(3) * Math.Min(s.GetSkillCount(At(1)), At(4)),

            // トレーニングの Lv の合計。
            117 when Gives(1) => Math.Min(At(3), s.TotalTrainingLevel),

            // 編成の種類に応じた能力ボーナス。友人とグループはスキルポイント。
            120 when bond >= At(2) => Math.Min(At(4), s.DeckTypes.Count(t => GetBonusType(t) == type)),
            _ => 0,
        };
    }

    private static int GetBonusType(SupportType type) => type.GetTraining() is { } training
        ? SupportEffectTypes.Speed + (int)training
        : SupportEffectTypes.SkillPoint;
}
