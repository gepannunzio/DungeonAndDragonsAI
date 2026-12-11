using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DndAi.App;

/// <summary>
/// A label with an icon before its text, in the text's color: <see cref="Icon"/> is one of the game-icons.net geometries in
/// Themes/Icons.xaml. With no content it is only the icon.
/// </summary>
public sealed class IconLabel : ContentControl
{
    public static readonly DependencyProperty IconProperty =
        DependencyProperty.Register(nameof(Icon), typeof(Geometry), typeof(IconLabel));

    public static readonly DependencyProperty IconSizeProperty =
        DependencyProperty.Register(nameof(IconSize), typeof(double), typeof(IconLabel), new PropertyMetadata(16.0));

    static IconLabel()
    {
        FocusableProperty.OverrideMetadata(typeof(IconLabel), new FrameworkPropertyMetadata(false));
        IsTabStopProperty.OverrideMetadata(typeof(IconLabel), new FrameworkPropertyMetadata(false));
    }

    public Geometry? Icon
    {
        get => (Geometry?)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public double IconSize
    {
        get => (double)GetValue(IconSizeProperty);
        set => SetValue(IconSizeProperty, value);
    }
}
