using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UmaTrainingPlanner.Core.Images;

namespace UmaTrainingPlanner.ViewModels;

/// <summary>不足画像の取得の ViewModel。</summary>
public sealed partial class ImageUpdateViewModel(CardImageDownloader downloader) : ObservableObject
{
    [ObservableProperty]
    public partial int Completed { get; private set; }

    [ObservableProperty]
    public partial int Total { get; private set; }

    [ObservableProperty]
    public partial string Message { get; private set; } = "";

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task UpdateAsync(CancellationToken cancellationToken)
    {
        var progress = new Progress<ImageDownloadProgress>(p =>
        {
            Completed = p.Completed + p.Failed;
            Total = p.Total;
        });

        Message = "不足している画像を確認しています";
        try
        {
            var result = await downloader.DownloadMissingAsync(progress, cancellationToken);
            Message = result switch
            {
                { Status: ImageDownloadStatus.Refused } => "取得元に拒否されたため、画像の取得を止めました",
                { Status: ImageDownloadStatus.Unreachable } => "取得元につながらないため、画像の取得を止めました",
                { Failed: > 0 } => $"画像を {result.Downloaded} 件取得しました({result.Failed} 件は取得できませんでした)",
                { Downloaded: > 0 } => $"画像を {result.Downloaded} 件取得しました",
                _ => "画像はすべて揃っています",
            };
        }
        catch (OperationCanceledException)
        {
            Message = "画像の取得を中断しました";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Message = $"画像を保存できませんでした: {e.Message}";
        }
    }
}
