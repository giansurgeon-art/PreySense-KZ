using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using PreySense.Frontend.Controls;
using PreySense.Frontend.ViewModels;
using PreySense.Mode;
using PreySense.Core.Services;
using PreySense.Frontend.Services;

namespace PreySense.Frontend.Views;

public partial class FanCurveWindow : Window
{
    private readonly FanWindowTelemetry _fanTelemetry = new();
    private int _fanTelemetryRevision;
    private static readonly byte[] Modes = [6, 0, 1, 4, 5];
    private readonly Dictionary<byte, FanCurveProfile> _drafts = new();
    private byte _mode = 1;
    private int? _cpuCelsius, _gpuCelsius;
    private bool _gpu, _loading, _applying;
    private FanCurveProfile _profile = new();
    private MainViewModel? _subscribedVm;
    private MainViewModel? Vm => DataContext as MainViewModel;

    public FanCurveWindow()
    {
        InitializeComponent();
        RowInterpolation.ItemsSource = new[] { LocalizationService.Translate("Stepped"), LocalizationService.Translate("Linear") };
        MaxHeight = SystemParameters.WorkArea.Height - 40;
        _fanTelemetry.SnapshotAvailable += OnFanWindowSnapshot;
        DataContextChanged += (_, _) =>
        {
            if (_subscribedVm != null) _subscribedVm.PropertyChanged -= OnVmPropertyChanged;
            _subscribedVm = Vm;
            if (_subscribedVm != null) _subscribedVm.PropertyChanged += OnVmPropertyChanged;
        };
        IsVisibleChanged += (_, _) =>
        {
            _fanTelemetryRevision++;
            ApplyFanReadings(TelemetrySnapshot.Empty);
            _fanTelemetry.SetVisible(IsVisible);
            if (IsVisible && IsLoaded && Vm != null && !_applying)
            {
                _drafts.Clear();
                _loading = true;
                _mode = Modes.Contains(Vm.ActivePowerMode) ? Vm.ActivePowerMode : (byte)1;
                ProfileRow.SelectedItem = ProfileManager.ModeToProfileName(_mode);
                _loading = false;
                LoadProfile();
                if (!Dispatcher.HasShutdownStarted) { UpdateRpmEstimate(); }
            }
        };
        Closed += (_, _) =>
        {
            _fanTelemetryRevision++;
            _fanTelemetry.Dispose();
            _fanTelemetry.SnapshotAvailable -= OnFanWindowSnapshot;
            if (_subscribedVm != null)
            {
                _subscribedVm.PropertyChanged -= OnVmPropertyChanged;
                _subscribedVm = null;
            }
        };
        Curve.RpmForPercent = percent => EstimateRpmForEditor(percent);
        Curve.Edited += (_, _) => OnCurveEdited();
        Curve.SelectionChanged += (_, _) => SyncSelectedPoint();
        UpdateEditor();
        Loaded += (_, _) =>
        {
            if (Vm == null) return;
            _loading = true;
            // Unknown hardware mode still opens an explicitly labelled Balanced editor.
            // Selecting an editor profile never changes the hardware operating mode.
            _mode = Modes.Contains(Vm.ActivePowerMode) ? Vm.ActivePowerMode : (byte)1;
            ProfileRow.SelectedItem = ProfileManager.ModeToProfileName(_mode);
            _loading = false;
            LoadProfile();
            if (!Dispatcher.HasShutdownStarted) { UpdateRpmEstimate(); }
        };
        ProfileRow.AddHandler(ComboBox.SelectionChangedEvent, new SelectionChangedEventHandler(Profile_Changed));
    }

    private void OnFanWindowSnapshot(TelemetrySnapshot snapshot)
    {
        if (Dispatcher.HasShutdownStarted) return;
        int revision = _fanTelemetryRevision;
        Dispatcher.BeginInvoke(() =>
        {
            if (IsVisible && revision == _fanTelemetryRevision) ApplyFanReadings(snapshot);
        });
    }

