using System.Text.Json;
using System.Windows.Media;
using PreySense.Core.Configuration;
using PreySense.Frontend.Services;

namespace PreySense.Tests;

[TestClass]
public class ThemeConfigurationTests
{
    private static readonly ApplicationTheme[] DarkPalettes =
    [
        ApplicationTheme.Dark, ApplicationTheme.Amoled, ApplicationTheme.Nord, ApplicationTheme.TokyoNight,
        ApplicationTheme.Dracula, ApplicationTheme.Catppuccin, ApplicationTheme.Cyberpunk
    ];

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
    [DataRow(ApplicationTheme.Amoled, "Amoled")]
    [DataRow(ApplicationTheme.Nord, "Nord")]
    [DataRow(ApplicationTheme.TokyoNight, "TokyoNight")]
    [DataRow(ApplicationTheme.Cyberpunk, "Cyberpunk")]
    [DataRow(ApplicationTheme.Dracula, "Dracula")]
    [DataRow(ApplicationTheme.Catppuccin, "Catppuccin")]
    public void NewThemesRoundTripByName(ApplicationTheme theme, string name)
    {
        var json = JsonSerializer.Serialize(new GeneralConfig { Theme = theme });
        StringAssert.Contains(json, $"\"Theme\":\"{name}\"");
        Assert.AreEqual(theme, ThemeManager.ResolveTheme(JsonSerializer.Deserialize<GeneralConfig>(json)!));
    }

    [TestMethod]
    public void RemovedGraphiteThemeStillLoadsAsDark()
    {
        // Settings saved while Graphite existed must keep loading.
        var config = JsonSerializer.Deserialize<GeneralConfig>("{\"Theme\":\"Graphite\"}")!;
        Assert.AreEqual(ApplicationTheme.Dark, ThemeManager.ResolveTheme(config));
        Assert.AreEqual(0, ThemeManager.ChoiceIndex(ApplicationTheme.Graphite));
        Assert.IsFalse(ThemeManager.Choices.Any(c => c.Theme == ApplicationTheme.Graphite));
    }

    [TestMethod]
    public void EveryThemeIsOfferedOnceAndRoundTripsThroughItsDropdownIndex()
    {
        var offered = ThemeManager.Choices.Select(c => c.Theme).ToList();
        CollectionAssert.AllItemsAreUnique(offered);
        foreach (var theme in Enum.GetValues<ApplicationTheme>().Where(t => t != ApplicationTheme.Graphite))
        {
            Assert.Contains(theme, offered, $"{theme} is missing from Settings.");
            Assert.AreEqual(theme, ThemeManager.Choices[ThemeManager.ChoiceIndex(theme)].Theme);
        }
    }

    [TestMethod]
    public void SettingsDropdownMatchesThemeChoicesInOrder()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "PreySense.slnx"))) root = Path.GetDirectoryName(root)!;
        var xaml = System.Xml.Linq.XDocument.Load(Path.Combine(root, "PreySense.Frontend", "Views", "SettingsWindow.xaml"));
        var selector = xaml.Descendants().Single(e => (string?)e.Attribute(System.Xml.Linq.XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml")) == "ThemeSelector");
        var items = selector.Elements().Where(e => e.Name.LocalName == "ComboBoxItem").Select(e => (string?)e.Attribute("Content")).ToArray();
        CollectionAssert.AreEqual(ThemeManager.Choices.Select(c => c.Name).ToArray(), items);
    }

    private static double Luminance(Color c)
    {
        static double Channel(byte v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    private static double Contrast(Color a, Color b)
    {
        double l1 = Luminance(a), l2 = Luminance(b);
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    [TestMethod]
    public void DarkPalettesKeepTextReadable()
    {
        // WCAG: body text 4.5:1 on the window and on tiles; muted text and the accent outline 3:1.
        foreach (var theme in DarkPalettes)
        {
            Color C(string key) => ThemeManager.DarkColor(theme, key);
            foreach (string surface in new[] { "WindowBgColor", "ButtonMainColor", "ButtonHoverColor" })
            {
                Assert.IsTrue(Contrast(C("TextPrimaryColor"), C(surface)) >= 4.5, $"{theme}: primary text on {surface}");
                Assert.IsTrue(Contrast(C("TextSecondaryColor"), C(surface)) >= 4.5, $"{theme}: secondary text on {surface}");
                Assert.IsTrue(Contrast(C("IconForegroundColor"), C(surface)) >= 3, $"{theme}: icons on {surface}");
            }
            Assert.IsTrue(Contrast(C("TextMutedColor"), C("ButtonMainColor")) >= 3, $"{theme}: muted text on tiles");
            Assert.IsTrue(Contrast(C("AccentColor"), C("ButtonMainColor")) >= 3, $"{theme}: accent outline on tiles");
            // TextOnAccent is drawn on active switches (ControlActive), not on the accent itself.
            Assert.IsTrue(Contrast(C("TextOnAccentColor"), C("ControlActiveColor")) >= 4.5, $"{theme}: active switch label");
            Assert.AreEqual(C("AccentColor"), C("ControlSelectedBorderColor"), $"{theme}: selection follows the accent");
        }
    }
}
