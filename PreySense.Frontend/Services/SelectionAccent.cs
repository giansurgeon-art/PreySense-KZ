using System.Windows;
using System.Windows.Media;

namespace PreySense.Frontend.Services;

/// <summary>
/// Color of the selection underline on tiles and segmented options. Shared styles default it to the theme
/// accent; the dashboard's performance-mode tiles set it to each mode's color.
/// Selection itself is <see cref="Motion.SelectionVisible"/>.
/// </summary>
public static class SelectionAccent
{
    public static readonly DependencyProperty BrushProperty = DependencyProperty.RegisterAttached(
        "Brush", typeof(Brush), typeof(SelectionAccent), new FrameworkPropertyMetadata(null));

    public static Brush? GetBrush(DependencyObject element) => (Brush?)element.GetValue(BrushProperty);
    public static void SetBrush(DependencyObject element, Brush? value) => element.SetValue(BrushProperty, value);
}
