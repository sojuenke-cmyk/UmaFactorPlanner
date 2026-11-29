using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Importing;
using UmaFactorPlanner.Services;

namespace UmaFactorPlanner.Tests.Importing;

/// <summary>全因子名の描画。時間がかかるので、テストの間で使い回す。</summary>
internal sealed class SharedRenderer : ITextRenderer
{
    private readonly Lazy<IReadOnlyList<IReadOnlyList<TextMask>>> _masks = new(() =>
        new WpfTextRenderer().RenderAll([.. FactorCatalog.LoadDefault().Factors.Select(f => f.Name)]));

    private SharedRenderer()
    {
    }

    public static SharedRenderer Instance { get; } = new();

    public IReadOnlyList<IReadOnlyList<TextMask>> RenderAll(IReadOnlyList<string> texts) => _masks.Value;
}
