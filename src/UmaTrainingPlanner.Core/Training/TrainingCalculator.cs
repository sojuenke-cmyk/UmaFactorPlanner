using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Racing;

namespace UmaTrainingPlanner.Core.Training;

/// <summary>編成のサポートカード 1 枚。</summary>
/// <param name="Stage">性能解放の段階。0 が無凸、4 が完凸。</param>
/// <param name="Bond">絆ゲージ。</param>
/// <param name="IsPassionate">グループの、友情トレーニングが起きる状態(情熱など)か。</param>
/// <param name="Performance">駿大祭の担当演目。無ければ null。</param>
public sealed record TrainingSupport(
    SupportCard Card, int Stage = SupportPerformance.MaxStage, int Bond = 100, bool IsPassionate = false, TrainingType? Performance = null)
{
    /// <summary>そのトレーニングで友情トレーニングが起きるか。</summary>
    public bool IsFriendship(TrainingType training, int requiredBond) => Card.Type switch
    {
        SupportType.Friend => false,
        SupportType.Group => IsPassionate,
        var type => Bond >= requiredBond && type.GetTraining() == training,
    };
}

/// <summary>1 回のトレーニング。</summary>
public sealed record TrainingRequest
{
    public required int ScenarioId { get; init; }

    public required TrainingType Type { get; init; }

    public required TrainingOption Option { get; init; }

    /// <summary>参加するサポートカード。</summary>
    public IReadOnlyList<TrainingSupport> Supports { get; init; } = [];

    /// <summary>編成の外の参加者。駿大祭では担当演目、ほかでは null。</summary>
    public IReadOnlyList<TrainingType?> Guests { get; init; } = [];

    /// <summary>育成ウマ娘の成長率。</summary>
    public StatValues Growth { get; init; } = new(0, 0, 0, 0, 0);

    public Mood Mood { get; init; } = Mood.Great;

    /// <summary>固有効果の条件。トレーニングと参加者に関わる項目は、計算のときに決める。</summary>
    public TrainingSituation Situation { get; init; } = new();

    /// <summary>駿大祭の進み具合。</summary>
    public FestivalState Festival { get; init; } = new();
}

/// <summary>トレーニングの結果。</summary>
/// <param name="Base">下段。サポートカードなどによる上昇。</param>
/// <param name="Scenario">上段。シナリオによる上昇。</param>
/// <param name="Energy">体力の増減。</param>
/// <param name="IsFriendship">友情トレーニングか。</param>
public sealed record TrainingResult(TrainingGains Base, TrainingGains Scenario, int Energy, bool IsFriendship)
{
    public TrainingGains Total => Base + Scenario;
}

/// <summary>トレーニングが成功したときの上昇量を計算する。シナリオの効果は、駿大祭だけを扱う。</summary>
public sealed class TrainingCalculator(TrainingCatalog catalog)
{
    /// <summary>計算の誤差で 1 小さくなるのを防ぐ。</summary>
    private const double Tolerance = 0.0002;

    private const int SkillPointIndex = 5;

    public TrainingResult Calculate(TrainingRequest request)
    {
        var rules = catalog.Rules;
        var isFriendship = request.Supports.Any(s => s.IsFriendship(request.Type, rules.FriendshipBond));
        var situation = request.Situation with
        {
            Training = request.Type,
            TrainingLevel = GetLevel(request),
            Participants = request.Supports.Count,
            IsFriendship = isFriendship,
        };

        int Sum(int type) => request.Supports.Sum(s => GetEffect(s, type, situation));
        var friendship = request.Supports
            .Where(s => s.IsFriendship(request.Type, rules.FriendshipBond))
            .Aggregate(1.0, (rate, s) => rate * SupportPerformance.GetFriendship(s.Card, s.Stage, s.Bond, situation));
        var common = friendship
            * (1 + rules.MoodRates[request.Mood] / 100.0 * Rate(Sum(SupportEffectTypes.Mood)))
            * Rate(Sum(SupportEffectTypes.Training))
            * Rate((request.Supports.Count + request.Guests.Count) * rules.MemberRate);

        int Get(int index)
        {
            // 基本の値が無い能力は、ボーナスがあっても上がらない。
            if (request.Option.Gains[index] is not (> 0 and var value))
            {
                return 0;
            }

            var bonus = index == SkillPointIndex ? SupportEffectTypes.SkillPoint : SupportEffectTypes.Speed + index;
            var growth = index == SkillPointIndex ? 0 : GetGrowth(request.Growth, (TrainingType)index);
            return (int)Math.Min(rules.Cap, (value + Sum(bonus)) * Rate(growth) * common + Tolerance);
        }

        var gains = new TrainingGains(Get(0), Get(1), Get(2), Get(3), Get(4), Get(SkillPointIndex));
        var isFestival = request.ScenarioId == catalog.Festival.ScenarioId;
        var teachings = isFestival ? GetTeachings(request) : [];
        return new(
            gains,
            isFestival ? GetFestivalGains(request, gains, isFriendship, teachings) : default,
            GetEnergy(request, situation, teachings),
            isFriendship);
    }

    private static double Rate(int percent) => 1 + percent / 100.0;

