namespace UmaFactorPlanner.Core.Factors;

/// <summary>1 つの因子。星は 1 から 3。</summary>
public sealed record Factor
{
    public Factor(FactorDefinition definition, int stars)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentOutOfRangeException.ThrowIfLessThan(stars, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(stars, 3);

        Definition = definition;
        Stars = stars;
    }

    public FactorDefinition Definition { get; }

    public int Stars { get; }
}
