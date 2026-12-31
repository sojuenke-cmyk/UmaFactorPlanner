using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UmaTrainingPlanner.Core.Importing;
using UmaTrainingPlanner.Core.Planning;
using UmaTrainingPlanner.Services;

namespace UmaTrainingPlanner.ViewModels;

/// <summary>比較の表の 1 行。狙うスキル 1 つと、ウマ娘ごとの因子。</summary>
/// <param name="Cells">読み込んだウマ娘の順。</param>
/// <param name="IsOwned">誰かが持っているか。</param>
public sealed record FactorComparisonRow(string Name, TargetPriority Priority, IReadOnlyList<FactorCheckRow> Cells, bool IsOwned);

/// <summary>結合した因子画像かゲームの画面からウマ娘の因子を読み、狙うスキルの因子をどれだけ持つかを比べる ViewModel。</summary>
public sealed partial class FactorCheckViewModel : ObservableObject
{
    private const string Guide = "ウマ娘詳細の「継承」を開いて、一番上からゆっくりスクロールしてください";

    // 別のウマ娘とみなす、つながらない画面の続く数。スクロール中の乱れた画面と区別する。
    private const int ApartScreens = 3;

    // 因子の画面を離れたとみなす、因子の無い画面の続く数。
    private const int LeftScreens = 2;

    private readonly PlannerViewModel _planner;
    private readonly FactorReader _reader;
    private readonly IImageLoader _loader;
    private readonly IGameScreen _screen;
    private readonly IDialogService _dialogs;
    private readonly IClipboardService _clipboard;

    // 画面から読んでいるウマ娘。まだ因子が見えていなければ null。
    private FactorSetViewModel? _current;
    private int _count;
    private bool _restartRequested;
    private bool _nextRequested;

    public FactorCheckViewModel(
        PlannerViewModel planner,
        FactorReader reader,
        IImageLoader loader,
        IGameScreen screen,
        IDialogService dialogs,
        IClipboardService clipboard)
    {
        _planner = planner;
        _reader = reader;
        _loader = loader;
        _screen = screen;
        _dialogs = dialogs;
        _clipboard = clipboard;
        planner.PropertyChanged += OnPlannerChanged;
        RefreshRows();
    }

    /// <summary>読み込んだウマ娘。読んだ順。</summary>
    public ObservableCollection<FactorSetViewModel> Sets { get; } = [];

    /// <summary>内訳を見るウマ娘。</summary>
    [ObservableProperty]
    public partial FactorSetViewModel? Selected { get; set; }

    /// <summary>狙うスキルごとの比較。優先度の高い順。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<FactorComparisonRow> Rows { get; private set; } = [];

    /// <summary>狙うスキルの数。</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = "";

    /// <summary>読み取りの様子。</summary>
    [ObservableProperty]
    public partial string Message { get; private set; } = "";

    /// <summary>このタブを開いているか。ほかのタブでは Ctrl+V に応じない。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PasteCommand))]
    public partial bool IsActive { get; set; }

    /// <summary>画像か画面を読んでいるか。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand), nameof(DropCommand), nameof(PasteCommand), nameof(CaptureCommand), nameof(RemoveCommand), nameof(ClearCommand))]
    public partial bool IsReading { get; private set; }

    /// <summary>画面を読んでいるか。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand), nameof(RestartCommand))]
    public partial bool IsCapturing { get; private set; }

    /// <summary>画像を選んで読む。</summary>
    [RelayCommand(CanExecute = nameof(CanRead))]
    private Task OpenAsync() => ReadAsync(_dialogs.PickImages());

    /// <summary>落とされた画像を読む。</summary>
    [RelayCommand(CanExecute = nameof(CanRead))]
    private Task DropAsync(string[] paths) => ReadAsync(paths);

