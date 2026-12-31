using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Decks;
using UmaTrainingPlanner.Core.Evaluation;
using UmaTrainingPlanner.Core.Planning;
using UmaTrainingPlanner.Core.Racing;
using UmaTrainingPlanner.Core.Skills;
using UmaTrainingPlanner.Core.Training;

namespace UmaTrainingPlanner.ViewModels;

/// <summary>選択肢。</summary>
public sealed record Choice<T>(T Value, string Name);

/// <summary>画面に出す名前。</summary>
public static class Labels
{
    public static IReadOnlyList<Choice<GroundCondition>> Grounds { get; } =
    [
        new(GroundCondition.Firm, "良"), new(GroundCondition.Good, "稍重"),
        new(GroundCondition.Soft, "重"), new(GroundCondition.Heavy, "不良"),
    ];

    /// <summary>季節。指定なしは 0 で、画面で null と置き換える(値が null の項目は、ComboBox で選ばれた状態にならない)。</summary>
    public static IReadOnlyList<Choice<int?>> Seasons { get; } =
        [new(0, "指定なし"), new(1, "春"), new(2, "夏"), new(3, "秋"), new(4, "冬"), new(5, "桜")];

    /// <summary>天候。指定なしは、季節と同じ。</summary>
    public static IReadOnlyList<Choice<int?>> Weathers { get; } =
        [new(0, "指定なし"), new(1, "晴"), new(2, "曇"), new(3, "雨"), new(4, "雪")];

    public static IReadOnlyList<Choice<Strategy>> Strategies { get; } =
    [
        new(Strategy.Runaway, "大逃げ"), new(Strategy.FrontRunner, "逃げ"), new(Strategy.PaceChaser, "先行"),
        new(Strategy.LateSurger, "差し"), new(Strategy.EndCloser, "追込"),
    ];

    public static IReadOnlyList<Choice<Mood>> Moods { get; } =
    [
        new(Mood.Great, "絶好調"), new(Mood.Good, "好調"), new(Mood.Normal, "普通"),
        new(Mood.Bad, "不調"), new(Mood.Awful, "絶不調"),
    ];

    public static IReadOnlyList<Aptitude> Aptitudes { get; } = Enum.GetValues<Aptitude>();

    /// <summary>適性。ゲームの並び順。</summary>
    public static IReadOnlyList<Choice<AptitudeKind>> AptitudeKinds { get; } =
    [
        new(AptitudeKind.Turf, "芝"), new(AptitudeKind.Dirt, "ダ"),
        new(AptitudeKind.Short, "短"), new(AptitudeKind.Mile, "マ"), new(AptitudeKind.Middle, "中"), new(AptitudeKind.Long, "長"),
        new(AptitudeKind.Runner, "逃"), new(AptitudeKind.Leader, "先"), new(AptitudeKind.Betweener, "差"), new(AptitudeKind.Chaser, "追"),
    ];

    /// <summary>選択肢の名前。</summary>
    public static string GetName<T>(IReadOnlyList<Choice<T>> choices, T value) =>
        choices.First(c => EqualityComparer<T>.Default.Equals(c.Value, value)).Name;

    public static string Get(SupportType type) => type switch
    {
        SupportType.Speed => "スピード",
        SupportType.Stamina => "スタミナ",
        SupportType.Power => "パワー",
        SupportType.Guts => "根性",
        SupportType.Wisdom => "賢さ",
        SupportType.Friend => "友人",
        _ => "グループ",
    };

    public static string Get(TrainingType type) => Get(Enum.Parse<SupportType>(type.ToString()));

    /// <summary>得意トレーニングの短い名前。</summary>
    public static string GetShort(SupportType type) => type switch
    {
        SupportType.Speed => "スピ",
        SupportType.Stamina => "スタ",
        SupportType.Power => "パワ",
        SupportType.Group => "グル",
        _ => Get(type),
    };

    public static string Get(TargetPriority priority) => priority switch
    {
        TargetPriority.High => "高",
        TargetPriority.Low => "低",
        _ => "中",
    };

    public static string Get(SkillForm form) => form switch
    {
        SkillForm.Common => "通常",
        SkillForm.Rare => "レア",
        SkillForm.Unique => "固有",
        SkillForm.InheritedUnique => "継承固有",
        SkillForm.Evolved => "進化",
        SkillForm.ScenarioEvolved => "シナリオ進化",
        _ => "継承固有の進化",
    };

    /// <summary>評価の注意の印。</summary>
    public static string GetMarks(SkillEvaluation evaluation) => string.Concat(
        evaluation.IsRandom ? "ラ" : "",
        evaluation.Assumptions.Count > 0 ? "展" : "",
        evaluation.HasOtherEffects ? "他" : "",
        evaluation.Skill.ConditionSource == ConditionSource.Restored ? "推" : "");

    /// <summary>評価の詳細。改行で始まる。</summary>
    public static string GetDetail(SkillEvaluation evaluation) =>
        (evaluation.Zone.Count == 0 ? "" : $"\n発動区間 {evaluation.Zone[0].Start:F0}〜{evaluation.Zone[^1].End:F0}m")
        + $"\n最速 {evaluation.Bashin.Earliest:F2} / 最遅 {evaluation.Bashin.Latest:F2} / 最大 {evaluation.Bashin.Best:F2}"
        + (evaluation.Assumptions.Count == 0 ? "" : $"\n満たす前提の条件 {string.Join("、", evaluation.Assumptions)}");

    public static string Get(TrainingEventSection section) => section switch
    {
        TrainingEventSection.Random => "ランダムイベント",
        TrainingEventSection.Outfit => "勝負服イベント",
        TrainingEventSection.Outing => "おでかけの後",
        TrainingEventSection.Fixed => "時期の決まったイベント",
        TrainingEventSection.GoalRace => "目標レースの後",
        TrainingEventSection.OtherRace => "目標以外のレースの後",
        TrainingEventSection.Special => "特殊イベント",
        TrainingEventSection.AfterRace => "レースの後",
        _ => "覚醒 Lv7 のイベント",
    };

    public static string Get(SkillSourceKind kind) => kind switch
    {
        SkillSourceKind.SupportHint => "ヒント",
        SkillSourceKind.SupportEvent or SkillSourceKind.TrainingEvent => "イベント",
        SkillSourceKind.Unique => "固有",
        SkillSourceKind.Initial => "初期",
        SkillSourceKind.Scenario => "シナリオ",
        _ => "覚醒",
    };
}
