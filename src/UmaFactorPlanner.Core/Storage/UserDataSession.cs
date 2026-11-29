namespace UmaFactorPlanner.Core.Storage;

/// <summary>読み込んだユーザーのデータを持ち、変更を保存する。</summary>
public sealed class UserDataSession(UserDataStore store)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _loaded;

    /// <summary>データが変わった。</summary>
    public event EventHandler? Changed;

    public UserData Data { get; private set; } = new();

    /// <summary>読み込む。失敗した間は保存できない(元のファイルを上書きしないため)。</summary>
    /// <exception cref="InvalidDataException">壊れているか、新しい版の形式。</exception>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _loaded = false;
            Data = await store.LoadAsync(cancellationToken);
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
    public async Task UpdateAsync(Func<UserData, UserData> update, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!_loaded)
            {
                throw new InvalidOperationException("保存データを読み込めていないため、変更できません。");
            }

            var data = update(Data);
            await store.SaveAsync(data, cancellationToken);
            Data = data;
        }
        finally
        {
            _gate.Release();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
