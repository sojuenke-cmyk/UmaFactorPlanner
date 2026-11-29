namespace UmaFactorPlanner.Services;

/// <summary>ユーザーへの問い合わせ。</summary>
public interface IDialogService
{
    /// <summary>画像を選ぶ。選ばなければ空。</summary>
    IReadOnlyList<string> PickImages();

    /// <summary>続けてよいか確かめる。</summary>
    bool Confirm(string message);
}
