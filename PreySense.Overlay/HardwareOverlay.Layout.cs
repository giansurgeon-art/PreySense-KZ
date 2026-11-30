using PreySense.Core.Configuration;
using System.Drawing;

namespace PreySense.Overlay;

public partial class HardwareOverlay
{
    private float GetScale() => BaseScale * (_scalePercent / 100f);

    private List<int> GetActiveSlotIndices()
    {
        var active = new List<int>(_columnCpu.Length);
        for (int i = 0; i < _columnCpu.Length; i++)
        {
            if (ResolveSlotMetric(i).Metric != "None") active.Add(i);
        }
        return active;
    }

    private int GetSlotsPerRow(int activeCount)
    {
        if (activeCount <= 0) return 1;
        return _orientation == OverlayOrientation.Horizontal && _columns <= 1
            ? activeCount
            : Math.Clamp(_columns, 1, OverlayConfig.MaxMetricSlots);
    }

    private readonly record struct GridCell(int Slot, int Row, int Col);

    /// <summary>A CPU/GPU device name drawn at X, offset from the first text line by OffsetY.</summary>
    private readonly record struct DeviceHeader(string Text, bool IsGpu, float X, int OffsetY);

    private readonly record struct GraphStrip(int Row, Rectangle Bounds);

    private readonly record struct OverlayLayoutMetrics(
        int PadY, int InnerPadY, int EntryGap, int[] RowOffsets, int[] ValueWidths,
        bool ShowFps, bool ShowHeaders, bool ShowLabels, bool VerticalLayout,
        bool SeparateFpsColumn,
        List<GridCell> Cells,
        int[] ColWidths,
        int SlotsPerRow, int RowCount, int LeftX, int ColumnsStartX,
        int DeviceHeaderHeight, int MetricsOriginY,
        Rectangle FpsPanelRect,
        Rectangle TextPanelRect, List<Rectangle> TextPanelRects, int Width, int Height,
        List<DeviceHeader> Headers, List<GraphStrip> GraphStrips, Rectangle Divider,
        bool SingleRow, bool CompactFps)
    {
        public bool SeparateFpsPanel => SeparateFpsColumn && FpsPanelRect.Width > 0 && FpsPanelRect.Height > 0;
    }

    private (string Metric, bool IsGpu) ResolveSlotMetric(int slot)
    {
        string cpu = _columnCpu[slot];
        if (!string.IsNullOrEmpty(cpu) && cpu != "None")
            return (cpu, false);
        string gpu = _columnGpu[slot];
        return (!string.IsNullOrEmpty(gpu) && gpu != "None") ? (gpu, true) : ("None", false);
    }

    /// <summary>"CPU" or "GPU" when every metric in <paramref name="cells"/> belongs to one device; otherwise null.</summary>
    private (string Text, bool IsGpu)? DeviceOf(IEnumerable<GridCell> cells)
    {
        bool hasCpu = false, hasGpu = false;
        foreach (var cell in cells)
        {
            var (metric, isGpu) = ResolveSlotMetric(cell.Slot);
            if (metric == "None") continue;
            if (isGpu) hasGpu = true;
            else hasCpu = true;
        }
        return hasCpu && !hasGpu ? ("CPU", false) : hasGpu && !hasCpu ? ("GPU", true) : null;
    }

    private string CompactFpsText() => _currentFps.ToString();

    /// <summary>
    /// Typical widest reading per metric ('0' = a digit). Columns reserve at least this width so the
    /// overlay keeps its size while values change; a reading beyond it still widens the column.
    /// </summary>
    private static (string Value, string Unit)? StableTemplate(string metric) => metric switch
    {
        "Usage" => ("100", "%"),
        "Temperature" => ("100", "°C"),
        "Clock" or "Effective Clock" => ("0000", "MHz"),
        "Memory Speed" => ("00000", "MHz"),
        "Voltage" => ("0.000", "v"),
        "Power" or "Power Limit" => ("000.0", "W"),
        "Memory" => ("00.0", "GB"),
        "Fan Speed" => ("0000", "RPM"),
        "FPS" => ("000", "FPS"),
        _ => null
    };

