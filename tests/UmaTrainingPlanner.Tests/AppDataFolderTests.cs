using System.IO;
using UmaTrainingPlanner.Core;

namespace UmaTrainingPlanner.Tests;

public sealed class AppDataFolderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "UmaTrainingPlanner.Tests", Guid.NewGuid().ToString("N"));

    public AppDataFolderTests() => Directory.CreateDirectory(_root);

    private string Current => Path.Combine(_root, "UmaTrainingPlanner");

    private string Former => Path.Combine(_root, "UmaFactorPlanner");

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void 前の名前のフォルダーを中身ごと引き継ぐ()
    {
        Write(Former, "plans.json", "前");
        Write(Path.Combine(Former, "images"), "1.png", "画像");

        Assert.Equal(Current, AppDataFolder.Resolve(_root));

        Assert.False(Directory.Exists(Former));
        Assert.Equal("前", File.ReadAllText(Path.Combine(Current, "plans.json")));
        Assert.Equal("画像", File.ReadAllText(Path.Combine(Current, "images", "1.png")));
    }

    [Fact]
    public void 今の名前のフォルダーがあれば前のものに触れない()
    {
        Write(Former, "plans.json", "前");
        Write(Current, "plans.json", "今");

        Assert.Equal(Current, AppDataFolder.Resolve(_root));

        Assert.Equal("前", File.ReadAllText(Path.Combine(Former, "plans.json")));
        Assert.Equal("今", File.ReadAllText(Path.Combine(Current, "plans.json")));
    }

    [Fact]
    public void どちらも無ければ今の名前を使う()
    {
        Assert.Equal(Current, AppDataFolder.Resolve(_root));
        Assert.False(Directory.Exists(Current));
    }

    [Fact]
    public void 使用中で引き継げなければ前のものを使う()
    {
        Write(Former, "plans.json", "前");
        using (File.Open(Path.Combine(Former, "plans.json"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal(Former, AppDataFolder.Resolve(_root));
        }

        Assert.False(Directory.Exists(Current));
        Assert.Equal("前", File.ReadAllText(Path.Combine(Former, "plans.json")));
        Assert.Equal(Current, AppDataFolder.Resolve(_root));
    }

    private static void Write(string folder, string name, string text)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, name), text);
    }
}
