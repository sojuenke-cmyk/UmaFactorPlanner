using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using UmaTrainingPlanner.Core.Succession;

namespace UmaTrainingPlanner.Core.Planning;

/// <summary>トレーニングの画面の設定。本育成とは別に持つ。</summary>
/// <param name="CharacterCardId">育成ウマ娘。決めていなければ null。</param>
/// <param name="Deck">サポートカード。</param>
public sealed record TrainingSetup(int ScenarioId, int? CharacterCardId, IReadOnlyList<int> Deck);

/// <summary>保存するデータ。</summary>
public sealed record PlanData
{
    /// <summary>今の形式の版。</summary>
    public const int CurrentVersion = 1;

    public int Version { get; init; } = CurrentVersion;

    public IReadOnlyList<FactorPlan> Plans { get; init; } = [];

    public IReadOnlyList<Blueprint> Blueprints { get; init; } = [];

    /// <summary>トレーニングの画面の設定。決めていなければ null。</summary>
    public TrainingSetup? Training { get; init; }

    /// <summary>サポートカードの性能解放の段階。無いものは完凸とする。</summary>
    public IReadOnlyDictionary<int, int> SupportStages { get; init; } = new Dictionary<int, int>();
}

/// <summary>データを読み込み、変更を JSON で保存する。1 つ前の内容を「.bak」に残す。</summary>
public sealed class PlanStore(string path)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _loaded;

    /// <summary>データが変わった。</summary>
    public event EventHandler? Changed;

    public PlanData Data { get; private set; } = new();

    /// <summary>読み込む。失敗した間は保存できない(元のファイルを上書きしないため)。</summary>
    /// <exception cref="InvalidDataException">壊れているか、新しい版の形式。</exception>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _loaded = false;
            Data = await ReadAsync(cancellationToken);
            _loaded = true;
        }
        finally
        {
            _gate.Release();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>データを変えて保存する。保存に失敗したら、変更前のままにする。</summary>
    /// <exception cref="InvalidOperationException">読み込んでいない。</exception>
    public async Task UpdateAsync(Func<PlanData, PlanData> update, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!_loaded)
            {
                throw new InvalidOperationException("保存データを読み込めていないため、変更できません。");
            }

            var data = update(Data) with { Version = PlanData.CurrentVersion };
            await WriteAsync(data, cancellationToken);
            Data = data;
        }
        finally
        {
            _gate.Release();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private async Task<PlanData> ReadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return new();
        }

        await using var stream = File.OpenRead(path);
        try
        {
            return await JsonSerializer.DeserializeAsync<PlanData>(stream, Options, cancellationToken) switch
            {
                null => throw new InvalidDataException("保存データが空です。"),
                { Version: > PlanData.CurrentVersion } => throw new InvalidDataException("新しい版の保存データです。"),
                var data => data,
            };
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("保存データを読み込めません。", e);
        }
    }

    private async Task WriteAsync(PlanData data, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + ".tmp";
        await using (var stream = File.Create(temporary))
        {
            await JsonSerializer.SerializeAsync(stream, data, Options, cancellationToken);
        }

        if (File.Exists(path))
        {
            File.Replace(temporary, path, path + ".bak");
        }
        else
        {
            File.Move(temporary, path);
        }
    }
}
