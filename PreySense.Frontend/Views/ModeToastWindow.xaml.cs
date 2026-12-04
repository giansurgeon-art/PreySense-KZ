using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using PreySense.Frontend.Controls;
using PreySense.Frontend.Services;

namespace PreySense.Frontend.Views
{
    /// <summary>
    /// On-screen display: a pill centered in the upper third of the screen for performance-mode and power-source changes.
    /// It never takes focus. Turbo shows a dithered flame and Performance flying particles behind the text, animated
    /// only while the pill is on screen; with Windows animations off they are drawn as one still frame.
    /// </summary>
    public partial class ModeToastWindow : Window
    {
        private const int GwlExStyle = -20;
        private const int WsExTransparent = 0x00000020;
        private const int WsExToolWindow = 0x00000080;
        private const int WsExNoActivate = 0x08000000;
        private const uint MonitorDefaultToNearest = 2;
        // Vertical position of the pill's center, as a share of the work area's height from the top.
        private const double VerticalCenterFraction = 0.22;

        private static readonly Duration EnterDuration = new(TimeSpan.FromMilliseconds(280));
        private static readonly Duration FadeInDuration = new(TimeSpan.FromMilliseconds(170));
        private static readonly Duration ExitDuration = new(TimeSpan.FromMilliseconds(200));
        private static readonly TimeSpan VisibleFor = TimeSpan.FromMilliseconds(2000);
        private static readonly TimeSpan PowerToastCoversModeFor = TimeSpan.FromMilliseconds(3000);
        private const double EnterOffsetY = 10.0;
        private const double EnterScale = 0.9;

        private static ModeToastWindow? _currentToast;
        // A power-source toast already names the mode being applied; the mode toast that follows is skipped.
        private static long _modeToastSuppressedUntil;
        private static byte _suppressedMode = 0xFF;

        private readonly DispatcherTimer _hideTimer;
        private readonly Stopwatch _effectClock = new();
        private bool _isShuttingDown;
        private long _displayGeneration;
        private DitherStyle _effectStyle;
        private Color _effectColor;
        private WriteableBitmap? _effectBitmap;
        private byte[]? _effectPixels;
        private bool _renderingHooked;

        /// <summary>What one toast shows.</summary>
        internal sealed record ToastContent(string Title, string Subtitle, string Glyph, string BrushKey, DitherStyle Effect);

        public ModeToastWindow()
        {
            InitializeComponent();
            _hideTimer = new DispatcherTimer { Interval = VisibleFor };
            _hideTimer.Tick += OnHideTimerTick;
            Closed += (_, _) => _hideTimer.Stop();
        }

        public static void ShowConfirmedMode(byte mode, string modeName)
        {
            if (!Enabled) return;
            App.Current?.Dispatcher?.InvokeAsync(() =>
            {
                if (mode == _suppressedMode && Environment.TickCount64 < _modeToastSuppressedUntil) return;
                _currentToast ??= new ModeToastWindow();
                _currentToast.Display(ForMode(mode, modeName));
            });
        }

        /// <summary>Plugged in / on battery, with the charge and the mode that the new source applies.</summary>
        public static void ShowPowerSource(bool pluggedIn, int? batteryPercent, byte mode, string modeName)
        {
            if (!Enabled) return;
            App.Current?.Dispatcher?.InvokeAsync(() =>
            {
                _suppressedMode = mode;
                _modeToastSuppressedUntil = Environment.TickCount64 + (long)PowerToastCoversModeFor.TotalMilliseconds;
                _currentToast ??= new ModeToastWindow();
                _currentToast.Display(ForPowerSource(pluggedIn, batteryPercent, modeName));
            });
        }

        private static bool Enabled =>
            PreySense.Core.Configuration.ConfigurationService.Instance.GetCurrent().General.ShowOsd;

        internal static ToastContent ForMode(byte mode, string modeName) => new(
            modeName,
            LocalizationService.Translate("Performance Mode"),
            GetModeGlyph(mode),
            mode switch
            {
                0x00 => "ModeQuietBrush",
                0x04 => "ModePerformanceBrush",
                0x05 => "ModeTurboBrush",
                0x06 => "ModeEcoBrush",
                _ => "ModeBalancedBrush"
            },
            mode switch
            {
                0x05 => DitherStyle.Flame,
                0x04 => DitherStyle.Streaks,
                _ => DitherStyle.None
            });

