using System.Collections.Generic;
using PreySense.Frontend.Services;
using PreySense.Frontend.ViewModels;

namespace PreySense.Frontend
{
    public partial class MainWindow
    {
        /// <summary>
        /// Tray shortcuts, rebuilt from the view model each time the menu opens so checks match the window.
        /// Actions reuse the window's commands; ones that may ask a question (GPU switch, MUX restart,
        /// "Keep this refresh rate?") bring the window up first so the prompt has a place to appear.
        /// </summary>
        private IReadOnlyList<TrayMenuItem> BuildTrayMenu()
        {
            static string T(string text) => LocalizationService.Translate(text);
            var items = new List<TrayMenuItem>();

            if (DataContext is MainViewModel vm && !_isExplicitExit)
            {
                TrayMenuItem Mode(string name, byte mode, bool active) =>
                    new(T(name), () => vm.SetModeCommand.Execute(mode.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                        Checked: active, Radio: true);
                items.Add(new TrayMenuItem(T("Performance Mode"), Children:
                [
                    Mode("Eco", 6, vm.IsEcoActive),
                    Mode("Quiet", 0, vm.IsQuietActive),
                    Mode("Balanced", 1, vm.IsBalancedActive),
                    Mode("Performance", 4, vm.IsPerformActive),
                    Mode("Turbo", 5, vm.IsTurboActive),
                ]));

                TrayMenuItem Gpu(string name, int mux, bool active) =>
                    new(T(name), () => WithWindow(() => vm.SetGpuMuxModeCommand.Execute(mux.ToString(System.Globalization.CultureInfo.InvariantCulture))),
                        Checked: active, Radio: true);
                var gpuModes = new List<TrayMenuItem> { Gpu("Auto", 1, vm.IsGpuAutoActive) };
                if (vm.ShowDdsGpuTiles)
                {
                    gpuModes.Add(Gpu("iGPU", 0, vm.IsGpuOptimusActive));
                    gpuModes.Add(Gpu("dGPU", 2, vm.IsGpuNvidiaOnlyActive));
                }
                gpuModes.Add(new TrayMenuItem(T("MUX (restart)"),
                    () => WithWindow(() => vm.SetBiosDiscreteGpuCommand.Execute(null)),
                    Checked: vm.IsBiosDiscreteGpuActive, Radio: true));
                items.Add(new TrayMenuItem(T("GPU Mode"), Children: gpuModes));

                if (vm.IsRefreshRateControlAvailable && vm.AvailableRefreshRates.Count > 0)
                {
                    string current = $"{vm.CurrentRefreshRate} Hz";
                    var rates = new List<TrayMenuItem>();
                    foreach (string option in vm.AvailableRefreshRates)
                    {
                        string picked = option;
                        rates.Add(new TrayMenuItem(option, () => WithWindow(() => _ = vm.CommitPickedRefreshRateAsync(picked)),
                            Checked: option == current, Radio: true));
                    }
                    items.Add(new TrayMenuItem(T("Refresh Rate"), Children: rates));
                }

                items.Add(new TrayMenuItem(T("Overlay"), OverlayBridge.Toggle, Checked: OverlayBridge.IsEnabled));
                items.Add(new TrayMenuItem(T("Lighting") + "…", () => WithWindow(ShowToolWindow<Views.KeyboardWindow>)));
                items.Add(TrayMenuItem.Separator);
            }

            items.Add(new TrayMenuItem(T("Check for Updates"), () => _ = UpdateCheckService.CheckForUpdatesManuallyAsync(null)));
            items.Add(new TrayMenuItem(T("Quit"), QuitApplication));
            return items;
        }

        /// <summary>Shows the main window, then runs an action whose prompts or windows belong to it.</summary>
        private void WithWindow(System.Action action)
        {
            if (_isExplicitExit) return;
            ShowAndRestore();
            action();
        }
    }
}
