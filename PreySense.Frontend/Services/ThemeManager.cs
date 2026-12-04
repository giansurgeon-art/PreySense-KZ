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
    /// <summary>Settings dropdown order and display names (proper nouns, not translated).</summary>
    public static IReadOnlyList<(ApplicationTheme Theme, string Name)> Choices { get; } =
    [
        (ApplicationTheme.Dark, "Dark"),
        (ApplicationTheme.Amoled, "AMOLED"),
        (ApplicationTheme.Light, "Light"),
        (ApplicationTheme.Glass, "Glass"),
        (ApplicationTheme.Nord, "Nord"),
        (ApplicationTheme.TokyoNight, "Tokyo Night"),
        (ApplicationTheme.Dracula, "Dracula"),
        (ApplicationTheme.Catppuccin, "Catppuccin"),
        (ApplicationTheme.Cyberpunk, "Cyberpunk"),
    ];

    public static int ChoiceIndex(ApplicationTheme theme)
    {
        theme = Normalize(theme);
        for (int i = 0; i < Choices.Count; i++)
            if (Choices[i].Theme == theme) return i;
        return 0;
    }

    /// <summary>Removed themes map to their replacement so old settings keep loading.</summary>
    public static ApplicationTheme Normalize(ApplicationTheme theme) =>
        theme == ApplicationTheme.Graphite || !Enum.IsDefined(theme) ? ApplicationTheme.Dark : theme;

    /// <summary>
    /// Dark-family palettes: overrides on top of the Dark palette. "AccentColor" drives selection outlines,
    /// focus rings and the subtle accent tint. "TextOnAccentColor" is drawn on active switches and the close button's red hover (not on the accent), so it stays light in every dark palette.
    /// </summary>
    private static readonly IReadOnlyDictionary<ApplicationTheme, IReadOnlyDictionary<string, Color>> DarkVariants =
        new Dictionary<ApplicationTheme, IReadOnlyDictionary<string, Color>>
        {
            // True black for OLED panels; the near-black PreySense palette from 3.0.7–3.1.4.
            [ApplicationTheme.Amoled] = Variant(
                ("WindowBgColor", "#000000"), ("CardBgColor", "#000000"), ("ToastSurfaceColor", "#0A0A0A"),
                ("ButtonMainColor", "#121212"), ("ButtonSecondColor", "#0A0A0A"), ("ButtonHoverColor", "#1E1E1E"),
                ("BorderMainColor", "#2A2A2A"), ("BorderSecondColor", "#1F1F1F"),
                ("ControlTrackColor", "#121212"), ("DisabledControlColor", "#262626"), ("ControlTrackFillColor", "#3A3A3A"),
                ("ControlSelectedColor", "#161616"), ("ControlActiveColor", "#1A1A1A")),
            // nordtheme.com: Polar Night surfaces, Snow Storm text, Frost accent.
            [ApplicationTheme.Nord] = Variant(
                ("WindowBgColor", "#2E3440"), ("CardBgColor", "#2E3440"), ("ToastSurfaceColor", "#3B4252"),
                ("ButtonMainColor", "#3B4252"), ("ButtonSecondColor", "#353C4A"), ("ButtonHoverColor", "#434C5E"),
                ("BorderMainColor", "#4C566A"), ("BorderSecondColor", "#434C5E"),
                ("ControlTrackColor", "#3B4252"), ("DisabledControlColor", "#4C566A"), ("ControlTrackFillColor", "#5E81AC"),
                ("ControlSelectedColor", "#434C5E"), ("ControlActiveColor", "#3B4252"),
                ("TextPrimaryColor", "#ECEFF4"), ("TextSecondaryColor", "#D8DEE9"), ("TextMutedColor", "#97A3B9"),
                ("IconForegroundColor", "#ECEFF4"), ("PlaceholderTextColor", "#97A3B9"),
                ("AccentColor", "#88C0D0")),
            // Tokyo Night (storm/night): navy surfaces, blue accent.
            [ApplicationTheme.TokyoNight] = Variant(
                ("WindowBgColor", "#1A1B26"), ("CardBgColor", "#1A1B26"), ("ToastSurfaceColor", "#16161E"),
                ("ButtonMainColor", "#24283B"), ("ButtonSecondColor", "#1F2335"), ("ButtonHoverColor", "#292E42"),
                ("BorderMainColor", "#3B4261"), ("BorderSecondColor", "#292E42"),
                ("ControlTrackColor", "#24283B"), ("DisabledControlColor", "#3B4261"), ("ControlTrackFillColor", "#3D59A1"),
                ("ControlSelectedColor", "#292E42"), ("ControlActiveColor", "#1F2335"),
                ("TextPrimaryColor", "#C0CAF5"), ("TextSecondaryColor", "#A9B1D6"), ("TextMutedColor", "#7A82A9"),
                ("IconForegroundColor", "#C0CAF5"), ("PlaceholderTextColor", "#7A82A9"),
                ("AccentColor", "#7AA2F7")),
            // draculatheme.com
            [ApplicationTheme.Dracula] = Variant(
                ("WindowBgColor", "#282A36"), ("CardBgColor", "#282A36"), ("ToastSurfaceColor", "#21222C"),
                ("ButtonMainColor", "#343746"), ("ButtonSecondColor", "#2E303E"), ("ButtonHoverColor", "#44475A"),
                ("BorderMainColor", "#44475A"), ("BorderSecondColor", "#343746"),
                ("ControlTrackColor", "#343746"), ("DisabledControlColor", "#44475A"), ("ControlTrackFillColor", "#6272A4"),
                ("ControlSelectedColor", "#3B3E4F"), ("ControlActiveColor", "#2E303E"),
                ("TextPrimaryColor", "#F8F8F2"), ("TextSecondaryColor", "#E2E2DC"), ("TextMutedColor", "#8C96C0"),
                ("IconForegroundColor", "#F8F8F2"), ("PlaceholderTextColor", "#8C96C0"),
                ("AccentColor", "#BD93F9")),
            // catppuccin.com Mocha: base/mantle surfaces, mauve accent.
            [ApplicationTheme.Catppuccin] = Variant(
                ("WindowBgColor", "#1E1E2E"), ("CardBgColor", "#1E1E2E"), ("ToastSurfaceColor", "#181825"),
                ("ButtonMainColor", "#313244"), ("ButtonSecondColor", "#252536"), ("ButtonHoverColor", "#45475A"),
                ("BorderMainColor", "#45475A"), ("BorderSecondColor", "#313244"),
                ("ControlTrackColor", "#313244"), ("DisabledControlColor", "#45475A"), ("ControlTrackFillColor", "#585B70"),
                ("ControlSelectedColor", "#3A3B50"), ("ControlActiveColor", "#2A2B3C"),
                ("TextPrimaryColor", "#CDD6F4"), ("TextSecondaryColor", "#BAC2DE"), ("TextMutedColor", "#9399B2"),
                ("IconForegroundColor", "#CDD6F4"), ("PlaceholderTextColor", "#7F849C"),
                ("AccentColor", "#CBA6F7")),
            // Neon on near-black: yellow accent, cyan icons, magenta-violet surfaces.
            [ApplicationTheme.Cyberpunk] = Variant(
                ("WindowBgColor", "#0A0A12"), ("CardBgColor", "#0A0A12"), ("ToastSurfaceColor", "#0F0F1A"),
                ("ButtonMainColor", "#16141F"), ("ButtonSecondColor", "#100F18"), ("ButtonHoverColor", "#231F35"),
                ("BorderMainColor", "#3A2F5B"), ("BorderSecondColor", "#24203A"),
                ("ControlTrackColor", "#16141F"), ("DisabledControlColor", "#2A2640"), ("ControlTrackFillColor", "#FF2A6D"),
                ("ControlSelectedColor", "#1E1A2E"), ("ControlActiveColor", "#181624"),
                ("TextPrimaryColor", "#ECEAF4"), ("TextSecondaryColor", "#B8B3CC"), ("TextMutedColor", "#837D9F"),
                ("IconForegroundColor", "#05D9E8"), ("PlaceholderTextColor", "#837D9F"),
                ("AccentColor", "#FCEE0A")),
        };

    private static IReadOnlyDictionary<string, Color> Variant(params (string Key, string Hex)[] colors)
    {
        var map = new Dictionary<string, Color>(StringComparer.Ordinal);
        foreach (var (key, hex) in colors) map[key] = Parse(hex);
        return map;
    }

    /// <summary>The dark-family value for a palette key: the active variant's override, otherwise Dark.</summary>
    private static Color DarkColor(string key) => DarkColor(CurrentTheme, key);

    /// <summary>A dark-family theme's colour for a palette token, without applying the theme (tests, previews).</summary>
    internal static Color DarkColor(ApplicationTheme theme, string key)
    {
        if (DarkVariants.TryGetValue(theme, out var variant))
        {
            if (variant.TryGetValue(key, out var color)) return color;
            // Accent-driven tokens follow the variant's accent.
            if (key is "ControlSelectedBorderColor" or "ControlFocusedBorderColor" && variant.TryGetValue("AccentColor", out var accent))
                return accent;
            if (key == "AccentSubtleColor" && variant.TryGetValue("AccentColor", out var subtle))
                return Color.FromArgb(0x20, subtle.R, subtle.G, subtle.B);
        }
        return Palette[key].Dark;
    }

    /// <summary>
    /// A theme's own colours for previews (the theme dropdown's swatches), without applying it: window
    /// background, raised surface, primary text and accent. Glass previews its dark tint over a frosted gradient.
    /// </summary>
    internal static (Brush Background, Brush Surface, Brush Text, Brush Accent) Preview(ApplicationTheme theme)
    {
        theme = Normalize(theme);
        Color background, surface, text, accent = Palette["AccentColor"].Dark;
        if (theme == ApplicationTheme.Light)
        {
            background = Palette["WindowBgColor"].Light;
            surface = Palette["ButtonMainColor"].Light;
            text = Palette["TextPrimaryColor"].Light;
        }
        else
        {
            background = DarkColor(theme, "WindowBgColor");
            surface = DarkColor(theme, "ButtonMainColor");
            text = DarkColor(theme, "TextPrimaryColor");
            if (theme != ApplicationTheme.Glass) accent = DarkColor(theme, "AccentColor");
        }
        Brush backgroundBrush = theme == ApplicationTheme.Glass
            ? new LinearGradientBrush(Parse("#5A6478"), Parse("#1C2027"), 45)
            : new SolidColorBrush(background);
        backgroundBrush.Freeze();
        return (backgroundBrush, Frozen(surface), Frozen(text), Frozen(accent));

        static SolidColorBrush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }

    /// <summary>Accent of the current theme (Glass and Light use the Predator cyan).</summary>
    public static Color Accent => IsLightTheme || IsGlassTheme ? Palette["AccentColor"].Dark : DarkColor("AccentColor");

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
            ["AccentColor"] = (Parse("#00AEC7"), Parse("#00AEC7")),
            ["AccentSubtleColor"] = (Parse("#2000AEC7"), Parse("#2000AEC7")),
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
        Normalize(general.Theme ?? ApplicationTheme.Dark);

    public static void Apply(bool isLight, bool persist = true) =>
        Apply(isLight ? ApplicationTheme.Light : ApplicationTheme.Dark, persist);

    public static void Apply(ApplicationTheme theme, bool persist = true)
    {
        if (!Enum.IsDefined(theme)) throw new ArgumentOutOfRangeException(nameof(theme));
        theme = Normalize(theme);
        CurrentTheme = theme;
        bool isLight = IsLightTheme;
        bool glass = IsGlassTheme;
        TrayIconManager.ApplyMenuTheme(isLight);
        if (Application.Current is not null)
        {
            // Theme switches swap brushes at once; hover/press tweens would otherwise animate every control.
            Motion.SuspendBrushTransitionsForThemeChange();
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
            SetBrush("SurfaceOverlayLightBrush", isLight ? Parse("#14000000") : Parse("#14FFFFFF"));
            // Usage area under the dashboard temperature lines.
            SetBrush("GraphUsageBrush", isLight ? Parse("#22000000") : Parse("#30FFFFFF"));
            // Softer accent for hover/focus borders on inputs.
            SetBrush("AccentMutedBrush", Color.FromArgb(0x8C, Accent.R, Accent.G, Accent.B));
            // Selected tiles and options: a step lighter than the raised button (darker on Light), above hover.
            SetBrush("SelectedFillBrush", glass ? Parse("#30FFFFFF") : isLight
                ? MixColor(Palette["ButtonMainColor"].Light, Palette["TextPrimaryColor"].Light, 0.08)
                : MixColor(DarkColor("ButtonMainColor"), DarkColor("TextPrimaryColor"), 0.12));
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
                SetBrush("ControlSelectedBorderBrush", Accent);
                SetBrush("ControlFocusedBorderBrush", Accent);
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

    private static Color MixColor(Color from, Color to, double amount)
    {
        byte Mix(byte a, byte b) => (byte)Math.Round(a + (b - a) * amount);
        return Color.FromRgb(Mix(from.R, to.R), Mix(from.G, to.G), Mix(from.B, to.B));
    }
}
