using UmaFactorPlanner.Core.Racing;

namespace UmaFactorPlanner.Core.Evaluation;

/// <summary>終盤の加速に関わるもの。スキル、脚色十分、追い比べ。</summary>
public sealed record AccelerationSource
{
    /// <summary>期待値で、区間を等分する数。終盤に接続する位置は狭いので、細かくする。</summary>
    private const int SampleCount = 24;

    private SkillPlacement? Placement { get; init; }

    private IReadOnlyList<double> Positions { get; init; } = [];

    private int UniqueLevel { get; init; } = 1;

    private double? DuelPosition { get; init; }

    /// <summary>有効か。有効なものを同時に働かせる。</summary>
    public required bool IsEnabled { get; init; }

    /// <summary>脚色十分か。</summary>
    internal bool IsConservedPower { get; private init; }

    internal RunnerStats Passives => Placement?.Passives ?? default;

    /// <param name="placement">スキル。</param>
    /// <param name="positions">パターンごとの発動する位置。</param>
    /// <param name="uniqueLevel">固有スキルの Lv。</param>
    /// <param name="isEnabled">有効か。</param>
    public static AccelerationSource Skill(
        SkillPlacement placement, IReadOnlyList<double> positions, int uniqueLevel = 1, bool isEnabled = true) =>
        new() { IsEnabled = isEnabled, Placement = placement, Positions = positions, UniqueLevel = uniqueLevel };

    /// <summary>脚色十分。</summary>
    public static AccelerationSource ConservedPower(bool isEnabled = true) => new() { IsEnabled = isEnabled, IsConservedPower = true };

    /// <summary>追い比べ。</summary>
    public static AccelerationSource Duel(double position, bool isEnabled = true) => new() { IsEnabled = isEnabled, DuelPosition = position };

    /// <summary>スキルを置くときの位置。区間の中のどこかで発動するものは中央、ほかは最も早い位置。</summary>
    public static IReadOnlyList<double> GetDefaultPositions(SkillPlacement placement) =>
        placement.GetPositions(r => r.IsRandom ? 0.5 : 0);

    internal IReadOnlyList<RaceEffect> CreateEffects(RunnerProfile profile) =>
        Placement is not null ? Placement.CreateEffects(profile, Positions, UniqueLevel)
        : DuelPosition is { } position && RaceMechanics.Duel(profile, position) is { } duel ? [duel]
        : [];

    /// <summary>区間の中のどこかで発動するものを、等分した位置に置く。位置が決まっていれば空。</summary>
    internal IReadOnlyList<AccelerationSource> GetSamples() => Placement?.Links[0].Range.IsRandom != true ? [] :
        [.. Enumerable.Range(0, SampleCount).Select(i => (i + 0.5) / SampleCount).Select(x => this with { Positions = Placement.GetPositions(r => r.IsRandom ? x : 0) })];
}

/// <summary>加速の計算の条件。</summary>
public sealed record AccelerationOptions
{
    /// <summary>脚色十分の持続時間(秒)。</summary>
    public double ConservedPowerDuration { get; init; } = 3;

    public bool StaminaBattle { get; init; } = true;

    public bool FullThrottle { get; init; } = true;
}

/// <summary>1 つの加速の収益(バ身)。</summary>
/// <param name="Alone">ほかに何も働いていないとき。</param>
/// <param name="Combined">有効なほかのものと同時に働くとき。有効でなければ、加えたとき。</param>
/// <param name="Expected">有効なほかのものと同時に働き、区間の中で均等に発動したときの平均。位置が決まっていれば null。</param>
/// <param name="Activations">同時に働かせたときの、効果の働いた区間。有効でなければ空。</param>
public sealed record AccelerationGain(
    double Alone, double Combined, double? Expected, IReadOnlyList<EffectActivation> Activations);

/// <summary>加速の計算の結果。</summary>
public sealed record AccelerationResult
{
    /// <summary>有効なものすべての収益(バ身)。</summary>
    public required double Total { get; init; }

    /// <summary>終盤開始と同時にスパート目標速度に届いたときの収益(バ身)。これより大きくはならない。</summary>
    public required double Limit { get; init; }

    /// <summary>スパート目標速度。</summary>
    public required double SpurtSpeed { get; init; }

    /// <summary>渡した順の収益。</summary>
    public required IReadOnlyList<AccelerationGain> Gains { get; init; }

