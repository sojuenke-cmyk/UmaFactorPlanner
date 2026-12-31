using System.Collections.Concurrent;
using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Scenarios;
using UmaTrainingPlanner.Core.Skills;

namespace UmaTrainingPlanner.Core.Decks;

/// <summary>編成・育成ウマ娘・育成シナリオから取得できるスキルを調べる。</summary>
public sealed class DeckAnalyzer(SkillCatalog skills, CardCatalog cards, TrainingEventCatalog events, ScenarioCatalog scenarios)
{
    private readonly ConcurrentDictionary<int, IReadOnlyList<(int SkillId, SkillSource Source)>> _supports = [];
    private readonly ConcurrentDictionary<int, IReadOnlyList<(int SkillId, SkillSource Source)>> _characters = [];
    private readonly ConcurrentDictionary<int, IReadOnlyList<int>> _covered = [];
    private ILookup<int, SkillSource>? _bySkill;

    /// <summary>取得できるスキル。含まれないスキルは取得できない。</summary>
    /// <param name="supportCardIds">サポートカード。</param>
    /// <param name="characterCardId">育成ウマ娘。決めていなければ null。</param>
    /// <param name="scenarioId">育成シナリオ。決めていなければ null。</param>
    public IReadOnlyDictionary<int, SkillAvailability> Analyze(
        IReadOnlyCollection<int> supportCardIds, int? characterCardId = null, int? scenarioId = null)
    {
        var all = supportCardIds.Distinct().SelectMany(GetSupport);
        if (characterCardId is { } id)
        {
            all = all.Concat(GetCharacter(id));
        }

        if (scenarioId is { } scenario)
        {
            all = all.Concat(GetScenario(scenario, supportCardIds, characterCardId));
        }

        return all.GroupBy(x => x.SkillId).ToDictionary(
            g => g.Key,
            g => new SkillAvailability(
                g.Max(x => x.Source.Availability),
                [.. g.Select(x => x.Source).Distinct().OrderByDescending(s => s.Availability).ThenBy(s => s.Kind)]));
    }

    /// <summary>そのスキルを得られるサポートカード。1 枚のカードに、入手先が複数あることがある。</summary>
    public IEnumerable<SkillSource> FindSupports(int skillId)
    {
        _bySkill ??= cards.Supports.SelectMany(c => GetSupport(c.Id)).ToLookup(x => x.SkillId, x => x.Source);
        return _bySkill[skillId];
    }

    /// <summary>そのスキルを得られるシナリオのイベント。新しいシナリオが先。</summary>
    public IEnumerable<ScenarioSource> FindScenarios(int skillId) =>
        from scenario in scenarios.Scenarios
        from scenarioEvent in scenario.Events
        from choice in scenarioEvent.Choices
        let normal = choice.Results.SelectMany(r => r).ToArray()
        from granted in normal.Concat(choice.LinkedResults.SelectMany(r => r)).Distinct()
        where GetCovered(granted).Contains(skillId)
        select new ScenarioSource(scenario, scenarioEvent, choice, granted, !normal.Contains(granted));

    /// <summary>そのスキルのヒントで取れるスキル。上位のスキルのヒントがあれば、下位も取れる。</summary>
    public IReadOnlyList<int> GetCovered(int skillId) => _covered.GetOrAdd(skillId, id =>
        skills.Find(id) is not { } skill ? [] :
        [
            id,
            .. skills.GetGroup(skill.GroupId)
                .Where(s => s.Form == SkillForm.Common && s.GroupRate > 0 && s.GroupRate < skill.GroupRate)
                .Select(s => s.Id),
        ]);

    /// <summary>イベントの選択肢ごとの、結果ごとに得られるスキル(下位を含む)。</summary>
    public IReadOnlyList<IReadOnlyList<IReadOnlySet<int>>> GetOutcomes(SupportEvent supportEvent) =>
        [.. supportEvent.Choices.Select(c => (IReadOnlyList<IReadOnlySet<int>>)[.. c.Results.Select(r =>
            (IReadOnlySet<int>)r.Effects.Select(e => e.SkillId).OfType<int>().SelectMany(GetCovered).ToHashSet())])];