        internal static ToastContent ForPowerSource(bool pluggedIn, int? batteryPercent, string modeName)
        {
            string source = LocalizationService.Translate(pluggedIn ? "Plugged in" : "On battery");
            string title = batteryPercent is int percent ? $"{source} · {percent}%" : source;
            string glyph = pluggedIn ? Glyphs.BatteryCharging : BatteryGlyph(batteryPercent);
            return new(title, modeName, glyph, "AccentBrush", DitherStyle.None);
        }

        private static string BatteryGlyph(int? percent) => percent switch
        {
            null => Glyphs.BatteryUnknown,
            >= 95 => Glyphs.BatteryFull,
            >= 80 => Glyphs.BatteryBar6,
            >= 65 => Glyphs.BatteryBar5,
            >= 50 => Glyphs.BatteryBar4,
            >= 35 => Glyphs.BatteryBar3,
            >= 20 => Glyphs.BatteryBar2,
            _ => Glyphs.BatteryBar1
        };

        public static void Shutdown()
        {
            if (_currentToast is null)
                return;

            _currentToast._isShuttingDown = true;
            _currentToast._hideTimer.Stop();
            _currentToast.StopEffect();
            _currentToast.ClearAnimations();
            _currentToast.Close();
            _currentToast = null;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var handle = new WindowInteropHelper(this).Handle;
            int styles = GetWindowLong(handle, GwlExStyle);
            SetWindowLong(handle, GwlExStyle, styles | WsExTransparent | WsExToolWindow | WsExNoActivate);
        }

        protected override void OnClosed(EventArgs e)
        {
            _hideTimer.Stop();
            _hideTimer.Tick -= OnHideTimerTick;
            StopEffect();
            ClearAnimations();
            if (!_isShuttingDown && ReferenceEquals(_currentToast, this))
                _currentToast = null;
            base.OnClosed(e);
        }

        private void ClearAnimations()
        {
            BeginAnimation(OpacityProperty, null);
            ToastSlide.BeginAnimation(TranslateTransform.YProperty, null);
            ToastScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            ToastScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            IconScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            IconScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        }

        private static bool AnimationsAllowed => SystemParameters.ClientAreaAnimation && !Motion.DisabledForSnapshots;

        private void Populate(ToastContent content)
        {
            TitleLabel.Text = content.Title;
            SubtitleLabel.Text = content.Subtitle;
            ModeIcon.Glyph = content.Glyph;
            ModeIcon.SetResourceReference(ForegroundProperty, content.BrushKey);
            IconDisc.SetResourceReference(Shape.FillProperty, content.BrushKey);
            _effectStyle = content.Effect;
            _effectColor = content.Effect == DitherStyle.Streaks
                ? Color.FromRgb(DitherField.ParticleBlue.R, DitherField.ParticleBlue.G, DitherField.ParticleBlue.B)
                : (TryFindResource(content.BrushKey) as SolidColorBrush)?.Color ?? Colors.White;
        }

        /// <summary>Lays out the pill off screen with the effect at time <paramref name="t"/>, for snapshot tests.</summary>
        internal FrameworkElement RenderPreview(ToastContent content, double t)
        {
            Populate(content);
            ToastBorder.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            ToastBorder.Arrange(new Rect(ToastBorder.DesiredSize));
            ToastBorder.UpdateLayout();
            if (PrepareEffectSurface()) RenderEffectFrame(t);
            // The effect image changed visibility and source: lay the pill out again before it is captured.
            ToastBorder.InvalidateMeasure();
            ToastBorder.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            ToastBorder.Arrange(new Rect(ToastBorder.DesiredSize));
            ToastBorder.UpdateLayout();
            return ToastBorder;
        }

