namespace UmaTrainingPlanner.Core.Racing;

/// <summary>効果の開始条件。位置を通過してから DelaySeconds 秒後に始まる。</summary>
public readonly record struct EffectStart(double Position, double DelaySeconds = 0);

/// <summary>走行中に働く一時的な効果。</summary>
public sealed record RaceEffect
{
    public required string Name { get; init; }

    public required EffectStart Start { get; init; }

    /// <summary>持続時間(秒)。距離による補正後の値。</summary>
    public double Duration { get; init; } = double.PositiveInfinity;

    /// <summary>この位置に達したら持続時間が残っていても終わる。</summary>
    public double? EndPosition { get; init; }

    /// <summary>目標速度の上昇。</summary>
    public double TargetSpeed { get; init; }

    /// <summary>加速度の上昇。</summary>
    public double Acceleration { get; init; }

    /// <summary>現在速度の上昇(発動時に速度そのものが上がる)。</summary>
    public double CurrentSpeed { get; init; }

    /// <summary>移動速度への減算(負の値)。</summary>
    public double SpeedDebuff { get; init; }

    /// <summary>全開スパートの加速度の上昇。</summary>
    public double FullThrottleAcceleration { get; init; }

    /// <summary>位置取り争いか(HP の消費が増える)。</summary>
    public bool IsLeadCompetition { get; init; }
}

/// <summary>スキルの効果。数値は、そのスキルの Lv を反映した値で指定する。</summary>
public sealed record SkillDefinition
{
    /// <summary>「伸びを見せる」の値を全開スパートの加速度に直す係数。</summary>
    private const double FullThrottleFactor = 0.1;

    public required string Name { get; init; }

    public SkillKind Kind { get; init; } = SkillKind.Common;

    /// <summary>固有スキルの Lv(1〜6)。賢さ補正の倍率に使う。</summary>
    public int Level { get; init; } = 1;

    /// <summary>基準の持続時間(秒)。距離 1000m あたり。</summary>
    public required double BaseDuration { get; init; }

    public double TargetSpeed { get; init; }

    public double Acceleration { get; init; }

    public double CurrentSpeed { get; init; }

    public double FullThrottle { get; init; }

    public RaceEffect ToEffect(EffectStart start, RunnerProfile profile)
    {
        var phase = profile.Course.GetPhaseAt(start.Position);
        var rate = 1.0;
        if (Kind != SkillKind.Common)
        {
            var levelScale = Kind == SkillKind.Unique
                ? profile.Parameters.UniqueLevel.TargetSpeed[Level - 1]
                : 1;
            rate += profile.WisdomSkillBonuses[(int)phase] * levelScale;
        }

        return new()
        {
            Name = Name,
            Start = start,
            Duration = BaseDuration * profile.Course.Distance / 1000,
            TargetSpeed = Math.Max(TargetSpeed, 0) * rate,
            Acceleration = Acceleration,
            CurrentSpeed = Math.Max(CurrentSpeed, 0) * rate,
            SpeedDebuff = Math.Min(TargetSpeed, 0) + Math.Min(CurrentSpeed, 0),
            FullThrottleAcceleration = FullThrottle * FullThrottleFactor,
        };
    }
}
