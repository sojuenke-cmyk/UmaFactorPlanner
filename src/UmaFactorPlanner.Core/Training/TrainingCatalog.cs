using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Racing;

namespace UmaFactorPlanner.Core.Training;

/// <summary>トレーニングの種類。</summary>
public enum TrainingType { Speed, Stamina, Power, Guts, Wisdom }

/// <summary>トレーニングで上がる量。</summary>
public readonly record struct TrainingGains(int Speed, int Stamina, int Power, int Guts, int Wisdom, int SkillPoint)
{
    /// <summary>5 つの基礎能力の合計。</summary>
    public int StatTotal => Speed + Stamina + Power + Guts + Wisdom;

    public static TrainingGains operator +(TrainingGains x, TrainingGains y) => new(
        x.Speed + y.Speed, x.Stamina + y.Stamina, x.Power + y.Power, x.Guts + y.Guts, x.Wisdom + y.Wisdom, x.SkillPoint + y.SkillPoint);
}

/// <summary>トレーニングの Lv や時期ごとの、基本の上昇量。</summary>
/// <param name="Level">固有効果などで使う、トレーニングの Lv。</param>
/// <param name="Gains">スピード、スタミナ、パワー、根性、賢さ、スキルポイント、体力の順。</param>
/// <param name="IsPractice">駿大祭の演目稽古か。</param>
public sealed record TrainingOption(string Name, int Level, IReadOnlyList<int> Gains, bool IsPractice = false)
{
    /// <summary>体力の増減。</summary>
    public int Energy => Gains[6];
}

/// <summary>1 種類のトレーニングの選択肢。</summary>
public sealed record TrainingOptions(TrainingType Type, IReadOnlyList<TrainingOption> Options);

/// <summary>育成シナリオのトレーニング。</summary>
public sealed record ScenarioTraining(int ScenarioId, IReadOnlyList<TrainingOptions> Trainings)
{
    public IReadOnlyList<TrainingOption> Get(TrainingType type) => Trainings.First(t => t.Type == type).Options;
}

/// <summary>シナリオによらない決まり。割合はすべて %。</summary>
/// <param name="Cap">1 回で上がる量の上限。</param>
/// <param name="MemberRate">参加者 1 人ごとの上昇。</param>
/// <param name="MaxMembers">1 か所に参加できる人数。</param>
/// <param name="FriendshipBond">友情トレーニングに要る絆。</param>
/// <param name="MoodRates">やる気ごとの上昇。</param>
public sealed record TrainingRules(
    int Cap, int MemberRate, int MaxMembers, int FriendshipBond, IReadOnlyDictionary<Mood, int> MoodRates);

/// <summary>シナリオのトレーニングの一覧。</summary>
public sealed class TrainingCatalog
{
    private readonly Dictionary<int, ScenarioTraining> _byId;

    public TrainingCatalog(TrainingData data)
    {
        Rules = data.Rules;
        Festival = data.Festival;
        _byId = data.Scenarios.ToDictionary(s => s.ScenarioId);
        if (data.Scenarios.Any(s => s.Trainings.Count != 5 || s.Trainings.Any(t => t.Options.Count == 0 || t.Options.Any(o => o.Gains.Count != 7))))
        {
            throw new InvalidDataException("トレーニングのデータの形が違います。");
        }
    }

    public TrainingRules Rules { get; }

    /// <summary>駿大祭の決まり。</summary>
    public FestivalRules Festival { get; }

    /// <summary>同梱データを読み込む。</summary>
    public static TrainingCatalog LoadDefault() => new(CoreJson.ReadData<TrainingData>("training.json"));

    public ScenarioTraining? Find(int scenarioId) => _byId.GetValueOrDefault(scenarioId);
}

/// <summary>トレーニングのデータ。</summary>
public sealed record TrainingData(TrainingRules Rules, FestivalRules Festival, IReadOnlyList<ScenarioTraining> Scenarios);

public static class TrainingTypes
{
    public static IReadOnlyList<TrainingType> All { get; } = Enum.GetValues<TrainingType>();

    /// <summary>得意トレーニング。友人とグループは null。</summary>
    public static TrainingType? GetTraining(this SupportType type) => type switch
    {
        SupportType.Speed => TrainingType.Speed,
        SupportType.Stamina => TrainingType.Stamina,
        SupportType.Power => TrainingType.Power,
        SupportType.Guts => TrainingType.Guts,
        SupportType.Wisdom => TrainingType.Wisdom,
        _ => null,
    };
}
