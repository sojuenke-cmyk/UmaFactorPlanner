using System.IO;
using System.Text.Json;
using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Farming;
using UmaFactorPlanner.Core.Racing;
using UmaFactorPlanner.Core.Storage;
using UmaFactorPlanner.Core.Succession;

namespace UmaFactorPlanner.Tests.Storage;

public sealed class UserDataStoreTests : IDisposable
{
    private static readonly FactorCatalog Factors = FactorCatalog.LoadDefault();

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "UmaFactorPlannerTests", Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(_folder, "data", "user-data.json");

    private UserDataStore Store => new(FilePath, Factors);

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, true);
        }
    }

    private static Factor Factor(string name, int stars) => new(Factors.FindByName(name)!, stars);

    private static UserData CreateData()
    {
        // 4 代上までの 31 枠。
        var node = new PedigreeNode { Factors = [Factor("芝", 3)] };
        for (var i = 0; i < 4; i++)
        {
            node = new() { CharacterCardId = 100101 + i, Factors = [Factor("スピード", 2)], Parent1 = node, Parent2 = node };
        }

        var plan = new FarmingPlan
        {
            Id = Guid.NewGuid(),
            Name = "ダート周回",
            Pedigree = node,
            Goal = new()
            {
                Blues = [StatKind.Speed],
                BlueMinStars = 3,
                Reds = [AptitudeKind.Dirt],
                RequiredWhites = [new(20001, 2, SkillGrade.Gold)],
            },
            Conditions = new()
            {
                Stats = new Dictionary<StatKind, int> { [StatKind.Speed] = 1200 },
                HighAptitudes = [AptitudeKind.Dirt],
                DesignatedRed = AptitudeKind.Dirt,
                MaxRedraws = 3,
            },
        };
        var record = new FarmingRecord
        {
            Id = Guid.NewGuid(),
            PlanId = plan.Id,
            RecordedAt = new(2026, 11, 29, 12, 0, 0, TimeSpan.FromHours(9)),
            CharacterCardId = 100402,
            Scenario = "駿大祭",
            Redraws = 2,
            Factors = [Factor("根性", 2), Factor("グッときて♪Chu", 2)],
        };
        return new()
        {
            Plans = [plan],
            Records = [record],
            Owned = [OwnedUma.FromRecord(record, plan, Guid.NewGuid(), record.RecordedAt)],
        };
    }

    [Fact]
    public async Task 無ければ空()
    {
        var data = await Store.LoadAsync();

        Assert.Empty(data.Owned);
        Assert.Empty(data.Plans);
        Assert.Empty(data.Records);
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public async Task 保存して読み込むと同じ内容()
    {
        var data = CreateData();

        await Store.SaveAsync(data);
        var loaded = await Store.LoadAsync();

        Assert.Equal(JsonSerializer.Serialize(data), JsonSerializer.Serialize(loaded));
        Assert.Equal(data.Plans[0].Pedigree.GetLegacies().Count(), loaded.Plans[0].Pedigree.GetLegacies().Count());
        Assert.Equal("駿大祭", loaded.Records[0].Scenario);
    }

    [Fact]
    public async Task 因子はIDと星だけ保存する()
    {
        await Store.SaveAsync(CreateData());
        var text = await File.ReadAllTextAsync(FilePath);

        Assert.DoesNotContain("グッときて", text);
        Assert.Contains("100402", text);
    }

    [Fact]
    public async Task 上書きすると前の内容が残る()
    {
        await Store.SaveAsync(CreateData());
        var before = await File.ReadAllTextAsync(FilePath);
        await Store.SaveAsync(new());

        Assert.Equal(before, await File.ReadAllTextAsync(FilePath + ".bak"));
        Assert.Empty((await Store.LoadAsync()).Records);
        Assert.False(File.Exists(FilePath + ".tmp"));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("""{ "version": 999 }""")]
    [InlineData("""{ "owned": [{ "id": "7b0f0c8e-3c5d-4c57-9d6f-0d4b6a2f6a11", "characterCardId": 100101, "registeredAt": "2026-11-29T00:00:00Z", "factors": [{ "id": -1, "stars": 1 }] }] }""")]
    [InlineData("""{ "owned": [{ "id": "7b0f0c8e-3c5d-4c57-9d6f-0d4b6a2f6a11", "characterCardId": 100101, "registeredAt": "2026-11-29T00:00:00Z", "factors": [{ "id": 1, "stars": 4 }] }] }""")]
    public async Task 読み込めないデータは例外にしてファイルを変えない(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        await File.WriteAllTextAsync(FilePath, text);

        await Assert.ThrowsAsync<InvalidDataException>(() => Store.LoadAsync());
        Assert.Equal(text, await File.ReadAllTextAsync(FilePath));
    }

    [Fact]
    public void 記録から所持に登録する()
    {
        var data = CreateData();
        var owned = data.Owned[0];

        Assert.Equal((100402, data.Records[0].Id), (owned.CharacterCardId, owned.RecordId));
        Assert.Equal(data.Records[0].Factors, owned.Factors);
        Assert.Equal(data.Plans[0].Pedigree.Parent1!.CharacterCardId, owned.Parent1?.CharacterCardId);
        Assert.Null(OwnedUma.FromRecord(data.Records[0], null, Guid.NewGuid(), default).Parent1);
    }
}
