namespace UmaFactorPlanner.Core.Models;

/// <summary>因子の色による分類。</summary>
public enum FactorKind
{
    /// <summary>青因子(基礎能力)。</summary>
    Blue,

    /// <summary>赤因子(適性)。</summary>
    Red,

    /// <summary>緑因子(固有スキル)。</summary>
    Green,

    /// <summary>白因子(レース・スキル・シナリオなど)。</summary>
    White,
}