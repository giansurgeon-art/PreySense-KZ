using System.Reflection;
using System.Runtime.CompilerServices;
using PreySense.Frontend.ViewModels;

namespace PreySense.Tests;

[TestClass]
public class PerformanceModeTileTests
{
    private static MainViewModel Vm(bool ac, byte mode)
    {
        var vm = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(MainViewModel).GetField("_isAcConnected", flags)!.SetValue(vm, ac);
        typeof(MainViewModel).GetField("_activePowerMode", flags)!.SetValue(vm, mode);
        return vm;
    }

    [TestMethod]
    [DataRow(true, (byte)1, false, true, 4)]   // AC, Balanced: no Eco
    [DataRow(false, (byte)1, true, false, 4)]  // Battery, Balanced: no Turbo
    [DataRow(true, (byte)6, true, true, 5)]    // Plugged in while in Eco: Eco stays until another mode is chosen
    [DataRow(false, (byte)5, true, true, 5)]   // Unplugged while in Turbo: Turbo stays likewise
    public void DashboardShowsFourModeTilesPerPowerSource(bool ac, byte mode, bool eco, bool turbo, int columns)
    {
        var vm = Vm(ac, mode);
        Assert.AreEqual(eco, vm.ShowEcoModeTile);
        Assert.AreEqual(turbo, vm.ShowTurboModeTile);
        Assert.AreEqual(columns, vm.PerformanceModeTileColumns);
    }
}
