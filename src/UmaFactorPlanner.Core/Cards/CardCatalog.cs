namespace UmaFactorPlanner.Core.Cards;

/// <summary>育成ウマ娘とサポートカードの一覧と検索。</summary>
public sealed class CardCatalog
{
    private readonly Dictionary<int, CharacterCard> _characters;
    private readonly Dictionary<int, SupportCard> _supports;
    private readonly ILookup<int, SupportCard> _supportsByEventSkill;

    public CardCatalog(IReadOnlyList<CharacterCard> characters, IReadOnlyList<SupportCard> supports)
    {
        Characters = characters;
        Supports = supports;
        _characters = characters.ToDictionary(c => c.Id);
        _supports = supports.ToDictionary(s => s.Id);
        _supportsByEventSkill = supports
            .SelectMany(s => s.GetEventSkillIds().Select(id => (id, s))).ToLookup(x => x.id, x => x.s);
    }

    public IReadOnlyList<CharacterCard> Characters { get; }

    public IReadOnlyList<SupportCard> Supports { get; }

    /// <summary>同梱データを読み込む。</summary>
    public static CardCatalog LoadDefault() => new(
        CoreJson.ReadEmbedded<CharacterCard[]>("character-cards.json"),
        CoreJson.ReadEmbedded<SupportCard[]>("support-cards.json"));

    public CharacterCard GetCharacter(int id) => _characters[id];

    public SupportCard GetSupport(int id) => _supports[id];

    /// <summary>同じウマ娘の育成ウマ娘。</summary>
    public IEnumerable<CharacterCard> GetByCharacter(int characterId) =>
        Characters.Where(c => c.CharacterId == characterId);

    /// <summary>イベントでそのスキルのヒントを得られるサポートカード。</summary>
    public IEnumerable<SupportCard> GetSupportsByEventSkill(int skillId) => _supportsByEventSkill[skillId];
}
