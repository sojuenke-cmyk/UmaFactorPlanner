using CommunityToolkit.Mvvm.ComponentModel;
using UmaTrainingPlanner.Core.Importing;
using UmaTrainingPlanner.Core.Planning;

namespace UmaTrainingPlanner.ViewModels;

/// <summary>1 人が持つ、狙うスキルの因子。</summary>
/// <param name="Stars">星の数。持っていなければ 0。</param>
/// <param name="IsCertain">名前を確かに読めたか。</param>
public sealed record OwnedStars(int Stars, bool IsCertain)
{
    public static OwnedStars None { get; } = new(0, true);

    public string Text => Stars == 0 ? "" : new string('★', Stars) + new string('☆', Math.Max(0, 3 - Stars)) + (IsCertain ? "" : " ?");

    /// <summary>比較の表に出す、短い形。</summary>
    public string ShortText => Stars == 0 ? "" : $"★{Stars}" + (IsCertain ? "" : "?");
}

/// <summary>狙うスキル 1 つと、本人・継承元の因子。</summary>
/// <param name="Holders">持っている人の数。</param>
public sealed record FactorCheckRow(
    string Name, TargetPriority Priority, OwnedStars Self, OwnedStars Parent1, OwnedStars Parent2, int Holders);

/// <summary>名前を読み切れず、確かめてもらう因子。</summary>
/// <param name="factor">読み取った因子。</param>
/// <param name="owner">誰の因子か。</param>
/// <param name="selected">選んである名前。</param>
/// <param name="select">名前を選んだときに呼ぶ。</param>
public sealed partial class UncertainFactor(ReadFactor factor, string owner, FactorName? selected, Action<UncertainFactor> select)
    : ObservableObject
{
    private const int MaxCandidates = 8;

    public object Key => factor.Key;

    public PixelImage Image => factor.Image;

    public string Owner => owner;

    /// <summary>似ている順の名前。</summary>
    public IReadOnlyList<FactorName> Names { get; } = [.. factor.Candidates.Take(MaxCandidates).Select(c => c.Factor)];

    [ObservableProperty]
    public partial FactorName? Selected { get; set; } = selected ?? factor.Best;

    partial void OnSelectedChanged(FactorName? value) => select(this);
}

/// <summary>読み込んだウマ娘 1 人(本人と継承元 2 人)の因子。比較の表の 1 列。</summary>
/// <param name="title">見分けるための名前。</param>
/// <param name="source">読んだ画像のファイル名。ゲームの画面なら null。</param>
/// <param name="onChanged">名前を選び直して、持っている因子が変わったときに呼ぶ。</param>
public sealed partial class FactorSetViewModel(string title, string? source, Action onChanged) : ObservableObject
{
    /// <summary>1 つの画面に出る人数。</summary>
    public const int People = 3;

    private static readonly string[] Owners = ["本人", "親 1", "親 2"];

    private static readonly PixelImage Blank = new(1, 1, new byte[4]);

    // 名前を選んで直したもの。
    private readonly Dictionary<object, FactorName> _names = [];
    private IReadOnlyList<IReadOnlyList<ReadFactor>> _sections = [];
    private IReadOnlyList<TargetSkill> _targets = [];

    [ObservableProperty]
    public partial string Title { get; set; } = title;

    public string? Source => source;

    /// <summary>狙うスキルごとの因子。優先度の高い順。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<FactorCheckRow> Rows { get; private set; } = [];

    /// <summary>名前を確かめてもらう因子。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<UncertainFactor> Uncertain { get; private set; } = [];

    /// <summary>狙うスキルのうち、3 人のどれかが持つ数。</summary>
    [ObservableProperty]
    public partial string OwnedText { get; private set; } = "";

    /// <summary>優先度ごとの、3 人のどれかが持つ数。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> PriorityTexts { get; private set; } = [];

    /// <summary>本人だけの数と、3 人のどれかが持つ数。</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = "";

    /// <summary>読み取った人数と因子の数。</summary>
    public string CountText => $"{_sections.Count} 人分、因子 {_sections.Sum(s => s.Count)} 個"
        + (Uncertain.Count == 0 ? "" : $"(名前を確かめるもの {Uncertain.Count} 個)");

    /// <summary>読み取った因子に置き換える。</summary>
    public void SetFactors(IReadOnlyList<IReadOnlyList<ReadFactor>> sections)
    {
        _sections = [.. sections.Take(People)];
        Uncertain =
        [
            .. _sections.Index().SelectMany(s => s.Item
                .Where(f => !f.IsCertain && f.Candidates.Count > 0)
                .Select(f => new UncertainFactor(f, Owners[s.Index], _names.GetValueOrDefault(f.Key), OnSelected))),
        ];
        RefreshRows();
    }

    /// <summary>読み終えた後に、もう使わない枠の画像を捨てる。</summary>
    public void Trim() =>
        _sections = [.. _sections.Select(s => (IReadOnlyList<ReadFactor>)[.. s.Select(f => f.IsCertain ? f with { Image = Blank } : f)])];

    /// <summary>狙うスキルを変える。</summary>
    public void SetTargets(IReadOnlyList<TargetSkill> targets)
    {
        _targets = targets;
        RefreshRows();
    }

    private void OnSelected(UncertainFactor factor)
    {
        if (factor.Selected is { } name)
        {
            _names[factor.Key] = name;
            RefreshRows();
            onChanged();
        }
    }

    private void RefreshRows()
    {
        // 人ごとの、スキルから因子への対応。
        var owned = _sections.Select(s => s
            .Select(f => (Factor: f, Name: _names.GetValueOrDefault(f.Key) ?? f.Best))
            .Where(x => x.Name?.SkillId is not null)
            .GroupBy(x => x.Name!.SkillId!.Value)
            .ToDictionary(g => g.Key, g => g
                .Select(x => new OwnedStars(x.Factor.Stars, x.Factor.IsCertain || _names.ContainsKey(x.Factor.Key)))
                .OrderByDescending(x => x.IsCertain).First())).ToArray();
        Rows = [.. _targets.Select(CreateRow)];

        OwnedText = $"{Rows.Count(IsOwned)}/{Rows.Count} 個";
        PriorityTexts = GetPriorityTexts(IsOwned);
        Summary = $"本人 {GetText(r => r.Self.Stars > 0)}\n3 人のどれか {GetText(IsOwned)}";

        static bool IsOwned(FactorCheckRow row) => row.Holders > 0;

        FactorCheckRow CreateRow(TargetSkill target)
        {
            OwnedStars[] stars = [.. Enumerable.Range(0, People)
                .Select(i => i < owned.Length ? owned[i].GetValueOrDefault(target.SkillId) ?? OwnedStars.None : OwnedStars.None)];
            return new(target.Name, target.Priority, stars[0], stars[1], stars[2], stars.Count(s => s.Stars > 0));
        }

        string GetText(Func<FactorCheckRow, bool> has) => $"{Rows.Count(has)} 個({string.Join("、", GetPriorityTexts(has))})";

        IReadOnlyList<string> GetPriorityTexts(Func<FactorCheckRow, bool> has) =>
            [.. Rows.GroupBy(r => r.Priority).Select(g => $"{Labels.Get(g.Key)} {g.Count(has)}/{g.Count()}")];
    }
}
