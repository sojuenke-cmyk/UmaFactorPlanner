using System.Text.Json.Serialization;
using UmaTrainingPlanner.Core.Training;

namespace UmaTrainingPlanner.Core.Scenarios;

/// <summary>シナリオのイベントの選択肢。</summary>
public sealed record ScenarioChoice
{
    /// <summary>選択肢の名前。選択肢が無ければ空。</summary>
    public required string Name { get; init; }

    /// <summary>結果ごとに得られるスキル。結果が 1 つなら、必ず得られる。</summary>
    public required IReadOnlyList<IReadOnlyList<int>> Results { get; init; }

    /// <summary>シナリオリンクのキャラ。いずれかを編成するか育成すると、<see cref="LinkedResults"/> になる。</summary>
    public IReadOnlyList<int> LinkCharacterIds { get; init; } = [];

    /// <summary>シナリオリンクのときの結果。</summary>
    public IReadOnlyList<IReadOnlyList<int>> LinkedResults { get; init; } = [];

    /// <summary>編成と育成ウマ娘での結果。</summary>
    /// <param name="members">カードごとのキャラ。複数のキャラのカードは、全員が対象のときだけシナリオリンクになる。</param>
    public IReadOnlyList<IReadOnlyList<int>> GetResults(IEnumerable<IReadOnlyList<int>> members) =>
        members.Any(m => m.Count > 0 && m.All(LinkCharacterIds.Contains)) ? LinkedResults : Results;
}

/// <summary>シナリオでスキルを得るイベント。</summary>
/// <param name="Condition">条件の説明。無ければ空。</param>
public sealed record ScenarioEvent(string Title, string Condition, IReadOnlyList<ScenarioChoice> Choices);

/// <summary>育成シナリオ。</summary>
public sealed record Scenario
{
    public required int Id { get; init; }

    public required string Name { get; init; }

    public required DateOnly StartedOn { get; init; }

    /// <summary>本育成で選べるか。因子周回では、これによらずすべて選べる。</summary>
    public bool Selectable { get; init; }

    public required IReadOnlyList<ScenarioEvent> Events { get; init; }

    /// <summary>トレーニングの種類ごとの、基本の上昇量。データが無ければ空。</summary>
    public IReadOnlyList<TrainingOptions> Training { get; init; } = [];

    /// <summary>得られるスキル。編成や選択肢によらず、すべて。</summary>
    [JsonIgnore]
    public IEnumerable<int> SkillIds => Events
        .SelectMany(e => e.Choices)
        .SelectMany(c => c.Results.Concat(c.LinkedResults))
        .SelectMany(r => r)
        .Distinct();
}

/// <summary>シナリオでのスキルの入手先。</summary>
/// <param name="GrantedSkillId">得るスキル。調べたスキルの上位のこともある。</param>
/// <param name="IsLinked">シナリオリンクのときだけか。</param>
public sealed record ScenarioSource(
    Scenario Scenario, ScenarioEvent Event, ScenarioChoice Choice, int GrantedSkillId, bool IsLinked);

/// <summary>育成シナリオの一覧。新しい順。</summary>
public sealed class ScenarioCatalog
{
    private readonly Dictionary<int, Scenario> _byId;

    public ScenarioCatalog(IEnumerable<Scenario> scenarios)
    {
        Scenarios = [.. scenarios.OrderByDescending(s => s.StartedOn)];
        Selectable = [.. Scenarios.Where(s => s.Selectable)];
        _byId = Scenarios.ToDictionary(s => s.Id);
    }

    public IReadOnlyList<Scenario> Scenarios { get; }

    /// <summary>本育成で選べるシナリオ。新しい順。</summary>
    public IReadOnlyList<Scenario> Selectable { get; }

    /// <summary>同梱データを読み込む。</summary>
    public static ScenarioCatalog LoadDefault() => new(CoreJson.ReadData<Scenario[]>("scenarios.json"));

    public Scenario? Find(int id) => _byId.GetValueOrDefault(id);
}
