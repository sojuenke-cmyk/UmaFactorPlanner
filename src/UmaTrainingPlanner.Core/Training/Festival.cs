using UmaTrainingPlanner.Core.Cards;

namespace UmaTrainingPlanner.Core.Training;

/// <summary>駿大祭の教えの種類。</summary>
public enum TeachingKind { Bond, Specialty, Hint, Assist, Energy, Focus, Diligence, Cooperation, Fortitude, Dual }

/// <summary>教えの効果の種類。値は %。</summary>
public enum TeachingEffect
{
    /// <summary>友情ボーナス。</summary>
    Friendship,

    /// <summary>演目稽古の友情ボーナス。</summary>
    PracticeFriendship,

    /// <summary>友情トレーニングでないときのトレーニング効果。</summary>
    NonFriendshipEffect,

    /// <summary>演目稽古のトレーニング効果。</summary>
    PracticeEffect,

    /// <summary>メインの能力の獲得量。</summary>
    Main,

    /// <summary>演目稽古の、メインの能力の獲得量。</summary>
    PracticeMain,

    /// <summary>サブの能力の獲得量。</summary>
    Sub,

    /// <summary>獲得上限。</summary>
    Cap,

    /// <summary>体力消費ダウン。</summary>
    EnergyDown,

    /// <summary>演目稽古の体力消費ダウン。</summary>
    PracticeEnergyDown,
}

/// <summary>教え。</summary>
/// <param name="Effects">演目 Lv1 からの効果。トレーニングの上昇量に関わるものだけ。</param>
/// <param name="Transformed">別の教えに転成した後も残る効果。転成元にできなければ null。</param>
public sealed record Teaching(
    TeachingKind Id, string Name, IReadOnlyDictionary<TeachingEffect, IReadOnlyList<int>> Effects,
    IReadOnlyDictionary<TeachingEffect, int>? Transformed = null);

/// <summary>演目。担当は、サポートカードの得意トレーニングで決まる。</summary>
/// <param name="LinkCharacterIds">得意トレーニングによらず、必ず担当するウマ娘。</param>
/// <param name="Overflow">担当が溢れたときの割り振り先。</param>
public sealed record Performance(
    TrainingType Type, string Name, IReadOnlyList<int> LinkCharacterIds, IReadOnlyList<TrainingType> Overflow);

/// <summary>演目稽古の、演目 Lv ごとの効果。</summary>
/// <param name="AllTypeSkillPointEffect">編成の種類が揃っているときの、スキルポイントのトレーニング効果。</param>
public sealed record PracticeEffects(
    IReadOnlyList<int> Friendship, IReadOnlyList<int> AllTypeSkillPointEffect,
    IReadOnlyList<int> AllTypeStatusCap, IReadOnlyList<int> AllTypeSkillPointCap);

/// <summary>発表会の結果で付く友情ボーナス。</summary>
public sealed record FestivalBonus(string Name, int Friendship);

/// <summary>駿大祭の決まり。</summary>
/// <param name="AllTypeCount">演目稽古の追加の効果に要る、編成の種類の数。</param>
/// <param name="SupportingTrainingEffect">「助力の支え」のトレーニング効果。</param>
/// <param name="PracticeStatusUp">演目稽古で、どの能力にも加わる量。</param>
public sealed record FestivalRules(
    int ScenarioId, int AllTypeCount, int MaxSupportsPerPerformance, int SupportingTrainingEffect, int PracticeStatusUp,
    PracticeEffects Practice, IReadOnlyList<Performance> Performances, IReadOnlyList<FestivalBonus> Bonuses, IReadOnlyList<Teaching> Teachings)
{
    /// <summary>演目 Lv の上限。</summary>
    public int MaxLevel => Practice.Friendship.Count;

    public Teaching Get(TeachingKind kind) => Teachings.First(t => t.Id == kind);

    /// <summary>
    /// 編成の担当の見込み。リンクするウマ娘、得意トレーニングの順に決め、溢れたら割り振り先に回す。
    /// 友人とグループは担当しない。ゲームで決まるものと違うことがある。
    /// </summary>
    public IReadOnlyList<TrainingType?> Assign(IReadOnlyList<SupportCard> cards)
    {
        var result = new TrainingType?[cards.Count];
        for (var i = 0; i < cards.Count; i++)
        {
            result[i] = Performances.FirstOrDefault(p => p.LinkCharacterIds.Intersect(cards[i].CharacterIds).Any())?.Type;
        }

        for (var i = 0; i < cards.Count; i++)
        {
            if (result[i] is null && cards[i].Type.GetTraining() is { } own)
            {
                result[i] = Performances.First(p => p.Type == own).Overflow.Prepend(own)
                    .Cast<TrainingType?>()
                    .FirstOrDefault(t => result.Count(r => r == t) < MaxSupportsPerPerformance) ?? own;
            }
        }

        return result;
    }
}

/// <summary>演目に割り当てた教え。</summary>
/// <param name="TransformedFrom">転成元の教え。無ければ null。</param>
public sealed record TeachingSlot(TeachingKind Kind, TeachingKind? TransformedFrom = null);

/// <summary>駿大祭の進み具合。</summary>
public sealed record FestivalState
{
    /// <summary>演目 Lv。無ければ 1。</summary>
    public IReadOnlyDictionary<TrainingType, int> Levels { get; init; } = new Dictionary<TrainingType, int>();

    public IReadOnlyDictionary<TrainingType, TeachingSlot> Teachings { get; init; } = new Dictionary<TrainingType, TeachingSlot>();

    /// <summary>発表会の結果で付く友情ボーナス。</summary>
    public int BonusFriendship { get; init; }

    /// <summary>「助力の支え」が働いているか。</summary>
    public bool IsSupporting { get; init; }

    public int GetLevel(TrainingType type) => Levels.GetValueOrDefault(type, 1);
}
