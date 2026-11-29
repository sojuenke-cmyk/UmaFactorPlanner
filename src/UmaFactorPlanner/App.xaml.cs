using System.IO;
using System.Net.Http;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Evaluation;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Farming;
using UmaFactorPlanner.Core.Images;
using UmaFactorPlanner.Core.Importing;
using UmaFactorPlanner.Core.Racing;
using UmaFactorPlanner.Core.Skills;
using UmaFactorPlanner.Core.Storage;
using UmaFactorPlanner.Core.Succession;
using UmaFactorPlanner.Services;
using UmaFactorPlanner.ViewModels;
using UmaFactorPlanner.Views;

namespace UmaFactorPlanner;

/// <summary>アプリの起点。DI コンテナーの構成と起動・終了だけを担う。</summary>
public partial class App : Application
{
    private readonly IHost _host;

    public App()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(_ => CardCatalog.LoadDefault());
        builder.Services.AddSingleton(_ => TrainingEventCatalog.LoadDefault());
        builder.Services.AddSingleton(_ => CourseCatalog.LoadDefault());
        builder.Services.AddSingleton(_ => SkillCatalog.LoadDefault());
        builder.Services.AddSingleton<SkillSourceCatalog>();
        builder.Services.AddSingleton(_ => FactorCatalog.LoadDefault());
        builder.Services.AddSingleton(_ => AffinityCalculator.LoadDefault());
        builder.Services.AddSingleton(_ => InheritanceParameters.LoadDefault());
        builder.Services.AddSingleton<InheritanceCalculator>();
        builder.Services.AddSingleton(_ => FarmingParameters.LoadDefault());
        builder.Services.AddSingleton<FarmingCalculator>();
        builder.Services.AddSingleton(p => new UserDataStore(
            GetDataPath("user-data.json"), p.GetRequiredService<FactorCatalog>()));
        builder.Services.AddSingleton<UserDataSession>();
        builder.Services.AddSingleton<IDialogService, WpfDialogService>();
        builder.Services.AddSingleton<IImageLoader, WpfImageLoader>();
        builder.Services.AddSingleton<ITextRenderer, WpfTextRenderer>();
        builder.Services.AddSingleton(_ => new GlyphStore(GetDataPath("glyphs")));
        builder.Services.AddSingleton<FactorNameMatcher>();
        builder.Services.AddSingleton<ReceiptReader>();
        builder.Services.AddSingleton(_ => ImageSources.LoadDefault());
        builder.Services.AddSingleton(_ => CreateHttpClient());
        builder.Services.AddSingleton(p => new CardImageStore(
            GetDataPath("images"), p.GetRequiredService<CardCatalog>(), p.GetRequiredService<ImageSources>()));
        builder.Services.AddSingleton<CardImageDownloader>();
        builder.Services.AddSingleton<ImageUpdateViewModel>();
        builder.Services.AddSingleton<CharacterChoices>();
        builder.Services.AddSingleton<SkillEvaluationViewModel>();
        builder.Services.AddSingleton<BlueprintViewModel>();
        builder.Services.AddSingleton<OwnedViewModel>();
        builder.Services.AddSingleton<MainViewModel>();
        builder.Services.AddSingleton<MainWindow>();
        _host = builder.Build();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _host.Start();
        _host.Services.GetRequiredService<MainWindow>().Show();
        _host.Services.GetRequiredService<OwnedViewModel>().LoadCommand.Execute(null);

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

    private static string GetDataPath(string name) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UmaFactorPlanner", name);

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
        return client;
    }
}