    /// <summary>クリップボードの画像か、コピーした画像のファイルを読む。</summary>
    [RelayCommand(CanExecute = nameof(CanPaste))]
    private async Task PasteAsync()
    {
        try
        {
            var content = _clipboard.Read();
            if (content.Image is { } image)
            {
                await ReadAsync([("貼り付けた画像", () => image)]);
            }
            else if (content.Files.Count > 0)
            {
                await ReadAsync(content.Files);
            }
            else
            {
                Message = "クリップボードに画像がありません";
            }
        }
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            Message = $"貼り付けられませんでした: {e.Message}";
        }
    }

    /// <summary>画面の読み取りを始める。止めるまで、見えた因子を加える。別のウマ娘を開くと、次の列に分ける。</summary>
    [RelayCommand(IncludeCancelCommand = true, CanExecute = nameof(CanRead))]
    private async Task CaptureAsync(CancellationToken cancellationToken)
    {
        IsReading = IsCapturing = true;
        (_restartRequested, _nextRequested) = (false, false);
        _reader.Clear();
        Message = "準備しています";
        var end = "ゲームのウィンドウが閉じました";

        // 因子の無い画面と、つながらない画面の続いた数。
        var (empty, apart) = (0, 0);
        try
        {
            await Task.Run(_reader.Prepare, cancellationToken);
            Message = Guide;
            await foreach (var image in _screen.CaptureAsync(cancellationToken))
            {
                var result = await AddAsync(image);
                if (_restartRequested)
                {
                    RestartCurrent();
                    (empty, apart) = (0, 0);
                    continue;
                }

                apart = result == ScanResult.NotConnected ? apart + 1 : 0;
                empty = result switch
                {
                    ScanResult.NoFactors => empty + 1,
                    ScanResult.NotConnected => empty,
                    _ => 0,
                };
                if (apart >= ApartScreens && (empty >= LeftScreens || _nextRequested))
                {
                    FinishCurrent();
                    (empty, apart) = (0, 0);
                    result = await AddAsync(image);
                }

                if (result == ScanResult.Added)
                {
                    ShowCurrent();
                }

                Message = GetMessage(result);
            }
        }
        catch (OperationCanceledException)
        {
            end = "読み取りを止めました";
        }
        catch (InvalidOperationException e)
        {
            end = e.Message;
        }

        if (_restartRequested)
        {
            RestartCurrent();
        }

        Message = _current is null ? end : $"{end}。{_current.Title}: {_current.CountText}";
        FinishCurrent();
        IsReading = IsCapturing = false;

        Task<ScanResult> AddAsync(PixelImage image) => Task.Run(
            () => _reader.AddScreen(image, empty >= LeftScreens, cancellationToken), cancellationToken);
    }

    /// <summary>今のウマ娘を終え、別のウマ娘が見えたら次の列に読む。</summary>
    [RelayCommand(CanExecute = nameof(IsCapturing))]
    private void Next() => _nextRequested = _current is not null;

    /// <summary>画面から読んでいるウマ娘を捨て、最初から読む。</summary>
    [RelayCommand(CanExecute = nameof(IsCapturing))]
    private void Restart() => _restartRequested = true;

    /// <summary>裏で読んでいない間に、読んでいるウマ娘を捨てる。</summary>
    private void RestartCurrent()
    {
        var current = _current;
        FinishCurrent();
        _restartRequested = false;
        if (current is not null)
        {
            RemoveSet(current);
        }

        Message = Guide;
    }

    /// <summary>読み込んだウマ娘を 1 人消す。</summary>
    [RelayCommand(CanExecute = nameof(CanRead))]
    private void Remove(FactorSetViewModel set) => RemoveSet(set);

    /// <summary>読み込んだウマ娘をすべて消す。</summary>
    [RelayCommand(CanExecute = nameof(CanRead))]
    private void Clear()
    {
        Sets.Clear();
        Selected = null;
        _count = 0;
        Message = "";
        RefreshRows();
    }

    private bool CanRead() => !IsReading;

    private bool CanPaste() => IsActive && CanRead();

    private Task ReadAsync(IReadOnlyList<string> paths) =>
        ReadAsync([.. paths.Select(p => (Path.GetFileName(p), (Func<PixelImage>)(() => _loader.Load(p))))]);

    /// <summary>画像を順に読み、それぞれを 1 列にする。</summary>
    private async Task ReadAsync(IReadOnlyList<(string Name, Func<PixelImage> Load)> images)
    {
        if (images.Count == 0)
        {
            return;
        }

        IsReading = true;
        var messages = new List<string>();
        foreach (var (index, (name, load)) in images.Index())
        {
            Message = images.Count == 1 ? "読み取っています" : $"読み取っています({index + 1}/{images.Count})";
            try
            {
                await Task.Run(() => _reader.ReadImage(load()));
                var sections = _reader.Sections;
                var set = AddSet(name);
                set.SetFactors(sections);
                set.Trim();
                RefreshRows();
                messages.Add($"{set.Title}: {set.CountText}" + (sections.Count > FactorSetViewModel.People
                    ? $"。{sections.Count} 人分のうち、先頭の {FactorSetViewModel.People} 人だけを使います"
                    : ""));
            }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                messages.Add($"{name} を読み取れませんでした: {e.Message}");
            }
        }

        _reader.Clear();
        Message = string.Join("\n", messages);
        IsReading = false;
    }

    private FactorSetViewModel AddSet(string? source)
    {
        var set = new FactorSetViewModel($"ウマ娘 {++_count}", source, RefreshRows);
        set.SetTargets(_planner.Targets);
        Sets.Add(set);
        Selected = set;
        return set;
    }

    private void RemoveSet(FactorSetViewModel set)
    {
        var index = Sets.IndexOf(set);
        if (index < 0)
        {
            return;
        }

        var selected = Selected == set ? null : Selected;
        Sets.RemoveAt(index);
        Selected = selected ?? (Sets.Count == 0 ? null : Sets[Math.Min(index, Sets.Count - 1)]);
        RefreshRows();
    }

    /// <summary>画面から読んだ内容を列に出す。</summary>
    private void ShowCurrent()
    {
        _current ??= AddSet(null);
        _current.SetFactors(_reader.Sections);
        RefreshRows();
    }

    /// <summary>画面から読んでいるウマ娘を終える。</summary>
    private void FinishCurrent()
    {
        _current?.Trim();
        _current = null;
        _nextRequested = false;
        _reader.Clear();
    }

    private string GetMessage(ScanResult result)
    {
        if (_current is not { } current)
        {
            return Guide;
        }

        var text = $"{current.Title}: {current.CountText}";
        return result switch
        {
            _ when _nextRequested => $"{text}。次のウマ娘の「継承」を、一番上から見せてください",
            ScanResult.NotConnected =>
                "前に読んだ所とつながりません。少し戻してください。別のウマ娘を読むときは「次のウマ娘へ」を押してください",
            _ when !_reader.HasStart => $"{text}。一番上まで戻すと、本人の因子がそろいます",
            _ => $"読み取り中。{text}",
        };
    }

    private void OnPlannerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlannerViewModel.Targets))
        {
            foreach (var set in Sets)
            {
                set.SetTargets(_planner.Targets);
            }

            RefreshRows();
        }
    }

    private void RefreshRows()
    {
        Rows = [.. _planner.Targets.Index().Select(t =>
        {
            FactorCheckRow[] cells = [.. Sets.Select(s => s.Rows[t.Index])];
            return new FactorComparisonRow(t.Item.Name, t.Item.Priority, cells, cells.Any(c => c.Holders > 0));
        })];
        Summary = Rows.Count == 0
            ? "狙うスキルがありません。「因子周回」のタブで選んでください"
            : $"狙うスキル {Rows.Count} 個";
    }
}
