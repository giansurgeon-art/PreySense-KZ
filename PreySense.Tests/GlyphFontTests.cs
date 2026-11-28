using System.Reflection;
using System.Windows.Media;
using PreySense.Frontend.Controls;

namespace PreySense.Tests;

[TestClass]
public class GlyphFontTests
{
    private static string Root()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "PreySense.slnx"))) root = Path.GetDirectoryName(root)!;
        return root;
    }

    [TestMethod]
    public void EveryGlyphExistsInTheEmbeddedSymbolFont()
    {
        // Adding a Glyphs constant without rebuilding Fonts/PreySenseSymbols.ttf (tools/MaterialSymbols)
        // would draw an empty box at runtime.
        var font = new GlyphTypeface(new Uri(Path.Combine(Root(), "PreySense.Frontend", "Fonts", "PreySenseSymbols.ttf")));
        var glyphs = typeof(Glyphs).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .ToDictionary(f => f.Name, f => (string)f.GetRawConstantValue()!);
        Assert.IsTrue(glyphs.Count > 20, $"Only {glyphs.Count} glyph constants found.");
        foreach (var (name, glyph) in glyphs)
        {
            Assert.AreEqual(1, glyph.Length, name);
            Assert.IsTrue(font.CharacterToGlyphMap.ContainsKey(glyph[0]), $"{name} (U+{(int)glyph[0]:X4}) is not in PreySenseSymbols.ttf.");
        }
    }

    [TestMethod]
    public void SymbolFontIsEmbeddedWithItsLicence()
    {
        string root = Root();
        string project = File.ReadAllText(Path.Combine(root, "PreySense.Frontend", "PreySense.Frontend.csproj"));
        StringAssert.Contains(project, @"<Resource Include=""Fonts\PreySenseSymbols.ttf"" />");
        StringAssert.Contains(File.ReadAllText(Path.Combine(root, "PreySense.Frontend", "Fonts", "LICENSE-MaterialSymbols.txt")), "Apache License");
    }
}
