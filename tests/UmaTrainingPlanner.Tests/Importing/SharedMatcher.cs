using UmaTrainingPlanner.Core.Importing;
using UmaTrainingPlanner.Core.Skills;
using UmaTrainingPlanner.Services;

namespace UmaTrainingPlanner.Tests.Importing;

/// <summary>全因子名の描画に時間がかかるので、テストの間で使い回す。</summary>
internal static class SharedMatcher
{
    public static FactorNameCatalog Names { get; } = FactorNameCatalog.Create(SkillCatalog.LoadDefault());

    public static FactorNameMatcher Instance { get; } = new(Names, new WpfTextRenderer());
}
