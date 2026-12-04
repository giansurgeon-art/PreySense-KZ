using System.Text.Json;
using PreySense.Core.Configuration;
using PreySense.Core.Hardware;
using PreySense.Mode;

namespace PreySense.Tests;

[TestClass]
public class WindowsPowerModeTests
{
    [TestMethod]
    [DataRow((byte)0x06, WindowsPowerMode.Efficiency)]
    [DataRow((byte)0x00, WindowsPowerMode.Efficiency)]
    [DataRow((byte)0x01, WindowsPowerMode.Balanced)]
    [DataRow((byte)0x04, WindowsPowerMode.Performance)]
    [DataRow((byte)0x05, WindowsPowerMode.Performance)]
    public void UnsetModesKeepTheDefaultMapping(byte mode, WindowsPowerMode expected) =>
        Assert.AreEqual(expected, WindowsPowerPolicy.Resolve(new TuningConfig(), mode));

    [TestMethod]
    public void ASavedChoiceOverridesTheDefaultForThatModeOnly()
    {
        var tuning = new TuningConfig();
        tuning.Turbo.WindowsPowerMode = WindowsPowerMode.Balanced;
        tuning.Eco.WindowsPowerMode = WindowsPowerMode.Unchanged;
        Assert.AreEqual(WindowsPowerMode.Balanced, WindowsPowerPolicy.Resolve(tuning, 0x05));
        Assert.AreEqual(WindowsPowerMode.Unchanged, WindowsPowerPolicy.Resolve(tuning, 0x06));
        Assert.AreEqual(WindowsPowerMode.Performance, WindowsPowerPolicy.Resolve(tuning, 0x04));
    }

    [TestMethod]
    public void UnknownModesLeaveWindowsAlone() =>
        Assert.AreEqual(WindowsPowerMode.Unchanged, WindowsPowerPolicy.Resolve(new TuningConfig(), 0xFF));

    [TestMethod]
    public void GuidsMatchWindowsPowerModes()
    {
        Assert.AreEqual(new Guid("961cc777-2547-4f9d-8174-7d86181b8a7a"), WindowsPowerModeService.GuidFor(WindowsPowerMode.Efficiency));
        Assert.AreEqual(Guid.Empty, WindowsPowerModeService.GuidFor(WindowsPowerMode.Balanced));
        Assert.AreEqual(new Guid("ded574b5-45a0-4f42-8737-46345c09c238"), WindowsPowerModeService.GuidFor(WindowsPowerMode.Performance));
        Assert.IsNull(WindowsPowerModeService.GuidFor(WindowsPowerMode.Unchanged));
        foreach (var mode in new[] { WindowsPowerMode.Efficiency, WindowsPowerMode.Balanced, WindowsPowerMode.Performance })
            Assert.AreEqual(mode, WindowsPowerModeService.FromGuid(WindowsPowerModeService.GuidFor(mode)!.Value));
    }

    [TestMethod]
    public void ChoiceIsSavedAsTextAndMissingMeansDefault()
    {
        var profile = new ModeTuningConfig { WindowsPowerMode = WindowsPowerMode.Efficiency };
        string json = JsonSerializer.Serialize(profile);
        StringAssert.Contains(json, "\"WindowsPowerMode\":\"Efficiency\"");
        Assert.IsNull(JsonSerializer.Deserialize<ModeTuningConfig>("{}")!.WindowsPowerMode);
        Assert.AreEqual(WindowsPowerMode.Efficiency, profile.Clone().WindowsPowerMode);
    }
}
