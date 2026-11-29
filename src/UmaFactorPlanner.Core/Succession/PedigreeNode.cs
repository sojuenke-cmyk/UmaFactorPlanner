using System.Text.Json.Serialization;
using UmaFactorPlanner.Core.Factors;

namespace UmaFactorPlanner.Core.Succession;

/// <summary>因子設計図の 1 枠。遠い世代は赤因子だけ分かればよいので、ウマ娘を決めなくてもよい。</summary>
public sealed record PedigreeNode
{
    /// <summary>所持から置いたときの、その所持。手で決めたものなら null。</summary>
    public Guid? OwnedId { get; init; }

    /// <summary>育成ウマ娘(カード)。決めていなければ null。</summary>
    public int? CharacterCardId { get; init; }

    public IReadOnlyList<Factor> Factors { get; init; } = [];

    public PedigreeNode? Parent1 { get; init; }

    public PedigreeNode? Parent2 { get; init; }

    /// <summary>何も決まっておらず、継承元も無いか。</summary>
    [JsonIgnore]
    public bool IsEmpty =>
        OwnedId is null && CharacterCardId is null && Factors.Count == 0 && Parent1 is null && Parent2 is null;

    /// <summary>この個体を育成したときの継承元(最大 6 人)。</summary>
    public IEnumerable<(LegacySlot Slot, PedigreeNode Node)> GetLegacies()
    {
        (LegacySlot Slot, PedigreeNode? Node)[] slots =
        [
            (LegacySlot.Parent1, Parent1),
            (LegacySlot.Grandparent11, Parent1?.Parent1),
            (LegacySlot.Grandparent12, Parent1?.Parent2),
            (LegacySlot.Parent2, Parent2),
            (LegacySlot.Grandparent21, Parent2?.Parent1),
            (LegacySlot.Grandparent22, Parent2?.Parent2),
        ];
        return slots.Where(x => x.Node is not null).Select(x => (x.Slot, x.Node!));
    }
}
