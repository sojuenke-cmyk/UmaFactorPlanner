namespace UmaFactorPlanner.Core.Skills;

/// <summary>スキルデータの一覧と、ID による検索。</summary>
public sealed class SkillCatalog
{
    private readonly Dictionary<int, Skill> _byId;
    private readonly ILookup<int, Skill> _byBase;
    private readonly ILookup<int, Skill> _byGroup;
    private readonly ILookup<int, Skill> _byCharacterCard;
    private readonly ILookup<int, Skill> _bySupportCard;

    private SkillCatalog(IReadOnlyList<Skill> skills)
    {
        Skills = skills;
        _byId = skills.ToDictionary(s => s.Id);
        _byBase = skills.Where(s => s.Evolution is not null).ToLookup(s => s.Evolution!.BaseSkillId);
        _byGroup = skills.ToLookup(s => s.GroupId);
        _byCharacterCard = skills.SelectMany(s => GetCardIds(s).Select(id => (id, s))).ToLookup(x => x.id, x => x.s);
        _bySupportCard = skills.SelectMany(s => s.SupportCardIds.Select(id => (id, s))).ToLookup(x => x.id, x => x.s);
    }

    public IReadOnlyList<Skill> Skills { get; }

    /// <summary>同梱データを読み込む。</summary>
    public static SkillCatalog LoadDefault() => new(CoreJson.ReadEmbedded<Skill[]>("skills.json"));

    /// <summary>差し替え用のデータを読み込む。</summary>
    public static SkillCatalog Load(Stream stream) => new(CoreJson.Read<Skill[]>(stream));

    public Skill Get(int id) => _byId[id];

    public Skill? Find(int id) => _byId.GetValueOrDefault(id);

    /// <summary>固有スキルを継承したときのスキル。</summary>
    public Skill? GetInherited(Skill unique) => unique.InheritedSkillId is { } id ? Get(id) : null;

    /// <summary>進化先。育成ウマ娘を指定すると、そのウマ娘のものだけ。</summary>
    public IEnumerable<Skill> GetEvolutions(int baseSkillId, int? characterCardId = null) =>
        _byBase[baseSkillId].Where(s => characterCardId is null || s.Evolution!.CharacterCardId == characterCardId);

    /// <summary>同じグループ(上位・下位)のスキル。</summary>
    public IEnumerable<Skill> GetGroup(int groupId) => _byGroup[groupId];

    /// <summary>育成ウマ娘の固有・所持・進化スキル。</summary>
    public IEnumerable<Skill> GetByCharacterCard(int characterCardId) => _byCharacterCard[characterCardId];

    /// <summary>サポートカードがヒントを持つスキル。イベントで得られるスキルは含まない。</summary>
    public IEnumerable<Skill> GetBySupportCard(int supportCardId) => _bySupportCard[supportCardId];

    private static IEnumerable<int> GetCardIds(Skill skill)
    {
        IEnumerable<int> ids = skill.CharacterCardIds;
        if (skill.CharacterCardId is { } owner)
        {
            ids = ids.Append(owner);
        }

        if (skill.Evolution is { } evolution)
        {
            ids = ids.Append(evolution.CharacterCardId);
        }

        return ids.Distinct();
    }
}
