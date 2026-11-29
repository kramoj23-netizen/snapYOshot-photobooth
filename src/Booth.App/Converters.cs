using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Booth.App;

/// <summary>null or empty string → Collapsed, anything else → Visible.</summary>
public sealed class NullToCollapsedConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is null || value is string { Length: 0 } ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>A file path → a frozen, downscaled image that doesn't lock the file.</summary>
public sealed class PathToImageConverter : IValueConverter
{
    public int MaxWidth { get; set; } = 1600;

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string path ? ImageLoader.Load(path, MaxWidth) : null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>int > 0 → Visible.</summary>
public sealed class PositiveToVisibleConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int n && n > 0 ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
