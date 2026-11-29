namespace UmaFactorPlanner.Core.Racing;

/// <summary>対人イベントの開催条件。</summary>
public sealed record RaceEvent
{
    public required string Name { get; init; }

    public required string ShortName { get; init; }

    /// <summary>開催時期。</summary>
    public required string Period { get; init; }

    public required int CourseId { get; init; }

    /// <summary>季節(1 春、2 夏、3 秋、4 冬、5 桜)。</summary>
    public required int Season { get; init; }

    /// <summary>天候(1 晴、2 曇、3 雨、4 雪)。ランダムなら null。</summary>
    public int? Weather { get; init; }

    /// <summary>バ場状態。ランダムなら null。</summary>
    public GroundCondition? Ground { get; init; }
}

/// <summary>対人イベントの一覧。開催の早い順。</summary>
public sealed class RaceEventCatalog(IReadOnlyList<RaceEvent> events)
{
    public IReadOnlyList<RaceEvent> Events { get; } = events;

    /// <summary>同梱データを読み込む。</summary>
    public static RaceEventCatalog LoadDefault() => new(CoreJson.ReadEmbedded<RaceEvent[]>("race-events.json"));
}
