namespace UmaTrainingPlanner.Core.Decks;

/// <summary>編成でのスキルの取得しやすさ。値が大きいほど確か。</summary>
public enum AvailabilityKind
{
    /// <summary>取得できない。</summary>
    None,

    /// <summary>イベントの結果しだいで取得できる。</summary>
    Uncertain,

    /// <summary>選ぶと、ほかのスキルを諦めることになる(択一)。</summary>
    Choice,

    /// <summary>取得できる。</summary>
    Certain,
}

/// <summary>スキルの入手先の種類。</summary>
public enum SkillSourceKind
{
    /// <summary>サポートカードのヒント。</summary>
    SupportHint,

    /// <summary>サポートカードのイベント。</summary>
    SupportEvent,

    /// <summary>育成ウマ娘の固有スキル。</summary>
    Unique,

    /// <summary>育成ウマ娘の初期スキル。</summary>
    Initial,

    /// <summary>育成ウマ娘の覚醒。</summary>
    Awakening,

    /// <summary>育成ウマ娘のイベント。</summary>
    TrainingEvent,

    /// <summary>育成シナリオ。</summary>
    Scenario,
}

/// <summary>スキルの入手先。</summary>
/// <param name="CardId">サポートカード、育成ウマ娘、育成シナリオのいずれか。</param>
/// <param name="Event">イベント名。イベントでなければ空。</param>
public sealed record SkillSource(SkillSourceKind Kind, int CardId, string Event, AvailabilityKind Availability);

/// <summary>編成でのスキルの取得。</summary>
public sealed record SkillAvailability(AvailabilityKind Kind, IReadOnlyList<SkillSource> Sources)
{
    /// <summary>取得できない。</summary>
    public static SkillAvailability None { get; } = new(AvailabilityKind.None, []);
}
