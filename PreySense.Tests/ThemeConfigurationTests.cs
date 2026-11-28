using System.Text.Json;
using PreySense.Core.Configuration;
using PreySense.Frontend.Services;

namespace PreySense.Tests;

[TestClass]
public class ThemeConfigurationTests
{
    [TestMethod]
    public void Glass_RoundTripsByName()
    {
        var json = JsonSerializer.Serialize(new GeneralConfig { Theme = ApplicationTheme.Glass });
        StringAssert.Contains(json, "\"Theme\":\"Glass\"");
        Assert.AreEqual(ApplicationTheme.Glass, ThemeManager.ResolveTheme(JsonSerializer.Deserialize<GeneralConfig>(json)!));
    }

    [TestMethod]
    public void ResolveTheme_DefaultsToDarkWhenThemeIsNull()
    {
        Assert.AreEqual(ApplicationTheme.Dark, ThemeManager.ResolveTheme(new()));
        Assert.AreEqual(ApplicationTheme.Light, ThemeManager.ResolveTheme(new() { Theme = ApplicationTheme.Light }));
        Assert.AreEqual(ApplicationTheme.Glass, ThemeManager.ResolveTheme(new() { Theme = ApplicationTheme.Glass }));
    }

    [TestMethod]
    public void Graphite_RoundTripsByNameAndKeepsExistingThemeNumbers()
    {
        var json = JsonSerializer.Serialize(new GeneralConfig { Theme = ApplicationTheme.Graphite });
        StringAssert.Contains(json, "\"Theme\":\"Graphite\"");
        Assert.AreEqual(ApplicationTheme.Graphite, ThemeManager.ResolveTheme(JsonSerializer.Deserialize<GeneralConfig>(json)!));
        // The Settings dropdown index is the enum value: appending Graphite must not renumber the others.
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 },
            new[] { ApplicationTheme.Dark, ApplicationTheme.Light, ApplicationTheme.Glass, ApplicationTheme.Graphite }.Select(t => (int)t).ToArray());
    }

    [TestMethod]
    public void SettingsOffersEveryThemeInEnumOrder()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "PreySense.slnx"))) root = Path.GetDirectoryName(root)!;
        string xaml = File.ReadAllText(Path.Combine(root, "PreySense.Frontend", "Views", "SettingsWindow.xaml"));
        int dark = xaml.IndexOf("<ComboBoxItem Content=\"Dark\"/>", StringComparison.Ordinal);
        int light = xaml.IndexOf("<ComboBoxItem Content=\"Light\"/>", StringComparison.Ordinal);
        int glass = xaml.IndexOf("<ComboBoxItem Content=\"Glass\"/>", StringComparison.Ordinal);
        int graphite = xaml.IndexOf("<ComboBoxItem Content=\"Graphite\"/>", StringComparison.Ordinal);
        Assert.IsTrue(dark >= 0 && dark < light && light < glass && glass < graphite);
    }
}