    private static int GetGrowth(StatValues growth, TrainingType type) => type switch
    {
        TrainingType.Speed => growth.Speed,
        TrainingType.Stamina => growth.Stamina,
        TrainingType.Power => growth.Power,
        TrainingType.Guts => growth.Guts,
        _ => growth.Wisdom,
    };

    /// <summary>演目稽古の Lv は、演目 Lv になる。</summary>
    private static int GetLevel(TrainingRequest request) =>
        request.Option.IsPractice ? request.Festival.GetLevel(request.Type) : request.Option.Level;

    private static int GetEffect(TrainingSupport support, int type, TrainingSituation situation) =>
        SupportPerformance.GetTotal(support.Card, support.Stage, type, support.Bond, situation);

    private int GetEnergy(TrainingRequest request, TrainingSituation situation, IReadOnlyDictionary<TeachingEffect, int> teachings)
    {
        var energy = request.Option.Energy;
        if (energy >= 0)
        {
            return energy + request.Supports
                .Where(s => s.IsFriendship(request.Type, catalog.Rules.FriendshipBond))
                .Sum(s => GetEffect(s, SupportEffectTypes.WisdomRecovery, situation));
        }

        var down = request.Supports.Sum(s => GetEffect(s, SupportEffectTypes.EnergyDown, situation))
            + teachings.GetValueOrDefault(TeachingEffect.EnergyDown)
            + (request.Option.IsPractice ? teachings.GetValueOrDefault(TeachingEffect.PracticeEnergyDown) : 0);
        return energy - (int)(energy * Math.Min(100, down) / 100.0);
    }

    /// <summary>参加者の担当演目に割り当てた教えの、効果の合計。</summary>
    private Dictionary<TeachingEffect, int> GetTeachings(TrainingRequest request)
    {
        var result = new Dictionary<TeachingEffect, int>();
        foreach (var performance in request.Supports.Select(s => s.Performance).Concat(request.Guests).OfType<TrainingType>())
        {
            if (!request.Festival.Teachings.TryGetValue(performance, out var slot))
            {
                continue;
            }

            var level = request.Festival.GetLevel(performance);
            foreach (var (effect, values) in catalog.Festival.Get(slot.Kind).Effects)
            {
                result[effect] = result.GetValueOrDefault(effect) + values[Math.Clamp(level, 1, values.Count) - 1];
            }

            if (slot.TransformedFrom is { } from)
            {
                foreach (var (effect, value) in catalog.Festival.Get(from).Transformed ?? new Dictionary<TeachingEffect, int>())
                {
                    result[effect] = result.GetValueOrDefault(effect) + value;
                }
            }
        }

        return result;
    }

    private TrainingGains GetFestivalGains(
        TrainingRequest request, TrainingGains gains, bool isFriendship, IReadOnlyDictionary<TeachingEffect, int> teachings)
    {
        var rules = catalog.Festival;
        int Of(TeachingEffect effect) => teachings.GetValueOrDefault(effect);
        var isPractice = request.Option.IsPractice;
        var friendship = isFriendship ? request.Festival.BonusFriendship + Of(TeachingEffect.Friendship) : 0;
        var training = (request.Festival.IsSupporting ? rules.SupportingTrainingEffect : 0)
            + (isFriendship ? 0 : Of(TeachingEffect.NonFriendshipEffect));
        var main = Of(TeachingEffect.Main);
        var statusCap = catalog.Rules.Cap + Of(TeachingEffect.Cap);
        var skillPointCap = statusCap;
        var skillPoint = 0;
        if (isPractice)
        {
            var index = Math.Clamp(request.Festival.GetLevel(request.Type), 1, rules.MaxLevel) - 1;
            friendship += isFriendship ? rules.Practice.Friendship[index] + Of(TeachingEffect.PracticeFriendship) : 0;
            training += Of(TeachingEffect.PracticeEffect);
            main += Of(TeachingEffect.PracticeMain);
            if (request.Situation.DeckTypes.Distinct().Count() >= rules.AllTypeCount)
            {
                skillPoint = rules.Practice.AllTypeSkillPointEffect[index];
                statusCap += rules.Practice.AllTypeStatusCap[index];
                skillPointCap += rules.Practice.AllTypeSkillPointCap[index];
            }
        }

        // 割合は整数のまま掛け、最後に切り捨てる。
        int Up(int value, int trainingRate, int mainRate, int cap) =>
            (int)Math.Min(cap, (long)value * (100 + friendship) * (100 + trainingRate) * (100 + mainRate) / 1_000_000 - value);
        int Stat(int value, TrainingType type) =>
            (type == request.Type ? Up(value, training, main, statusCap) : Up(value, training + Of(TeachingEffect.Sub), 0, statusCap))
            + (isPractice ? rules.PracticeStatusUp : 0);
        return new(
            Stat(gains.Speed, TrainingType.Speed), Stat(gains.Stamina, TrainingType.Stamina), Stat(gains.Power, TrainingType.Power),
            Stat(gains.Guts, TrainingType.Guts), Stat(gains.Wisdom, TrainingType.Wisdom),
            Up(gains.SkillPoint, training + skillPoint, 0, skillPointCap));
    }
}
