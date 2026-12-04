using PreySense.Battery;

namespace PreySense.Tests;

[TestClass]
public class BatteryDetailsTests
{
    private static BatteryDetails Sample(int? design = 90000, int? full = 88242, int? remaining = 70224, int? rate = -12500,
        bool relative = false) =>
        new(design, full, remaining, 16446, rate, false, rate < 0, rate >= 0, relative, 30, "LION", "SMP", "AP21A7T",
            null, null, null);

    [TestMethod]
    public void HealthIsFullChargeOverDesignCapacity()
    {
        var details = Sample();
        Assert.AreEqual(98.05, details.HealthPercent!.Value, 0.01);
        Assert.AreEqual(1.95, details.WearPercent!.Value, 0.01);
        Assert.AreEqual(79.58, details.ChargePercent!.Value, 0.01);
        Assert.AreEqual(-12.5, details.PowerWatts!.Value, 0.001);
    }

    [TestMethod]
    public void MissingOrRelativeValuesAreNotInvented()
    {
        Assert.IsNull(Sample(design: null).HealthPercent);
        Assert.AreEqual(100, Sample(design: 80000).HealthPercent);
        Assert.IsNull(Sample(rate: null).PowerWatts);
        Assert.IsNull(Sample(relative: true).PowerWatts);
    }

    [TestMethod]
    [DataRow(0x4E4F494Cu, "LION")]
    [DataRow(0x0050694Cu, "LiP")]
    [DataRow(0u, null)]
    [DataRow(0x0102034Cu, null)]
    public void ChemistryIsTheFourCharacterCode(uint code, string? expected) =>
        Assert.AreEqual(expected, BatteryDetailsReader.ChemistryText(code));

    [TestMethod]
    public void WindowTextsShowHealthStateAndOnlyKnownRows()
    {
        var plugged = PreySense.Frontend.Views.BatteryWindow.Format(new BatteryDetails(90013, 88242, 70224, 16445, 0,
            false, false, true, false, 30, "LION", "SIMPLO", "AP21A7T", null, null, null), chargeLimitEnabled: true);
        Assert.AreEqual("98%", plugged.Health);
        StringAssert.Contains(plugged.HealthDetail, "88.2");
        StringAssert.Contains(plugged.HealthDetail, "90.0");
        Assert.AreEqual("80% · 70.2 Wh", plugged.Charge);
        Assert.AreEqual("16.45 V", plugged.Voltage);
        Assert.IsNull(plugged.TimeRemaining, "Time remaining only applies on battery.");
        Assert.IsNull(plugged.Temperature, "The PHN16-73 battery reports no temperature.");
        Assert.AreEqual("AP21A7T · SIMPLO · Li-ion", plugged.Model);

        var draining = PreySense.Frontend.Views.BatteryWindow.Format(new BatteryDetails(90013, 88242, 60000, 15900, -21300,
            false, true, false, false, 30, "LION", null, null, null, 31.5, TimeSpan.FromMinutes(165)), chargeLimitEnabled: false);
        Assert.AreEqual("2 h 45 min", draining.TimeRemaining);
        Assert.AreEqual("32 °C", draining.Temperature);
        StringAssert.Contains(draining.Power, "21.3");
        StringAssert.EndsWith(draining.Limit, "100%");

        var none = PreySense.Frontend.Views.BatteryWindow.Format(null, true);
        Assert.AreEqual("—", none.Health);
    }

    // Reads this machine's battery: PREYSENSE_LIVE_BATTERY=1 dotnet test --filter LiveBattery
    [TestMethod]
    public void LiveBattery()
    {
        if (Environment.GetEnvironmentVariable("PREYSENSE_LIVE_BATTERY") != "1") return;
        var details = BatteryDetailsReader.Read();
        Console.WriteLine(details?.ToString() ?? "no battery");
        Console.WriteLine($"health {details?.HealthPercent:0.0}% charge {details?.ChargePercent:0.0}% power {details?.PowerWatts} W");
        Assert.IsNotNull(details);
    }
}
