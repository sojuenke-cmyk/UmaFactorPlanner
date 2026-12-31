using System.Text.Json.Serialization;
using UmaTrainingPlanner.Core.Racing;

namespace UmaTrainingPlanner.Core.Skills;

/// <summary>スキルの区分。</summary>
public enum SkillForm
{
    /// <summary>通常。</summary>
    Common,

    /// <summary>レア(金)。</summary>
    Rare,

    /// <summary>固有。</summary>
    Unique,

    /// <summary>継承した固有。</summary>
    InheritedUnique,

    /// <summary>育成ウマ娘の進化スキル。</summary>
    Evolved,

    /// <summary>シナリオの進化スキル。</summary>
    ScenarioEvolved,

    /// <summary>継承した固有の進化。</summary>
    InheritedEvolved,
}

/// <summary>効果の分類。1 つのスキルが複数に当たることがある。</summary>
[Flags]
public enum SkillEffectGroups
{
    None = 0,

    /// <summary>緑。能力を常に上げ下げする。</summary>
    Green = 1,

    /// <summary>自分の速度を上げる。</summary>
    Speed = 2,

    /// <summary>自分の加速力を上げる。</summary>
    Acceleration = 4,

    /// <summary>自分の持久力を回復する。</summary>
    Recovery = 8,

    /// <summary>ほかのウマ娘の速度や持久力などを下げる。</summary>
    Hindrance = 16,

    /// <summary>どれでもない。視野、横移動など。</summary>
    Other = 32,
}

/// <summary>発動条件の出どころ。</summary>
public enum ConditionSource
{
    /// <summary>元の条件式そのもの。</summary>
    Master,

    /// <summary>整形後の条件が一致する、元の条件式を当てたもの。</summary>
    Matched,

    /// <summary>整形後の条件から組み立て直したもの。一部の条件が欠けている可能性がある。</summary>
    Restored,
}

/// <summary>スキルの効果。</summary>
/// <param name="Type">効果の種類。</param>
/// <param name="Value">効果量(1 万倍)。</param>
/// <param name="Target">対象の種類。1 は自分。</param>
/// <param name="TargetValue">対象の数など。</param>
public sealed record SkillEffect(int Type, int Value, int Target, int TargetValue)
{
    /// <summary>効果の種類の番号。意味を確認できたものだけ。</summary>
    public static class Types
    {
        public const int Speed = 1;
        public const int Stamina = 2;
        public const int Power = 3;
        public const int Guts = 4;
        public const int Wisdom = 5;
        public const int Recovery = 9;
        public const int CurrentSpeed = 22;
        public const int TargetSpeed = 27;
        public const int Temptation = 13;
        public const int Acceleration = 31;
        public const int FullThrottle = 48;
    }

    /// <summary>自分への効果か。</summary>
    [JsonIgnore]
    public bool IsSelf => Target == 1;

    /// <summary>実際の効果量。</summary>
    [JsonIgnore]
    public double ActualValue => Value / 10000.0;
}

/// <summary>発動条件と効果の組。1 つのスキルが複数持つことがある。</summary>
public sealed record SkillPattern
{
    private SkillCondition? _parsedCondition;
    private SkillCondition? _parsedPrecondition;

    /// <summary>前提条件の式。無ければ空。</summary>
    public required string Precondition { get; init; }

    /// <summary>発動条件の式。</summary>
    public required string Condition { get; init; }

    /// <summary>持続時間(1 万倍の秒)。負の値は常時。</summary>
    public required int Duration { get; init; }

    /// <summary>再発動までの時間(1 万倍の秒)。</summary>
    public required int Cooldown { get; init; }

    public required IReadOnlyList<SkillEffect> Effects { get; init; }

    /// <summary>持続時間(秒)。常時なら null。</summary>
    [JsonIgnore]
    public double? DurationSeconds => Duration < 0 ? null : Duration / 10000.0;

    [JsonIgnore]
    public SkillCondition ParsedCondition => _parsedCondition ??= SkillCondition.Parse(Condition);

    [JsonIgnore]
    public SkillCondition ParsedPrecondition => _parsedPrecondition ??= SkillCondition.Parse(Precondition);
}

/// <summary>進化の条件。</summary>
public sealed record EvolutionRequirement(long Id, string Text);

/// <summary>進化スキルの情報。</summary>
/// <param name="CharacterCardId">進化できる育成ウマ娘。</param>
/// <param name="Rank">必要な覚醒 Lv など。</param>
/// <param name="BaseSkillId">進化元のスキル。</param>
/// <param name="ConditionGroups">進化条件。グループの中はどれか 1 つ、グループの間はすべて満たす。</param>
public sealed record SkillEvolution(
    int CharacterCardId, int Rank, int BaseSkillId, IReadOnlyList<IReadOnlyList<EvolutionRequirement>> ConditionGroups);

