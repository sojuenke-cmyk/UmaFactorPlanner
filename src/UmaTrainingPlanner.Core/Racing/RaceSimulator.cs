namespace UmaTrainingPlanner.Core.Racing;

/// <summary>掛かりの区間。</summary>
public readonly record struct RushInterval(int StartSection, double Seconds);

/// <summary>シミュレーションの条件。</summary>
public sealed record SimulationOptions
{
    /// <summary>最初のセクションをペースダウンとして扱うか(先行・差し・追込)。</summary>
    public bool PaceDownInFirstSection { get; init; } = true;

    public bool StaminaBattle { get; init; } = true;

    /// <summary>スタミナ勝負の速度上昇に掛ける係数。</summary>
    public double StaminaBattleRate { get; init; } = 1;

    public bool ConservedPower { get; init; } = true;

    /// <summary>脚色十分の持続時間(秒)。</summary>
    public double ConservedPowerDuration { get; init; } = 3;

    public bool FullThrottle { get; init; } = true;

    /// <summary>全開スパートの速度上昇の上限(m/s)。</summary>
    public double FullThrottleLimit { get; init; } = 1;

    /// <summary>
    /// 終盤以降、効果による速度の上昇を数えないか。速度は、効果の無いときの目標速度まで上がる。
    /// 終盤開始までの速度の上昇と、加速の効果だけを調べるときに使う。
    /// </summary>
    public bool IgnoreFinalSpeedBonus { get; init; }

    public RushInterval? Rush { get; init; }

    /// <summary>助走の時間を含めるか。</summary>
    public bool IncludeRunUp { get; init; }

    /// <summary>計算の刻み(秒)。</summary>
    public double TimeStep { get; init; } = 0.001;

    /// <summary>走行の記録の間隔(秒)。0 なら記録しない。</summary>
    public double SampleInterval { get; init; }
}

public readonly record struct RaceSample(double Time, double Position, double Speed, double Hp);

/// <summary>効果が働いた区間。</summary>
public sealed record EffectActivation(RaceEffect Effect, double StartPosition, double? EndPosition)
{
    public string Name => Effect.Name;
}

public sealed record RaceResult
{
    /// <summary>走破タイム(秒)。</summary>
    public required double Time { get; init; }

    /// <summary>終盤開始からゴールまでの時間(秒)。</summary>
    public required double FinalTime { get; init; }

    public required double FinalHp { get; init; }

    /// <summary>HP が尽きた位置。尽きなければ null。尽きた後の減速は計算に含まない。</summary>
    public double? HpDepletedPosition { get; init; }

    /// <summary>スパート目標速度に届いた位置。</summary>
    public double? SpurtReachedPosition { get; init; }

    /// <summary>終盤開始からスパート目標速度に届くまでの時間(秒)。</summary>
    public double? SpurtAccelerationTime { get; init; }

    /// <summary>坂による低下を含む、その場のスパート目標速度に、初めて届いた位置。</summary>
    public double? FullSpeedPosition { get; init; }

    /// <summary>終盤開始から、その場のスパート目標速度に初めて届くまでの時間(秒)。</summary>
    public double? FullSpeedTime { get; init; }

    public required IReadOnlyList<EffectActivation> Activations { get; init; }

    public IReadOnlyList<RaceSample> Samples { get; init; } = [];
}

/// <summary>
/// 単走のレースを時間積分で計算する。他のウマ娘、枠、乱数、下り坂加速モードは扱わない。
/// </summary>
public static class RaceSimulator
{
    private const double StartSpeed = 3;
    private const double StartDashAcceleration = 24;
    private const double StartDashRate = 0.85;
    private const double PaceDownRate = 0.915;
    private const double UphillAccelerationRate = 2 / 3.0;
    private const double MaximumSeconds = 600;

