using System.Collections.ObjectModel;
using UmaTrainingPlanner.ViewModels;

namespace UmaTrainingPlanner.Tests.ViewModels;

public class CollectionSyncTests
{
    [Theory]
    [InlineData("a b c", "a b c", true)]
    [InlineData("a b c", "a c", true)]
    [InlineData("a c", "a b c d", true)]
    [InlineData("b c", "a c d", true)]
    [InlineData("a b c", "c b a", false)]
    [InlineData("a b c", "d e f g", false)]
    [InlineData("", "a b", true)]
    public void 差分だけ反映する(string before, string after, bool expected)
    {
        string[] items = after.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var target = new ObservableCollection<string>(before.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var original = target.ToArray();

        Assert.Equal(expected, target.TrySync(items, 4));
        Assert.Equal(expected ? items : original, target);
    }
}
