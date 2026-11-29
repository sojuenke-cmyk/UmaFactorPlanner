using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using UmaFactorPlanner.Core.Evaluation;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Farming;
using UmaFactorPlanner.Core.Succession;

namespace UmaFactorPlanner.Core.Storage;

/// <summary>ユーザーのデータ。</summary>
public sealed record UserData
{
    /// <summary>今の形式の版。</summary>
    public const int CurrentVersion = 1;

    public int Version { get; init; } = CurrentVersion;

    public IReadOnlyList<OwnedUma> Owned { get; init; } = [];

    public IReadOnlyList<RaceGoal> Goals { get; init; } = [];

    public IReadOnlyList<Blueprint> Blueprints { get; init; } = [];

    public IReadOnlyList<FarmingPlan> Plans { get; init; } = [];

    public IReadOnlyList<FarmingRecord> Records { get; init; } = [];
}

/// <summary>ユーザーのデータを JSON で保存する。1 つ前の内容を「.bak」に残す。</summary>
public sealed class UserDataStore(string path, FactorCatalog factors)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    private readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        MaxDepth = 64,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(), new FactorConverter(factors) },
    };

    private string BackupPath => path + ".bak";

    private string TemporaryPath => path + ".tmp";

    /// <summary>読み込む。ファイルが無ければ空のデータを返す。</summary>
    /// <exception cref="InvalidDataException">壊れているか、新しい版の形式。ファイルは変更しない。</exception>
    public async Task<UserData> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(path))
            {
                return new();
            }

            await using var stream = File.OpenRead(path);
            UserData? data;
            try
            {
                data = await JsonSerializer.DeserializeAsync<UserData>(stream, _options, cancellationToken);
            }
            catch (JsonException e)
            {
                throw new InvalidDataException("保存データを読み込めません。", e);
            }

            return data switch
            {
                null => throw new InvalidDataException("保存データが空です。"),
                { Version: > UserData.CurrentVersion } => throw new InvalidDataException("新しい版の保存データです。"),
                _ => data,
            };
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>保存する。途中で失敗しても、元のファイルは残る。</summary>
    public async Task SaveAsync(UserData data, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            await using (var stream = File.Create(TemporaryPath))
            {
                await JsonSerializer.SerializeAsync(
                    stream, data with { Version = UserData.CurrentVersion }, _options, cancellationToken);
            }

            if (File.Exists(path))
            {
                File.Replace(TemporaryPath, path, BackupPath);
            }
            else
            {
                File.Move(TemporaryPath, path);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>因子を ID と星だけで保存する。</summary>
    private sealed class FactorConverter(FactorCatalog factors) : JsonConverter<Factor>
    {
        public override Factor Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var value = JsonSerializer.Deserialize<StoredFactor>(ref reader, options);
            return value is { Stars: >= 1 and <= 3 } && factors.Find(value.Id) is { } definition
                ? new(definition, value.Stars)
                : throw new JsonException($"因子が正しくありません(ID {value?.Id}、星 {value?.Stars})。");
        }

        public override void Write(Utf8JsonWriter writer, Factor value, JsonSerializerOptions options) =>
            JsonSerializer.Serialize(writer, new StoredFactor(value.Definition.Id, value.Stars), options);
    }

    private sealed record StoredFactor(int Id, int Stars);
}
