using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using PreySense.Core.Services;
using PreySense.Frontend.Services;
using PreySense.Frontend.ViewModels;

namespace PreySense.Frontend
{
    public partial class MainWindow : Window
    {
        private Services.KeyboardHook? _keyboardHook;
        private Services.TrayIconManager? _trayIconManager;
        private Services.HidDeviceArrivalWatcher? _hidArrivalWatcher;
        private bool _isExplicitExit = false;
        private readonly WindowVisibilitySession<Window> _visibilitySession = new();
        private readonly Dictionary<Type, Window> _toolWindows = new();
        private Window? _lastActiveWindow;
        private ForegroundWindowEvents? _windowActivityEvents;
        private System.Windows.Interop.HwndSource? _hwndSource;
        private bool _sessionResourcesDisposed;

        // Refresh-rate dropdown: a closed ComboBox normally changes its selection on arrow keys,
        // which here would switch display modes. Only a pick from the open list is applied.
        private bool _refreshRatePickCanceled;

        private static bool IsSelectionNavigationKey(System.Windows.Input.Key key) => key is
            System.Windows.Input.Key.Up or System.Windows.Input.Key.Down or
            System.Windows.Input.Key.Left or System.Windows.Input.Key.Right or
            System.Windows.Input.Key.Home or System.Windows.Input.Key.End or
            System.Windows.Input.Key.PageUp or System.Windows.Input.Key.PageDown;

        private void RefreshRateComboBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            var combo = (System.Windows.Controls.ComboBox)sender;
            if (combo.IsDropDownOpen)
            {
                if (e.Key == System.Windows.Input.Key.Escape) _refreshRatePickCanceled = true;
                return;
            }
            // Alt+Down / F4 still open the list; plain navigation keys never change a closed box.
            bool altHeld = (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Alt) != 0;
            if (IsSelectionNavigationKey(e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key) && !altHeld)
                e.Handled = true;
        }

        private void RefreshRateComboBox_DropDownOpened(object? sender, EventArgs e) => _refreshRatePickCanceled = false;

        private void RefreshRateComboBox_DropDownClosed(object? sender, EventArgs e)
        {
            if (DataContext is not MainViewModel vm || sender is not System.Windows.Controls.ComboBox combo) return;
            if (_refreshRatePickCanceled)
            {
                _refreshRatePickCanceled = false;
                vm.RestoreRefreshRateSelection();
                return;
            }
            _ = vm.CommitPickedRefreshRateAsync(combo.SelectedItem as string);
        }

        /// <summary>
        /// Tests that render the dashboard to an image set this: the window then only loads its XAML with this
        /// view model, without the tray icon, keyboard hooks or real hardware.
        /// </summary>
        internal static MainViewModel? SnapshotViewModel { get; set; }

        public MainWindow()
        {
            InitializeComponent();
            if (SnapshotViewModel is { } snapshotViewModel)
            {
                DataContext = snapshotViewModel;
                return;
            }
            Activated += (_, _) =>
            {
                _lastActiveWindow = this;
                _visibilitySession.RecordForeground(true);
            };
            IsVisibleChanged += (_, _) =>
            {
                if (DataContext is MainViewModel viewModel) viewModel.SetMainWindowTelemetryVisible(IsVisible);
                _windowActivityEvents?.Dispose();
                _windowActivityEvents = IsVisible
                    ? new ForegroundWindowEvents(window =>
                    {
                        _visibilitySession.RecordForeground(IsApplicationForeground(window));
                        QueueAutoHide();
                    })
                    : null;
            };

            var helper = new System.Windows.Interop.WindowInteropHelper(this);
            IntPtr hWnd = helper.EnsureHandle();

            _trayIconManager = new Services.TrayIconManager(hWnd, onOpen: ShowAndRestore, buildMenu: BuildTrayMenu);
            _hwndSource = System.Windows.Interop.HwndSource.FromHwnd(hWnd);
            _hwndSource?.AddHook(_trayIconManager.WndProc);
            ApplyTrayTemperatureIcons();
            Services.TrayIconManager.TemperatureIconSettingsChanged += ApplyTrayTemperatureIcons;
            try { _hidArrivalWatcher = new Services.HidDeviceArrivalWatcher(hWnd); } catch { }

            IHardwareService hw;
            try
            {
                hw = new ProductionHardwareService();
            }
            catch (Exception ex)
            {
                PreySense.AppLogger.Error($"Hardware service initialization failed: {ex}");
                hw = new MockHardwareService();
            }

            var vm = new MainViewModel(hw);
            vm.ConfirmRefreshRateChange = (newHz, previousHz) =>
                DisplayChangeConfirmation.AskAsync(this, newHz, previousHz, MainViewModel.RefreshRateConfirmSeconds);
            DataContext = vm;
            ApplyResponsivePercentageSize();

            // Setup Predator Sense Key & Combos
            try
            {
                _keyboardHook = new Services.KeyboardHook(
                    onPredatorSensePressed: ToggleAppVisibility,
                    onPredatorNumberPressed: number =>
                    {
                        byte mode = number switch
                        {
                            1 => 0x06, // Eco
                            2 => 0x00, // Quiet
                            3 => 0x01, // Balanced
                            4 => 0x04, // Performance
                            5 => 0x05, // Turbo
                            _ => 0xFF
                        };
                        if (mode != 0xFF)
                        {
                            RunOnUi(() =>
                            {
                                if (DataContext is MainViewModel mvm)
                                {
                                    _ = mvm.SetModeAsync(mode);
                                }
                            });
                        }
                    },
                    onPredatorRPressed: () =>
                    {
                        RunOnUi(OverlayBridge.Toggle);
                    },
                    onModeKeyPressed: () =>
                    {
                        RunOnUi(() =>
                        {
                            if (DataContext is MainViewModel mvm)
                                mvm.HandleModeKeyPressed();
                        });
                    },
                    onBrightnessDelta: delta => vm.HandleFnBrightness(delta, "Keyboard"));
            }
            catch { }


            StateChanged += (_, _) =>
            {
                if (WindowState == WindowState.Minimized)
                    HideApplicationWindowsForAutoHide();
            };

            Closed += (_, _) => DisposeSessionResources();
        }