    /// <summary>何も働いていない走行。</summary>
    public required RaceResult Bare { get; init; }

    /// <summary>有効なものすべてが働く走行。</summary>
    public required RaceResult Full { get; init; }

    /// <summary>有効なもののうち 1 つを除くか、有効でないもの 1 つを加えた走行。指定しなければ null。</summary>
    public RaceResult? Compared { get; init; }
}

/// <summary>
/// 終盤の加速による収益を、ほかの加速などと同時に働く条件で求める。
/// 終盤開始からゴールまでの時間を、終盤の速度の上昇を除いて比べる。そのため、中盤の速度の上昇による差は含まず、
/// 終盤開始のときに速度が上がっていることによる、加速の短縮だけを含む。
/// 緑スキルは、パワーだけを収益に含む。ほかの能力は、有効なものを常に働かせる。
/// </summary>
public sealed class AccelerationCalculator(RaceContext context, AccelerationOptions? options = null)
{
    private const double SampleInterval = 0.1;

    /// <summary>効果が終盤まで届くかを見るための、速さの上限(m/s)。</summary>
    private const double FastestSpeed = 30;

    /// <summary>効果が切れた後に、上がった速度が残る距離の上限(m)。</summary>
    private const double FadeDistance = 100;

    private readonly AccelerationOptions _options = options ?? new();
    private readonly RunnerProfile _base = context.Profile;

    /// <param name="sources">加速に関わるもの。</param>
    /// <param name="compared">有無の走行を比べるものの番号。</param>
    /// <param name="cancellationToken">中止。</param>
    public AccelerationResult Calculate(
        IReadOnlyList<AccelerationSource> sources, int? compared = null, CancellationToken cancellationToken = default)
    {
        var field = new Field(this, [.. sources.Where(s => s.IsEnabled)]);
        var bareTime = field.GetTime([]);
        var fullTime = field.GetTime(field.Active);
        var full = field.Run(field.Active, isActual: true);
        var gains = sources.AsParallel().AsOrdered().WithCancellation(cancellationToken).Select(s => new AccelerationGain(
            field.ToBashin(bareTime - field.GetTime([s])),
            GetCombined(field, s, fullTime),
            GetExpected(field, s, fullTime),
            !s.IsEnabled ? [] : [.. full.Activations.Where(a => field.Effects[s].Any(e => ReferenceEquals(e, a.Effect)))])).ToArray();

        return new()
        {
            Total = field.ToBashin(bareTime - fullTime),
            Limit = field.ToBashin(bareTime - field.GetLimitTime()),
            SpurtSpeed = field.SpurtSpeed,
            Gains = gains,
            Bare = field.Run([], isActual: true),
            Full = full,
            Compared = compared is { } index ? field.Run(field.Toggle(sources[index]), isActual: true) : null,
        };
    }

    /// <summary>候補をそれぞれ加えたときの収益(バ身)。区間の中のどこかで発動するものは、平均にする。</summary>
    public IReadOnlyList<double> CalculateAdditions(
        IReadOnlyList<AccelerationSource> sources, IReadOnlyList<AccelerationSource> candidates, CancellationToken cancellationToken = default)
    {
        var field = new Field(this, [.. sources.Where(s => s.IsEnabled)]);
        var fullTime = field.GetTime(field.Active);
        return [.. candidates.AsParallel().AsOrdered().WithCancellation(cancellationToken)
            .WithDegreeOfParallelism(Math.Max(1, Environment.ProcessorCount - 2))
            .Select(c => c with { IsEnabled = false })
            .Select(c => GetExpected(field, c, fullTime) ?? GetCombined(field, c, fullTime))];
    }

    private static double GetCombined(Field field, AccelerationSource source, double fullTime) => field.ToBashin(source.IsEnabled
        ? field.GetTime(field.Toggle(source)) - fullTime
        : fullTime - field.GetTimeWith(field.Active, source, fullTime));

    private static double? GetExpected(Field field, AccelerationSource source, double fullTime)
    {
        var samples = source.GetSamples();
        if (samples.Count == 0)
        {
            return null;
        }

        AccelerationSource[] others = source.IsEnabled ? field.Toggle(source) : field.Active;
        var without = source.IsEnabled ? field.GetTime(others) : fullTime;
        return field.ToBashin(without - samples.Average(s => field.GetTimeWith(others, s, without)));
    }

