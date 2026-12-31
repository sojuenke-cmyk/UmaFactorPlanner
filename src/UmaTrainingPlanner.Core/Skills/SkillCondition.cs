using System.Globalization;
using System.Text.RegularExpressions;

namespace UmaTrainingPlanner.Core.Skills;

/// <summary>条件の比較。</summary>
public enum ConditionOperator { Equal, NotEqual, Less, LessOrEqual, Greater, GreaterOrEqual }

/// <summary>条件の 1 項。</summary>
public readonly record struct ConditionTerm(string Name, ConditionOperator Operator, double Value);

/// <summary>
/// スキルの条件式。<c>@</c> は「または」、<c>&amp;</c> は「かつ」を表す。
/// </summary>
public sealed partial class SkillCondition
{
    private SkillCondition(IReadOnlyList<IReadOnlyList<ConditionTerm>> groups) => Groups = groups;

    /// <summary>外側が「または」、内側が「かつ」。条件が無ければ空。</summary>
    public IReadOnlyList<IReadOnlyList<ConditionTerm>> Groups { get; }

    public IEnumerable<string> Names => Groups.SelectMany(g => g).Select(t => t.Name).Distinct();

    public static SkillCondition Parse(string expression)
    {
        if (expression.Length == 0)
        {
            return new([]);
        }

        return new([.. expression.Split('@').Select(
            IReadOnlyList<ConditionTerm> (group) => [.. group.Split('&').Select(ParseTerm)])]);
    }

    private static ConditionTerm ParseTerm(string text)
    {
        var match = TermPattern().Match(text);
        if (!match.Success)
        {
            throw new FormatException($"条件を解釈できません: {text}");
        }

        var comparison = match.Groups[2].Value switch
        {
            "==" => ConditionOperator.Equal,
            "!=" => ConditionOperator.NotEqual,
            "<" => ConditionOperator.Less,
            "<=" => ConditionOperator.LessOrEqual,
            ">" => ConditionOperator.Greater,
            _ => ConditionOperator.GreaterOrEqual,
        };
        return new(match.Groups[1].Value, comparison, double.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture));
    }

    [GeneratedRegex(@"^([A-Za-z0-9_]+)(==|!=|<=|>=|<|>)(-?\d+(?:\.\d+)?)$")]
    private static partial Regex TermPattern();
}