    private float _stableWidthScale = -1;
    private readonly Dictionary<string, int> _stableWidths = new(StringComparer.Ordinal);

    /// <summary>Width of the metric's template, drawn with the font's widest digit; 0 when it has none.</summary>
    private int StableWidth(Graphics graphics, string metric)
    {
        if (StableTemplate(metric) is not { } template) return 0;
        if (_stableWidthScale != _lastScale)
        {
            _stableWidths.Clear();
            _stableWidthScale = _lastScale;
        }
        if (_stableWidths.TryGetValue(metric, out int cached)) return cached;

        var format = StringFormat.GenericTypographic;
        char widest = '0';
        float widestW = 0;
        for (char digit = '0'; digit <= '9'; digit++)
        {
            float w = graphics.MeasureString(digit.ToString(), _font!, 1000, format).Width;
            if (w > widestW) { widestW = w; widest = digit; }
        }
        int width = (int)Math.Ceiling(MeasureOrDrawMetric(graphics, (template.Value.Replace('0', widest), template.Unit)));
        _stableWidths[metric] = width;
        return width;
    }

    private OverlayLayoutMetrics ComputeOverlayLayout(float sc)
    {
        int padX = S(sc, BasePadX);
        int padY = S(sc, BasePadY);
        int lineH = S(sc, BaseLineHeight);
        EnsureFonts(sc);
        int innerPadX = S(sc, BaseInnerPadX);
        int innerPadY = S(sc, BaseInnerPadY);
        int innerH = lineH;

        bool showFps = ShouldShowFps();
        bool verticalLayout = _orientation == OverlayOrientation.Vertical;
        int labelColW = 0;
        int entryGap = S(sc, Math.Clamp(_entryGapPixels, 0, 24));
        // Entry gap follows orientation: horizontal between columns, vertical between rows.
        int bandGap = verticalLayout ? entryGap : S(sc, 2);
        var active = GetActiveSlotIndices();

        bool useExplicitGrid = active.Count > 0
            && _slotRows.Length == _columnCpu.Length
            && _slotCols.Length == _columnCpu.Length
            && active.All(s => _slotRows[s].HasValue && _slotCols[s].HasValue);

        int slotsPerRow = GetSlotsPerRow(active.Count);
        var cells = new List<GridCell>(active.Count);
        int maxRow = 0;
        int maxCol = 0;
        for (int pos = 0; pos < active.Count; pos++)
        {
            int slot = active[pos];
            int r = useExplicitGrid ? Math.Max(0, _slotRows[slot]!.Value) : pos / slotsPerRow;
            int c = useExplicitGrid ? Math.Max(0, _slotCols[slot]!.Value) : pos % slotsPerRow;
            cells.Add(new(slot, r, c));
            if (r > maxRow) maxRow = r;
            if (c > maxCol) maxCol = c;
        }

        // Single row: the GPU band moves beside the CPU band, as a second group after a gap.
        bool singleRow = !verticalLayout && _singleRow && maxRow == 1 && cells.Exists(cell => cell.Row == 0);
        int splitCol = 0;
        if (singleRow)
        {
            splitCol = maxCol + 1;
            for (int i = 0; i < cells.Count; i++)
                if (cells[i].Row == 1)
                    cells[i] = cells[i] with { Row = 0, Col = cells[i].Col + splitCol };
            maxRow = 0;
            maxCol = cells.Max(cell => cell.Col);
        }

        int rowCount = active.Count == 0 ? 0 : maxRow + 1;
        int gridCols = active.Count == 0 ? 0 : maxCol + 1;
        if (useExplicitGrid || singleRow) slotsPerRow = Math.Max(1, gridCols);
        // In a single strip the FPS counter is one line of text, so the strip stays one line tall.
        bool compactFps = singleRow && showFps;
        int fpsColW = 0;
        int fpsContentH = 0;
        int rowPanelH = padY * 2 + innerH;
        if (showFps && !compactFps)
        {
            using var glyphs = CreateFpsGlyphs(_fpsBold!);
            RectangleF glyphBounds = glyphs.GetBounds();
            fpsColW = (int)Math.Ceiling(glyphBounds.Width) + S(sc, 8);
            fpsContentH = (int)Math.Ceiling(glyphBounds.Height) + 2 * (padY + innerPadY);
        }
        else if (compactFps)
        {
            fpsContentH = rowPanelH;
        }
        // Headers = CPU/GPU device names; labels = metric short names (optional in vertical).
        // Gap is orientation-axis only: vertical between header/rows, horizontal between columns.
        bool showMetricLabels = verticalLayout && _showLabels;
        // Vertical draws one card: rows sit closer than the header, and the card gets a little air.
        int cardPadY = verticalLayout ? S(sc, 3) : 0;
        int rowGap = verticalLayout ? entryGap / 2 : bandGap;
        int deviceHeaderH = verticalLayout && _showHeaders && cells.Count > 0 ? rowPanelH + bandGap : 0;
        var graphCells = cells.Where(HasGraph).ToList();
        int graphRowHeight = S(sc, GraphHeight) + entryGap;
        var rowHasGraph = new bool[rowCount];
        if (verticalLayout)
            foreach (var cell in graphCells) rowHasGraph[cell.Row] = true;
        var rowOffsets = new int[rowCount];
        int textPanelH = cardPadY + deviceHeaderH;
        for (int r = 0; r < rowCount; r++)
        {
            rowOffsets[r] = textPanelH;
            textPanelH += rowPanelH + (rowHasGraph[r] ? graphRowHeight : 0);
            if (r < rowCount - 1) textPanelH += rowGap;
        }
        textPanelH += cardPadY;

        int[] colWidths = new int[gridCols];
        int[] valueWidths = new int[gridCols];
        // Horizontal: Gap spaces columns. Vertical: Gap spaces rows; columns use a fixed gap.
        int columnGap = S(sc, 10);
        int cellGap = verticalLayout ? columnGap : entryGap;

        int padsX = padX + innerPadX;
        int deviceWidth;
        var format = StringFormat.GenericTypographic;
        lock (MeasureLock)
        {
            Graphics graphics = GetMeasureGraphics();
            int DeviceWidth(string device) => (int)Math.Ceiling(graphics.MeasureString(device, _font!, 1000, format).Width);
            deviceWidth = _showHeaders ? Math.Max(DeviceWidth("CPU"), DeviceWidth("GPU")) : 0;
            if (_showHeaders && !verticalLayout && cells.Count > 0)
                labelColW = deviceWidth;
            if (compactFps)
                fpsColW = Math.Max(StableWidth(graphics, "FPS"),
                    (int)Math.Ceiling(MeasureOrDrawMetric(graphics, (CompactFpsText(), "FPS"))));

            foreach (var cell in cells)
            {
                var (metric, isGpu) = ResolveSlotMetric(cell.Slot);
                if (showMetricLabels)
                {
                    string label = DescriptiveLabel(metric, isGpu);
                    int labelWidth = (int)Math.Ceiling(graphics.MeasureString(label, _font!, 1000, format).Width);
                    labelColW = Math.Max(labelColW, labelWidth);
                }

                int valueWidth = Math.Max(StableWidth(graphics, metric),
                    (int)Math.Ceiling(MeasureOrDrawMetric(graphics, GetMetricText(metric, isGpu))));
                int contentWidth = Math.Max(valueWidth, verticalLayout && _showHeaders ? deviceWidth : 0);
                valueWidths[cell.Col] = Math.Max(valueWidths[cell.Col], contentWidth);
            }
        }

        var inlineGraphColumns = new bool[gridCols];
        if (!verticalLayout)
            foreach (var cell in graphCells) inlineGraphColumns[cell.Col] = true;

        int panelGap = Math.Max(bandGap, S(sc, 4));
        // Vertical: FPS is its own top row. Horizontal: FPS is a left column.
        bool fpsAsRows = verticalLayout && showFps;
        bool separateFpsColumn = showFps && !fpsAsRows;
        int fpsPanelWidth = fpsColW + 2 * padsX;
        int metricsOriginX = separateFpsColumn && rowCount > 0 ? fpsPanelWidth + panelGap : 0;

        int leftX = metricsOriginX + padsX;
        int columnsStartX;
        int metricsContentW;
        int groupStartX = 0; // single row: left edge of the GPU group's panel
        if (verticalLayout)
        {
            // One card: label column, then value columns separated by a fixed column gap.
            columnsStartX = leftX + (labelColW > 0 ? labelColW + columnGap : 0);
            int totalColsWidth = 0;
            for (int c = 0; c < gridCols; c++)
            {
                colWidths[c] = valueWidths[c] + (c < gridCols - 1 ? columnGap : 0);
                totalColsWidth += colWidths[c];
            }
            metricsContentW = (columnsStartX - metricsOriginX) + totalColsWidth + padsX;
        }
        else
        {
            if (labelColW > 0) labelColW += entryGap;
            int totalColsWidth = 0;
            int groupBreak = 2 * padsX + panelGap + labelColW;
            for (int c = 0; c < gridCols; c++)
            {
                bool groupEnd = singleRow && c == splitCol - 1;
                colWidths[c] = valueWidths[c]
                    + (!groupEnd && c < gridCols - 1 && valueWidths[c] > 0 ? cellGap : 0)
                    + (inlineGraphColumns[c] ? S(sc, GraphWidth) + entryGap : 0)
                    + (groupEnd ? groupBreak : 0);
                totalColsWidth += colWidths[c];
                if (groupEnd)
                    groupStartX = leftX + labelColW + totalColsWidth - padsX - labelColW;
            }
            columnsStartX = leftX + labelColW;
            metricsContentW = (columnsStartX - metricsOriginX) + totalColsWidth + padsX;
        }

        int fpsRowH = Math.Max(rowPanelH, fpsContentH);
        int fpsColumnHeight = showFps && !fpsAsRows ? Math.Max(textPanelH, fpsContentH) : textPanelH;
        int metricsOffsetY = (fpsColumnHeight - textPanelH) / 2;
        int fpsBlockH = fpsAsRows && rowCount > 0 ? fpsRowH + bandGap : 0;

        if (rowCount == 0) metricsContentW = 0;
        if (fpsAsRows)
            metricsContentW = Math.Max(metricsContentW, fpsPanelWidth);
        int textPanelW = metricsOriginX + metricsContentW;
        int metricsTop = fpsBlockH + metricsOffsetY;
        var textPanelRect = new Rectangle(metricsOriginX, metricsTop, metricsContentW, textPanelH);

        var fpsPanelRect = Rectangle.Empty;
        if (fpsAsRows)
        {
            fpsPanelRect = new Rectangle(0, 0, textPanelW, fpsRowH);
        }
        else if (showFps)
        {
            fpsPanelRect = new Rectangle(0, 0, fpsPanelWidth, fpsColumnHeight);
        }

        var textPanelRects = new List<Rectangle>();
        var headers = new List<DeviceHeader>();
        var graphStrips = new List<GraphStrip>();
        var divider = Rectangle.Empty;
        if (verticalLayout)
        {
            if (rowCount > 0)
                textPanelRects.Add(textPanelRect);

            int[] colX = new int[gridCols];
            for (int c = 0, x = columnsStartX; c < gridCols; x += colWidths[c], c++)
                colX[c] = x;

            if (deviceHeaderH > 0)
            {
                lock (MeasureLock)
                {
                    Graphics graphics = GetMeasureGraphics();
                    for (int c = 0; c < gridCols; c++)
                    {
                        if (DeviceOf(cells.Where(cell => cell.Col == c)) is not { } device) continue;
                        float w = graphics.MeasureString(device.Text, _font!, 1000, format).Width;
                        // Right-aligned like the values below it.
                        headers.Add(new(device.Text, device.IsGpu, colX[c] + valueWidths[c] - w, cardPadY));
                    }
                }
                if (rowCount > 0)
                {
                    int thickness = Math.Max(1, (int)Math.Round(sc / 2));
                    int dividerY = metricsTop + rowOffsets[0] - bandGap / 2 - thickness / 2;
                    divider = new Rectangle(leftX, dividerY, metricsContentW - 2 * padsX, thickness);
                }
            }

            int graphInsetX = Math.Max(1, padsX / 2);
            foreach (var row in graphCells.Select(cell => cell.Row).Distinct())
            {
                // The next row's text sits below its own top padding, so lean the strip toward the row above.
                int graphY = metricsTop + rowOffsets[row] + rowPanelH + entryGap / 4;
                graphStrips.Add(new(row, new Rectangle(metricsOriginX + graphInsetX, graphY,
                    metricsContentW - 2 * graphInsetX, S(sc, GraphHeight))));
            }
        }
        else if (singleRow)
        {
            int cpuRight = groupStartX - panelGap;
            textPanelRects.Add(new Rectangle(metricsOriginX, metricsTop, cpuRight - metricsOriginX, textPanelH));
            textPanelRects.Add(new Rectangle(groupStartX, metricsTop, textPanelW - groupStartX, textPanelH));
            if (_showHeaders)
            {
                if (DeviceOf(cells.Where(cell => cell.Col < splitCol)) is { } cpu)
                    headers.Add(new(cpu.Text, cpu.IsGpu, leftX, 0));
                if (DeviceOf(cells.Where(cell => cell.Col >= splitCol)) is { } gpu)
                    headers.Add(new(gpu.Text, gpu.IsGpu, groupStartX + padsX, 0));
            }
        }
        else
        {
            for (int r = 0; r < rowCount; r++)
            {
                textPanelRects.Add(new Rectangle(metricsOriginX, metricsTop + rowOffsets[r], metricsContentW,
                    rowPanelH + (rowHasGraph[r] ? graphRowHeight : 0)));
                if (_showHeaders && DeviceOf(cells.Where(cell => cell.Row == r)) is { } device)
                    headers.Add(new(device.Text, device.IsGpu, leftX, rowOffsets[r]));
            }
        }

        int totalW = Math.Max(1, Math.Max(textPanelW, fpsPanelRect.Right));
        int totalH = Math.Max(1, Math.Max(metricsTop + textPanelH, fpsPanelRect.Bottom));

        return new(padY, innerPadY, entryGap, rowOffsets, valueWidths,
            showFps, _showHeaders, showMetricLabels, verticalLayout, showFps, cells,
            colWidths, slotsPerRow, rowCount, leftX, columnsStartX, deviceHeaderH, metricsTop,
            fpsPanelRect, textPanelRect, textPanelRects, totalW, totalH,
            headers, graphStrips, divider, singleRow, compactFps);
    }

    public Size CalculateOverlaySize(int scalePercent)
    {
        float sc = BaseScale * (scalePercent / 100f);
        lock (_telemetryLock)
        {
            var layout = ComputeOverlayLayout(sc);
            return new Size(layout.Width, layout.Height);
        }
    }

    private static int ClampToDisplay(int position, int start, int end, int overlayLength)
    {
        const int margin = 5;
        int minimum = start + margin;
        // An oversized overlay cannot fit; keep its leading edge reachable instead of throwing.
        return Math.Clamp(position, minimum, Math.Max(minimum, end - overlayLength - margin));
    }

    private static int S(float sc, int v) => (int)(v * sc);
    private static string FmtTemp(double? t) => TelemetryText.Format(t, "°C", allowZero: false);
    private static string FmtPow(double? p) => TelemetryText.Format(p, "W", 1);

    private static string FormatFan(int? fan)
    {
        if (fan is null || fan < 0) return "—";
        return fan.Value.ToString();
    }
}
