using System.Windows;
using Microsoft.Win32;

namespace UmaTrainingPlanner.Services;

/// <summary>ユーザーへの問い合わせ。</summary>
public interface IDialogService
{
    /// <summary>続けてよいか確かめる。</summary>
    bool Confirm(string message);

    /// <summary>画像のファイルを選ぶ。複数を選べる。選ばなければ空。</summary>
    IReadOnlyList<string> PickImages();
}

public sealed class WpfDialogService : IDialogService
{
    public bool Confirm(string message) =>
        MessageBox.Show(message, "確認", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel)
            == MessageBoxResult.OK;

    public IReadOnlyList<string> PickImages()
    {
        var dialog = new OpenFileDialog { Multiselect = true, Filter = "画像|*.png;*.jpg;*.jpeg;*.webp;*.bmp|すべてのファイル|*.*" };
        return dialog.ShowDialog() == true ? dialog.FileNames : [];
    }
}
