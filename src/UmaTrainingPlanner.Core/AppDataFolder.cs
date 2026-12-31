namespace UmaTrainingPlanner.Core;

/// <summary>計画・画像・取得したデータを置くフォルダー。</summary>
public static class AppDataFolder
{
    /// <summary>フォルダーの名前。</summary>
    public const string Name = "UmaTrainingPlanner";

    /// <summary>1.4.0 までのフォルダーの名前。</summary>
    public const string FormerName = "UmaFactorPlanner";

    /// <summary>
    /// 使うフォルダーを決める。今の名前のものが無く、前の名前のものがあれば、名前を変えて引き継ぐ。
    /// 使用中などで変えられないときは、前の名前のまま使い、次の起動でまた試す。
    /// </summary>
    /// <param name="parent">フォルダーを置く場所。</param>
    public static string Resolve(string parent)
    {
        var current = Path.Combine(parent, Name);
        var former = Path.Combine(parent, FormerName);
        if (Directory.Exists(current) || !Directory.Exists(former))
        {
            return current;
        }

        try
        {
            Directory.Move(former, current);
            return current;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return former;
        }
    }
}
