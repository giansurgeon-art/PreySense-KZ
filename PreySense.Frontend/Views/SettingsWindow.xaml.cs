using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PreySense.Frontend.Views
{
    public partial class SettingsWindow : Window
    {
        private bool _openingTuningSettings;

        public SettingsWindow()
        {
            InitializeComponent();
            Controls.ThemeChoices.Configure(ThemeSelector);
            Loaded += async (_, _) =>
            {
                if (DataContext is ViewModels.MainViewModel vm)
                    await vm.RefreshStartupPreferenceAsync();
            };
            IsVisibleChanged += async (_, _) =>
            {
                if (!IsVisible) return;
                UpdateUsbChargingLabel();
                LanguageSelector.SelectedIndex = Services.LocalizationService.LanguageIndex;
                if (DataContext is ViewModels.MainViewModel vm)
                    await vm.RefreshStartupPreferenceAsync();
            };
            UpdateUsbChargingLabel();
            LanguageSelector.SelectedIndex = Services.LocalizationService.LanguageIndex;
            _loadingUpdatePreference = true;
            var general = Core.Configuration.ConfigurationService.Instance.GetCurrent().General;
            SwitchCheckUpdatesAtStartup.IsChecked = general.CheckForUpdatesAtStartup;
            SwitchShowOsd.IsChecked = general.ShowOsd;
            SwitchTrayCpuTemperature.IsChecked = general.TrayCpuTemperature;
            SwitchTrayGpuTemperature.IsChecked = general.TrayGpuTemperature;
            _loadingUpdatePreference = false;
            MaxHeight = SystemParameters.WorkArea.Height - 40;
            SettingsScroll.MaxHeight = Math.Max(240, MaxHeight - 56);
        }

        private bool _loadingUpdatePreference;

        private void CheckUpdatesAtStartup_Changed(object sender, RoutedEventArgs e)
        {
            if (_loadingUpdatePreference) return;
            bool enabled = SwitchCheckUpdatesAtStartup.IsChecked == true;
            Core.Configuration.ConfigurationService.Instance.Update(config => config.General.CheckForUpdatesAtStartup = enabled);
        }

        private void NotificationSettings_Changed(object sender, RoutedEventArgs e)
        {
            if (_loadingUpdatePreference) return;
            bool osd = SwitchShowOsd.IsChecked == true;
            bool cpu = SwitchTrayCpuTemperature.IsChecked == true;
            bool gpu = SwitchTrayGpuTemperature.IsChecked == true;
            Core.Configuration.ConfigurationService.Instance.Update(config =>
            {
                config.General.ShowOsd = osd;
                config.General.TrayCpuTemperature = cpu;
                config.General.TrayGpuTemperature = gpu;
            });
            Services.TrayIconManager.NotifyTemperatureIconSettingsChanged();
        }

        private async void BtnCheckForUpdates_Click(object sender, RoutedEventArgs e)
        {
            RowCheckForUpdates.IsEnabled = false;
            try { await Services.UpdateCheckService.CheckForUpdatesManuallyAsync(this); }
            finally { RowCheckForUpdates.IsEnabled = true; }
        }

        private void BtnOpenTuningSettings_Click(object sender, RoutedEventArgs e)
        {
            if (_openingTuningSettings || DataContext is not ViewModels.MainViewModel vm || !vm.IsHardwareTuningEnabled) return;
            _openingTuningSettings = true;
            try
            {
                if (!IsLoaded || !IsVisible || !vm.IsHardwareTuningEnabled) return;
                bool previousSuppression = App.SuppressAutoHide;
                App.SuppressAutoHide = true;
                try
                {
                    new TuningSettingsWindow { Owner = this, DataContext = vm }.ShowDialog();
                }
                finally { App.SuppressAutoHide = previousSuppression; }
            }
            catch (System.Exception ex) { PreySense.AppLogger.Error($"Could not open tuning settings: {ex}"); }
            finally { _openingTuningSettings = false; }
        }

        private void BtnOpenLightingModeSettings_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is not ViewModels.MainViewModel vm) return;
            bool previousSuppression = App.SuppressAutoHide;
            App.SuppressAutoHide = true;
            try
            {
                new LightingSettingsWindow { Owner = this, DataContext = vm }.ShowDialog();
            }
            finally { App.SuppressAutoHide = previousSuppression; }
        }

        private void BtnOpenFanSettings_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is not ViewModels.MainViewModel vm) return;
            bool previousSuppression = App.SuppressAutoHide;
            App.SuppressAutoHide = true;
            try
            {
                new FanSettingsWindow { Owner = this, DataContext = vm }.ShowDialog();
            }
            finally { App.SuppressAutoHide = previousSuppression; }
        }

        private void UsbCharging_DraftValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            UpdateUsbChargingLabel(e.NewValue);
        }

        private async void UsbCharging_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            UpdateUsbChargingLabel();
            if (IsLoaded)
                await CommitUsbChargingSafelyAsync();
        }

        private void UpdateUsbChargingLabel() => UpdateUsbChargingLabel(UsbChargingSlider.Value);

        private void UpdateUsbChargingLabel(double value)
        {
            UsbChargingSlider.ValueText = value == 0
                ? Services.LocalizationService.Translate("Disabled") : $"{value:0}%";
        }

        private async System.Threading.Tasks.Task CommitUsbChargingSafelyAsync()
        {
            try
            {
                await CommitUsbChargingAsync();
            }
            catch (System.Exception ex)
            {
                PreySense.AppLogger.Error($"Could not apply USB charging cutoff: {ex}");
            }
        }

        private async System.Threading.Tasks.Task CommitUsbChargingAsync()
        {
            if (DataContext is ViewModels.MainViewModel vm)
                await vm.SetUsbChargingAsync((int)UsbChargingSlider.Value);
        }

        private void LanguageSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LanguageSelector.SelectedItem is ComboBoxItem item && item.Tag is string language)
            {
                Services.LocalizationService.SetLanguage(language);
                UpdateUsbChargingLabel();
            }
        }

    }
}
