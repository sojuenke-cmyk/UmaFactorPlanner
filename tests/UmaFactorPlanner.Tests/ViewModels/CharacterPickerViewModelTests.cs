using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Images;
using UmaFactorPlanner.ViewModels;

namespace UmaFactorPlanner.Tests.ViewModels;

public class CharacterPickerViewModelTests
{
    private static readonly CardCatalog Cards = CardCatalog.LoadDefault();
    private static readonly CharacterChoices Choices = new(Cards, new("images", Cards, ImageSources.LoadDefault()));

    private readonly CharacterPickerViewModel _viewModel = new(Choices);

    [Fact]
    public void 全員がアイコンを持ち衣装違いは続けて並ぶ()
    {
        Assert.Equal(Cards.Characters.Count, _viewModel.Items.Count);
        Assert.Equal(_viewModel.Items.Count, _viewModel.Items.Select(c => c.ImagePath).Distinct().Count());

        var ids = _viewModel.Items.Select(c => c.Card.CharacterId).ToArray();
        var groups = 1 + ids.Zip(ids.Skip(1)).Count(x => x.First != x.Second);
        Assert.Equal(ids.Distinct().Count(), groups);
    }

    [Fact]
    public void 選ぶと一覧が閉じる()
    {
        _viewModel.IsOpen = true;
        _viewModel.PickCommand.Execute(Choices.Find(100402));

        Assert.Equal((100402, false), (_viewModel.SelectedCard?.Id, _viewModel.IsOpen));

        _viewModel.IsOpen = true;
        _viewModel.ClearCommand.Execute(null);
        Assert.Null(_viewModel.SelectedCard);
        Assert.False(_viewModel.IsOpen);
        Assert.False(_viewModel.ClearCommand.CanExecute(null));
    }

    [Theory]
    [InlineData("マルゼンスキー", 3)]
    [InlineData("さまーナイト", 1)]
    [InlineData("スペ", -1)]
    [InlineData("存在しない", 0)]
    public void 名前や二つ名で絞り込む(string text, int expected)
    {
        _viewModel.SearchText = text;

        if (expected >= 0)
        {
            Assert.Equal(expected, _viewModel.Items.Count);
        }
        else
        {
            Assert.Contains(_viewModel.Items, c => c.Card.Id == 100101);
        }
    }

    [Fact]
    public void 開き直すと絞り込みが消える()
    {
        _viewModel.SearchText = "マルゼンスキー";
        _viewModel.IsOpen = true;

        Assert.Equal(Choices.All.Count, _viewModel.Items.Count);
    }

    [Fact]
    public void 選んだことを知らせる()
    {
        Assert.PropertyChanged(_viewModel, nameof(_viewModel.SelectedCard), () => _viewModel.Select(100101));
        _viewModel.Select(null);
        Assert.Null(_viewModel.Selected);
    }
}