        internal void DisposeSessionResources()
        {
            if (_sessionResourcesDisposed) return;
            _sessionResourcesDisposed = true;
            _windowActivityEvents?.Dispose();
            _windowActivityEvents = null;
            _hidArrivalWatcher?.Dispose();
            _hidArrivalWatcher = null;
            _keyboardHook?.Dispose();
            _keyboardHook = null;
            Services.TrayIconManager.TemperatureIconSettingsChanged -= ApplyTrayTemperatureIcons;
            if (_trayIconManager != null)
            {
                _hwndSource?.RemoveHook(_trayIconManager.WndProc);
                _trayIconManager.Dispose();
                _trayIconManager = null;
            }
            _hwndSource = null;
            OverlayBridge.Dispose();
            if (DataContext is MainViewModel vm)
                vm.Dispose();
        }

        private void RunOnUi(Action action)
        {
            if (Dispatcher.CheckAccess())
                action();
            else
                _ = Dispatcher.BeginInvoke(action);
        }

        public void QuitApplication()
        {
            RunOnUi(async () =>
            {
                if (_isExplicitExit) return;
                _isExplicitExit = true;
                try
                {
                    if (DataContext is MainViewModel vm)
                    {
                        await vm.PrepareGameModeShutdownAsync();
                    }
                }
                catch (Exception ex) { PreySense.AppLogger.Error($"Game tuning shutdown restore failed: {ex}"); }
                finally
                {
                    // Also drain if either preceding restore failed. Keep the dispatcher
                    // available until all in-flight mode/tuning work has released its gate.
                    try
                    {
                        if (DataContext is MainViewModel closingVm)
                            await closingVm.PrepareModeSwitchShutdownAsync();
                    }
                    catch (Exception ex) { PreySense.AppLogger.Error($"Mode switch shutdown drain failed: {ex}"); }
                    try
                    {
                        foreach (Window w in Application.Current.Windows.Cast<Window>().ToArray())
                            WindowTransition.Cancel(w);
                        Close();
                    }
                    catch { }
                    Application.Current?.Shutdown();
                }
            });
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (!_isExplicitExit && SnapshotViewModel is null)
            {
                e.Cancel = true;
                HideApplicationWindowsForAutoHide();
                return;
            }
            base.OnClosing(e);
        }

        private void ApplyResponsivePercentageSize()
        {
            var workArea = SystemParameters.WorkArea;
            Width = 500;
            double h = double.IsNaN(Height) || Height <= 0 ? 580 : Height;
            Left = workArea.Left + (workArea.Width - Width) / 2;
            Top = Math.Max(workArea.Top + 40, workArea.Top + (workArea.Height - h) / 2);
        }

        private void MinimizeButton_Click(object sender, RoutedEventArgs e)
        {
            HideApplicationWindowsForAutoHide();
        }

        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            ShowToolWindow<Views.SettingsWindow>();
        }

        private void ModeSettingsButton_Click(object sender, RoutedEventArgs e)
        {
            ShowModeSettingsWindow();
        }

        private void BatteryCard_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
            ShowToolWindow<Views.BatteryWindow>();

        private void PowerCard_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
            ShowToolWindow<Views.PowerWindow>();

        private void FansButton_Click(object sender, RoutedEventArgs e) =>
            ShowToolWindow<Views.FanCurveWindow>();

        private void GamesButton_Click(object sender, RoutedEventArgs e) =>
            ShowToolWindow<Views.GamesWindow>();

        private void ShowModeSettingsWindow() => ShowToolWindow<Views.ModeSettingsWindow>();

        private void KeyboardButton_Click(object sender, RoutedEventArgs e)
        {
            ShowToolWindow<Views.KeyboardWindow>();
        }

        private void MetricsButton_Click(object sender, RoutedEventArgs e)
        {
            ShowToolWindow<Views.MetricsWindow>();
        }

        private void ShowToolWindow<TWindow>() where TWindow : Window, new()
        {
            if (_isExplicitExit) return;
            if (!_toolWindows.TryGetValue(typeof(TWindow), out Window? window))
            {
                window = new TWindow { Owner = this, DataContext = DataContext, ShowInTaskbar = false };
                _toolWindows.Add(typeof(TWindow), window);
                window.Activated += (_, _) => _lastActiveWindow = window;
                window.Closing += (_, _) => GuardToolWindowClose();
                window.Closed += (_, _) => _toolWindows.Remove(typeof(TWindow));
            }
            window.Topmost = true;
            if (!window.IsVisible)
            {
                WindowTransition.PrepareEnter(window);
                window.Show();
            }
            WindowTransition.PlayEnter(window);
            ForceToForeground(window);
        }

        private void QuitButton_Click(object sender, RoutedEventArgs e)
        {
            QuitApplication();
        }
    }
}
