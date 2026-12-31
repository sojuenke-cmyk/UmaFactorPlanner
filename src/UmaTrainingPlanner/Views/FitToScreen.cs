using System.Windows;

namespace UmaTrainingPlanner.Views;

/// <summary>起動したときのウィンドウを、画面(タスクバーを除く)に収めて中央に置く。</summary>
public static class FitToScreen
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(FitToScreen), new(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    /// <summary>望む大きさを画面に収めた範囲。</summary>
    /// <param name="workArea">画面のうち、タスクバーなどを除いた範囲。</param>
    /// <param name="desired">望む大きさ。</param>
    public static Rect Fit(Rect workArea, Size desired)
    {
        var width = Math.Min(desired.Width, workArea.Width);
        var height = Math.Min(desired.Height, workArea.Height);
        return new(
            workArea.Left + (workArea.Width - width) / 2,
            workArea.Top + (workArea.Height - height) / 2,
            width,
            height);
    }

    private static void OnIsEnabledChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        // 大きさの指定を読み終えてから合わせる。
        if (element is Window window && e.NewValue is true)
        {
            window.Initialized += OnInitialized;
        }
    }

    private static void OnInitialized(object? sender, EventArgs e)
    {
        var window = (Window)sender!;
        window.Initialized -= OnInitialized;
        var bounds = Fit(SystemParameters.WorkArea, new(window.Width, window.Height));
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = bounds.Left;
        window.Top = bounds.Top;
        window.Width = bounds.Width;
        window.Height = bounds.Height;
    }
}
