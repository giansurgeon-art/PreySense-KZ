using System;
using System.Windows.Media;

namespace PreySense.Frontend.Controls;

/// <summary>
/// App icon set: Material Symbols Rounded (outlined, weight 400, optical size 20), embedded as a small
/// subset in Fonts/PreySenseSymbols.ttf so it looks the same on every Windows version. Rebuild it with
/// tools/MaterialSymbols when adding an icon. One source of truth so every window uses the same icons.
/// </summary>
public static class Glyphs
{
    public static readonly FontFamily FontFamily =
        new(new Uri("pack://application:,,,/PreySense;component/"), "./Fonts/#Material Symbols Rounded");

    /// <summary>
    /// Material Symbols leave more padding inside the em box than text fonts; drawing at 1.2× the icon box
    /// gives the same optical size the UI was laid out for.
    /// </summary>
    public const double OpticalScale = 1.2;

    public const string Settings = "";      // settings
    public const string Gauge = "";         // speed
    public const string Close = "";         // close

    // Performance modes
    public const string Eco = "";           // eco
    public const string Quiet = "";         // bedtime
    public const string Balanced = "";      // balance
    public const string Performance = "";   // bolt
    public const string Turbo = "";         // local_fire_department

    // Hardware
    public const string Gpu = "";           // developer_board
    public const string Cpu = "";           // memory
    public const string Laptop = "";        // laptop
    public const string Monitor = "";       // monitor
    public const string Keyboard = "";      // keyboard
    public const string Fan = "";           // mode_fan

    // GPU modes: Auto (switching), iGPU (integrated drives the screen), dGPU (NVIDIA drives it), MUX (firmware switch)
    public const string Automatic = "";     // auto_mode
    public const string IntegratedGpu = Cpu;      // memory: integrated graphics live in the CPU
    public const string DiscreteGpu = Gpu;        // developer_board: graphics card
    public const string Mux = "";           // swap_horiz: hardware display switch
    public const string Gamepad = "";       // sports_esports

    // Tools
    public const string Lighting = "";      // palette
    public const string Overlay = "";       // monitoring
    public const string Controls = "";      // tune
    public const string Brightness = "";    // light_mode
    public const string Effects = "";       // auto_awesome
    public const string Power = "";         // power_settings_new
    public const string Battery = "";       // battery_charging_full
}
