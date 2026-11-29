using UmaFactorPlanner.Core.Evaluation;
using UmaFactorPlanner.Core.Racing;
using UmaFactorPlanner.Core.Skills;

namespace UmaFactorPlanner.ViewModels;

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

    public static IReadOnlyList<Choice<int?>> Seasons { get; } =
        [new(null, "指定なし"), new(1, "春"), new(2, "夏"), new(3, "秋"), new(4, "冬"), new(5, "桜")];

    public static IReadOnlyList<Choice<int?>> Weathers { get; } =
        [new(null, "指定なし"), new(1, "晴"), new(2, "曇"), new(3, "雨"), new(4, "雪")];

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

    public static IReadOnlyList<int> UniqueLevels { get; } = [1, 2, 3, 4, 5, 6];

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

    public static string Get(SkillSourceKind kind) => kind switch
    {
        SkillSourceKind.Factor => "因子",
        SkillSourceKind.Unique => "固有スキル",
        SkillSourceKind.Initial => "初期スキル",
        SkillSourceKind.Awakening => "覚醒",
        SkillSourceKind.TrainingEvent => "育成イベント",
        SkillSourceKind.Evolution => "進化",
        SkillSourceKind.SupportHint => "サポートのヒント",
        _ => "サポートのイベント",
    };
}
