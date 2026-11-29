using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using PreySense.Core.Configuration;

namespace PreySense.Frontend.Services;

public static class ThemeManager
{
    public static ApplicationTheme CurrentTheme { get; private set; }
    public static bool IsLightTheme => CurrentTheme == ApplicationTheme.Light;
    public static bool IsGlassTheme => CurrentTheme == ApplicationTheme.Glass && IsGlassSupported;
    public static bool IsGlassSupported => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621);
    public static bool IsGraphiteTheme => CurrentTheme == ApplicationTheme.Graphite;

    /// <summary>
    /// Graphite: the grey dark palette PreySense used before 3.0.7 (#1C1C1C window, #2E2E2E tiles), with
    /// today's accent. Everything not listed here falls back to the Dark palette.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, Color> GraphitePalette = new Dictionary<string, Color>
    {
        ["WindowBgColor"] = Parse("#1C1C1C"),
        ["CardBgColor"] = Parse("#1C1C1C"),
        ["ToastSurfaceColor"] = Parse("#242424"),
        ["ButtonMainColor"] = Parse("#2E2E2E"),
        ["ButtonSecondColor"] = Parse("#242424"),
        ["ButtonHoverColor"] = Parse("#383838"),
        ["BorderMainColor"] = Parse("#373737"),
        ["BorderSecondColor"] = Parse("#2A2A2A"),
        ["ControlTrackColor"] = Parse("#282B32"),
        ["DisabledControlColor"] = Parse("#3A3A3A"),
        ["ControlTrackFillColor"] = Parse("#4A5260"),
        ["ControlSelectedColor"] = Parse("#333333"),
        ["ControlActiveColor"] = Parse("#3A3A3A"),
        ["TextMutedColor"] = Parse("#8A8A8A")
    };

    /// <summary>The dark-family value for a palette key: Graphite overrides, otherwise Dark.</summary>
    private static Color DarkColor(string key) =>
        IsGraphiteTheme && GraphitePalette.TryGetValue(key, out var graphite) ? graphite : Palette[key].Dark;

    /// <summary>Solid window surface of the current theme (used before WPF paints, e.g. DWM composition).</summary>
    public static Color WindowBackground => IsLightTheme ? Palette["WindowBgColor"].Light : DarkColor("WindowBgColor");

    private static readonly IReadOnlyDictionary<string, Color> GlassPalette = new Dictionary<string, Color>
    {
        ["WindowBgColor"] = Parse("#4508080C"),
        ["ToastSurfaceColor"] = Parse("#D808080C"),
        ["CardBgColor"] = Parse("#24101116"),
        ["ButtonMainColor"] = Parse("#3514151C"),
        ["ButtonSecondColor"] = Parse("#450A0B10"),
        ["ButtonHoverColor"] = Parse("#5A12141A"),
        ["BorderMainColor"] = Parse("#60E1EFFF"),
        ["BorderSecondColor"] = Parse("#28E1EFFF"),
        ["ControlTrackColor"] = Parse("#45282B32"),
        ["DisabledControlColor"] = Parse("#453A3A3A"),
        ["ControlTrackFillColor"] = Parse("#804A5260"),
        ["ControlSelectedColor"] = Parse("#50333742"),
        ["ControlActiveColor"] = Parse("#503E4450")
    };

    private static readonly IReadOnlyDictionary<string, (Color Dark, Color Light)> Palette =
        new Dictionary<string, (Color, Color)>
        {
            ["WindowBgColor"] = (Parse("#1C1C1E"), Parse("#F5F6F8")),
            ["CardBgColor"] = (Parse("#1C1C1E"), Parse("#FFFFFF")),
            ["ButtonMainColor"] = (Parse("#2C2C2E"), Parse("#FFFFFF")),
            ["ButtonSecondColor"] = (Parse("#242426"), Parse("#EEF0F3")),
            ["ButtonHoverColor"] = (Parse("#3A3A3C"), Parse("#E2E6EB")),
            ["BorderMainColor"] = (Parse("#48484A"), Parse("#B9C0C9")),
            ["BorderSecondColor"] = (Parse("#3A3A3C"), Parse("#D8DDE3")),
            ["TextPrimaryColor"] = (Parse("#F0F0F0"), Parse("#17191C")),
            ["IconForegroundColor"] = (Parse("#FFFFFF"), Parse("#000000")),
            ["TextSecondaryColor"] = (Parse("#A8A8A8"), Parse("#535B66")),
            ["TextMutedColor"] = (Parse("#787878"), Parse("#747E8A")),
            ["TextOnAccentColor"] = (Parse("#FFFFFF"), Parse("#17191C")),
            ["ControlTrackColor"] = (Parse("#141414"), Parse("#DDE1E6")),
            ["DisabledControlColor"] = (Parse("#2A2A2A"), Parse("#C5CAD1")),
            ["ControlTrackFillColor"] = (Parse("#3A3A3A"), Parse("#98A3B0")),
            ["ControlThumbColor"] = (Parse("#5C6576"), Parse("#FFFFFF")),
            ["ControlThumbHoverColor"] = (Parse("#758197"), Parse("#F7F9FB")),
            ["ControlThumbPressedColor"] = (Parse("#8B97AF"), Parse("#E9EDF2")),
            ["ControlSelectedColor"] = (Parse("#2C2C2E"), Parse("#DFEAFE")),
            ["ControlSelectedBorderColor"] = (Parse("#00AEC7"), Parse("#00AEC7")),
            ["ControlFocusedBorderColor"] = (Parse("#00AEC7"), Parse("#00AEC7")),
            ["ControlActiveColor"] = (Parse("#242426"), Parse("#DCE8FD")),
            ["ControlThumbBorderColor"] = (Parse("#EAEFF5"), Parse("#66717E")),
            ["ToastSurfaceColor"] = (Parse("#0A0A0A"), Parse("#F2FFFFFF")),
            ["WarningSurfaceColor"] = (Parse("#2A1810"), Parse("#FFF4E8")),
            ["WarningSurfaceSubtleColor"] = (Parse("#251A10"), Parse("#FFF8EF")),
            ["WarningTextColor"] = (Parse("#F5B041"), Parse("#8A4500")),
            ["SuccessSurfaceColor"] = (Parse("#142618"), Parse("#EAF8EF")),
            ["SuccessTextColor"] = (Parse("#82E0AA"), Parse("#176B38")),
            ["PlaceholderTextColor"] = (Parse("#8F8F8F"), Parse("#69727D"))
        };

    public static ApplicationTheme LoadAndApply()
    {
        var theme = ApplicationTheme.Dark;
        try { theme = ResolveTheme(ConfigurationService.Instance.GetCurrent().General); }
        catch { }
        Apply(theme, persist: false);
        return theme;
    }

    public static ApplicationTheme ResolveTheme(GeneralConfig general) =>
        general.Theme ?? ApplicationTheme.Dark;

    public static void Apply(bool isLight, bool persist = true) =>
        Apply(isLight ? ApplicationTheme.Light : ApplicationTheme.Dark, persist);

    public static void Apply(ApplicationTheme theme, bool persist = true)
    {
        if (!Enum.IsDefined(theme)) throw new ArgumentOutOfRangeException(nameof(theme));
        CurrentTheme = theme;
        bool isLight = IsLightTheme;
        bool glass = IsGlassTheme;
        TrayIconManager.ApplyMenuTheme(isLight);
        if (Application.Current is not null)
        {
            foreach (var (key, colors) in Palette)
            {
                var color = glass && GlassPalette.TryGetValue(key, out var translucent) ? translucent : isLight ? colors.Light : DarkColor(key);
                Application.Current.Resources[key] = color;
                SetBrush(key.Replace("Color", "Brush", StringComparison.Ordinal), color);
            }

            SetBrush("SelectedTileGradientBrush", glass ? Parse("#3514151C") : isLight ? Parse("#EAF1FE") : DarkColor("ButtonMainColor"));
            SetBrush("ButtonRaisedBgBrush", glass ? Parse("#3514151C") : isLight ? Parse("#FFFFFF") : DarkColor("ButtonMainColor"));
            SetBrush("ButtonRaisedBorderBrush", glass ? Parse("#60E1EFFF") : isLight ? Parse("#C8CED6") : DarkColor("BorderMainColor"));
            SetBrush("WindowHostBgBrush", glass ? Colors.Transparent : WindowBackground);
            // Glass popups use a translucent tint over DWM acrylic (PopupGlassBackdrop).
            SetBrush("PopupBgBrush", glass ? Parse("#E608080C") : WindowBackground);
            SetBrush("PopupBorderBrush", glass ? Parse("#40FFFFFF") : isLight ? Parse("#C8CED6") : DarkColor("BorderMainColor"));
            SetBrush("PopupItemHoverBrush", glass ? Parse("#5A12141A") : isLight ? Palette["ButtonHoverColor"].Light : DarkColor("ButtonHoverColor"));
            // Dropdowns retain their filled selected-item state in Glass.
            SetBrush("PopupItemSelectedBrush", glass ? Parse("#5A12141A") : isLight ? Palette["ControlSelectedColor"].Light : DarkColor("ControlSelectedColor"));
            SetBrush("BorderSubtleBrush", glass ? GlassPalette["BorderSecondColor"] : isLight ? Palette["BorderSecondColor"].Light : DarkColor("BorderSecondColor"));
            SetBrush("ElevatedCardBgBrush", glass ? GlassPalette["ButtonSecondColor"] : isLight ? Palette["ButtonSecondColor"].Light : DarkColor("ButtonSecondColor"));

            SetBrush("WindowShellBgBrush", WindowBackground);
            SetBrush("WindowShellBorderBrush", Colors.Transparent);
            SetBrush("SeparatorBrush", glass ? Parse("#28FFFFFF") : isLight ? Palette["BorderMainColor"].Light : DarkColor("BorderMainColor"));
            Application.Current.Resources["WindowShellBorderThickness"] = new Thickness(0);
            Application.Current.Resources["SelectedControlBorderThickness"] = new Thickness(2);
            SetBrush("InputBgBrush", isLight ? Palette["ButtonMainColor"].Light : DarkColor("ButtonMainColor"));
            SetBrush("InputFocusBgBrush", isLight ? Palette["ButtonMainColor"].Light : DarkColor("ButtonMainColor"));
            Application.Current.Resources["MainSectionMargin"] = new Thickness(0, 0, 0, glass ? 12 : 8);
            if (glass)
            {
                // A regular reading surface beneath the thinner control/navigation layer.
                SetBrush("WindowShellBgBrush", Parse("#4508080C"));
                SetBrush("InputBgBrush", Parse("#3514151C"));
                SetBrush("InputFocusBgBrush", Parse("#5A12141A"));

                foreach (string key in new[] { "ButtonMainBrush", "ButtonRaisedBgBrush", "ElevatedCardBgBrush" })
                    SetBrush(key, Parse("#3514151C"));

                SetBrush("SelectedTileGradientBrush", Parse("#3514151C"));
                SetBrush("ControlActiveBrush", Parse("#3514151C"));
                SetBrush("ControlSelectedBrush", Parse("#3514151C"));
                SetBrush("ControlSelectedBorderBrush", Parse("#00AEC7"));
                SetBrush("ControlFocusedBorderBrush", Parse("#00AEC7"));
                SetBrush("ControlThumbBrush", Parse("#C05C6576"));
                SetBrush("ControlThumbHoverBrush", Parse("#E0758197"));
                SetBrush("ControlThumbPressedBrush", Parse("#FF8B97AF"));
                SetBrush("TextPrimaryBrush", Parse("#F5F5F7"));
                SetBrush("ButtonHoverBrush", Parse("#5A12141A"));
                SetBrush("CardBgBrush", Parse("#24101116"));
                SetBrush("TextSecondaryBrush", Parse("#A8A8A8"));
                SetBrush("TextMutedBrush", Parse("#787878"));
            }

            // Idle surfaces are borderless in every theme. Selection and focus keep their accent brushes.
            foreach (string key in new[] { "ButtonRaisedBorderBrush", "BorderMainBrush", "BorderSecondBrush",
                "BorderSubtleBrush", "ControlThumbBorderBrush", "PopupBorderBrush", "WindowShellBorderBrush" })
                SetBrush(key, Colors.Transparent);

            // Active performance modes keep the ordinary fill; colored/Accent border identifies selection.
            SetBrush("PerformanceModeActiveBrush", glass ? Parse("#3514151C") : isLight ? Parse("#EAF1FE") : DarkColor("ButtonMainColor"));

            PopupGlassBackdrop.RefreshTheme();

            foreach (Window window in Application.Current.Windows)
            {
                WindowSystemShadow.RefreshTheme(window);
                window.InvalidateVisual();
            }
        }

        if (!persist)
            return;

        try
        {
            ConfigurationService.Instance.Update(cfg =>
            {
                cfg.General.Theme = theme;
            });
        }
        catch { }
    }

    private static Color Parse(string value) => (Color)ColorConverter.ConvertFromString(value);

    private static void SetBrush(string key, Color color) =>
        SetBrush(Application.Current.Resources, key, color);

    private static void SetBrush(ResourceDictionary resources, string key, Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        resources[key] = brush;
    }
}
