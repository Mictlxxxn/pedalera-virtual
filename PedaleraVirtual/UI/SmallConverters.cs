using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace PedaleraVirtual.UI;

/// <summary>Convierte cents (-50..50) en desplazamiento horizontal dentro de la barra del afinador (180 px).</summary>
public sealed class CentsToOffsetConverter : IValueConverter
{
    public static readonly CentsToOffsetConverter Instance = new();
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        double cents = value is double d ? d : value is float f ? f : 0;
        const double width = 180, dot = 10;
        var center = width / 2 - dot / 2;
        return center + Math.Clamp(cents, -50, 50) / 50.0 * (width / 2 - dot / 2);
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class ZeroToVisibilityConverter : IValueConverter
{
    public static readonly ZeroToVisibilityConverter Instance = new();
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is int i && i == 0 ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class NotNullConverter : IValueConverter
{
    public static readonly NotNullConverter Instance = new();
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value != null && !(value is string s && s.Length == 0);
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class InverseBoolConverter : IValueConverter
{
    public static readonly InverseBoolConverter Instance = new();
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
}
