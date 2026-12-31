using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UmaTrainingPlanner.Core.Updates;
using UmaTrainingPlanner.Services;

namespace UmaTrainingPlanner.ViewModels;

/// <summary>データの取得の ViewModel。</summary>
public sealed partial class DataUpdateViewModel(DataUpdater updater, DataStore store, IRestartService restartService)
    : ObservableObject
{
    [ObservableProperty]
    public partial string Message { get; private set; } = $"データ {store.ActiveVersion}";

    /// <summary>再起動すると新しいデータになるか。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestartCommand))]
    public partial bool CanRestart { get; private set; }

    [RelayCommand]
    private async Task UpdateAsync(CancellationToken cancellationToken)
    {
        var current = $"データ {store.ActiveVersion}";
        Message = $"{current}(新しいデータを確認しています)";
        try
        {
            var result = await updater.UpdateAsync(cancellationToken);
            var pending = store.PendingVersion;
            CanRestart = pending is not null;
            Message = result.Status switch
            {
                DataUpdateStatus.Downloaded => $"新しいデータ {result.Version} を取得しました。再起動すると反映されます",
                _ when pending is not null => $"新しいデータ {pending} を取得済みです。再起動すると反映されます",
                DataUpdateStatus.UpToDate => $"{current}(最新)",
                DataUpdateStatus.Refused => $"{current}(GitHub に拒否されたため、新しいデータを確認できませんでした)",
                DataUpdateStatus.Unreachable => $"{current}(GitHub につながらないため、新しいデータを確認できませんでした)",
                _ => $"{current}(取得したデータを読み込めないため、使いませんでした)",
            };
        }
        catch (OperationCanceledException)
        {
            Message = current;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Message = $"{current}(新しいデータを保存できませんでした: {e.Message})";
        }
    }

    [RelayCommand(CanExecute = nameof(CanRestart))]
    private void Restart() => restartService.Restart();
}