    private void ApplyFanReadings(TelemetrySnapshot snapshot)
    {
        var readings = FanWindowTelemetry.Format(snapshot);
        CpuTemperatureReading.Text = readings.CpuTemperature;
        CpuFanReading.Text = readings.CpuFan;
        GpuTemperatureReading.Text = readings.GpuTemperature;
        GpuFanReading.Text = readings.GpuFan;
        _cpuCelsius = snapshot.IsValid && snapshot.CpuTemp > 0 ? snapshot.CpuTemp : null;
        _gpuCelsius = snapshot.IsValid && snapshot.GpuTemp > 0 ? snapshot.GpuTemp : _cpuCelsius;
        Curve.CurrentCelsius = _gpu ? _gpuCelsius : _cpuCelsius;
    }

    private void SaveDraft()
    {
        _profile.ControlMode = MaxOption.IsChecked == true ? FanControlMode.Max
            : CustomOption.IsChecked == true ? FanControlMode.Custom : FanControlMode.Auto;
        _profile.UseSlider = Vm?.FanCustomUseSlider ?? _profile.UseSlider;
        _drafts[_mode] = _profile;
    }

    private void LoadProfile()
    {
        _loading = true;
        _profile = _drafts.TryGetValue(_mode, out var draft) ? draft : Vm?.LoadFanProfile(_mode) ?? FanCurveProfile.CreateDefault(_mode);
        AutoOption.IsChecked = _profile.ControlMode == FanControlMode.Auto;
        MaxOption.IsChecked = _profile.ControlMode == FanControlMode.Max;
        CustomOption.IsChecked = _profile.ControlMode == FanControlMode.Custom;
        Curve.SelectedIndex = -1;
        SyncManualSlider();
        SyncCurveBehavior();
        _loading = false;
        UpdateEditor();
        SyncCurve();
    }

    private void SyncCurve()
    {
        int previous = Curve.SelectedIndex;
        Curve.Points = _profile.Points(_gpu);
        Curve.LeadIn = _profile.LeadIn(_gpu);
        Curve.Interpolation = _profile.Interpolation;
        Curve.CurrentCelsius = _gpu ? _gpuCelsius : _cpuCelsius;
        Curve.SelectedIndex = previous;
        Curve.InvalidateVisual();
        BtnCopyCurve.Content = LocalizationService.Translate(_gpu ? "Copy to CPU Fan" : "Copy to GPU Fan");
        SyncSelectedPoint();
    }

    private void OnCurveEdited()
    {
        if (_loading || CustomOption.IsChecked != true) return;
        _profile.SetLeadIn(_gpu, Curve.LeadIn);
        SyncSelectedPoint();
        SaveDraft();
    }

    private void SyncSelectedPoint()
    {
        var points = _profile.Points(_gpu);
        int index = Curve.SelectedIndex;
        bool isCustom = CustomOption.IsChecked == true;
        string fan = _gpu ? "GPU" : "CPU";
        _loading = true;
        RowDuty.Title = LocalizationService.Format("{0} Fan Boost", fan);
        RowTemp.Title = LocalizationService.Format("{0} Temp", fan);
        if (index == WpfFanCurveControl.LeadInIndex)
        {
            // The lead-in has no temperature of its own: it applies below the first point.
            RowTemp.IsEnabled = false;
            RowTemp.Value = points.Count > 0 ? points[0].TemperatureC : WpfFanCurveControl.MinCelsius;
            RowTemp.Title = LocalizationService.Translate("Below First Point");
            var (min, max) = WpfFanCurveControl.DutyBounds(points, Curve.LeadIn, index);
            RowDuty.IsEnabled = isCustom;
            RowDuty.Minimum = min;
            RowDuty.Maximum = max;
            RowDuty.Value = Curve.LeadIn;
        }
        else if (index >= 0 && index < points.Count)
        {
            var (minC, maxC) = WpfFanCurveControl.TemperatureBounds(points, index);
            var (minD, maxD) = WpfFanCurveControl.DutyBounds(points, Curve.LeadIn, index);
            RowTemp.IsEnabled = RowDuty.IsEnabled = isCustom;
            RowTemp.Minimum = minC;
            RowTemp.Maximum = maxC;
            RowTemp.Value = points[index].TemperatureC;
            RowDuty.Minimum = minD;
            RowDuty.Maximum = maxD;
            RowDuty.Value = points[index].DutyPercent;
        }
        else
        {
            RowTemp.IsEnabled = RowDuty.IsEnabled = false;
        }
        _loading = false;
        BtnRemovePoint.IsEnabled = isCustom && Curve.CanRemoveSelected;
        CurveHint.Text = LocalizationService.Translate(Curve.CanAddPoint
            ? "Double-click the graph to add a point"
            : "Up to 12 points per fan");
        UpdateRpmEstimate();
        UpdateEditor();
    }

