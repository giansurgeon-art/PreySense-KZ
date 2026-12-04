using PreySense.Core.Hardware;
using PreySense.Mode;

namespace PreySense.Tests;

[TestClass]
public class Phn16_73EcTelemetryTests
{
    [TestMethod]
    [DataRow(" predator phn16-73 ", "macan_arx", true)]
    [DataRow("Predator PHN16-73", null, false)]
    [DataRow("Predator PHN16-73", "OtherBoard", false)]
    [DataRow("Predator PHN16-74", "Macan_ARX", false)]
    [DataRow(null, "Macan_ARX", false)]
    public void EcLayoutRequiresBothVerifiedIdentifiers(string? product, string? board, bool expected) =>
        Assert.AreEqual(expected, FanRpmCalibration.HasPhn16_73EcLayout(product, board));

    [TestMethod]
    public void DecodesThermalRegistersAndReadsOnlyTheRequestedFan()
    {
        var memory = new Memory();
        memory.Set(0x58, 61);
        memory.Set(0x59, 54);
        memory.Set(0x5C, 0x18);
        memory.Set(0x5D, 0xB3);
        memory.Set(0x6A, 0);
        memory.Set(0x6B, 0);
        var source = new Phn16_73EcTelemetry(memory);

        Assert.AreEqual(61, source.ReadCpuTemperature());
        Assert.AreEqual(54, source.ReadGpuTemperature());
        Assert.AreEqual(((int?)6323, (int?)null), source.ReadFanRpms(cpu: true, gpu: false));
        CollectionAssert.AreEqual(new ulong[] { 0x58, 0x59, 0x5C, 0x5D, 0x5C }, memory.Reads);
        Assert.AreEqual(((int?)null, (int?)0), source.ReadFanRpms(cpu: false, gpu: true));
    }

    [TestMethod]
    public void UnavailableOrInvalidRegistersReturnNullForFallback()
    {
        var memory = new Memory();
        memory.Set(0x59, 0xFF);
        memory.Set(0x5C, 0xFF);
        memory.Set(0x5D, 0xFF);
        var source = new Phn16_73EcTelemetry(memory);

        Assert.IsNull(source.ReadCpuTemperature());
        Assert.IsNull(source.ReadGpuTemperature());
        Assert.AreEqual(((int?)null, (int?)null), source.ReadFanRpms(cpu: true, gpu: true));
    }

    [TestMethod]
    [DataRow(0x00, 0)]
    [DataRow(0x30, 1)]
    [DataRow(0xF0, 1)]
    [DataRow(0x10, null)]
    [DataRow(0x20, null)]
    [DataRow(0xFF, null)]
    public void BatteryHealthReadRequiresAgreementBetweenUserAndActiveMode(int register, int? expected)
    {
        var memory = new Memory();
        memory.Set(0x58, 62);
        memory.Set(0x74, (byte)register);

        Assert.AreEqual(expected, new Phn16_73EcTelemetry(memory).ReadBatteryHealthMode());
        CollectionAssert.AreEqual(new ulong[] { 0x58, 0x74 }, memory.Reads);
    }

    [TestMethod]
    public void BatteryHealthReadRejectsADeadWindowOrMissingState()
    {
        var memory = new Memory();
        var source = new Phn16_73EcTelemetry(memory);
        memory.Set(0x58, 0);
        memory.Set(0x74, 0);
        Assert.IsNull(source.ReadBatteryHealthMode());

        var missingRegister = new Memory();
        missingRegister.Set(0x58, 62);
        Assert.IsNull(new Phn16_73EcTelemetry(missingRegister).ReadBatteryHealthMode());
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(20, 20)]
    [DataRow(37, 37)]
    [DataRow(120, 120)]
    [DataRow(121, null)]
    [DataRow(0xFF, null)]
    public void KeyboardBacklightTimeoutReadsOnlySupportedSeconds(int register, int? expected)
    {
        var memory = new Memory();
        memory.Set(0x58, 62);
        memory.Set(0xF2, (byte)register);

        Assert.AreEqual(expected, new Phn16_73EcTelemetry(memory).ReadKeyboardBacklightTimeout());
        CollectionAssert.AreEqual(new ulong[] { 0x58, 0xF2 }, memory.Reads);
    }

