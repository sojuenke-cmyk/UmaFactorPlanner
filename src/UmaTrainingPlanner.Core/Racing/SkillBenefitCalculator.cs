namespace UmaTrainingPlanner.Core.Racing;

/// <summary>スキルで得られる差。</summary>
public sealed record SkillBenefit(double SecondsGained, double Bashin, RaceResult Without, RaceResult With);

/// <summary>スキルの有無でのタイム差を計算する。</summary>
public static class SkillBenefitCalculator
{
    /// <param name="profile">走行の条件。</param>
    /// <param name="skills">差を調べる効果。</param>
    /// <param name="preconditions">有り・無しの両方で働かせる効果。</param>
    /// <param name="options">シミュレーションの条件。</param>
    public static SkillBenefit Calculate(
        RunnerProfile profile,
        IEnumerable<RaceEffect> skills,
        IEnumerable<RaceEffect>? preconditions = null,
        SimulationOptions? options = null)
    {
        RaceEffect[] common = [.. preconditions ?? []];
        var without = RaceSimulator.Run(profile, common, options);
        var with = RaceSimulator.Run(profile, [.. common, .. skills], options);
        var seconds = without.Time - with.Time;
        return new(seconds, RaceFormulas.ToBashin(seconds, profile.SpurtSpeed), without, with);
    }

    /// <summary>加速スキルなどを、終盤開始から遅らせて発動させたときの差を並べる。</summary>
    public static IReadOnlyList<(double Delay, SkillBenefit Benefit)> SweepFromFinalStart(
        RunnerProfile profile,
        SkillDefinition skill,
        IEnumerable<double> delays,
        IEnumerable<RaceEffect>? preconditions = null,
        SimulationOptions? options = null)
    {
        RaceEffect[] common = [.. preconditions ?? []];
        return [.. delays.Select(d => (d, Calculate(
            profile, [skill.ToEffect(new(profile.Course.FinalStart + d), profile)], common, options)))];
    }
}
