using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Farming;
using UmaFactorPlanner.Core.Images;

namespace UmaFactorPlanner.ViewModels;

/// <summary>所持の 1 人分の因子の表示。</summary>
public sealed record OwnedUmaSection(string Role, string Name, string? ImagePath, IReadOnlyList<Factor> Factors);

/// <summary>所持の 1 件の表示。</summary>
public sealed class OwnedItemViewModel
{
    public OwnedItemViewModel(OwnedUma uma, CardCatalog cards, CardImageStore images)
    {
        Uma = uma;
        var sections = new List<OwnedUmaSection> { Create("本人", uma.CharacterCardId, uma.Factors) };
        OwnedParent?[] parents = [uma.Parent1, uma.Parent2];
        for (var i = 0; i < parents.Length; i++)
        {
            if (parents[i] is { } parent)
            {
                sections.Add(Create($"継承元 {i + 1}", parent.CharacterCardId, parent.Factors));
            }
        }

        Sections = sections;

        OwnedUmaSection Create(string role, int? cardId, IReadOnlyList<Factor> factors) => cardId is { } id
            ? new(role, GetName(cards.GetCharacter(id)), images.GetCharacterPath(id), factors)
            : new(role, "(不明)", null, factors);
    }

    public OwnedUma Uma { get; }

    public IReadOnlyList<OwnedUmaSection> Sections { get; }

    public string Name => Sections[0].Name;

    public string? ImagePath => Sections[0].ImagePath;

    /// <summary>青・赤・緑の因子。</summary>
    public IReadOnlyList<Factor> MainFactors =>
        [.. Uma.Factors.Where(f => f.Definition.Color != FactorColor.White)];

    public int WhiteCount => Uma.Factors.Count(f => f.Definition.Color == FactorColor.White);

    public DateTimeOffset RegisteredAt => Uma.RegisteredAt.ToLocalTime();

    private static string GetName(CharacterCard card) => $"{card.Title} {card.CharacterName}";
}
