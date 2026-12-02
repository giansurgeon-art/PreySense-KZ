using System.Linq;
using System.Windows;
using System.Windows.Media;
using PreySense.Frontend.Services;

namespace PreySense.Frontend.Controls;

/// <summary>One theme dropdown entry: its name and the colours its swatch shows (see ThemeChoiceTemplate).</summary>
internal sealed record ThemeChoice(string Name, Brush Background, Brush Surface, Brush Text, Brush Accent)
{
    public override string ToString() => Name;
}

internal static class ThemeChoices
{
    /// <summary>Fills a dropdown with every theme in <see cref="ThemeManager.Choices"/> order, each with its swatch.</summary>
    public static void Configure(SettingDropdownRow row)
    {
        int selected = row.SelectedIndex;
        row.ComboBox.ItemTemplate = (DataTemplate)row.FindResource("ThemeChoiceTemplate");
        System.Windows.Controls.TextSearch.SetTextPath(row.ComboBox, nameof(ThemeChoice.Name));
        row.ItemsSource = ThemeManager.Choices.Select(choice =>
        {
            var (background, surface, text, accent) = ThemeManager.Preview(choice.Theme);
            return new ThemeChoice(choice.Name, background, surface, text, accent);
        }).ToArray();
        row.SetCurrentValue(SettingDropdownRow.SelectedIndexProperty, selected);
    }
}
