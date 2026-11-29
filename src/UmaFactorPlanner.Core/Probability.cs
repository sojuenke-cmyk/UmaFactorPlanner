namespace UmaFactorPlanner.Core;

/// <summary>確率の計算。</summary>
internal static class Probability
{
    /// <summary>独立な事象が起きる数の分布。添字が数。</summary>
    public static double[] CountDistribution(IEnumerable<double> rates)
    {
        double[] result = [1];
        foreach (var rate in rates)
        {
            var next = new double[result.Length + 1];
            for (var i = 0; i < result.Length; i++)
            {
                next[i] += result[i] * (1 - rate);
                next[i + 1] += result[i] * rate;
            }

            result = next;
        }

        return result;
    }

    /// <summary>二項係数。</summary>
    public static double Choose(int n, int k)
    {
        var value = 1.0;
        for (var i = 1; i <= k; i++)
        {
            value = value * (n - k + i) / i;
        }

        return value;
    }
}
