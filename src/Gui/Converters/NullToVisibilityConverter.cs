using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace HardDriveUnmounter.Gui.Converters;

/// <summary>
/// Converts a null reference to a <see cref="Visibility"/>. With
/// <see cref="CollapseWhenNull"/> = true (default), null becomes <see cref="Visibility.Collapsed"/>;
/// with false, null becomes <see cref="Visibility.Visible"/> (inverse).
/// </summary>
public sealed class NullToVisibilityConverter : IValueConverter
{
    public bool CollapseWhenNull { get; set; } = true;

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool isNull = value is null;
        bool show = CollapseWhenNull ? !isNull : isNull;
        return show ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
