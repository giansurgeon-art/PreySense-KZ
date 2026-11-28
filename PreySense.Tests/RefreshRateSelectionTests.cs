using System.Collections.ObjectModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using PreySense.Core.Services;
using PreySense.Frontend.ViewModels;
using PreySense.Helpers;

namespace PreySense.Tests;

[TestClass]
[DoNotParallelize]
public class RefreshRateSelectionTests
{
    private static MainViewModel Create(DisplayHardware hardware, bool panelActive = true)
    {
        var vm = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        void Set(string field, object? value) => typeof(MainViewModel).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(vm, value);
        Set("_hw", hardware);
        Set("_currentRefreshRate", 240);
        Set("_isRefreshRateControlAvailable", panelActive);
        Set("<AvailableRefreshRates>k__BackingField", new ObservableCollection<string> { "240 Hz", "120 Hz", "60 Hz" });
        return vm;
    }

    [TestMethod]
    public void SelectionChangesAloneNeverSwitchTheDisplay()
    {
        // A closed ComboBox moves its selection on arrow keys; that must not retime the panel.
        var hardware = new DisplayHardware();
        var vm = Create(hardware);
        vm.SelectedRefreshRateOption = "120 Hz";
        vm.SelectedRefreshRateOption = "60 Hz";
        Assert.IsEmpty(hardware.Requests);
        Assert.AreEqual(240, hardware.Rate);
    }

    [TestMethod]
    public async Task KeptPickStaysApplied()
    {
        var hardware = new DisplayHardware();
        var vm = Create(hardware);
        (int New, int Previous)? asked = null;
        vm.ConfirmRefreshRateChange = (n, p) => { asked = (n, p); return Task.FromResult(true); };

        await vm.CommitPickedRefreshRateAsync("120 Hz");

        Assert.AreEqual((120, 240), asked);
        CollectionAssert.AreEqual(new[] { 120 }, hardware.Requests);
        Assert.AreEqual(120, vm.CurrentRefreshRate);
    }

    [TestMethod]
    public async Task DeclinedOrExpiredPickRevertsToThePreviousRate()
    {
        var hardware = new DisplayHardware();
        var vm = Create(hardware);
        vm.ConfirmRefreshRateChange = (_, _) => Task.FromResult(false);

        await vm.CommitPickedRefreshRateAsync("120 Hz");

        CollectionAssert.AreEqual(new[] { 120, 240 }, hardware.Requests);
        Assert.AreEqual(240, vm.CurrentRefreshRate);
        Assert.AreEqual("240 Hz", vm.SelectedRefreshRateOption);
        Assert.Contains("240", vm.DiagnosticMessage);
    }

    [TestMethod]
    public async Task FailingConfirmationRevertsInsteadOfKeepingAnUnconfirmedMode()
    {
        var hardware = new DisplayHardware();
        var vm = Create(hardware);
        vm.ConfirmRefreshRateChange = (_, _) => throw new InvalidOperationException("no UI");

        await vm.CommitPickedRefreshRateAsync("60 Hz");

        Assert.AreEqual(240, hardware.Rate);
    }

    [TestMethod]
    public async Task RejectedPickDoesNotAskOrRevert()
    {
        var hardware = new DisplayHardware { Accept = false };
        var vm = Create(hardware);
        bool asked = false;
        vm.ConfirmRefreshRateChange = (_, _) => { asked = true; return Task.FromResult(true); };

        await vm.CommitPickedRefreshRateAsync("120 Hz");

        Assert.IsFalse(asked);
        CollectionAssert.AreEqual(new[] { 120 }, hardware.Requests);
    }

    [TestMethod]
    [DataRow("240 Hz")]
    [DataRow(null)]
    [DataRow("—")]
    public async Task SameOrInvalidPickIsANoOp(string? option)
    {
        var hardware = new DisplayHardware();
        var vm = Create(hardware);
        vm.SelectedRefreshRateOption = "60 Hz";

        await vm.CommitPickedRefreshRateAsync(option);

        Assert.IsEmpty(hardware.Requests);
        Assert.AreEqual("240 Hz", vm.SelectedRefreshRateOption, "Selection shows the live rate again.");
    }

    [TestMethod]
    public async Task NothingIsAppliedWhileTheBuiltInPanelIsOff()
    {
        var hardware = new DisplayHardware();
        var vm = Create(hardware, panelActive: false);

        await vm.CommitPickedRefreshRateAsync("120 Hz");
        typeof(MainViewModel).GetField("_isAutoRefreshRateEnabled", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(vm, true);
        vm.ApplyAutoRefreshForPower(onExternalPower: false);
        await Task.Delay(50);

        Assert.IsEmpty(hardware.Requests);
    }

    [TestMethod]
    public void NoBuiltInPanelDisablesTheControlWithAReason()
    {
        var vm = Create(new DisplayHardware());
        typeof(MainViewModel).GetMethod("ApplyRefreshRateOptions", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(vm, [new List<int>(), 0]);
        Assert.IsFalse(vm.IsRefreshRateControlAvailable);
        Assert.IsNotNull(vm.RefreshRateUnavailableText);
        Assert.IsNull(vm.SelectedRefreshRateOption);

        typeof(MainViewModel).GetMethod("ApplyRefreshRateOptions", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(vm, [new List<int> { 60, 240 }, 240]);
        Assert.IsTrue(vm.IsRefreshRateControlAvailable);
        Assert.IsNull(vm.RefreshRateUnavailableText);
    }

    [TestMethod]
    [DataRow(0x80000000u, true)]  // DISPLAYCONFIG_OUTPUT_TECHNOLOGY_INTERNAL
    [DataRow(11u, true)]          // DisplayPort embedded (eDP)
    [DataRow(6u, true)]           // LVDS
    [DataRow(13u, true)]          // UDI embedded
    [DataRow(5u, false)]          // HDMI
    [DataRow(10u, false)]         // DisplayPort external
    public void OnlyBuiltInOutputsAreRefreshRateTargets(uint technology, bool builtIn)
    {
        Assert.AreEqual(builtIn, DisplayManager.IsBuiltInOutputTechnology(technology));
    }

    [TestMethod]
    public void MainWindowBlocksArrowKeyNavigationAndClosedDropdownSelection()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "PreySense.slnx"))) root = Path.GetDirectoryName(root)!;
        string xaml = File.ReadAllText(Path.Combine(root, "PreySense.Frontend", "MainWindow.xaml"));
        Assert.Contains("KeyboardNavigation.DirectionalNavigation=\"None\"", xaml);
        Assert.Contains("IsTextSearchEnabled=\"False\"", xaml);
        Assert.Contains("PreviewKeyDown=\"RefreshRateComboBox_PreviewKeyDown\"", xaml);
        Assert.Contains("DropDownClosed=\"RefreshRateComboBox_DropDownClosed\"", xaml);
    }

    private sealed class DisplayHardware : MockHardwareService, IHardwareService
    {
        public bool Accept = true;
        public int Rate = 240;
        public List<int> Requests = new();
        public new int GetDisplayRefreshRate() => Rate;
        public new bool SetDisplayRefreshRate(int hz)
        {
            Requests.Add(hz);
            if (Accept) Rate = hz;
            return Accept;
        }
    }
}
