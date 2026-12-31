namespace UmaTrainingPlanner.Core.Racing;

/// <summary>追い比べなど、システム側の効果を作る。条件を満たさなければ null。</summary>
public static class RaceMechanics
{
    private const double MinimumDuelPosition = 200;
    private const double LeadCompetitionStart = 150;

    /// <summary>追い比べ。最終直線でだけ発動する。</summary>
    public static RaceEffect? Duel(RunnerProfile profile, double position, double? duration = null)
    {
        var straight = ActivationZone.FinalStraight(profile.Course);
        if (straight.IsEmpty || position < straight.Segments[0].Start || position > profile.Course.Distance)
        {
            return null;
        }

        return new()
        {
            Name = "追い比べ",
            Start = new(Math.Max(position, MinimumDuelPosition)),
            Duration = duration ?? double.PositiveInfinity,
            TargetSpeed = RaceFormulas.DuelSpeed(profile.Adjusted.Guts),
            Acceleration = RaceFormulas.DuelAcceleration(profile.Adjusted.Guts),
        };
    }

    /// <summary>位置取り争い。逃げ・大逃げだけ。</summary>
    public static RaceEffect? LeadCompetition(
        RunnerProfile profile, double position = LeadCompetitionStart, double? duration = null)
    {
        var section = profile.Course.SectionLength;
        if (!profile.IsFrontRunner || position < LeadCompetitionStart || position > section * 6)
        {
            return null;
        }

        var limit = RaceFormulas.LeadCompetitionDuration(profile.Uncapped.Guts);
        return new()
        {
            Name = "位置取り争い",
            Start = new(position),
            Duration = Math.Min(duration ?? limit, limit),
            EndPosition = section * 9,
            TargetSpeed = RaceFormulas.LeadCompetitionSpeed(profile.Uncapped.Guts),
            IsLeadCompetition = true,
        };
    }

    /// <summary>リード確保。追込以外。</summary>
    public static RaceEffect? SecureLead(RunnerProfile profile, double position, double duration = 2)
    {
        var p = profile.Parameters;
        var strategy = profile.Condition.Strategy;
        if (strategy == Strategy.EndCloser || !IsInPositionWindow(profile, position))
        {
            return null;
        }

        return new()
        {
            Name = "リード確保",
            Start = new(position),
            Duration = duration,
            TargetSpeed = RaceFormulas.SecureLeadSpeed(profile.Uncapped.Guts) * p.SecureLead[strategy]
                * (profile.Condition.IsSoloFrontRunner ? p.SecureLeadSolo[strategy] : 1),
        };
    }

    /// <summary>位置取り調整。</summary>
    public static RaceEffect? PositionAdjustment(RunnerProfile profile, double position, double duration = 2)
    {
        var p = profile.Parameters;
        var strategy = profile.Condition.Strategy;
        if (!IsInPositionWindow(profile, position))
        {
            return null;
        }

        return new()
        {
            Name = "位置取り調整",
            Start = new(position),
            Duration = duration,
            TargetSpeed = RaceFormulas.PositionAdjustmentSpeed(profile.Uncapped.Power, profile.Uncapped.Guts)
                * p.PositionAdjustment[strategy]
                * (profile.Condition.IsSoloFrontRunner ? p.PositionAdjustmentSolo[strategy] : 1),
        };
    }

    private static bool IsInPositionWindow(RunnerProfile profile, double position) =>
        position >= profile.Course.SectionLength * 10 && position <= profile.Course.SectionLength * 15;
}
