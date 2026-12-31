namespace UmaTrainingPlanner.Core.Racing;

/// <summary>5 つの基礎能力。</summary>
public readonly record struct RunnerStats(double Speed, double Stamina, double Power, double Guts, double Wisdom)
{
    public static RunnerStats operator +(RunnerStats a, RunnerStats b) => new(
        a.Speed + b.Speed, a.Stamina + b.Stamina, a.Power + b.Power, a.Guts + b.Guts, a.Wisdom + b.Wisdom);
}

/// <summary>出走するウマ娘の条件。</summary>
public sealed record RunnerCondition
{
    /// <summary>補正前の能力値。</summary>
    public required RunnerStats Stats { get; init; }

    /// <summary>緑スキルによる加算。</summary>
    public RunnerStats GreenSkillBonus { get; init; }

    public Aptitude DistanceAptitude { get; init; } = Aptitude.A;

    public Aptitude SurfaceAptitude { get; init; } = Aptitude.A;

    public Mood Mood { get; init; } = Mood.Great;

    public required Strategy Strategy { get; init; }

    /// <summary>スピードに掛かるコース補正(1.0〜1.2)。</summary>
    public double CourseSpeedMultiplier { get; init; } = 1;

    /// <summary>単逃げ・単大逃げとして扱うか。</summary>
    public bool IsSoloFrontRunner { get; init; }
}

/// <summary>コースと条件から求めた、走行計算に使う値。</summary>
public sealed record RunnerProfile
{
    public required RunnerCondition Condition { get; init; }

    public required RaceCourse Course { get; init; }

    public required GroundCondition Ground { get; init; }

    public required RaceParameters Parameters { get; init; }

    /// <summary>1200 超の半減・やる気・コース・バ場の補正をした能力値。</summary>
    public required RunnerStats Adjusted { get; init; }

    /// <summary>1200 超を半減しない能力値(やる気込み)。</summary>
    public required RunnerStats Uncapped { get; init; }

    public required double BaseSpeed { get; init; }

    public required double MinimumSpeed { get; init; }

    /// <summary>目標速度(序盤・中盤・終盤)。</summary>
    public required IReadOnlyList<double> TargetSpeeds { get; init; }

    public required double SpurtSpeed { get; init; }

    /// <summary>平地での加速度(序盤・中盤・終盤)。</summary>
    public required IReadOnlyList<double> Accelerations { get; init; }

    public required double InitialHp { get; init; }

    public required double SkillActivationRate { get; init; }

    public required double RushRate { get; init; }

    /// <summary>スタミナ勝負の速度上昇。</summary>
    public required double StaminaBattleSpeed { get; init; }

    /// <summary>脚色十分の加速度上昇。</summary>
    public required double ConservedPowerAcceleration { get; init; }

    /// <summary>全開スパートの加速度。条件を満たさなければ 0。</summary>
    public required double FullThrottleAcceleration { get; init; }

    /// <summary>賢さによるスキル効果の増加率(序盤・中盤・終盤・最終盤)。</summary>
    public required IReadOnlyList<double> WisdomSkillBonuses { get; init; }

    public bool IsFrontRunner => Condition.Strategy is Strategy.Runaway or Strategy.FrontRunner;

    public static RunnerProfile Create(
        RunnerCondition condition, RaceCourse course, GroundCondition ground, RaceParameters? parameters = null)
    {
        var p = parameters ?? RaceParameters.Default;
        var mood = p.MoodFactor[condition.Mood];
        var raw = condition.Stats;
        var green = condition.GreenSkillBonus;

        double Adjust(double value, double bonus) => RaceFormulas.HalveOver1200(value) * mood + bonus;

        var adjusted = new RunnerStats(
            RaceFormulas.HalveOver1200(raw.Speed) * mood * condition.CourseSpeedMultiplier
                + p.GroundSpeed[course.Surface][ground] + green.Speed,
            Adjust(raw.Stamina, green.Stamina),
            Adjust(raw.Power, green.Power) + p.GroundPower[course.Surface][ground],
            Adjust(raw.Guts, green.Guts),
            Adjust(raw.Wisdom, green.Wisdom));
        var uncapped = new RunnerStats(
            raw.Speed * mood + green.Speed,
            raw.Stamina * mood + green.Stamina,
            raw.Power * mood + green.Power,
            raw.Guts * mood + green.Guts,
            raw.Wisdom * mood + green.Wisdom);

        var baseSpeed = RaceFormulas.BaseSpeed(course.Distance);
        var speedRates = p.StrategySpeed[condition.Strategy];
        var accelerationRates = p.StrategyAcceleration[condition.Strategy];
        var distanceSpeed = p.DistanceSpeed[condition.DistanceAptitude];
        var finalTarget = baseSpeed * speedRates[2] + RaceFormulas.FinalSpeedBonus(adjusted.Speed, distanceSpeed);
        var aptitude = p.SurfaceAcceleration[condition.SurfaceAptitude]
            * p.DistanceAcceleration[condition.DistanceAptitude];
        double[] accelerations =
            [.. accelerationRates.Select(r => RaceFormulas.Acceleration(adjusted.Power) * r * aptitude)];
        var wisdomFactor = RaceFormulas.WisdomSkillFactor(uncapped.Wisdom, p);

        return new()
        {
            Condition = condition,
            Course = course,
            Ground = ground,
            Parameters = p,
            Adjusted = adjusted,
            Uncapped = uncapped,
            BaseSpeed = baseSpeed,
            MinimumSpeed = RaceFormulas.MinimumSpeed(baseSpeed, adjusted.Guts),
            TargetSpeeds = [baseSpeed * speedRates[0], baseSpeed * speedRates[1], finalTarget],
            SpurtSpeed = RaceFormulas.SpurtSpeed(finalTarget, baseSpeed, adjusted.Speed, distanceSpeed, adjusted.Guts),
            Accelerations = accelerations,
            InitialHp = RaceFormulas.InitialHp(adjusted.Stamina, p.StrategyHp[condition.Strategy], course.Distance),
            SkillActivationRate = RaceFormulas.SkillActivationRate(
                RaceFormulas.HalveOver1200(raw.Wisdom) * mood, p.MinimumSkillActivationRate),
            RushRate = RaceFormulas.RushRate(adjusted.Wisdom),
            StaminaBattleSpeed = RaceFormulas.StaminaBattleSpeed(uncapped.Stamina, course.Distance, p),
            ConservedPowerAcceleration = RaceFormulas.ConservedPowerAcceleration(uncapped.Power),
            FullThrottleAcceleration = raw.Speed + green.Speed > 2000
                ? RaceFormulas.FullThrottleAcceleration(accelerations[2], course.Distance)
                : 0,
            WisdomSkillBonuses = [.. p.WisdomPhaseRate[condition.Strategy].Select(r => r * wisdomFactor)],
        };
    }
}