    /// <summary>イベントでのスキルの取得しやすさ。</summary>
    /// <param name="choices">選択肢ごとの、結果ごとに得られるスキル。</param>
    public static AvailabilityKind Classify(IReadOnlyList<IReadOnlyList<IReadOnlySet<int>>> choices, int skillId)
    {
        if (!choices.Any(c => c.Any(r => r.Contains(skillId))))
        {
            return AvailabilityKind.None;
        }

        var certain = choices.Where(c => c.All(r => r.Contains(skillId))).ToArray();
        if (certain.Length == 0)
        {
            return AvailabilityKind.Uncertain;
        }

        // そのスキルを選んでも、ほかの選択肢のスキルを失わない選び方があれば、択一ではない。
        var isFree = certain.Any(c =>
        {
            var own = c.SelectMany(r => r).ToHashSet();
            return choices.Where(o => !ReferenceEquals(o, c)).SelectMany(o => o).All(r => r.IsSubsetOf(own));
        });
        return isFree ? AvailabilityKind.Certain : AvailabilityKind.Choice;
    }

    private IReadOnlyList<(int SkillId, SkillSource Source)> GetSupport(int cardId) => _supports.GetOrAdd(cardId, id =>
    {
        var card = cards.GetSupport(id);
        return
        [
            .. card.HintSkillIds.SelectMany(GetCovered).Distinct()
                .Select(s => (s, new SkillSource(SkillSourceKind.SupportHint, id, "", AvailabilityKind.Certain))),
            .. card.Events.SelectMany(e => Classify(SkillSourceKind.SupportEvent, id, e.Title, GetOutcomes(e))),
        ];
    });

    private IReadOnlyList<(int SkillId, SkillSource Source)> GetCharacter(int cardId) => _characters.GetOrAdd(cardId, id =>
    {
        var card = cards.GetCharacter(id);
        IEnumerable<(int, SkillSource)> Create(IEnumerable<int> ids, SkillSourceKind kind) => ids.SelectMany(GetCovered).Distinct()
            .Select(s => (s, new SkillSource(kind, id, "", AvailabilityKind.Certain)));

        // 同じイベントの、違う選択肢をまとめる。
        var training = events.Get(id).Skills
            .GroupBy(s => (s.Section, s.Event))
            .SelectMany(g => Classify(SkillSourceKind.TrainingEvent, id, g.Key.Event,
                [.. g.GroupBy(s => s.Choice).Select(c => GetOutcomes([.. c]))]));
        return
        [
            .. Create(card.UniqueSkillIds, SkillSourceKind.Unique),
            .. Create(card.InitialSkillIds, SkillSourceKind.Initial),
            .. Create(card.AwakeningSkills.Select(a => a.SkillId), SkillSourceKind.Awakening),
            .. training,
        ];
    });

    /// <summary>育成イベントの選択肢の、結果ごとに得られるスキル。</summary>
    private IReadOnlyList<IReadOnlySet<int>> GetOutcomes(IReadOnlyList<TrainingEventSkill> choice)
    {
        IReadOnlySet<int> Cover(IEnumerable<TrainingEventSkill> skills) => skills.SelectMany(s => GetCovered(s.SkillId)).ToHashSet();

        // 得られないことがあるスキルがあれば、得られなかった結果も加える。
        return choice.Any(s => s.IsChance) ? [Cover(choice), Cover(choice.Where(s => !s.IsChance))] : [Cover(choice)];
    }

    private IEnumerable<(int SkillId, SkillSource Source)> GetScenario(
        int scenarioId, IEnumerable<int> supportCardIds, int? characterCardId)
    {
        var members = supportCardIds.Select(id => cards.GetSupport(id).CharacterIds).ToList();
        if (characterCardId is { } id)
        {
            members.Add([cards.GetCharacter(id).CharacterId]);
        }

        return scenarios.Find(scenarioId)?.Events.SelectMany(e => Classify(SkillSourceKind.Scenario, scenarioId, e.Title,
            [.. e.Choices.Select(c => (IReadOnlyList<IReadOnlySet<int>>)[.. c.GetResults(members).Select(r =>
                (IReadOnlySet<int>)r.SelectMany(GetCovered).ToHashSet())])])) ?? [];
    }

    private static IEnumerable<(int, SkillSource)> Classify(
        SkillSourceKind kind, int cardId, string title, IReadOnlyList<IReadOnlyList<IReadOnlySet<int>>> choices) =>
        choices.SelectMany(c => c).SelectMany(r => r).Distinct()
            .Select(s => (s, new SkillSource(kind, cardId, title, Classify(choices, s))));
}