/// <summary>スキル。</summary>
public sealed record Skill
{
    public required int Id { get; init; }

    public required string Name { get; init; }

    public string? Kana { get; init; }

    /// <summary>ゲーム内の説明文。</summary>
    public required string Description { get; init; }

    [JsonPropertyName("kind")]
    public required SkillForm Form { get; init; }

    public required int Rarity { get; init; }

    /// <summary>上位・下位などをまとめるグループ。</summary>
    public required int GroupId { get; init; }

    public required int GroupRate { get; init; }

    /// <summary>評価点。</summary>
    public required int GradeValue { get; init; }

    public required int Category { get; init; }

    public required IReadOnlyList<int> Tags { get; init; }

    /// <summary>育成シナリオ独自のスキルか。タグの 800 番台が、シナリオを表す。</summary>
    [JsonIgnore]
    public bool IsScenario => Tags.Any(t => t is > 800 and < 900);

    /// <summary>継承した固有か。その進化も含む。</summary>
    [JsonIgnore]
    public bool IsInherited => Form is SkillForm.InheritedUnique or SkillForm.InheritedEvolved;

    /// <summary>賢さによる発動判定の有無を表す値。</summary>
    public required int ActivateLot { get; init; }

    public required int IconId { get; init; }

    /// <summary>習得に必要なスキル Pt。習得の対象でなければ null。</summary>
    public int? NeedSkillPoint { get; init; }

    /// <summary>通常スキルの条件を満たすが、白因子の無いもの。</summary>
    public bool NoFactor { get; init; }

    /// <summary>白因子で得られるか。○ などの基本の通常スキルだけで、◎ や × には無い。</summary>
    [JsonIgnore]
    public bool HasFactor => Form == SkillForm.Common && GroupRate == 1 && NeedSkillPoint > 0 && !NoFactor;

    /// <summary>
    /// リーグ オブ ヒーローズや、一部のシナリオ・イベントでだけ発動する、特殊なスキルか。
    /// 習得の対象でなく、ID が通常の範囲(30 万未満)の外にある。
    /// </summary>
    [JsonIgnore]
    public bool IsSpecial => Form is SkillForm.Common or SkillForm.Rare && NeedSkillPoint is null && Id >= 300000;

    /// <summary>固有スキルの持ち主の育成ウマ娘。</summary>
    public int? CharacterCardId { get; init; }

    /// <summary>このスキルを持つ育成ウマ娘(覚醒など)。</summary>
    public IReadOnlyList<int> CharacterCardIds { get; init; } = [];

    /// <summary>このスキルのヒントを持つサポートカード。</summary>
    public IReadOnlyList<int> SupportCardIds { get; init; } = [];

    /// <summary>固有では継承したときのスキル、継承進化では進化前の継承スキル。</summary>
    public int? InheritedSkillId { get; init; }

    /// <summary>継承・継承進化の元になる固有スキル。</summary>
    public int? OriginalSkillId { get; init; }

    /// <summary>星 1・2 のときの固有スキル。</summary>
    public int? LowerSkillId { get; init; }

    public SkillEvolution? Evolution { get; init; }

    public required ConditionSource ConditionSource { get; init; }

    public required IReadOnlyList<SkillPattern> Patterns { get; init; }

    /// <summary>効果の分類。</summary>
    [JsonIgnore]
    public SkillEffectGroups EffectGroups
    {
        get
        {
            var groups = Patterns
                .SelectMany(p => p.Effects.Select(e => e.Type switch
                {
                    // 掛かりの時間は、延ばすのが妨害。ほかは下げるのが妨害。
                    _ when !e.IsSelf => e.Value < 0 || e.Type == SkillEffect.Types.Temptation
                        ? SkillEffectGroups.Hindrance : SkillEffectGroups.None,
                    >= SkillEffect.Types.Speed and <= SkillEffect.Types.Wisdom when p.DurationSeconds is null => SkillEffectGroups.Green,
                    SkillEffect.Types.CurrentSpeed or SkillEffect.Types.TargetSpeed or SkillEffect.Types.FullThrottle
                        when e.Value > 0 => SkillEffectGroups.Speed,
                    SkillEffect.Types.Acceleration when e.Value > 0 => SkillEffectGroups.Acceleration,
                    SkillEffect.Types.Recovery when e.Value > 0 => SkillEffectGroups.Recovery,
                    _ => SkillEffectGroups.None,
                }))
                .Aggregate(SkillEffectGroups.None, (a, b) => a | b);
            return groups == SkillEffectGroups.None ? SkillEffectGroups.Other : groups;
        }
    }

    /// <summary>レースの計算での種類。</summary>
    [JsonIgnore]
    public SkillKind Kind => Rarity switch
    {
        1 => SkillKind.Common,
        3 or 4 or 5 => SkillKind.Unique,
        _ => SkillKind.Rare,
    };
}
