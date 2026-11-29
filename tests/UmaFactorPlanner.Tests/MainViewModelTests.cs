using UmaFactorPlanner.ViewModels;

namespace UmaFactorPlanner.Tests;

public class MainViewModelTests
{
    [Fact]
    public void Titleの変更が通知される()
    {
        var viewModel = new MainViewModel();

        Assert.PropertyChanged(viewModel, nameof(MainViewModel.Title), () => viewModel.Title = "変更後");
    }
}