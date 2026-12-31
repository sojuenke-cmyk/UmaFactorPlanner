using System.Windows;
using System.Windows.Input;

namespace UmaTrainingPlanner.Views;

/// <summary>ファイルを落とされたら、コマンドにパスの一覧を渡す添付プロパティ。</summary>
public static class FileDrop
{
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
        "Command", typeof(ICommand), typeof(FileDrop), new(null, OnCommandChanged));

    public static ICommand? GetCommand(DependencyObject element) => (ICommand?)element.GetValue(CommandProperty);

    public static void SetCommand(DependencyObject element, ICommand? value) => element.SetValue(CommandProperty, value);

    private static void OnCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element)
        {
            return;
        }

        element.AllowDrop = e.NewValue is not null;
        element.DragOver -= OnDragOver;
        element.Drop -= OnDrop;
        if (e.NewValue is not null)
        {
            element.DragOver += OnDragOver;
            element.Drop += OnDrop;
        }
    }

    private static void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private static void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths
            && GetCommand((DependencyObject)sender) is { } command
            && command.CanExecute(paths))
        {
            command.Execute(paths);
            e.Handled = true;
        }
    }
}
