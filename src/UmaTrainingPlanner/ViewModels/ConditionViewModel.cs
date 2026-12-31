using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UmaTrainingPlanner.Core.Planning;
using UmaTrainingPlanner.Core.Racing;

namespace UmaTrainingPlanner.ViewModels;

/// <summary>対人イベントのボタン。</summary>
public sealed record RaceEventChoice(RaceEvent Event, RaceCourse Course)
{
    public string Text => $"{Event.Period} {Event.ShortName}";

    public string ToolTip =>
        $"{Event.Name}\n{Course.Name} {Labels.GetName(Labels.Seasons, Event.Season)} "
        + (Event.Weather is { } weather ? Labels.GetName(Labels.Weathers, weather) : "天候ランダム(指定なしにします)") + " "
        + (Event.Ground is { } ground ? Labels.GetName(Labels.Grounds, ground) : "バ場状態ランダム(良にします)");
}

/// <summary>レースの条件と、走るウマ娘の想定の ViewModel。</summary>
public sealed partial class ConditionViewModel(CourseCatalog courses, RaceEventCatalog events) : ObservableObject
{
    private bool _isSwitching;

    public IReadOnlyList<RaceCourse> Courses { get; } = courses.Courses;

    /// <summary>条件を設定できる対人イベント。開催の早い順。</summary>
    public IReadOnlyList<RaceEventChoice> Events { get; } = [.. events.Events.Select(e => new RaceEventChoice(e, courses.Get(e.CourseId)))];

    /// <summary>レース場。</summary>
    public IReadOnlyList<string> Tracks { get; } = [.. courses.Courses.Select(c => c.Track).Distinct()];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Note))]
    public partial RaceCourse Course { get; set; } = courses.Courses[0];

    /// <summary>レース場。変えると、同じ距離に最も近いコースにする。</summary>
    public string Track
    {
        get => Course.Track;
        set
        {
            if (value is not null && value != Track)
            {
                Course = Courses.Where(c => c.Track == value)
                    .OrderBy(c => c.Surface != Course.Surface)
                    .ThenBy(c => Math.Abs(c.Distance - Course.Distance))
                    .First();
            }
        }
    }

    /// <summary>選んだレース場のコース。</summary>
    public IReadOnlyList<RaceCourse> TrackCourses { get; private set; } = GetTrackCourses(courses, courses.Courses[0].Track);

    /// <summary>画面で選ぶコース。一覧が入れ替わる間の null は受け付けない。</summary>
    public RaceCourse? SelectedCourse
    {
        get => _isSwitching ? null : Course;
        set
        {
            if (!_isSwitching && value is not null && value.Track == Track)
            {
                Course = value;
            }
        }
    }

    /// <summary>
    /// 一覧を入れ替える間は、選んだコースを無しにする。
    /// 画面は一覧が変わると選択を空にするので、後で改めて知らせないと空のままになる。
    /// </summary>
    partial void OnCourseChanged(RaceCourse oldValue, RaceCourse newValue)
    {
        if (oldValue.Track != newValue.Track)
        {
            _isSwitching = true;
            OnPropertyChanged(nameof(SelectedCourse));
            TrackCourses = GetTrackCourses(courses, newValue.Track);
            OnPropertyChanged(nameof(Track));
            OnPropertyChanged(nameof(TrackCourses));
            _isSwitching = false;
        }

        OnPropertyChanged(nameof(SelectedCourse));
    }

    private static IReadOnlyList<RaceCourse> GetTrackCourses(CourseCatalog courses, string track) =>
        [.. courses.Courses.Where(c => c.Track == track).OrderBy(c => c.Surface).ThenBy(c => c.Distance)];

    [ObservableProperty]
    public partial GroundCondition Ground { get; set; }

    [ObservableProperty]
    public partial int? Season { get; set; }

    [ObservableProperty]
    public partial int? Weather { get; set; }

    [ObservableProperty]
    public partial Strategy Strategy { get; set; } = Strategy.PaceChaser;

    [ObservableProperty]
    public partial int Speed { get; set; } = 1600;

    [ObservableProperty]
    public partial int Stamina { get; set; } = 1200;

    [ObservableProperty]
    public partial int Power { get; set; } = 1200;

    [ObservableProperty]
    public partial int Guts { get; set; } = 1200;

    [ObservableProperty]
    public partial int Wisdom { get; set; } = 1200;

    [ObservableProperty]
    public partial Aptitude DistanceAptitude { get; set; } = Aptitude.S;

    [ObservableProperty]
    public partial Aptitude SurfaceAptitude { get; set; } = Aptitude.A;

    [ObservableProperty]
    public partial Mood Mood { get; set; }

    /// <summary>コースの注意。</summary>
    public string Note => !Course.IsVerified ? "コースのデータに裏付けの無いところがあります" : "";

    /// <summary>入力のおかしなところ。無ければ空。</summary>
    public string GetError() =>
        new[] { Speed, Stamina, Power, Guts, Wisdom }.Any(v => v is < 1 or > 9999) ? "能力は 1〜9999 で入力してください"
        : "";

    /// <summary>対人イベントの開催条件にする。ランダムなものは、天候は指定なし、バ場状態は良にする。</summary>
    [RelayCommand]
    private void SetEvent(RaceEventChoice choice)
    {
        Course = choice.Course;
        Season = choice.Event.Season;
        Weather = choice.Event.Weather;
        Ground = choice.Event.Ground ?? GroundCondition.Firm;
    }

    public void Load(FactorPlan plan)
    {
        Course = Courses.FirstOrDefault(c => c.Id == plan.CourseId) ?? Courses[0];
        Ground = plan.Ground;
        Season = plan.Season;
        Weather = plan.Weather;
        Strategy = plan.Strategy;
        (Speed, Stamina, Power, Guts, Wisdom) = (
            (int)plan.Stats.Speed, (int)plan.Stats.Stamina, (int)plan.Stats.Power, (int)plan.Stats.Guts, (int)plan.Stats.Wisdom);
        DistanceAptitude = plan.DistanceAptitude;
        SurfaceAptitude = plan.SurfaceAptitude;
        Mood = plan.Mood;
    }

    /// <summary>計画に条件を入れる。</summary>
    public FactorPlan Apply(FactorPlan plan) => plan with
    {
        CourseId = Course.Id,
        Ground = Ground,
        Season = Season,
        Weather = Weather,
        Strategy = Strategy,
        Stats = new(Speed, Stamina, Power, Guts, Wisdom),
        DistanceAptitude = DistanceAptitude,
        SurfaceAptitude = SurfaceAptitude,
        Mood = Mood,
    };
}
