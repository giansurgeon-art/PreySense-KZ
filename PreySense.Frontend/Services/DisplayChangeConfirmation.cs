using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using PreySense.Frontend.Views;

namespace PreySense.Frontend.Services;

/// <summary>
/// Windows-style "Keep these display settings?" prompt: anything but an explicit Keep within the
/// countdown (timeout, Revert, close) reverts, so an unreadable mode can never strand the user.
/// </summary>
internal static class DisplayChangeConfirmation
{
    public static Task<bool> AskAsync(Window? owner, int newHz, int previousHz, int seconds)
    {
        var dispatcher = owner?.Dispatcher ?? Application.Current?.Dispatcher;
        if (dispatcher == null) return Task.FromResult(true);
        return dispatcher.InvokeAsync(() => Ask(owner, newHz, previousHz, seconds)).Task;
    }

    private static bool Ask(Window? owner, int newHz, int previousHz, int seconds)
    {
        int remaining = Math.Max(1, seconds);
        var dialog = new CustomModalDialog
        {
            Owner = owner is { IsVisible: true } ? owner : null,
            WindowStartupLocation = owner is { IsVisible: true } ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            Title = "PreySense • " + LocalizationService.Translate("Display"),
            HeaderSubtitle = " • " + LocalizationService.Translate("Display"),
            ConfirmText = LocalizationService.Translate("Keep"),
            CancelText = LocalizationService.Translate("Revert"),
            ShowCancelButton = true,
            Topmost = true
        };

        void UpdateMessage() => dialog.Message = LocalizationService.Format(
            "Refresh rate changed to {0} Hz. Keep this setting?\nReverting to {1} Hz in {2} s.", newHz, previousHz, remaining);
        UpdateMessage();

        var timer = new DispatcherTimer(DispatcherPriority.Normal, dialog.Dispatcher) { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) =>
        {
            remaining--;
            if (remaining <= 0)
            {
                timer.Stop();
                dialog.CloseWithResult(false);
                return;
            }
            UpdateMessage();
        };
        dialog.Loaded += (_, _) => timer.Start();
        dialog.Closed += (_, _) => timer.Stop();
        return dialog.ShowDialog() == true;
    }
}
