using System.Windows;
using Microsoft.Win32;

namespace UmaFactorPlanner.Services;

public sealed class WpfDialogService : IDialogService
{
    public IReadOnlyList<string> PickImages()
    {
        var dialog = new OpenFileDialog
        {
            Title = "レシート因子画像を選ぶ",
            Filter = "画像|*.png;*.jpg;*.jpeg;*.webp;*.bmp|すべてのファイル|*.*",
            Multiselect = true,
        };
        return dialog.ShowDialog() == true ? dialog.FileNames : [];
    }

    public bool Confirm(string message) =>
        MessageBox.Show(message, "確認", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel)
            == MessageBoxResult.OK;
}