    /// <summary>同時に働くものと、走行の条件。</summary>
    private sealed class Field
    {
        private readonly AccelerationCalculator _owner;
        private readonly RunnerProfile _profile;

        public Field(AccelerationCalculator owner, AccelerationSource[] active)
        {
            _owner = owner;
            Active = active;

            // パワーのほかは、比べる走行の間で変えない。速度の差が収益に入らないようにする。
            _profile = CreateProfile(active.Aggregate(default(RunnerStats), (sum, s) => sum + s.Passives) with { Power = 0 });
            Effects = active.ToDictionary(s => s, s => s.CreateEffects(_profile), (IEqualityComparer<AccelerationSource>)ReferenceEqualityComparer.Instance);
        }

        public AccelerationSource[] Active { get; }

        /// <summary>有効なものの効果。</summary>
        public Dictionary<AccelerationSource, IReadOnlyList<RaceEffect>> Effects { get; }

        public double SpurtSpeed => _profile.SpurtSpeed;

        /// <summary>タイム差をバ身に直す。計算の誤差は 0 にする。</summary>
        public double ToBashin(double seconds) => Math.Abs(seconds) < 1e-6 ? 0 : RaceFormulas.ToBashin(seconds, SpurtSpeed);

        /// <summary>有効なら除き、有効でなければ加える。</summary>
        public AccelerationSource[] Toggle(AccelerationSource source) =>
            source.IsEnabled ? [.. Active.Where(s => !ReferenceEquals(s, source))] : [.. Active, source];

        /// <summary>終盤開始からゴールまでの時間(秒)。</summary>
        public double GetTime(IReadOnlyCollection<AccelerationSource> sources) => Run(sources, isActual: false).FinalTime;

        /// <summary>1 つを加えたときの、終盤開始からゴールまでの時間(秒)。加速に関わらないものは、計算を省く。</summary>
        /// <param name="others">ほかに働くもの。</param>
        /// <param name="source">加えるもの。</param>
        /// <param name="time">加えないときの時間。</param>
        public double GetTimeWith(AccelerationSource[] others, AccelerationSource source, double time)
        {
            var start = _owner._base.Course.FinalStart;
            var matters = source.IsConservedPower || source.Passives.Power != 0 || source.CreateEffects(_profile).Any(e =>
                e.Start.Position >= start
                    ? e is not { Acceleration: 0, CurrentSpeed: 0, SpeedDebuff: 0 }
                    : e.Start.Position + e.Duration * FastestSpeed + FadeDistance >= start);
            return matters ? GetTime([.. others, source]) : time;
        }

        /// <summary>終盤開始と同時にスパート目標速度に届いたときの時間(秒)。</summary>
        public double GetLimitTime() => Run([], isActual: false,
            [new() { Name = "", Start = new(_owner._base.Course.FinalStart), Acceleration = 1e5 }]).FinalTime;

        /// <param name="isActual">終盤の速度の上昇も働かせ、走行を記録するか。</param>
        public RaceResult Run(IReadOnlyCollection<AccelerationSource> sources, bool isActual, IReadOnlyList<RaceEffect>? extra = null)
        {
            var power = sources.Sum(s => s.Passives.Power);
            var profile = power == 0 ? _profile : CreateProfile(
                _profile.Condition.GreenSkillBonus with { Power = _profile.Condition.GreenSkillBonus.Power + power }, isWhole: true);
            return RaceSimulator.Run(
                profile,
                [.. sources.SelectMany(s => Effects.TryGetValue(s, out var effects) ? effects : s.CreateEffects(_profile)), .. extra ?? []],
                new()
                {
                    TimeStep = 0.005,
                    StaminaBattle = _owner._options.StaminaBattle,
                    FullThrottle = _owner._options.FullThrottle,
                    ConservedPower = sources.Any(s => s.IsConservedPower),
                    ConservedPowerDuration = _owner._options.ConservedPowerDuration,
                    IgnoreFinalSpeedBonus = !isActual,
                    SampleInterval = isActual ? SampleInterval : 0,
                });
        }

        private RunnerProfile CreateProfile(RunnerStats bonus, bool isWhole = false)
        {
            var b = _owner._base;
            return !isWhole && bonus == default ? b : RunnerProfile.Create(
                b.Condition with { GreenSkillBonus = isWhole ? bonus : b.Condition.GreenSkillBonus + bonus }, b.Course, b.Ground, b.Parameters);
        }
    }
}
