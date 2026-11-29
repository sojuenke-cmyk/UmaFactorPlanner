namespace UmaFactorPlanner.Core.Factors;

/// <summary>因子の一覧と検索。</summary>
public sealed class FactorCatalog
{
    private readonly Dictionary<int, FactorDefinition> _byId;
    private readonly Dictionary<string, FactorDefinition> _byName;
    private readonly Dictionary<int, FactorDefinition> _greenByCard;
    private readonly ILookup<int, FactorDefinition> _bySkill;
    private readonly Dictionary<int, FactorDefinition> _geneByRed;

    private FactorCatalog(IReadOnlyList<FactorDefinition> factors)
    {
        Factors = factors;
        _byId = factors.ToDictionary(f => f.Id);
        _byName = factors.ToDictionary(f => f.Name);
        _greenByCard = factors.Where(f => f.CharacterCardId is not null).ToDictionary(f => f.CharacterCardId!.Value);
        _bySkill = factors.Where(f => f.SkillId is not null).ToLookup(f => f.SkillId!.Value);
        _geneByRed = factors.Where(f => f.RedFactorId is not null).ToDictionary(f => f.RedFactorId!.Value);
    }

    public IReadOnlyList<FactorDefinition> Factors { get; }

    /// <summary>同梱データを読み込む。</summary>
    public static FactorCatalog LoadDefault() => new(CoreJson.ReadEmbedded<FactorDefinition[]>("factors.json"));

    public FactorDefinition Get(int id) => _byId[id];

    /// <summary>ID が一致する因子。無ければ null。</summary>
    public FactorDefinition? Find(int id) => _byId.GetValueOrDefault(id);

    /// <summary>名前が一致する因子。無ければ null。</summary>
    public FactorDefinition? FindByName(string name) => _byName.GetValueOrDefault(name);

    /// <summary>その育成ウマ娘の緑因子。</summary>
    public FactorDefinition GetGreen(int characterCardId) => _greenByCard[characterCardId];

    /// <summary>そのスキルを得られる因子。緑因子は継承固有の ID で探す。</summary>
    public IEnumerable<FactorDefinition> GetBySkill(int skillId) => _bySkill[skillId];

    /// <summary>その赤因子に対応する遺伝子。</summary>
    public FactorDefinition GetGene(int redFactorId) => _geneByRed[redFactorId];
}
