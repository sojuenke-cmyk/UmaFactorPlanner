namespace UmaTrainingPlanner.Core.Racing;

/// <summary>レースの計算式。状態を持たない。</summary>
public static class RaceFormulas
{
    /// <summary>1 バ身の長さ(m)。</summary>
    public const double BashinLength = 2.5;

    /// <summary>1200 を超えた分を半分にする。</summary>
    public static double HalveOver1200(double value) => value > 1200 ? 1200 + (value - 1200) / 2 : value;

    public static double BaseSpeed(double distance) => 22 - distance / 1000;

    public static double MinimumSpeed(double baseSpeed, double guts) => 0.85 * baseSpeed + Math.Sqrt(200 * guts) * 0.001;

    /// <summary>終盤の目標速度に加わる、スピードと距離適性による分。</summary>
    public static double FinalSpeedBonus(double speed, double distanceAptitude) =>
        Math.Sqrt(500 * speed) * distanceAptitude * 0.002;

    public static double SpurtSpeed(
        double finalTarget, double baseSpeed, double speed, double distanceAptitude, double guts) =>
        (finalTarget + 0.01 * baseSpeed) * 1.05
        + FinalSpeedBonus(speed, distanceAptitude)
        + Math.Pow(450 * guts, 0.597) * 0.0001;

    /// <summary>脚質と適性を掛ける前の加速度。</summary>
    public static double Acceleration(double power) => 0.0006 * Math.Sqrt(500 * power);

    /// <summary>上り坂での目標速度の低下。</summary>
    public static double UphillPenalty(double grade, double power) => grade <= 0 ? 0 : grade * 200 / power;

    public static double InitialHp(double stamina, double strategyRate, double distance) =>
        0.8 * strategyRate * stamina + distance;

    /// <summary>1 秒あたりの HP 消費(終盤の根性補正と状態の係数を含まない)。</summary>
    public static double HpPerSecond(double speed, double baseSpeed, double groundRate) =>
        20 * Math.Pow(speed - baseSpeed + 12, 2) / 144 * groundRate;

    /// <summary>終盤以降の HP 消費に掛かる係数。</summary>
    public static double FinalHpRate(double guts) => 1 + 200 / Math.Sqrt(600 * guts);

    /// <summary>スキル発動率。緑スキルを含まない賢さを渡す。</summary>
    public static double SkillActivationRate(double wisdom, double minimum) =>
        wisdom <= 0 ? minimum : Math.Max(1 - 90 / wisdom, minimum);

    public static double RushRate(double wisdom) => Math.Pow(6.5 / Math.Log10(0.1 * wisdom + 1), 2) / 100;

    public static double StaminaBattleSpeed(double stamina, double distance, RaceParameters parameters) =>
        Math.Sqrt(Math.Max(stamina - 1200, 0)) * 0.0085
        * parameters.StaminaBattle.Last(t => t.From <= distance).Value;

    /// <summary>脚色十分の加速度上昇。</summary>
    public static double ConservedPowerAcceleration(double power) =>
        Math.Sqrt(130 * Math.Max(power - 1200, 0)) * 0.001;

    public static double FullThrottleAcceleration(double finalAcceleration, double distance) =>
        0.068 * finalAcceleration / Math.Pow(distance / 1000, 1.5);

    /// <summary>追い比べの速度上昇。</summary>
    public static double DuelSpeed(double guts) => Math.Pow(200 * guts, 0.708) * 0.0001;

    /// <summary>追い比べの加速度上昇。</summary>
    public static double DuelAcceleration(double guts) => Math.Pow(160 * guts, 0.59) * 0.0001;

    /// <summary>位置取り争いの速度上昇。</summary>
    public static double LeadCompetitionSpeed(double guts) => Math.Pow(500 * guts, 0.6) * 0.0001;

    /// <summary>位置取り争いの持続時間(秒)。</summary>
    public static double LeadCompetitionDuration(double guts) => Math.Sqrt(700 * guts) * 0.012;

    /// <summary>リード確保の速度上昇(脚質係数を掛ける前)。</summary>
    public static double SecureLeadSpeed(double guts) => Math.Sqrt(guts / 2000) * 0.3;

    /// <summary>位置取り調整の速度上昇(脚質係数を掛ける前)。</summary>
    public static double PositionAdjustmentSpeed(double power, double guts) =>
        (Math.Sqrt(power / 1500) * 2 + Math.Pow(guts / 3000, 0.2)) * 0.1;

    /// <summary>1200 を超えた賢さによるスキル効果の係数。</summary>
    public static double WisdomSkillFactor(double wisdom, RaceParameters parameters)
    {
        var excess = wisdom - 1200;
        if (excess <= 0)
        {
            return 0;
        }

        // 区間の累計には、その区間自身の単位を使う。
        var bands = parameters.WisdomBands;
        var total = 0.0;
        for (var i = 0; i < bands.Length; i++)
        {
            var isLast = i == bands.Length - 1 || excess < bands[i + 1].From;
            var length = (isLast ? excess : bands[i + 1].From) - bands[i].From;
            total += Math.Ceiling(length / bands[i].Unit - 1e-5) * bands[i].Rate;
            if (isLast)
            {
                break;
            }
        }

        return total;
    }

    /// <summary>タイム差をバ身に直す。</summary>
    public static double ToBashin(double seconds, double spurtSpeed) => seconds * spurtSpeed / BashinLength;
}
