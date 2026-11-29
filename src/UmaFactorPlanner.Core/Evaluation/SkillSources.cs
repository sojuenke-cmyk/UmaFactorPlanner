using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Skills;

namespace UmaFactorPlanner.Core.Evaluation;

/// <summary>スキルの入手先の種類。</summary>
public enum SkillSourceKind
{
    /// <summary>因子の継承。</summary>
    Factor,

    /// <summary>育成ウマ娘の固有スキル。</summary>
    Unique,

    /// <summary>育成ウマ娘の初期スキル。</summary>
    Initial,

    /// <summary>育成ウマ娘の覚醒。</summary>
    Awakening,

    /// <summary>育成ウマ娘のイベント。</summary>
    TrainingEvent,

    /// <summary>育成ウマ娘のスキルの進化。</summary>
    Evolution,

    /// <summary>サポートカードのヒント。</summary>
    SupportHint,

    /// <summary>サポートカードのイベント。</summary>
    SupportEvent,
}

/// <summary>スキルの入手先。</summary>
/// <param name="CardId">育成ウマ娘かサポートカード。因子なら、緑因子の元の育成ウマ娘。</param>
/// <param name="Level">覚醒 Lv。覚醒でなければ 0。</param>
public sealed record SkillSource(SkillSourceKind Kind, int? CardId = null, int Level = 0);

/// <summary>スキルの入手先の一覧。</summary>
public sealed class SkillSourceCatalog
{
    private readonly ILookup<int, SkillSource> _sources;

    public SkillSourceCatalog(
        SkillCatalog skills, FactorCatalog factors, CardCatalog cards, TrainingEventCatalog events)
    {
        IEnumerable<(int SkillId, SkillSource Source)> all =
        [
            .. factors.Factors.Where(f => f.SkillId is not null)
                .Select(f => (f.SkillId!.Value, new SkillSource(SkillSourceKind.Factor, f.CharacterCardId))),
            .. cards.Characters.SelectMany(c => c.UniqueSkillIds.Select(s => (s, new SkillSource(SkillSourceKind.Unique, c.Id)))),
            .. cards.Characters.SelectMany(c => c.InitialSkillIds.Select(s => (s, new SkillSource(SkillSourceKind.Initial, c.Id)))),
            .. cards.Characters.SelectMany(c => c.AwakeningSkills
                .Select(a => (a.SkillId, new SkillSource(SkillSourceKind.Awakening, c.Id, a.Level)))),
            .. events.Cards.SelectMany(c => c.Skills
                .Select(s => (s.SkillId, new SkillSource(SkillSourceKind.TrainingEvent, c.CardId)))),
            .. skills.Skills.Where(s => s.Evolution is not null)
                .Select(s => (s.Id, new SkillSource(SkillSourceKind.Evolution, s.Evolution!.CharacterCardId))),
            .. cards.Supports.SelectMany(c => c.HintSkillIds.Select(s => (s, new SkillSource(SkillSourceKind.SupportHint, c.Id)))),
            .. cards.Supports.SelectMany(c => c.GetEventSkillIds()
                .Select(s => (s, new SkillSource(SkillSourceKind.SupportEvent, c.Id)))),
        ];
        _sources = all.Distinct().ToLookup(x => x.SkillId, x => x.Source);
    }

    /// <summary>そのスキルの入手先。</summary>
    public IEnumerable<SkillSource> Get(int skillId) => _sources[skillId];
}