    [TestMethod]
    public void KeyboardBacklightTimeoutRejectsADeadWindowOrMissingSetting()
    {
        var deadWindow = new Memory();
        deadWindow.Set(0x58, 0);
        deadWindow.Set(0xF2, 0);
        Assert.IsNull(new Phn16_73EcTelemetry(deadWindow).ReadKeyboardBacklightTimeout());

        var missingSetting = new Memory();
        missingSetting.Set(0x58, 62);
        Assert.IsNull(new Phn16_73EcTelemetry(missingSetting).ReadKeyboardBacklightTimeout());
    }

    [TestMethod]
    [DataRow(0, 5)]
    [DataRow(1, 4)]
    [DataRow(2, 1)]
    [DataRow(3, 0)]
    [DataRow(4, 6)]
    public void OperatingModeMustAgreeWithTheFirmwareMirror(int fanm, int mode)
    {
        var memory = new Memory();
        memory.Set(0x58, 62);
        memory.Set(0x54, (byte)fanm);
        memory.Set(0x5F4, (byte)mode, (byte)((mode + 1) % 7));
        var source = new Phn16_73EcTelemetry(memory);

        Assert.AreEqual((byte)mode, source.ReadOperatingMode());
        Assert.IsNull(source.ReadOperatingMode());
    }

    [TestMethod]
    [DataRow(0x41, 10, 0)]
    [DataRow(0x71, 30, 0)]
    [DataRow(0xC1, 10, 10)]
    [DataRow(0xF1, 20, 20)]
    [DataRow(0xF1, 30, 30)]
    [DataRow(0xFF, 20, null)]
    [DataRow(0xC1, 40, null)]
    public void UsbCutoffUsesTheEnableBitIndependentlyOfFanState(int flags, int cutoff, int? expected)
    {
        var memory = new Memory();
        memory.Set(0x58, 62);
        memory.Set(0x64, (byte)flags);
        memory.Set(0xD2, (byte)cutoff);

        Assert.AreEqual(expected, new Phn16_73EcTelemetry(memory).ReadUsbChargingLevel());
    }

