namespace UmaTrainingPlanner.Core.Cards;

/// <summary>適性の種類。値は赤因子の ID と同じ。</summary>
public enum AptitudeKind
{
    Turf = 11,
    Dirt = 12,

    /// <summary>逃げ。</summary>
    Runner = 21,

    /// <summary>先行。</summary>
    Leader = 22,

    /// <summary>差し。</summary>
    Betweener = 23,

    /// <summary>追込。</summary>
    Chaser = 24,

    Short = 31,
    Mile = 32,
    Middle = 33,
    Long = 34,
}