    public static RaceResult Run(
        RunnerProfile profile, IEnumerable<RaceEffect>? effects = null, SimulationOptions? options = null)
    {
        var o = options ?? new();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(o.TimeStep);

        var course = profile.Course;
        var p = profile.Parameters;
        var strategy = profile.Condition.Strategy;
        EffectState[] states = [.. (effects ?? []).Select(e => new EffectState(e))];
        var paceDown = o.PaceDownInFirstSection && !profile.IsFrontRunner;
        var groundHp = p.GroundHp[course.Surface][profile.Ground];
        var finalHpRate = RaceFormulas.FinalHpRate(profile.Adjusted.Guts);
        var staminaBattleSpeed = o.StaminaBattle ? profile.StaminaBattleSpeed * o.StaminaBattleRate : 0;
        var canFullThrottle = o.FullThrottle && profile.FullThrottleAcceleration > 0;
        var rushStart = o.Rush is { } rush ? (rush.StartSection - 1) * course.SectionLength : double.PositiveInfinity;

        double time = 0, position = -course.RunUp, speed = StartSpeed, extraSpeed = 0, hp = profile.InitialHp;
        var finalPassed = 0.0;
        double? gateTime = null, finalTime = null, spurtPosition = null, spurtTime = null, fullPosition = null, fullTime = null, depleted = null, rushEnd = null;
        var dashing = true;
        var battling = false;
        var fullThrottle = false;
        var samples = new List<RaceSample>();
        var nextSample = 0.0;

        while (position < course.Distance)
        {
            if (position >= 0)
            {
                gateTime ??= time;
            }

            var section = position < course.MiddleStart ? 0 : position < course.FinalStart ? 1 : 2;
            var isFinal = section == 2;
            if (isFinal)
            {
                finalTime ??= time;
            }

            double targetBonus = 0, accelerationBonus = 0, currentBonus = 0, debuff = 0, throttleBonus = 0;
            var leadCompetition = false;
            var arrivedSpeed = speed;
            foreach (var state in states)
            {
                state.Update(time, position, ref speed);
                if (!state.IsActive)
                {
                    continue;
                }

                targetBonus += state.Effect.TargetSpeed;
                accelerationBonus += state.Effect.Acceleration;
                currentBonus += state.Effect.CurrentSpeed;
                debuff += state.Effect.SpeedDebuff;
                throttleBonus += state.Effect.FullThrottleAcceleration;
                leadCompetition |= state.Effect.IsLeadCompetition;
            }

            var ignoresBonus = isFinal && o.IgnoreFinalSpeedBonus;
            if (ignoresBonus)
            {
                targetBonus = currentBonus = throttleBonus = 0;
            }

            var isPaceDown = paceDown && position < course.SectionLength;
            var penalty = RaceFormulas.UphillPenalty(course.GetUphillGrade(position), profile.Adjusted.Power);

            if (isFinal)
            {
                if (speed >= profile.SpurtSpeed)
                {
                    battling = true;
                    spurtPosition ??= position;
                    spurtTime ??= time;
                }

                if (speed >= profile.SpurtSpeed - penalty)
                {
                    fullThrottle = canFullThrottle;
                    fullPosition ??= position;
                    fullTime ??= time;
                }
            }

            var target = (isFinal ? profile.SpurtSpeed : profile.TargetSpeeds[section] * (isPaceDown ? PaceDownRate : 1))
                - penalty + targetBonus + (battling ? staminaBattleSpeed : 0);
            target = Math.Max(target, profile.MinimumSpeed) + currentBonus;
            if (ignoresBonus)
            {
                speed = Math.Min(speed, Math.Max(arrivedSpeed, target));
            }

            var acceleration = profile.Accelerations[section] * (penalty > 0 ? UphillAccelerationRate : 1) + accelerationBonus;
            if (isFinal && o.ConservedPower && time - finalTime < o.ConservedPowerDuration)
            {
                acceleration += profile.ConservedPowerAcceleration;
            }

            var dashLimit = StartDashRate * profile.BaseSpeed + currentBonus;
            dashing = dashing && speed < dashLimit;
            if (dashing)
            {
                acceleration += StartDashAcceleration;
                target = Math.Min(target, dashLimit);
            }

            // 加速度を下げる効果があっても、減速はしない。
            acceleration = Math.Max(acceleration, 0);

            var deceleration = isPaceDown ? 0.5 : section switch { 0 => 1.2, 1 => 0.8, _ => 1.0 };
            var nextSpeed = speed < target
                ? Math.Min(target, speed + acceleration * o.TimeStep)
                : Math.Max(target, speed - deceleration * o.TimeStep);
            var nextExtra = fullThrottle
                ? Math.Min(o.FullThrottleLimit, extraSpeed + (profile.FullThrottleAcceleration + throttleBonus) * o.TimeStep)
                : extraSpeed;

            var runningSpeed = (speed + nextSpeed + extraSpeed + nextExtra) / 2;
            var movingSpeed = runningSpeed + debuff;
            if (movingSpeed <= 0 || time > MaximumSeconds)
            {
                throw new InvalidOperationException("ゴールに到達できない条件です。");
            }

            if (position >= rushStart)
            {
                rushEnd ??= time + o.Rush!.Value.Seconds;
            }

            var hpRate = (leadCompetition, time < rushEnd) switch
            {
                (true, true) => p.RushedLeadCompetitionHp[strategy],
                (true, false) => p.LeadCompetitionHp[strategy],
                (false, true) => p.RushedHp,
                _ => 1,
            };

            if (o.SampleInterval > 0 && time >= nextSample)
            {
                samples.Add(new(time, position, speed + extraSpeed, hp));
                nextSample += o.SampleInterval;
            }

            var step = Math.Min(o.TimeStep, (course.Distance - position) / movingSpeed);
            hp -= RaceFormulas.HpPerSecond(runningSpeed, profile.BaseSpeed, groundHp)
                * hpRate * (isPaceDown ? p.PaceDownHp : 1) * (isFinal ? finalHpRate : 1) * step;
            if (hp <= 0)
            {
                depleted ??= position;
            }

            var nextPosition = step < o.TimeStep ? course.Distance : position + movingSpeed * step;
            if (!isFinal && nextPosition >= course.FinalStart)
            {
                // 終盤開始を通過した時刻は、刻みの途中まで求める。終盤だけを比べるときは、刻みもそこで切る。
                var reach = (course.FinalStart - position) / movingSpeed;
                finalPassed = time + reach;
                (step, nextPosition) = o.IgnoreFinalSpeedBonus ? (reach, course.FinalStart) : (step, nextPosition);
            }

            time += step;
            position = nextPosition;
            speed = nextSpeed;
            extraSpeed = nextExtra;
        }

        return new()
        {
            Time = o.IncludeRunUp ? time : time - (gateTime ?? 0),
            FinalTime = time - finalPassed,
            FinalHp = hp,
            HpDepletedPosition = depleted,
            SpurtReachedPosition = spurtPosition,
            SpurtAccelerationTime = spurtTime - finalTime,
            FullSpeedPosition = fullPosition,
            FullSpeedTime = fullTime - finalTime,
            Activations = [.. states.Where(s => s.StartPosition is not null)
                .Select(s => new EffectActivation(s.Effect, s.StartPosition!.Value, s.EndPosition))],
            Samples = samples,
        };
    }

    private sealed class EffectState(RaceEffect effect)
    {
        private double? _passedTime;
        private double _endTime;

        public RaceEffect Effect { get; } = effect;

        public bool IsActive { get; private set; }

        public double? StartPosition { get; private set; }

        public double? EndPosition { get; private set; }

        public void Update(double time, double position, ref double speed)
        {
            if (IsActive && (time >= _endTime || position >= Effect.EndPosition))
            {
                IsActive = false;
                EndPosition = position;
            }

            if (StartPosition is not null || position < Effect.Start.Position)
            {
                return;
            }

            _passedTime ??= time;
            if (time - _passedTime >= Effect.Start.DelaySeconds)
            {
                IsActive = true;
                StartPosition = position;
                _endTime = time + Effect.Duration;
                speed += Effect.CurrentSpeed;
            }
        }
    }
}
