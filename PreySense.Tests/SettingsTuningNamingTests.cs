using System.Globalization;
using PreySense.Frontend.Services;

namespace PreySense.Tests;

/// <summary>
/// The title-bar cog (app Settings) and the footer Tuning button (CPU/GPU power tuning) must read as
/// different things in every language. Spanish once had "Ajustes" / "Ajuste" and "Ajustes de ajuste".
/// </summary>
[TestClass]
public class SettingsTuningNamingTests
{
    private static IEnumerable<object[]> Languages() =>
        UiText.Languages.Where(l => l != "en-US").Select(l => new object[] { l });

    private static string Stem(string word)
    {
        string w = word.ToLower(CultureInfo.InvariantCulture).Normalize(System.Text.NormalizationForm.FormD);
        w = new string(w.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        // Crude stem: compare the first five letters so plural/inflected forms collide (ajuste/ajustes, ayar/ayarlar).
        return w.Length > 5 ? w[..5] : w;
    }

    [TestMethod]
    [DynamicData(nameof(Languages), DynamicDataSourceType.Method)]
    public void SettingsAndTuningAreDistinctWords(string language)
    {
        var table = UiText.For(language)!;
        string settings = table["Settings"], tuning = table["Tuning"];
        var settingsStems = settings.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Stem).ToHashSet();
        var tuningStems = tuning.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Stem).ToHashSet();
        Assert.IsFalse(settingsStems.Overlaps(tuningStems), $"{language}: \"{settings}\" vs \"{tuning}\" look like the same word.");
    }

    [TestMethod]
    [DynamicData(nameof(Languages), DynamicDataSourceType.Method)]
    public void SettingsTitlesNeverRepeatAWord(string language)
    {
        var table = UiText.For(language)!;
        foreach (string key in new[] { "Tuning Settings", "Fan Settings", "Game Settings", "Lighting Settings", "App settings" })
        {
            Assert.IsTrue(table.TryGetValue(key, out string? text), $"{language}: missing \"{key}\".");
            var stems = text!.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 3).Select(Stem).ToList();
            Assert.AreEqual(stems.Count, stems.Distinct().Count(), $"{language}: \"{text}\" repeats a word.");
        }
    }
}
