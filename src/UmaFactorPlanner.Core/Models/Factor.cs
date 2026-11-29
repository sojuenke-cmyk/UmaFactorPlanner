namespace UmaFactorPlanner.Core.Models;

/// <summary>1 つの因子。星は 1 から 3。</summary>
public sealed record Factor
{
    public Factor(FactorKind kind, string name, int stars)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfLessThan(stars, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(stars, 3);

        Kind = kind;
        Name = name;
        Stars = stars;
    }

    public FactorKind Kind { get; }

    public string Name { get; }

    public int Stars { get; }
}