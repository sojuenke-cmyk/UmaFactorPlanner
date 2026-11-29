using UmaFactorPlanner.Core.Farming;

namespace UmaFactorPlanner.Core.Succession;

/// <summary>因子設計図。</summary>
public sealed record Blueprint
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    /// <summary>目標。決めなければ null。</summary>
    public Guid? GoalId { get; init; }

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

    /// <summary>すべての位置(31 枠)。世代の近い順。</summary>
    public static IReadOnlyList<string> All { get; } =
        [.. Enumerable.Range(0, MaxGeneration + 1).SelectMany(GetGeneration)];

    /// <summary>その世代の位置。上から順。</summary>
    public static IReadOnlyList<string> GetGeneration(int generation) => generation == 0
        ? [""]
        : [.. GetGeneration(generation - 1).SelectMany(p => new[] { p + "1", p + "2" })];

    public static PedigreeNode? Get(PedigreeNode? root, string path) =>
        path.Aggregate(root, (node, side) => side == '1' ? node?.Parent1 : node?.Parent2);

    /// <summary>枠の中身を置き換える。その枠の継承元も、渡したものになる。</summary>
    /// <param name="node">null なら、枠とその継承元を空にする。</param>
    public static PedigreeNode Replace(PedigreeNode root, string path, PedigreeNode? node)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(path.Length, MaxGeneration);
        return ReplaceCore(root, path, node) ?? new();
    }

    /// <summary>枠の中身だけを変え、継承元はそのままにする。</summary>
    public static PedigreeNode Update(PedigreeNode root, string path, Func<PedigreeNode, PedigreeNode> update) =>
        Replace(root, path, update(Get(root, path) ?? new()));

    /// <summary>所持のウマ娘を置くときの枠。継承元 2 人も入る。</summary>
    public static PedigreeNode FromOwned(OwnedUma owned) => new()
    {
        OwnedId = owned.Id,
        CharacterCardId = owned.CharacterCardId,
        Factors = owned.Factors,
        Parent1 = FromParent(owned.Parent1),
        Parent2 = FromParent(owned.Parent2),
    };

    /// <summary>最も遠い世代より先を切り落とす。</summary>
    public static PedigreeNode? Trim(PedigreeNode? node, int generations) => node is null || generations < 0 ? null : node with
    {
        Parent1 = Trim(node.Parent1, generations - 1),
        Parent2 = Trim(node.Parent2, generations - 1),
    };

    private static PedigreeNode? FromParent(OwnedParent? parent) =>
        parent is null ? null : new() { CharacterCardId = parent.CharacterCardId, Factors = parent.Factors };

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
