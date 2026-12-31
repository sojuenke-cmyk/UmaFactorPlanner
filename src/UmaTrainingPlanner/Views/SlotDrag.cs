using System.Windows;
using System.Windows.Input;
using UmaTrainingPlanner.ViewModels;

namespace UmaTrainingPlanner.Views;

/// <summary>設計図の枠を、別の枠へドラッグしてコピーする添付プロパティ。</summary>
public static class SlotDrag
{
    /// <summary>枠の位置。</summary>
    public static readonly DependencyProperty PathProperty = DependencyProperty.RegisterAttached(
        "Path", typeof(string), typeof(SlotDrag), new(null, OnPathChanged));

    /// <summary>落とされたときに <see cref="SlotCopy"/> を渡すコマンド。</summary>
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
        "Command", typeof(ICommand), typeof(SlotDrag));

    private static Point? s_start;

    public static string? GetPath(DependencyObject element) => (string?)element.GetValue(PathProperty);

    public static void SetPath(DependencyObject element, string? value) => element.SetValue(PathProperty, value);

    public static ICommand? GetCommand(DependencyObject element) => (ICommand?)element.GetValue(CommandProperty);

    public static void SetCommand(DependencyObject element, ICommand? value) => element.SetValue(CommandProperty, value);

    private static void OnPathChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element || e.OldValue is not null)
        {
            return;
        }

        element.AllowDrop = true;
        element.PreviewMouseLeftButtonDown += (_, args) => s_start = args.GetPosition(null);
        element.PreviewMouseLeftButtonUp += (_, _) => s_start = null;
        element.PreviewMouseMove += OnMouseMove;
        element.DragOver += OnDragOver;
        element.Drop += OnDrop;
    }

    private static void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || s_start is not { } start || sender is not UIElement element)
        {
            return;
        }

        var moved = e.GetPosition(null) - start;
        if (Math.Abs(moved.X) >= SystemParameters.MinimumHorizontalDragDistance
            || Math.Abs(moved.Y) >= SystemParameters.MinimumVerticalDragDistance)
        {
            s_start = null;
            DragDrop.DoDragDrop(element, new DataObject(typeof(SlotDrag), GetPath(element) ?? ""), DragDropEffects.Copy);
        }
    }

    private static void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(typeof(SlotDrag)) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private static void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(SlotDrag)) is string from && sender is DependencyObject element && GetPath(element) is { } to)
        {
            GetCommand(element)?.Execute(new SlotCopy(from, to));
            e.Handled = true;
        }
    }
}