    [TestMethod]
    [DataRow(0x05, 0, 0)]
    [DataRow(0x0A, 1, 1)]
    [DataRow(0x0B, 2, 1)]
    [DataRow(0x0D, 0, 2)]
    [DataRow(0x0F, 2, 2)]
    public void FanModeIsDecodedSeparatelyAndStaleCustomDutyIsRejected(int flags, int cpuMode, int gpuMode)
    {
        var memory = new Memory();
        memory.Set(0x58, 62);
        memory.Set(0x5F0, (byte)flags);
        memory.Set(0x5F1, 31);
        memory.Set(0x49, 31);
        memory.Set(0x5F2, 47);
        memory.Set(0x4A, 43);
        var result = new Phn16_73EcTelemetry(memory).ReadFanSettings();

        Assert.IsNotNull(result);
        Assert.AreEqual(cpuMode, result.Value.CpuMode);
        Assert.AreEqual(gpuMode, result.Value.GpuMode);
        Assert.AreEqual(cpuMode == 2 ? (int?)31 : null, result.Value.CpuDuty);
        Assert.IsNull(result.Value.GpuDuty);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void StartupFanSpeedsAreStagedInAutoAndVerifiedAfterActivation(bool applyBoth)
    {
        var memory = new Memory();
        memory.Set(0x58, 62);
        memory.Set(0x5F0, 5);
        memory.Set(0x5F1, 41);
        memory.Set(0x5F2, 25);
        var source = new Phn16_73EcTelemetry(memory);

        bool applied = source.TryApplyStartupFanSpeeds(32, 78, () =>
        {
            CollectionAssert.AreEqual(new (ulong, byte)[] { (0x5F1, 32), (0x5F2, 78) }, memory.Writes);
            memory.Set(0x5F0, 15);
            memory.Set(0x49, 32);
            memory.Set(0x4A, applyBoth ? (byte)78 : (byte)25);
            return true;
        });

        Assert.AreEqual(applyBoth, applied);
        Assert.HasCount(2, memory.Writes);
    }

    [TestMethod]
    public void StartupRestoresInactiveCpuRequestWhenStagingGpuFails()
    {
        var memory = new Memory { UnwritableOffset = 0x5F2 };
        memory.Set(0x58, 62);
        memory.Set(0x5F0, 5);
        memory.Set(0x5F1, 41);
        memory.Set(0x5F2, 25);
        var source = new Phn16_73EcTelemetry(memory);

        Assert.IsFalse(source.TryApplyStartupFanSpeeds(32, 78, () => throw new AssertFailedException("Fan mode was changed.")));
        CollectionAssert.AreEqual(new (ulong, byte)[] { (0x5F1, 32), (0x5F1, 41) }, memory.Writes);
    }

    [TestMethod]
    [DataRow(0x0A)]
    [DataRow(0x0D)]
    [DataRow(0x0F)]
    public void StartupStagesNothingUnlessBothFansAreInAuto(int mode)
    {
        var memory = new Memory();
        memory.Set(0x58, 62);
        memory.Set(0x5F0, (byte)mode);
        var source = new Phn16_73EcTelemetry(memory);

        Assert.IsFalse(source.TryApplyStartupFanSpeeds(32, 78, () => throw new AssertFailedException("Fan mode was changed.")));
        Assert.IsEmpty(memory.Writes);
    }

    [TestMethod]
    public void CustomFanSpeedsAreWrittenToTheCacheThenTheAppliedRequests()
    {
        var memory = new Memory();
        memory.Set(0x58, 62);
        memory.Set(0x5F0, 0x0F);
        memory.Set(0x64, 0x71);
        var source = new Phn16_73EcTelemetry(memory);

        Assert.IsTrue(source.TrySetCustomFanSpeeds(44, 22));
        CollectionAssert.AreEqual(new (ulong, byte)[] { (0x5F1, 44), (0x5F2, 22), (0x49, 44), (0x4A, 22) }, memory.Writes);
    }

    [TestMethod]
    [DataRow(0x05, 0x41)]   // both Auto
    [DataRow(0x0A, 0x71)]   // both Max
    [DataRow(0x0D, 0x71)]   // CPU Custom, GPU Max
    [DataRow(0x0F, 0x41)]   // mirror says Custom but the firmware is not running Custom
    [DataRow(0x0F, 0x51)]   // only one ownership bit
    public void CustomFanSpeedsAreNotWrittenUnlessBothFansRunInCustom(int mode, int ownership)
    {
        var memory = new Memory();
        memory.Set(0x58, 62);
        memory.Set(0x5F0, (byte)mode);
        memory.Set(0x64, (byte)ownership);
        var source = new Phn16_73EcTelemetry(memory);

        Assert.IsFalse(source.TrySetCustomFanSpeeds(44, 22));
        Assert.IsEmpty(memory.Writes);
    }

    [TestMethod]
    public void CustomFanSpeedsReportFailureWhenAWriteFailsSoWmiIsUsed()
    {
        var memory = new Memory { UnwritableOffset = 0x4A };
        memory.Set(0x58, 62);
        memory.Set(0x5F0, 0x0F);
        memory.Set(0x64, 0x71);
        var source = new Phn16_73EcTelemetry(memory);

        Assert.IsFalse(source.TrySetCustomFanSpeeds(44, 22));
    }

    [TestMethod]
    public void RetriesWhenTheTachometerHighByteChangesDuringARead()
    {
        var memory = new Memory();
        memory.Set(0x6A, 0x07, 0x08, 0x08, 0x08);
        memory.Set(0x6B, 0x00, 0x02);
        var source = new Phn16_73EcTelemetry(memory);

        Assert.AreEqual(((int?)null, (int?)2050), source.ReadFanRpms(cpu: false, gpu: true));
    }

    private sealed class Memory : IPhysicalMemoryByteAccess
    {
        private const ulong EramBase = 0xFE800500;
        private readonly Dictionary<ulong, Queue<byte>> _values = new();
        public readonly List<ulong> Reads = new();
        public readonly List<(ulong Offset, byte Value)> Writes = new();
        public ulong? UnwritableOffset { get; init; }

        public void Set(ulong offset, params byte[] values) => _values[offset] = new(values);

        public bool ReadPhysicalByte(ulong physicalAddress, out byte value)
        {
            ulong offset = physicalAddress - EramBase;
            Reads.Add(offset);
            value = 0;
            if (!_values.TryGetValue(offset, out var values)) return false;
            value = values.Count == 1 ? values.Peek() : values.Dequeue();
            return true;
        }

        public bool WritePhysicalByte(ulong physicalAddress, byte value)
        {
            ulong offset = physicalAddress - EramBase;
            if (offset == UnwritableOffset) return false;
            Writes.Add((offset, value));
            Set(offset, value);
            return true;
        }
        public void Dispose() { }
    }
}
