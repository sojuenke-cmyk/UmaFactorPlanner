using CommunityToolkit.Mvvm.ComponentModel;
using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Evaluation;
using UmaFactorPlanner.Core.Racing;

namespace UmaFactorPlanner.ViewModels;

/// <summary>目標のレースと想定の入力の ViewModel。</summary>
public sealed partial class RaceGoalEditViewModel : ObservableObject
{
    private Guid _id = Guid.NewGuid();

    public RaceGoalEditViewModel(CourseCatalog courses, CardCatalog cards)
    {
        Courses = courses.Courses;
        Course = Courses[0];
        Cards = [.. cards.Characters
            .OrderBy(c => c.CharacterName, StringComparer.CurrentCulture)
            .ThenBy(c => c.Id)
            .Select(c => new CardChoice(c, $"{c.CharacterName} {c.Title}"))];
        Load(new() { Id = Guid.NewGuid(), Name = "新しい目標", CourseId = Course.Id });
    }

    public IReadOnlyList<RaceCourse> Courses { get; }

    public IReadOnlyList<CardChoice> Cards { get; }

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CourseNote))]
    public partial RaceCourse Course { get; set; }

    [ObservableProperty]
    public partial GroundCondition Ground { get; set; }

    [ObservableProperty]
    public partial int? Season { get; set; }

    [ObservableProperty]
    public partial int? Weather { get; set; }

    [ObservableProperty]
    public partial Strategy Strategy { get; set; }

    [ObservableProperty]
    public partial int Speed { get; set; }

    [ObservableProperty]
    public partial int Stamina { get; set; }

    [ObservableProperty]
    public partial int Power { get; set; }

    [ObservableProperty]
    public partial int Guts { get; set; }

    [ObservableProperty]
    public partial int Wisdom { get; set; }

    [ObservableProperty]
    public partial Aptitude DistanceAptitude { get; set; }

    [ObservableProperty]
    public partial Aptitude SurfaceAptitude { get; set; }

    [ObservableProperty]
    public partial Mood Mood { get; set; }

    /// <summary>走る育成ウマ娘。決めなければ null。</summary>
    [ObservableProperty]
    public partial CardChoice? Card { get; set; }

    [ObservableProperty]
    public partial int UniqueLevel { get; set; }

    /// <summary>コースの注意。</summary>
    public string CourseNote => Course is { IsVerified: false } ? "コースのデータに裏付けの無いところがあります" : "";

    /// <summary>入力のおかしなところ。無ければ空。</summary>
    public string GetError() =>
        Course is null ? "コースを選んでください"
        : new[] { Speed, Stamina, Power, Guts, Wisdom }.Any(v => v is < 1 or > 9999) ? "能力は 1〜9999 で入力してください"
        : "";

    public void Load(RaceGoal goal)
    {
        _id = goal.Id;
        Name = goal.Name;
        Course = Courses.FirstOrDefault(c => c.Id == goal.CourseId) ?? Courses[0];
        Ground = goal.Ground;
        Season = goal.Season;
        Weather = goal.Weather;
        Strategy = goal.Strategy;
        (Speed, Stamina, Power, Guts, Wisdom) = (
            (int)goal.Stats.Speed, (int)goal.Stats.Stamina, (int)goal.Stats.Power, (int)goal.Stats.Guts, (int)goal.Stats.Wisdom);
        DistanceAptitude = goal.DistanceAptitude;
        SurfaceAptitude = goal.SurfaceAptitude;
        Mood = goal.Mood;
        Card = Cards.FirstOrDefault(c => c.Card.Id == goal.CharacterCardId);
        UniqueLevel = goal.UniqueLevel;
    }

    public RaceGoal ToGoal(IEnumerable<int> wantedFactorIds) => new()
    {
        Id = _id,
        Name = string.IsNullOrWhiteSpace(Name) ? Course.Name : Name.Trim(),
        CourseId = Course.Id,
        Ground = Ground,
        Season = Season,
        Weather = Weather,
        Strategy = Strategy,
        Stats = new(Speed, Stamina, Power, Guts, Wisdom),
        DistanceAptitude = DistanceAptitude,
        SurfaceAptitude = SurfaceAptitude,
        Mood = Mood,
        CharacterCardId = Card?.Card.Id,
        UniqueLevel = UniqueLevel,
        WantedFactorIds = [.. wantedFactorIds.Order()],
    };
}
