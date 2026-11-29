using System.Text.Json.Serialization;

namespace UmaFactorPlanner.Core.Factors;

/// <summary>因子の色。</summary>
public enum FactorColor
{
    /// <summary>青因子。</summary>
    Blue,

    /// <summary>赤因子。</summary>
    Red,

    /// <summary>緑因子。</summary>
    Green,

    /// <summary>白因子。</summary>
    White,
}

/// <summary>因子の種類。</summary>
public enum FactorCategory
{
    /// <summary>青因子(基礎能力)。</summary>
    Blue,

    /// <summary>赤因子(適性)。</summary>
    Red,

    /// <summary>緑因子(固有スキル)。</summary>
    Green,

    /// <summary>レース。</summary>
    Race,

    /// <summary>スキル。</summary>
    Skill,

    /// <summary>シナリオ。</summary>
    Scenario,

    /// <summary>遺伝子(適性)。</summary>
    Gene,

    /// <summary>目覚め(能力、回り、季節)。</summary>
    Awakening,

    /// <summary>東の雄、叩き良化型など、その他の白因子。</summary>
    Other,
}

/// <summary>因子の定義。星は持たない。</summary>
public sealed record FactorDefinition
{
    public required int Id { get; init; }

    public required FactorCategory Category { get; init; }

    public required string Name { get; init; }

    /// <summary>得られるスキル。緑因子は継承固有。スキル以外や、対応するスキルが未確認の因子は null。</summary>
    public int? SkillId { get; init; }

    /// <summary>緑因子の元の育成ウマ娘。</summary>
    public int? CharacterCardId { get; init; }

    /// <summary>遺伝子に対応する赤因子。</summary>
    public int? RedFactorId { get; init; }

    [JsonIgnore]
    public FactorColor Color => Category switch
    {
        FactorCategory.Blue => FactorColor.Blue,
        FactorCategory.Red => FactorColor.Red,
        FactorCategory.Green => FactorColor.Green,
        _ => FactorColor.White,
    };
}
