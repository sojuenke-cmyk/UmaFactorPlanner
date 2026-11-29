using System.Text.Json.Serialization;

namespace UmaFactorPlanner.Core.Cards;

/// <summary>育成イベントの種類。</summary>
public enum TrainingEventSection
{
    /// <summary>ランダムイベント。</summary>
    Random,

    /// <summary>勝負服イベント。</summary>
    Outfit,

    /// <summary>おでかけの後のイベント。</summary>
    Outing,

    /// <summary>時期の決まったイベント。</summary>
    Fixed,

    /// <summary>目標レースの後のイベント。</summary>
    GoalRace,

    /// <summary>目標以外のレースの後のイベント。</summary>
    OtherRace,

    /// <summary>条件を満たすと起きるなどの特殊イベント。</summary>
    Special,

    /// <summary>レースの後に起きるイベント(レースを問わない)。切れ者だけで使う。</summary>
    AfterRace,

    /// <summary>覚醒 Lv7 で起きる専用イベント。</summary>
    Awakening,
}

/// <summary>元の情報がどこまで書かれているか。</summary>
public enum TrainingEventStatus
{
    /// <summary>書かれている。</summary>
    Filled,

    /// <summary>一部だけ書かれている。</summary>
    Partial,

    /// <summary>書かれていない。</summary>
    Empty,
}

/// <summary>育成イベントで得るスキルのヒント。</summary>
/// <param name="Section">イベントの種類。</param>
/// <param name="Event">イベント名。</param>
/// <param name="Choice">選択肢や条件。無ければ空。</param>
/// <param name="SkillId">スキル。</param>
/// <param name="HintLevel">ヒントの Lv。スキルを直接得るなら 0。</param>
/// <param name="Detail">イベントの効果。</param>
/// <param name="IsChance">同じ選択肢でも、得られないことがあるか。</param>
public sealed record TrainingEventSkill(
    TrainingEventSection Section, string Event, string Choice, int SkillId, int HintLevel, string Detail, bool IsChance = false);

/// <summary>「切れ者」を得られるイベント。</summary>
/// <param name="Section">イベントの種類。</param>
/// <param name="Event">イベント名。未確認なら空。</param>
/// <param name="Choice">選択肢や条件。無ければ空。</param>
/// <param name="IsChance">その結果になっても、得られるかが確率か。</param>
/// <param name="Detail">イベントの効果の全文。</param>
/// <param name="Sources">情報源。</param>
public sealed record FastLearnerEvent(
    TrainingEventSection Section, string Event, string Choice, bool IsChance, string Detail, IReadOnlyList<string> Sources);

/// <summary>固有のイベントでの「切れ者」の取りやすさ。</summary>
public enum FastLearnerChance
{
    /// <summary>固有のイベントでは取れない(全員に共通のイベントだけ)。</summary>
    None,

    /// <summary>取れることがある。</summary>
    Chance,

    /// <summary>覚醒 Lv7 や選択肢の成功など、条件を満たせば取れる。</summary>
    Conditional,
}

/// <summary>1 人の育成ウマ娘の育成イベント。</summary>
public sealed record CardTrainingEvents
{
    public required int CardId { get; init; }

    public required TrainingEventStatus Status { get; init; }

    public required IReadOnlyList<TrainingEventSkill> Skills { get; init; }

    /// <summary>固有のイベントで「切れ者」を得られるもの。全員に共通のランダムイベントは含まない。</summary>
    public required IReadOnlyList<FastLearnerEvent> FastLearner { get; init; }

    /// <summary>固有のイベントで「切れ者」を取れるキャラか。</summary>
    [JsonIgnore]
    public bool IsFastLearner => FastLearner.Count > 0;

    /// <summary>レースの後に起きるイベントで「切れ者」を取れるキャラか。</summary>
    [JsonIgnore]
    public bool IsAfterRaceFastLearner => FastLearner.Any(e => e.Section == TrainingEventSection.AfterRace);

    [JsonIgnore]
    public FastLearnerChance FastLearnerChance =>
        !IsFastLearner ? FastLearnerChance.None
        : FastLearner.Any(e => !e.IsChance) ? FastLearnerChance.Conditional
        : FastLearnerChance.Chance;
}

/// <summary>育成イベントの一覧と検索。</summary>
public sealed class TrainingEventCatalog
{
    private readonly Dictionary<int, CardTrainingEvents> _byCard;
    private readonly ILookup<int, CardTrainingEvents> _bySkill;

    private TrainingEventCatalog(IReadOnlyList<CardTrainingEvents> cards)
    {
        Cards = cards;
        _byCard = cards.ToDictionary(c => c.CardId);
        _bySkill = cards.SelectMany(c => c.Skills.Select(s => s.SkillId).Distinct().Select(id => (id, c)))
            .ToLookup(x => x.id, x => x.c);
    }

    public IReadOnlyList<CardTrainingEvents> Cards { get; }

    /// <summary>同梱データを読み込む。</summary>
    public static TrainingEventCatalog LoadDefault() =>
        new(CoreJson.ReadEmbedded<CardTrainingEvents[]>("training-events.json"));

    public CardTrainingEvents Get(int cardId) => _byCard[cardId];

    /// <summary>育成イベントでそのスキルのヒントを得られる育成ウマ娘。</summary>
    public IEnumerable<CardTrainingEvents> GetBySkill(int skillId) => _bySkill[skillId];

    /// <summary>固有のイベントで「切れ者」を得られる育成ウマ娘。</summary>
    public IEnumerable<CardTrainingEvents> GetFastLearners() => Cards.Where(c => c.IsFastLearner);
}
