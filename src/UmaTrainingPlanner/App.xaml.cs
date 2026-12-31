using System.IO;
using System.Net.Http;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using UmaTrainingPlanner.Core;
using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Decks;
using UmaTrainingPlanner.Core.Images;
using UmaTrainingPlanner.Core.Importing;
using UmaTrainingPlanner.Core.Planning;
using UmaTrainingPlanner.Core.Racing;
using UmaTrainingPlanner.Core.Scenarios;
using UmaTrainingPlanner.Core.Skills;
using UmaTrainingPlanner.Core.Succession;
using UmaTrainingPlanner.Core.Training;
using UmaTrainingPlanner.Core.Updates;
using UmaTrainingPlanner.Services;
using UmaTrainingPlanner.ViewModels;
using UmaTrainingPlanner.Views;

namespace UmaTrainingPlanner;

/// <summary>アプリの起点。DI コンテナーの構成と起動・終了だけを担う。</summary>
public partial class App : Application
{
    private static readonly string DataFolder = AppDataFolder.Resolve(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    private readonly IHost _host;

    public App()
    {
        // 取得済みのデータを使うかは、データを読み込む前に決める。
        var dataStore = new DataStore(GetDataPath("data"));
        if (dataStore.Activate() is { } dataDirectory)
        {
            DataPackage.Use(dataDirectory);
        }

        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddSingleton(dataStore);
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(_ => CardCatalog.LoadDefault());
        builder.Services.AddSingleton(_ => TrainingEventCatalog.LoadDefault());
        builder.Services.AddSingleton(_ => RaceEventCatalog.LoadDefault());
        builder.Services.AddSingleton(_ => ScenarioCatalog.LoadDefault());
        builder.Services.AddSingleton(_ => TrainingCatalog.LoadDefault());
        builder.Services.AddSingleton<TrainingCalculator>();
        builder.Services.AddSingleton(_ => CourseCatalog.LoadDefault());
        builder.Services.AddSingleton(_ => SkillCatalog.LoadDefault());
        builder.Services.AddSingleton(_ => AffinityCalculator.LoadDefault());
        builder.Services.AddSingleton(_ => SuccessionParameters.LoadDefault());
        builder.Services.AddSingleton<PedigreeCalculator>();
        builder.Services.AddSingleton<DeckAnalyzer>();
        builder.Services.AddSingleton<SupportScorer>();
        builder.Services.AddSingleton<SupportSkillCalculator>();
        builder.Services.AddSingleton<TargetSelector>();
        builder.Services.AddSingleton<CharacterGainCalculator>();
        builder.Services.AddSingleton(_ => new PlanStore(GetDataPath("plans.json")));
        builder.Services.AddSingleton<IDialogService, WpfDialogService>();
        builder.Services.AddSingleton(_ => ImageSources.LoadDefault());
        builder.Services.AddSingleton(_ => CreateHttpClient());
        builder.Services.AddSingleton(p => new CardImageStore(
            GetDataPath("images"), p.GetRequiredService<CardCatalog>(), p.GetRequiredService<ImageSources>()));
        builder.Services.AddSingleton<CardImageDownloader>();
        builder.Services.AddSingleton<ImageUpdateViewModel>();
        builder.Services.AddSingleton<DataUpdater>();
        builder.Services.AddSingleton<IRestartService, WpfRestartService>();
        builder.Services.AddSingleton<DataUpdateViewModel>();
        builder.Services.AddSingleton<CharacterChoices>();
        builder.Services.AddSingleton<SupportChoices>();
        builder.Services.AddSingleton<PlannerViewModel>();
        builder.Services.AddSingleton<DeckSkillsViewModel>();
        builder.Services.AddSingleton<TrainingViewModel>();
        builder.Services.AddSingleton<AccelerationViewModel>();
        builder.Services.AddSingleton<BlueprintViewModel>();
        builder.Services.AddSingleton(p => FactorNameCatalog.Create(p.GetRequiredService<SkillCatalog>()));
        builder.Services.AddSingleton<ITextRenderer, WpfTextRenderer>();
        builder.Services.AddSingleton<FactorNameMatcher>();
        builder.Services.AddSingleton<FactorReader>();
        builder.Services.AddSingleton<IImageLoader, WpfImageLoader>();
        builder.Services.AddSingleton<IClipboardService, WpfClipboardService>();
        builder.Services.AddSingleton<IGameScreen, GameScreen>();
        builder.Services.AddSingleton<FactorCheckViewModel>();
        builder.Services.AddSingleton<MainViewModel>();
        builder.Services.AddSingleton<MainWindow>();
        _host = builder.Build();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _host.Start();
        _host.Services.GetRequiredService<MainWindow>().Show();
        _host.Services.GetRequiredService<PlannerViewModel>().LoadCommand.Execute(null);

        // 新しいデータがあれば裏で取得する。反映は次の起動から。
        _host.Services.GetRequiredService<DataUpdateViewModel>().UpdateCommand.Execute(null);

        // 不足している画像を裏で取得する。すべて揃っていれば通信しない。
        _host.Services.GetRequiredService<ImageUpdateViewModel>().UpdateCommand.Execute(null);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _host.Services.GetRequiredService<ImageUpdateViewModel>().UpdateCommand.Cancel();
        _host.StopAsync().GetAwaiter().GetResult();
        _host.Dispose();
        base.OnExit(e);
    }

    private static string GetDataPath(string name) => Path.Combine(DataFolder, name);

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
        return client;
    }
}