    private int? SelectedDuty()
    {
        int index = Curve.SelectedIndex;
        var points = _profile.Points(_gpu);
        return index == WpfFanCurveControl.LeadInIndex ? Curve.LeadIn
            : index >= 0 && index < points.Count ? points[index].DutyPercent : null;
    }

    private void SyncCurveBehavior()
    {
        RowInterpolation.SelectedIndex = (int)_profile.Interpolation;
        RowHysteresis.Value = _profile.HysteresisCelsius;
        RowDecreaseDelay.Value = _profile.DecreaseDelaySeconds;
    }

    private void CurveBehavior_Changed(object sender, SelectionChangedEventArgs e) => CurveBehavior_Committed(sender, e);

    private void CurveBehavior_Committed(object? sender, EventArgs e)
    {
        if (_loading || CustomOption.IsChecked != true) return;
        _profile.Interpolation = RowInterpolation.SelectedIndex == 1 ? FanCurveInterpolation.Linear : FanCurveInterpolation.Stepped;
        _profile.HysteresisCelsius = Math.Clamp((int)Math.Round(RowHysteresis.Value), 0, FanCurveProfile.MaxHysteresisCelsius);
        _profile.DecreaseDelaySeconds = Math.Clamp((int)Math.Round(RowDecreaseDelay.Value), 0, FanCurveProfile.MaxDecreaseDelaySeconds);
        SyncCurve();
        SaveDraft();
    }

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.FanCpuMaxRpm) or nameof(MainViewModel.FanGpuMaxRpm))
        {
            UpdateRpmEstimate();
            if (ManualDutySlider != null)
                UpdateManualSliderLabels(Math.Clamp((int)Math.Round(ManualDutySlider.Value), 0, 100));
        }
        else if (e.PropertyName == nameof(MainViewModel.FanCustomUseSlider))
        {
            UpdateEditor();
        }
    }

    private int ConfiguredMaxRpm() =>
        _gpu ? (Vm?.FanGpuMaxRpm ?? _profile.GpuMaxRpm) : (Vm?.FanCpuMaxRpm ?? _profile.CpuMaxRpm);

    /// <summary>
    /// Lowest RPM a request guarantees: its share of the fan's maximum. The firmware adds the request on top of
    /// its own temperature-based speed, which is not exposed, so the fan can run faster than this but not slower.
    /// Uses the measured maximum on a known laptop, otherwise the configured one.
    /// </summary>
    private int EstimateRpmForEditor(int dutyPercent) =>
        FanRpmCalibration.MinimumRpm(dutyPercent, FanRpmCalibration.ForThisMachine?.MaxRpm(_gpu) ?? ConfiguredMaxRpm());

    internal static int EstimateRpm(int dutyPercent, int maxRpm) =>
        (int)Math.Round(Math.Clamp(dutyPercent, 0, 100) / 100.0 * Math.Max(0, maxRpm));

    private void UpdateRpmEstimate()
    {
        if (!Modes.Contains(_mode) || SelectedDuty() is not int duty)
        {
            EstimatedRpmReading.Text = "—";
            return;
        }
        EstimatedRpmReading.Text = $"{EstimateRpmForEditor(duty):N0}";
    }

    private void StageField_Committed(object? sender, EventArgs e)
    {
        if (_loading || CustomOption.IsChecked != true) return;
        var points = _profile.Points(_gpu);
        int index = Curve.SelectedIndex;
        if (index == WpfFanCurveControl.LeadInIndex)
        {
            if (!ReferenceEquals(sender, RowDuty)) return;
            var (min, max) = WpfFanCurveControl.DutyBounds(points, Curve.LeadIn, index);
            Curve.LeadIn = Math.Clamp((int)Math.Round(RowDuty.Value), min, max);
            _profile.SetLeadIn(_gpu, Curve.LeadIn);
        }
        else if (index >= 0 && index < points.Count)
        {
            int celsius = ReferenceEquals(sender, RowTemp) ? (int)Math.Round(RowTemp.Value) : points[index].TemperatureC;
            int duty = ReferenceEquals(sender, RowDuty) ? (int)Math.Round(RowDuty.Value) : points[index].DutyPercent;
            WpfFanCurveControl.SetPoint(points, Curve.LeadIn, index, celsius, duty);
        }
        else return;
        SyncCurve();
        SaveDraft();
    }

    private void RemovePoint_Click(object sender, RoutedEventArgs e)
    {
        if (CustomOption.IsChecked != true) return;
        Curve.RemoveSelected();
        Curve.Focus();
    }

    private void CopyCurve_Click(object sender, RoutedEventArgs e)
    {
        if (CustomOption.IsChecked != true) return;
        // Copies the curve shown into the other fan's curve, then switches to it so the result is visible.
        _profile.CopyCurve(fromGpu: _gpu);
        SaveDraft();
        FanTabs.SelectedIndex = _gpu ? 0 : 1;
    }

    private async void FanMode_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || _applying) return;
        SaveDraft();
        UpdateEditor();
        SyncSelectedPoint();
        if (_profile.ControlMode == FanControlMode.Custom || Vm is not { } vm) return;

        byte mode = _mode;
        var snapshot = _profile.Copy();
        SetApplying(true);
        try
        {
            await System.Threading.Tasks.Task.Run(() => vm.SaveFanProfile(mode, snapshot));
            _drafts.Remove(mode);
            if (mode == vm.ActivePowerMode) await vm.ApplyFanProfileAsync();
        }
        catch (Exception ex) { ReportFailure(ex); }
        finally { SetApplying(false); }
    }

    private void UpdateEditor()
    {
        if (CurveEditor == null) return;
        bool isCustom = CustomOption.IsChecked == true;
        bool useSlider = Vm?.FanCustomUseSlider ?? _profile.UseSlider;
        if (CustomContent != null)
            CustomContent.Visibility = isCustom ? Visibility.Visible : Visibility.Collapsed;
        if (SliderEditor != null)
        {
            SliderEditor.Visibility = isCustom && useSlider ? Visibility.Visible : Visibility.Collapsed;
            SliderEditor.IsEnabled = isCustom && useSlider && !_applying;
        }
        CurveEditor.Visibility = isCustom && !useSlider ? Visibility.Visible : Visibility.Collapsed;
        CurveEditor.IsEnabled = isCustom && !useSlider && !_applying;
        if (FooterPanel != null)
            FooterPanel.Visibility = isCustom && !useSlider ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SyncManualSlider()
    {
        if (ManualDutySlider == null) return;
        int duty = Math.Clamp(_gpu ? _profile.ManualGpuDutyPercent : _profile.ManualCpuDutyPercent, 0, 100);
        ManualDutySlider.Value = duty;
        UpdateManualSliderLabels(duty);
    }

    private void UpdateManualSliderLabels(int duty)
    {
        if (ManualSliderPercentText != null)
            ManualSliderPercentText.Text = $"{duty}%";
        if (ManualEstimatedRpmReading != null)
        {
            int estimated = EstimateRpmForEditor(duty);
            ManualEstimatedRpmReading.Text = $"{estimated:N0}";
        }
    }

    private void ManualSlider_DraftValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        int duty = Math.Clamp((int)Math.Round(e.NewValue), 0, 100);
        UpdateManualSliderLabels(duty);
    }

    private async void ManualSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        int duty = Math.Clamp((int)Math.Round(e.NewValue), 0, 100);
        UpdateManualSliderLabels(duty);
        if (_loading || _applying || CustomOption.IsChecked != true || Vm?.FanCustomUseSlider != true) return;
        if (_gpu) _profile.ManualGpuDutyPercent = duty;
        else _profile.ManualCpuDutyPercent = duty;
        SaveDraft();
        byte mode = _mode;
        var draft = _profile;
        var snapshot = draft.Copy();
        try
        {
            await Vm.ApplyManualFanDutyAsync(mode, snapshot);
            if (_drafts.TryGetValue(mode, out var current) && ReferenceEquals(current, draft)
                && current.ControlMode == snapshot.ControlMode && current.UseSlider == snapshot.UseSlider
                && current.ManualCpuDutyPercent == snapshot.ManualCpuDutyPercent
                && current.ManualGpuDutyPercent == snapshot.ManualGpuDutyPercent)
                _drafts.Remove(mode);
        }
        catch (Exception ex) { ReportFailure(ex); }
    }

    private void Profile_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _applying || !IsLoaded || Vm == null) return;
        int index = Array.IndexOf(Vm.FanCurveModeNames, ProfileRow.SelectedItem as string);
        if (index < 0 || Modes[index] == _mode) return;
        SaveDraft();
        _mode = Modes[index];
        LoadProfile();
    }

    private void FanTab_Changed(object sender, RoutedEventArgs e)
    {
        if (Curve == null) return;
        Curve.SelectedIndex = -1;
        _gpu = FanTabs.SelectedIndex == 1;
        _loading = true;
        SyncManualSlider();
        _loading = false;
        SyncCurve();
    }

    private async void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (_applying) return;
        var defaultProfile = FanCurveProfile.CreateDefault(_mode);
        defaultProfile.ControlMode = _profile.ControlMode;
        _drafts[_mode] = defaultProfile;
        LoadProfile();
        SetApplying(true);
        try
        {
            var snapshot = defaultProfile.Copy();
            if (Vm is { } vm)
            {
                await System.Threading.Tasks.Task.Run(() => vm.SaveFanProfile(_mode, snapshot));
                if (_mode == vm.ActivePowerMode) await vm.ApplyFanProfileAsync();
            }
        }
        catch (Exception ex) { ReportFailure(ex); }
        finally { SetApplying(false); }
    }

    private void ReportFailure(Exception error)
    {
        AppLogger.Error($"Fan operation failed: {error}");
        OperationError.Text = $"Fan operation failed: {error.Message}";
        OperationError.Visibility = Visibility.Visible;
    }

    private void SetApplying(bool applying)
    {
        if (applying) OperationError.Visibility = Visibility.Collapsed;
        _applying = applying;
        ProfileRow.IsEnabled = AutoOption.IsEnabled = MaxOption.IsEnabled = CustomOption.IsEnabled = !applying;
        FooterPanel.IsEnabled = !applying;
        UpdateEditor();
    }

    private async System.Threading.Tasks.Task SaveAllAsync()
    {
        if (Vm is not { } vm) return;
        SaveDraft();
        var snapshots = _drafts.Select(entry => (entry.Key, Profile: entry.Value.Copy())).ToArray();
        await System.Threading.Tasks.Task.Run(() =>
        {
            PreySense.Core.Configuration.ConfigurationService.Instance.Update(cfg =>
            {
                foreach (var (mode, profile) in snapshots)
                {
                    var saved = profile.Copy();
                    saved.Normalize(mode);
                    var fanMode = mode switch
                    {
                        0 => cfg.Fans.Quiet,
                        6 => cfg.Fans.Eco,
                        4 => cfg.Fans.Performance,
                        5 => cfg.Fans.Turbo,
                        _ => cfg.Fans.Balanced
                    };
                    fanMode.ControlMode = (int)saved.ControlMode;
                    fanMode.Interpolation = (int)saved.Interpolation;
                    fanMode.HysteresisCelsius = saved.HysteresisCelsius;
                    fanMode.DecreaseDelaySeconds = saved.DecreaseDelaySeconds;
                    fanMode.StoreCurves(saved);
                }
            });
        });
        _drafts.Clear();
        if (snapshots.Any(entry => entry.Key == vm.ActivePowerMode))
            await vm.ApplyFanProfileAsync();
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_applying) return;
        SetApplying(true);
        try { await SaveAllAsync(); }
        catch (Exception ex) { ReportFailure(ex); }
        finally { SetApplying(false); }
    }

}
