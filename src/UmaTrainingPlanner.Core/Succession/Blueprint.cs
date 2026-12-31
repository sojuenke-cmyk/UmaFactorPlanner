using System.Text.Json.Serialization;
using UmaTrainingPlanner.Core.Cards;

namespace UmaTrainingPlanner.Core.Succession;

/// <summary>赤因子。</summary>
/// <param name="Stars">星(1〜3)。</param>
public sealed record RedFactor(AptitudeKind Kind, int Stars);

/// <summary>設計図の 1 枠。</summary>
public sealed record PedigreeNode
{
    /// <summary>育成ウマ娘(カード)。決めていなければ null。</summary>
    public int? CharacterCardId { get; init; }

    public RedFactor? Red { get; init; }

    public PedigreeNode? Parent1 { get; init; }

    public PedigreeNode? Parent2 { get; init; }

    /// <summary>何も決まっておらず、継承元も無いか。</summary>
    [JsonIgnore]
    public bool IsEmpty => CharacterCardId is null && Red is null && Parent1 is null && Parent2 is null;

    /// <summary>この個体を育成したときの継承元(最大 6 人)。</summary>
    public IEnumerable<PedigreeNode> GetLegacies()
    {
        PedigreeNode?[] nodes = [Parent1, Parent1?.Parent1, Parent1?.Parent2, Parent2, Parent2?.Parent1, Parent2?.Parent2];
        return nodes.OfType<PedigreeNode>();
    }
}

/// <summary>因子設計図。</summary>
public sealed record Blueprint
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    /// <summary>育成ウマ娘を根とする家系。</summary>
    public required PedigreeNode Root { get; init; }
}

/// <summary>
/// 設計図の枠の位置と編集。位置は、育成ウマ娘からたどる親の番号(1 か 2)を並べた文字列。
/// 育成ウマ娘が空文字、親 1 が「1」、親 1 の親 2 が「12」。
/// </summary>
public static class PedigreePath
{
    /// <summary>育成ウマ娘から数えた最も遠い世代。</summary>
    public const int MaxGeneration = 4;

    /// <summary>その世代の位置。左から順。</summary>
    public static IReadOnlyList<string> GetGeneration(int generation) => generation == 0
        ? [""]
        : [.. GetGeneration(generation - 1).SelectMany(p => new[] { p + "1", p + "2" })];

    public static PedigreeNode? Get(PedigreeNode? root, string path) =>
        path.Aggregate(root, (node, side) => side == '1' ? node?.Parent1 : node?.Parent2);

    /// <summary>枠とその継承元を置き換える。null なら空にする。最も遠い世代より先は切り落とす。</summary>
    public static PedigreeNode Replace(PedigreeNode root, string path, PedigreeNode? node)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(path.Length, MaxGeneration);
        return ReplaceCore(root, path, Trim(node, MaxGeneration - path.Length)) ?? new();
    }

    /// <summary>枠の中身だけを変え、継承元はそのままにする。</summary>
    public static PedigreeNode Update(PedigreeNode root, string path, Func<PedigreeNode, PedigreeNode> update) =>
        Replace(root, path, update(Get(root, path) ?? new()));

    private static PedigreeNode? Trim(PedigreeNode? node, int generations) => node is null || generations < 0 ? null : node with
    {
        Parent1 = Trim(node.Parent1, generations - 1),
        Parent2 = Trim(node.Parent2, generations - 1),
    };

    private static PedigreeNode? ReplaceCore(PedigreeNode? current, string path, PedigreeNode? node)
    {
        if (path.Length == 0)
        {
            return node is { IsEmpty: true } ? null : node;
        }

        var updated = current ?? new();
        updated = path[0] == '1'
            ? updated with { Parent1 = ReplaceCore(updated.Parent1, path[1..], node) }
            : updated with { Parent2 = ReplaceCore(updated.Parent2, path[1..], node) };
        return updated.IsEmpty ? null : updated;
    }
}
