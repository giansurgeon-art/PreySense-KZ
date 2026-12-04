using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace PreySense.Overlay
{
    public partial class HardwareOverlay
    {
        protected override void PerformPaint(PaintEventArgs e)
        {
            lock (_telemetryLock)
            {
                float sc = GetScale();
                var layout = ComputeOverlayLayout(sc);
                int padY = layout.PadY;
                int innerPadY = layout.InnerPadY;
                bool showFps = layout.ShowFps;
                int rowCount = layout.RowCount;
                int leftX = layout.LeftX;
                int columnsStartX = layout.ColumnsStartX;
                int width = layout.Width;
                int totalH = layout.Height;

                if (Size.Width != width || Size.Height != totalH)
                    _size = new Size(width, totalH);

                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                // ClearType assumes an opaque backdrop and corrupts glyph alpha on a layered window.
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                SolidBrush fillBrush = _dragModeActive && _bgAlpha < DragMinAlpha ? _dragBgBrush : _bgBrush;
                if (layout.SeparateFpsPanel)
                    FillRoundedPanel(g, fillBrush, layout.FpsPanelRect, sc);
                foreach (var panelRect in layout.TextPanelRects)
                    FillRoundedPanel(g, fillBrush, panelRect, sc);
                if (layout.SeparateFpsPanel || layout.TextPanelRects.Count > 1)
                    g.ResetClip();

                var font    = _font!;
                var fpsBold = _fpsBold!;
                var sf = StringFormat.GenericTypographic;

                int metricsOriginY = layout.MetricsOriginY;
                int topY = metricsOriginY + padY + innerPadY + 2;
                int textY = topY + (int)Math.Round(sc);

                if (showFps && layout.CompactFps)
                {
                    // Single strip: FPS reads like the other values ("144 FPS"), centered in its panel.
                    var fpsText = (CompactFpsText(), "FPS");
                    Rectangle panel = layout.FpsPanelRect;
                    float fpsW = MeasureOrDrawMetric(g, fpsText);
                    int fpsTextY = panel.Top + (textY - metricsOriginY) + (panel.Height - layout.TextPanelRect.Height) / 2;
                    MeasureOrDrawMetric(g, fpsText, _gpuBrush, new PointF(panel.Left + (panel.Width - fpsW) / 2f, fpsTextY));
                }
                else if (showFps)
                {
                    using var glyphs = CreateFpsGlyphs(fpsBold);
                    RectangleF bounds = glyphs.GetBounds();
                    Rectangle panel = layout.FpsPanelRect;
                    using var translation = new Matrix();
                    translation.Translate(panel.Left + (panel.Width - bounds.Width) / 2f - bounds.Left,
                        panel.Top + (panel.Height - bounds.Height) / 2f - bounds.Top);
                    glyphs.Transform(translation);
                    g.FillPath(_gpuBrush, glyphs);
                }

                // Precompute column X offsets from auto-sized column widths
                int[] colXOffsets = new int[layout.ColWidths.Length];
                int curX = columnsStartX;
                for (int c = 0; c < layout.ColWidths.Length; c++)
                {
                    colXOffsets[c] = curX;
                    curX += layout.ColWidths[c];
                }

                // Headers: CPU/GPU (vertical column titles / horizontal group prefixes).
                // Vertical titles and labels are secondary text, so the values stay the brightest thing.
                foreach (var header in layout.Headers)
                {
                    var brush = layout.VerticalLayout
                        ? (header.IsGpu ? _gpuMutedBrush : _cpuMutedBrush)
                        : (header.IsGpu ? _gpuBrush : _cpuBrush);
                    g.DrawString(header.Text, font, brush, new PointF(header.X, textY + header.OffsetY), sf);
                }
                if (!layout.Divider.IsEmpty)
                    g.FillRectangle(_dividerBrush, layout.Divider);

                if (layout.ShowLabels)
                {
                    for (int r = 0; r < rowCount; r++)
                    {
                        string? metricLabel = null;
                        bool metricIsGpu = false;
                        foreach (var cell in layout.Cells)
                        {
                            if (cell.Row != r) continue;
                            var (m, isGpu) = ResolveSlotMetric(cell.Slot);
                            if (m == "None") continue;
                            metricLabel = DescriptiveLabel(m, isGpu);
                            metricIsGpu = isGpu;
                            break;
                        }
                        if (string.IsNullOrEmpty(metricLabel)) continue;
                        g.DrawString(metricLabel, font, metricIsGpu ? _gpuMutedBrush : _cpuMutedBrush,
                            new PointF(leftX, textY + layout.RowOffsets[r]), sf);
                    }
                }

                // Metric values: right-aligned in vertical columns, left-aligned in horizontal columns.
                foreach (var cell in layout.Cells)
                {
                    int bandOffsetY = layout.RowOffsets[cell.Row];
                    int bandTextY = textY + bandOffsetY;
                    int cellX = colXOffsets[cell.Col];
                    var (metric, isGpu) = ResolveSlotMetric(cell.Slot);
                    var brush = isGpu ? _gpuBrush : _cpuBrush;
                    var metricText = GetMetricText(metric, isGpu);
                    float drawX = cellX;
                    if (layout.VerticalLayout)
                    {
                        float valueW = MeasureOrDrawMetric(g, metricText);
                        drawX = cellX + layout.ValueWidths[cell.Col] - valueW;
                    }
                    MeasureOrDrawMetric(g, metricText, brush, new PointF(drawX, bandTextY));
                    if (!layout.VerticalLayout && HasGraph(cell))
                    {
                        int graphX = cellX + layout.ValueWidths[cell.Col] + layout.EntryGap;
                        int graphHeight = S(sc, InlineGraphHeight);
                        int graphY = metricsOriginY + bandOffsetY + padY + (S(sc, BaseLineHeight) - graphHeight) / 2;
                        var graphBounds = new Rectangle(graphX, graphY,
                            S(sc, GraphWidth), graphHeight);
                        DrawGraph(g, graphBounds, [cell], fillBrush, sc);
                    }
                }

                foreach (var strip in layout.GraphStrips)
                    DrawGraph(g, strip.Bounds, layout.Cells.Where(cell => cell.Row == strip.Row && HasGraph(cell)), fillBrush, sc);
            }
        }

        private static string DescriptiveLabel(string metric, bool gpu) => (gpu, metric) switch
        {
            (_, "None") => "",
            (_, "Usage") => "Usg",
            (_, "Temperature") => "Tmp",
            (_, "Clock") or (false, "Effective Clock") => "Clk",
            (_, "Voltage") => "Vlt",
            (_, "Power") => "Pwr",
            (_, "Power Limit") => "Lmt",
            (_, "Throttle Reason") or (_, "PerfCap Reason") => "Cap",
            (false, "Memory") => "RAM",
            (true, "Memory") => "VRAM",
            (_, "Memory Speed") => "MClk",
            (_, "Fan Speed") => "Fan",
            _ => metric.Length <= 4 ? metric : metric[..3]
        };

        private void FillRoundedPanel(Graphics g, SolidBrush fillBrush, Rectangle rect, float sc)
        {
            g.ResetClip();
            int radius = Math.Min(S(sc, _cornerRadius), Math.Min(rect.Width, rect.Height) / 2);
            if (radius > 0)
            {
                g.FillRoundedRectangle(fillBrush, rect, radius);
                _clipPath.Reset();
                int diameter = Math.Max(1, radius * 2);
                _clipPath.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
                _clipPath.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
                _clipPath.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
                _clipPath.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
                _clipPath.CloseAllFigures();
                g.SetClip(_clipPath);
            }
            else
            {
                g.FillRectangle(fillBrush, rect);
                g.SetClip(rect);
            }

            if (_showBackgroundShading)
            {
                g.FillRectangle(_topGlowBrush, rect.X + 1, rect.Y + 1, rect.Width - 2, Math.Max(1, rect.Height / 3));
                g.FillRectangle(_bottomGlowBrush, rect.X + 1, rect.Bottom - Math.Max(2, rect.Height / 4), rect.Width - 2, Math.Max(2, rect.Height / 4));
            }
        }

        private void EnsureFonts(float sc)
        {
            if (sc == _lastScale) return;
            ClearMeasuredTextWidths();
            _font?.Dispose();
            _rpmFont?.Dispose();
            _unitFont?.Dispose();
            _fpsBold?.Dispose();
            _font = new Font("Bahnschrift SemiBold", BaseFontSize * sc, FontStyle.Regular, GraphicsUnit.Pixel);
            _rpmFont = new Font("Bahnschrift", BaseRpmFontSize * sc, FontStyle.Regular, GraphicsUnit.Pixel);
            _unitFont = new Font("Bahnschrift SemiBold", (BaseFontSize - 1f) * sc, FontStyle.Regular, GraphicsUnit.Pixel);
            _fpsBold = new Font("Bahnschrift", (BaseLineHeight * 2 + BaseLineSpacing) * sc / 1.15f, FontStyle.Bold, GraphicsUnit.Pixel);
            _lastScale = sc;
        }

        private GraphicsPath CreateFpsGlyphs(Font font)
        {
            using var family = font.FontFamily;
            var glyphs = new GraphicsPath(FillMode.Winding);
            glyphs.AddString(_currentFps.ToString(), family, (int)font.Style, font.Size, PointF.Empty,
                StringFormat.GenericTypographic);
            return glyphs;
        }

        private static (string Value, string Unit) GetMetricText(string metric, bool gpu)
        {
            if (metric == "Fan Speed")
            {
                string speed = FormatFan(gpu ? HardwareControl.gpuFanRPM : HardwareControl.cpuFanRPM);
                return (speed, speed == "—" ? "" : "RPM");
            }

            int? memoryMb = gpu ? HardwareControl.vramUsedMb : HardwareControl.ramUsedMb;
            string text = metric switch
            {
                "Usage" => TelemetryText.Format(gpu ? HardwareControl.gpuUsage : HardwareControl.cpuUsage, "%"),
                "Temperature" => FmtTemp(gpu ? HardwareControl.gpuTemp : HardwareControl.cpuTemp),
                "Clock" => TelemetryText.Format(gpu ? HardwareControl.gpuActiveMhz : null, "MHz"),
                "Effective Clock" => TelemetryText.Format(gpu ? null : HardwareControl.cpuEffectiveMhz, "MHz"),
                "Power Limit" => FmtPow(gpu ? HardwareControl.gpuPowerLimit : HardwareControl.cpuPl1Watts),
                "PerfCap Reason" or "Throttle Reason" => gpu
                    ? GpuThrottleReasonText.Format(HardwareControl.gpuThrottleReasons)
                    : CpuThrottleReasonText.Format(HardwareControl.cpuThrottleReasons),
                "Voltage" => TelemetryText.Format(gpu ? HardwareControl.gpuVoltage : HardwareControl.cpuVoltage, "v", 3),
                "Power" => FmtPow(gpu ? HardwareControl.gpuPower : HardwareControl.cpuPower),
                "Memory" => TelemetryText.Format(memoryMb / 1024.0, "GB", 1),
                "Memory Speed" => TelemetryText.Format(gpu ? HardwareControl.vramSpeedMhz : HardwareControl.ramSpeedMhz, "MHz"),
                _ => ""
            };

            string unit = metric switch
            {
                "Usage" => "%",
                "Temperature" => "°C",
                "Clock" or "Effective Clock" or "Memory Speed" => "MHz",
                "Power" or "Power Limit" => "W",
                "Voltage" => "v",
                "Memory" => "GB",
                _ => ""
            };
            return unit.Length > 0 && text.EndsWith(unit, StringComparison.Ordinal)
                ? (text[..^unit.Length].TrimEnd(), unit)
                : (text, "");
        }

        private float MeasureOrDrawMetric(Graphics g, (string Value, string Unit) text, Brush? brush = null,
            PointF origin = default)
        {
            var format = StringFormat.GenericTypographic;
            float valueWidth = g.MeasureString(text.Value, _font!, 1000, format).Width;
            if (brush != null)
                g.DrawString(text.Value, _font!, brush, origin, format);

            if (text.Unit.Length == 0) return valueWidth;

            bool rpm = text.Unit == "RPM";
            var unitFont = rpm ? _rpmFont! : _unitFont!;
            float unitOffset = valueWidth + (rpm ? 2f * _lastScale : 0.5f * _font!.Size / 11f);
            if (brush != null)
                g.DrawString(text.Unit, unitFont, brush, new PointF(origin.X + unitOffset, origin.Y), format);

            return unitOffset + MeasureCachedTextWidth(g, text.Unit, unitFont);
        }

        // Units, labels and headers repeat every paint; values change and are measured fresh.
        private readonly System.Collections.Generic.Dictionary<(Font Font, string Text), float> _measuredTextWidths = new();

        private float MeasureCachedTextWidth(Graphics g, string text, Font font)
        {
            lock (_measuredTextWidths)
            {
                if (_measuredTextWidths.TryGetValue((font, text), out float cached)) return cached;
                if (_measuredTextWidths.Count >= 64) _measuredTextWidths.Clear();
                float width = g.MeasureString(text, font, 1000, StringFormat.GenericTypographic).Width;
                _measuredTextWidths[(font, text)] = width;
                return width;
            }
        }

        private void ClearMeasuredTextWidths()
        {
            lock (_measuredTextWidths) _measuredTextWidths.Clear();
        }

        private static readonly object MeasureLock = new();
        private static Bitmap? _measureBitmap;
        private static Graphics? _measureGraphics;

        private static Graphics GetMeasureGraphics()
        {
            if (_measureGraphics != null) return _measureGraphics;
            _measureBitmap = new Bitmap(1, 1);
            _measureGraphics = Graphics.FromImage(_measureBitmap);
            _measureGraphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            return _measureGraphics;
        }

    }
}
