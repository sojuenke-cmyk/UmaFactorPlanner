using System.Collections.ObjectModel;

namespace UmaTrainingPlanner.ViewModels;

/// <summary>一覧の差分の反映。作り直すより速く、画面の位置も変わらない。</summary>
public static class CollectionSync
{
    /// <summary>差分が少なく、残るものの順が同じなら、差分だけ反映する。</summary>
    /// <param name="limit">反映する差分の上限。</param>
    /// <returns>反映したか。false なら、何も変えていない。</returns>
    public static bool TrySync<T>(this ObservableCollection<T> target, IReadOnlyList<T> items, int limit)
        where T : class
    {
        var (current, next) = (target.ToHashSet(), items.ToHashSet());
        var removed = current.Where(i => !next.Contains(i)).ToArray();
        if (removed.Length + next.Count(i => !current.Contains(i)) > limit
            || !target.Where(next.Contains).SequenceEqual(items.Where(current.Contains)))
        {
            return false;
        }

        foreach (var item in removed)
        {
            target.Remove(item);
        }

        for (var i = 0; i < items.Count; i++)
        {
            if (i >= target.Count || !target[i].Equals(items[i]))
            {
                target.Insert(i, items[i]);
            }
        }

        return true;
    }
}