        internal void Display(ToastContent content)
        {
            long generation = ++_displayGeneration;
            _hideTimer.Stop();
            bool wasVisible = IsVisible && Opacity > 0.05;
            Populate(content);

            if (!IsVisible)
            {
                Opacity = 0;
                UpdateLayout();
                PositionOnMainWindowMonitor();
                Show();
            }
            UpdateLayout();
            PositionOnMainWindowMonitor();
            StartEffect();

            bool animate = AnimationsAllowed;
            if (!animate)
            {
                ClearAnimations();
                Opacity = 1;
                ToastSlide.Y = 0;
                ToastScale.ScaleX = ToastScale.ScaleY = 1;
                _hideTimer.Start();
                return;
            }

            if (wasVisible)
            {
                // Already on screen (e.g. cycling modes with the Predator key): keep it up and pulse the icon.
                ClearAnimations();
                Opacity = 1;
                ToastSlide.Y = 0;
                ToastScale.ScaleX = ToastScale.ScaleY = 1;
                var pulse = new DoubleAnimationUsingKeyFrames { Duration = new Duration(TimeSpan.FromMilliseconds(260)) };
                pulse.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromPercent(0)));
                pulse.KeyFrames.Add(new EasingDoubleKeyFrame(1.18, KeyTime.FromPercent(0.4), Motion.EaseOut));
                pulse.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromPercent(1), Motion.EaseInOut));
                IconScale.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
                IconScale.BeginAnimation(ScaleTransform.ScaleYProperty, pulse);
                _hideTimer.Start();
                return;
            }

            // Enter: fade in while rising and growing slightly past full size, then settling.
            var back = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 };
            var fadeIn = new DoubleAnimation(0, 1.0, FadeInDuration) { EasingFunction = Motion.EaseOut };
            var rise = new DoubleAnimation(EnterOffsetY, 0, EnterDuration) { EasingFunction = Motion.EaseOut };
            var grow = new DoubleAnimation(EnterScale, 1.0, EnterDuration) { EasingFunction = back };
            fadeIn.Completed += (_, _) =>
            {
                if (IsVisible && generation == _displayGeneration)
                    _hideTimer.Start();
            };
            BeginAnimation(OpacityProperty, fadeIn, HandoffBehavior.SnapshotAndReplace);
            ToastSlide.BeginAnimation(TranslateTransform.YProperty, rise, HandoffBehavior.SnapshotAndReplace);
            ToastScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow, HandoffBehavior.SnapshotAndReplace);
            ToastScale.BeginAnimation(ScaleTransform.ScaleYProperty, grow, HandoffBehavior.SnapshotAndReplace);
        }

        private void OnHideTimerTick(object? sender, EventArgs e)
        {
            _hideTimer.Stop();
            long generation = _displayGeneration;
            if (!AnimationsAllowed)
            {
                StopEffect();
                Hide();
                return;
            }
            var fadeOut = new DoubleAnimation(Opacity, 0, ExitDuration) { EasingFunction = Motion.EaseIn };
            var sink = new DoubleAnimation(ToastSlide.Y, 6.0, ExitDuration) { EasingFunction = Motion.EaseIn };
            var shrink = new DoubleAnimation(ToastScale.ScaleX, 0.96, ExitDuration) { EasingFunction = Motion.EaseIn };
            fadeOut.Completed += (_, _) =>
            {
                if (generation == _displayGeneration && Opacity <= 0.01)
                {
                    ClearAnimations();
                    ToastSlide.Y = 0;
                    ToastScale.ScaleX = ToastScale.ScaleY = 1;
                    StopEffect();
                    Hide();
                }
            };
            BeginAnimation(OpacityProperty, fadeOut, HandoffBehavior.SnapshotAndReplace);
            ToastSlide.BeginAnimation(TranslateTransform.YProperty, sink, HandoffBehavior.SnapshotAndReplace);
            ToastScale.BeginAnimation(ScaleTransform.ScaleXProperty, shrink, HandoffBehavior.SnapshotAndReplace);
            ToastScale.BeginAnimation(ScaleTransform.ScaleYProperty, shrink, HandoffBehavior.SnapshotAndReplace);
        }

        // ---- Animated pixel field behind the pill ----

        private void StartEffect()
        {
            if (!PrepareEffectSurface())
            {
                StopEffect();
                return;
            }
            if (!_effectClock.IsRunning) _effectClock.Restart();
            RenderEffectFrame(AnimationsAllowed ? _effectClock.Elapsed.TotalSeconds : StillFrameSeconds);
            if (AnimationsAllowed && !_renderingHooked)
            {
                CompositionTarget.Rendering += OnRendering;
                _renderingHooked = true;
            }
        }

        // With animations off the field is drawn once, at a moment where it is well developed.
        private const double StillFrameSeconds = 0.8;

        /// <summary>Sizes the effect bitmap to the pill. False (and hidden) when the content has no effect.</summary>
        private bool PrepareEffectSurface()
        {
            if (_effectStyle == DitherStyle.None)
            {
                EffectImage.Visibility = Visibility.Collapsed;
                return false;
            }

            double width = ToastBorder.ActualWidth, height = ToastBorder.ActualHeight;
            int cell = DitherField.CellSize(_effectStyle);
            int cellsX = Math.Max(1, (int)Math.Ceiling(width / cell)), cellsY = Math.Max(1, (int)Math.Ceiling(height / cell));
            if (_effectBitmap is null || _effectBitmap.PixelWidth != cellsX || _effectBitmap.PixelHeight != cellsY)
            {
                _effectBitmap = new WriteableBitmap(cellsX, cellsY, 96, 96, PixelFormats.Bgra32, null);
                _effectPixels = new byte[cellsX * cellsY * 4];
                EffectImage.Source = _effectBitmap;
            }
            EffectImage.Width = width;
            EffectImage.Height = height;
            EffectImage.Clip = new RectangleGeometry(new Rect(0, 0, width, height),
                ToastBorder.CornerRadius.TopLeft, ToastBorder.CornerRadius.TopLeft);
            EffectImage.Visibility = Visibility.Visible;
            return true;
        }

        private void StopEffect()
        {
            if (_renderingHooked)
            {
                CompositionTarget.Rendering -= OnRendering;
                _renderingHooked = false;
            }
            _effectClock.Reset();
        }

        private void OnRendering(object? sender, EventArgs e)
        {
            if (!IsVisible) { StopEffect(); return; }
            RenderEffectFrame(_effectClock.Elapsed.TotalSeconds);
        }

        private void RenderEffectFrame(double t)
        {
            if (_effectBitmap is null || _effectPixels is null) return;
            int w = _effectBitmap.PixelWidth, h = _effectBitmap.PixelHeight;
            DitherField.Render(_effectPixels, w, h, _effectStyle, t,
                _effectColor.R, _effectColor.G, _effectColor.B, DitherField.DefaultOpacity(_effectStyle));
            _effectBitmap.WritePixels(new Int32Rect(0, 0, w, h), _effectPixels, w * 4, 0);
        }

        private void PositionOnMainWindowMonitor()
        {
            nint targetHandle = App.Current?.MainWindow is Window mainWindow
                ? new WindowInteropHelper(mainWindow).Handle
                : nint.Zero;
            if (targetHandle == nint.Zero)
                targetHandle = new WindowInteropHelper(this).Handle;

            nint monitor = MonitorFromWindow(targetHandle, MonitorDefaultToNearest);
            var monitorInfo = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (monitor == nint.Zero || !GetMonitorInfo(monitor, ref monitorInfo))
                return;

            uint dpi = GetDpiForWindow(targetHandle);
            double scale = dpi > 0 ? dpi / 96.0 : 1.0;
            double workLeft = monitorInfo.WorkArea.Left / scale;
            double workTop = monitorInfo.WorkArea.Top / scale;
            double workHeight = (monitorInfo.WorkArea.Bottom - monitorInfo.WorkArea.Top) / scale;
            double workWidth = (monitorInfo.WorkArea.Right - monitorInfo.WorkArea.Left) / scale;

            Left = workLeft + ((workWidth - ActualWidth) / 2.0);
            Top = workTop + workHeight * VerticalCenterFraction - ActualHeight / 2.0;
        }

        private static string GetModeGlyph(byte mode) => mode switch
        {
            0x00 => Glyphs.Quiet,
            0x01 => Glyphs.Balanced,
            0x04 => Glyphs.Performance,
            0x05 => Glyphs.Turbo,
            0x06 => Glyphs.Eco,
            _ => Glyphs.Balanced
        };

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public NativeRect Monitor;
            public NativeRect WorkArea;
            public uint Flags;
        }

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(nint windowHandle, int index);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(nint windowHandle, int index, int newLong);

        [DllImport("user32.dll")]
        private static extern nint MonitorFromWindow(nint windowHandle, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo monitorInfo);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(nint windowHandle);
    }
}
