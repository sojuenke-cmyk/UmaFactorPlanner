using System.Globalization;
using UmaFactorPlanner.Core.Cards;

namespace UmaFactorPlanner.Core.Images;

/// <summary>画像の取得元。</summary>
public sealed record ImageSources(string CharacterUrl, string SupportUrl, int IntervalMilliseconds)
{
    public static ImageSources LoadDefault() => CoreJson.ReadEmbedded<ImageSources>("image-sources.json");
}

/// <summary>1 枚の画像の保存先と取得元。</summary>
public sealed record CardImage(string Path, Uri Source);

/// <summary>カード画像の保存場所。</summary>
public sealed class CardImageStore(string root, CardCatalog catalog, ImageSources sources)
{
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static ReadOnlySpan<byte> PngEnd => [0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82];

    public string GetCharacterPath(int cardId) => GetPath("cards", cardId);

    public string GetSupportPath(int cardId) => GetPath("supports", cardId);

    /// <summary>すべての画像。</summary>
    public IEnumerable<CardImage> GetAll()
    {
        foreach (var card in catalog.Characters)
        {
            yield return new(GetCharacterPath(card.Id), CreateUri(sources.CharacterUrl, "{dressId}", card.DressId));
        }

        foreach (var card in catalog.Supports)
        {
            yield return new(GetSupportPath(card.Id), CreateUri(sources.SupportUrl, "{id}", card.Id));
        }
    }

    /// <summary>手元に無い画像。</summary>
    public IReadOnlyList<CardImage> GetMissing() => [.. GetAll().Where(i => !File.Exists(i.Path))];

    /// <summary>末尾まで揃った PNG か。</summary>
    public static bool IsCompletePng(ReadOnlySpan<byte> data) =>
        data.Length > 64 && data.StartsWith(PngSignature) && data.EndsWith(PngEnd);

    private static Uri CreateUri(string template, string placeholder, int id) =>
        new(template.Replace(placeholder, id.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));

    private string GetPath(string folder, int id) =>
        Path.Combine(root, folder, string.Create(CultureInfo.InvariantCulture, $"{id}.png"));
}
