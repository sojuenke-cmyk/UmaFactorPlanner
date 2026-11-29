namespace UmaFactorPlanner.Core.Racing;

/// <summary>コースデータの一覧。</summary>
public sealed class CourseCatalog
{
    private CourseCatalog(IReadOnlyList<RaceCourse> courses) => Courses = courses;

    public IReadOnlyList<RaceCourse> Courses { get; }

    /// <summary>同梱データを読み込む。</summary>
    public static CourseCatalog LoadDefault() => new(CoreJson.ReadEmbedded<RaceCourse[]>("courses.json"));

    /// <summary>差し替え用のデータを読み込む。</summary>
    public static CourseCatalog Load(Stream stream) => new(CoreJson.Read<RaceCourse[]>(stream));

    public RaceCourse Get(int id) => Courses.Single(c => c.Id == id);

    /// <summary>コースを 1 つに特定して返す。内・外などで複数あるコースは layout を指定する。</summary>
    public RaceCourse Get(string track, Surface surface, int distance, string? layout = null) =>
        Courses.Single(c => c.Track == track && c.Surface == surface && c.Distance == distance
            && (layout is null ? c.IsVerified : c.Layout == layout));
}
