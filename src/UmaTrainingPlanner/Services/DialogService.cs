using System.Windows;

namespace UmaTrainingPlanner.Services;

/// <summary>ユーザーへの問い合わせ。</summary>
public interface IDialogService
{
    /// <summary>続けてよいか確かめる。</summary>
    bool Confirm(string message);
}

public sealed class WpfDialogService : IDialogService
{
    public bool Confirm(string message) =>
        MessageBox.Show(message, "確認", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel)
            == MessageBoxResult.OK;
}
