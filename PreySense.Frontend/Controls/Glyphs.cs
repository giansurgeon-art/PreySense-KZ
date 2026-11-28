using System.Windows;
using System.Windows.Media;

namespace PreySense.Frontend.Controls;

/// <summary>
/// App icon set: Segoe Fluent Icons (Windows 11), falling back to Segoe MDL2 Assets on Windows 10,
/// which shares these code points. One source of truth so every window uses the same icons.
/// </summary>
public static class Glyphs
{
    public static readonly FontFamily FontFamily = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public const string Settings = "";
    public const string Gauge = "";
    public const string Close = "";

    // Performance modes
    public const string Eco = "";
    public const string Quiet = "";
    public const string Balanced = "";
    public const string Performance = "";
    public const string Turbo = "";

    // Hardware
    public const string Gpu = "";
    public const string Cpu = "";
    public const string Laptop = "";
    public const string Monitor = "";
    public const string Keyboard = "";

    // GPU modes
    public const string Automatic = "";
    public const string SwitchGpu = "";
    public const string Gamepad = "";

    // Tools
    public const string Lighting = "";
    public const string Overlay = "";
    public const string Controls = "";
    public const string Brightness = "";
    public const string Effects = "";
    public const string Power = "";

    /// <summary>
    /// Fluent has no fan glyph: a three-blade outline drawn on the same 24 px grid and stroke weight.
    /// </summary>
    public static Geometry Fan { get; } = CreateFan();

    private static Geometry CreateFan()
    {
        // Swept blade: narrow at the hub, wide near the rim; rotated copies sit inside the housing ring.
        var blade = Geometry.Parse("M12,9.8 C11,8.2 10.6,6 11.4,4.4 C12.2,3 14.8,3.2 15.6,4.8 C16.3,6.4 14.6,8.8 12,9.8 Z");
        var group = new GeometryGroup { FillRule = FillRule.Nonzero };
        foreach (double angle in new[] { 0.0, 120.0, 240.0 })
        {
            var copy = blade.Clone();
            copy.Transform = new RotateTransform(angle, 12, 12);
            group.Children.Add(copy);
        }
        group.Children.Add(new EllipseGeometry(new Point(12, 12), 1.8, 1.8));
        group.Children.Add(new EllipseGeometry(new Point(12, 12), 10, 10));
        group.Freeze();
        return group;
    }
}
