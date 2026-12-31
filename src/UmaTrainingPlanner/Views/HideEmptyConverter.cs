using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace UmaTrainingPlanner.Views;

/// <summary>null、空文字、0、false を隠す。</summary>
public sealed class HideEmptyConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is null or "" or 0 or false ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
