using System.Net.Http;
using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Images;
using UmaFactorPlanner.Core.Updates;
using UmaFactorPlanner.ViewModels;

namespace UmaFactorPlanner.Tests;

public class MainViewModelTests
{
    [Fact]
    public void Titleの変更が通知される()
    {
        var sources = ImageSources.LoadDefault();
        var store = new CardImageStore("", new CardCatalog([], []), sources);
        var downloader = new CardImageDownloader(new HttpClient(), store, sources, TimeProvider.System);
        var viewModel = new MainViewModel(
            null!, null!, null!, null!, null!, new ImageUpdateViewModel(downloader), new DataUpdateViewModel(null!, new DataStore(""), null!));

        Assert.PropertyChanged(viewModel, nameof(MainViewModel.Title), () => viewModel.Title = "変更後");
    }
}
