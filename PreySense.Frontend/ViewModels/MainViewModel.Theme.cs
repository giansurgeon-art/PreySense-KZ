using CommunityToolkit.Mvvm.ComponentModel;
using PreySense.Frontend.Services;

namespace PreySense.Frontend.ViewModels;

public partial class MainViewModel
{
    /// <summary>Index into <see cref="ThemeManager.Choices"/> (the Settings dropdown order), not the enum value.</summary>
    [ObservableProperty]
    private int _selectedThemeIndex;

    partial void OnSelectedThemeIndexChanged(int value)
    {
        if (value < 0 || value >= ThemeManager.Choices.Count) return;
        var (theme, name) = ThemeManager.Choices[value];
        ThemeManager.Apply(theme);
        DiagnosticMessage = "Theme: " + LocalizationService.Translate(name);
    }
}
