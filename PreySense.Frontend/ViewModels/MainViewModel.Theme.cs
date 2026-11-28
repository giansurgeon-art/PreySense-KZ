using CommunityToolkit.Mvvm.ComponentModel;
using PreySense.Frontend.Services;

namespace PreySense.Frontend.ViewModels;

public partial class MainViewModel
{
    [ObservableProperty]
    private int _selectedThemeIndex;

    partial void OnSelectedThemeIndexChanged(int value)
    {
        if (!System.Enum.IsDefined((PreySense.Core.Configuration.ApplicationTheme)value)) return;
        var theme = (PreySense.Core.Configuration.ApplicationTheme)value;
        ThemeManager.Apply(theme);
        DiagnosticMessage = "Theme: " + LocalizationService.Translate(theme.ToString());
    }
}
