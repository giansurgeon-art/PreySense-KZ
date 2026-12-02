using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using PreySense.Mode;

namespace PreySense.Frontend.Controls;

/// <summary>
/// Editable fan curve (X = °C, Y = requested %). Edits one fan's point list in place:
/// drag a point (or the lead-in handle at the left edge), double-click empty space to add a point,
/// Delete to remove the selected one, arrow keys to nudge. The line is traced by <see cref="FanCurveMath.Outline"/>,
/// the same math the runtime follows, so the graph shows exactly what the fan will be asked for.
/// </summary>
public sealed class WpfFanCurveControl : FrameworkElement
{
    public const int MinCelsius = FanCurveMath.MinCelsius;
    public const int MaxCelsius = FanCurveMath.MaxCelsius;
    /// <summary><see cref="SelectedIndex"/> value when the lead-in handle is selected.</summary>
    public const int LeadInIndex = -2;

    private static readonly FrameworkPropertyMetadataOptions Render = FrameworkPropertyMetadataOptions.AffectsRender;

    public static readonly DependencyProperty LeadInProperty = DependencyProperty.Register(
        nameof(LeadIn), typeof(int), typeof(WpfFanCurveControl), new FrameworkPropertyMetadata(0, Render));
    public static readonly DependencyProperty InterpolationProperty = DependencyProperty.Register(
        nameof(Interpolation), typeof(FanCurveInterpolation), typeof(WpfFanCurveControl),
        new FrameworkPropertyMetadata(FanCurveInterpolation.Stepped, Render));
    public static readonly DependencyProperty CurrentCelsiusProperty = DependencyProperty.Register(
        nameof(CurrentCelsius), typeof(int?), typeof(WpfFanCurveControl), new FrameworkPropertyMetadata(null, Render));
    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(
        nameof(Accent), typeof(Brush), typeof(WpfFanCurveControl), new FrameworkPropertyMetadata(Brushes.SkyBlue, Render));
    public static readonly DependencyProperty TextBrushProperty = DependencyProperty.Register(
        nameof(TextBrush), typeof(Brush), typeof(WpfFanCurveControl), new FrameworkPropertyMetadata(Brushes.Gray, Render));
    public static readonly DependencyProperty StrongTextBrushProperty = DependencyProperty.Register(
        nameof(StrongTextBrush), typeof(Brush), typeof(WpfFanCurveControl), new FrameworkPropertyMetadata(Brushes.White, Render));
    public static readonly DependencyProperty GridBrushProperty = DependencyProperty.Register(
        nameof(GridBrush), typeof(Brush), typeof(WpfFanCurveControl), new FrameworkPropertyMetadata(Brushes.Gray, Render));
    public static readonly DependencyProperty SurfaceProperty = DependencyProperty.Register(
        nameof(Surface), typeof(Brush), typeof(WpfFanCurveControl), new FrameworkPropertyMetadata(Brushes.Black, Render));
    public static readonly DependencyProperty BubbleBrushProperty = DependencyProperty.Register(
        nameof(BubbleBrush), typeof(Brush), typeof(WpfFanCurveControl), new FrameworkPropertyMetadata(Brushes.DimGray, Render));

    /// <summary>Request below the first point.</summary>
    public int LeadIn { get => (int)GetValue(LeadInProperty); set => SetValue(LeadInProperty, value); }
    public FanCurveInterpolation Interpolation { get => (FanCurveInterpolation)GetValue(InterpolationProperty); set => SetValue(InterpolationProperty, value); }
    /// <summary>Live temperature of this fan's sensor; drawn as a marker with the request it produces.</summary>
    public int? CurrentCelsius { get => (int?)GetValue(CurrentCelsiusProperty); set => SetValue(CurrentCelsiusProperty, value); }
    public Brush Accent { get => (Brush)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public Brush TextBrush { get => (Brush)GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }
    public Brush StrongTextBrush { get => (Brush)GetValue(StrongTextBrushProperty); set => SetValue(StrongTextBrushProperty, value); }
    public Brush GridBrush { get => (Brush)GetValue(GridBrushProperty); set => SetValue(GridBrushProperty, value); }
    public Brush Surface { get => (Brush)GetValue(SurfaceProperty); set => SetValue(SurfaceProperty, value); }
    public Brush BubbleBrush { get => (Brush)GetValue(BubbleBrushProperty); set => SetValue(BubbleBrushProperty, value); }

    /// <summary>Optional minimum RPM for a request, shown in the value bubble (null hides it).</summary>
    public Func<int, int?>? RpmForPercent { get; set; }

    private string RpmSuffix(int percent) =>
        RpmForPercent?.Invoke(percent) is int rpm ? $" · ≥{rpm:N0} RPM" : "";

    private List<FanCurvePoint> _points = new();
    /// <summary>The fan's points (sorted by °C); edited in place.</summary>
    public List<FanCurvePoint> Points
    {
        get => _points;
        set
        {
            _points = value ?? new List<FanCurvePoint>();
            if (_selectedIndex >= _points.Count) _selectedIndex = -1;
            InvalidateVisual();
        }
    }

    private int _selectedIndex = -1;
    /// <summary>-1 none, <see cref="LeadInIndex"/> the lead-in handle, otherwise a point index.</summary>
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            if (value != LeadInIndex && (value < -1 || value >= _points.Count)) value = -1;
            if (_selectedIndex == value) return;
            _selectedIndex = value;
            InvalidateVisual();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool CanAddPoint => _points.Count < FanCurveMath.MaxPointsPerFan;
    public bool CanRemoveSelected => _selectedIndex >= 0 && _points.Count > 1;

    public event EventHandler? Edited;
    public event EventHandler? SelectionChanged;

    private bool _editing, _dragging;
    private Point _dragOrigin;
    private int _dragStartDuty, _dragStartCelsius;
    private int _hoverIndex = -1;

    public WpfFanCurveControl()
    {
        Focusable = true;
        FocusVisualStyle = null;
        Cursor = Cursors.Arrow;
        SetResourceReference(AccentProperty, "AccentBrush");
        SetResourceReference(TextBrushProperty, "TextSecondaryBrush");
        SetResourceReference(StrongTextBrushProperty, "TextPrimaryBrush");
        // SeparatorBrush stays visible in Glass (Border* brushes are cleared there).
        SetResourceReference(GridBrushProperty, "SeparatorBrush");
        SetResourceReference(SurfaceProperty, "WindowBgBrush");
        SetResourceReference(BubbleBrushProperty, "ButtonMainBrush");
    }

    // ── Geometry ────────────────────────────────────────────────────────────────

    private Rect Plot => new(36, 10, Math.Max(1, ActualWidth - 48), Math.Max(1, ActualHeight - 34));

    private double X(double celsius)
    {
        var r = Plot;
        return r.Left + r.Width * (Math.Clamp(celsius, MinCelsius, MaxCelsius) - MinCelsius) / (MaxCelsius - MinCelsius);
    }

    private double Y(double duty)
    {
        var r = Plot;
        return r.Bottom - r.Height * Math.Clamp(duty, 0, 100) / 100.0;
    }

    private Point PointAt(int index) => index == LeadInIndex
        ? new Point(Plot.Left, Y(LeadIn))
        : new Point(X(_points[index].TemperatureC), Y(_points[index].DutyPercent));

    private int XToCelsius(double x)
    {
        var r = Plot;
        double t = r.Width <= 0 ? 0 : (x - r.Left) / r.Width;
        return (int)Math.Round(MinCelsius + Math.Clamp(t, 0, 1) * (MaxCelsius - MinCelsius));
    }

    private int YToDuty(double y)
    {
        var r = Plot;
        double t = r.Height <= 0 ? 0 : (r.Bottom - y) / r.Height;
        return (int)Math.Round(Math.Clamp(t, 0, 1) * 100);
    }

    // ── Bounds (keep °C unique/ascending and the request non-decreasing) ────────

    public static (int Min, int Max) TemperatureBounds(IReadOnlyList<FanCurvePoint> points, int index)
    {
        if (index < 0 || index >= points.Count) return (MinCelsius, MaxCelsius);
        int min = index == 0 ? MinCelsius : points[index - 1].TemperatureC + 1;
        int max = index == points.Count - 1 ? MaxCelsius : points[index + 1].TemperatureC - 1;
        return min > max ? (points[index].TemperatureC, points[index].TemperatureC) : (min, max);
    }

    public static (int Min, int Max) DutyBounds(IReadOnlyList<FanCurvePoint> points, int leadIn, int index)
    {
        if (index == LeadInIndex) return (0, points.Count > 0 ? points[0].DutyPercent : 100);
        if (index < 0 || index >= points.Count) return (0, 100);
        int min = index == 0 ? leadIn : points[index - 1].DutyPercent;
        int max = index == points.Count - 1 ? 100 : points[index + 1].DutyPercent;
        return min > max ? (max, max) : (min, max);
    }

    /// <summary>Sets a point's °C and % within its neighbours; returns whether anything changed.</summary>
    public static bool SetPoint(List<FanCurvePoint> points, int leadIn, int index, int celsius, int duty)
    {
        if (index < 0 || index >= points.Count) return false;
        var (minC, maxC) = TemperatureBounds(points, index);
        var (minD, maxD) = DutyBounds(points, leadIn, index);
        var point = points[index];
        int newC = Math.Clamp(celsius, minC, maxC), newD = Math.Clamp(duty, minD, maxD);
        if (newC == point.TemperatureC && newD == point.DutyPercent) return false;
        point.TemperatureC = newC;
        point.DutyPercent = newD;
        return true;
    }

    /// <summary>
    /// Adds a point at a free °C (the clicked one, or the nearest free one), with its request kept between its
    /// neighbours. Returns the new index, or -1 when the curve is full or no °C is free.
    /// </summary>
    public static int AddPoint(List<FanCurvePoint> points, int leadIn, int celsius, int duty)
    {
        if (points.Count >= FanCurveMath.MaxPointsPerFan) return -1;
        celsius = Math.Clamp(celsius, MinCelsius, MaxCelsius);
        int free = -1;
        for (int offset = 0; offset <= MaxCelsius - MinCelsius && free < 0; offset++)
        {
            foreach (int candidate in new[] { celsius + offset, celsius - offset })
                if (candidate is >= MinCelsius and <= MaxCelsius && !points.Exists(p => p.TemperatureC == candidate))
                { free = candidate; break; }
        }
        if (free < 0) return -1;
        int index = points.FindIndex(p => p.TemperatureC > free);
        if (index < 0) index = points.Count;
        int min = index == 0 ? leadIn : points[index - 1].DutyPercent;
        int max = index == points.Count ? 100 : points[index].DutyPercent;
        points.Insert(index, new FanCurvePoint(free, Math.Clamp(duty, min, Math.Max(min, max))));
        return index;
    }

    // ── Editing API used by the window ──────────────────────────────────────────

    public void RemoveSelected()
    {
        if (!CanRemoveSelected) return;
        int index = _selectedIndex;
        _points.RemoveAt(index);
        _selectedIndex = -1;
        SelectedIndex = Math.Min(index, _points.Count - 1);
        InvalidateVisual();
        Edited?.Invoke(this, EventArgs.Empty);
    }

    private void Commit()
    {
        InvalidateVisual();
        Edited?.Invoke(this, EventArgs.Empty);
    }

    // ── Rendering ───────────────────────────────────────────────────────────────

    private Typeface? _typeface;

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var plot = Plot;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // hit-testable background
        var grid = new Pen(GridBrush, 1);
        grid.Freeze();

        for (int percent = 0; percent <= 100; percent += 20)
        {
            double y = Y(percent);
            dc.DrawLine(grid, new(plot.Left, y), new(plot.Right, y));
            Text(dc, percent + "%", plot.Left - 6, y, TextAlignment.Right, TextBrush, 10);
        }
        // Fixed 10 °C grid: labels never overlap, whatever the points' temperatures.
        for (int celsius = MinCelsius; celsius <= MaxCelsius; celsius += 10)
        {
            double x = X(celsius);
            dc.DrawLine(grid, new(x, plot.Top), new(x, plot.Bottom));
            Text(dc, celsius + "°", x, plot.Bottom + 12, TextAlignment.Center, TextBrush, 10);
        }

        var outline = FanCurveMath.Outline(_points, LeadIn, Interpolation);
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(new Point(X(outline[0].Celsius), Y(outline[0].Duty)), false, false);
            for (int i = 1; i < outline.Count; i++)
                g.LineTo(new Point(X(outline[i].Celsius), Y(outline[i].Duty)), true, true);
        }
        geometry.Freeze();

        // Soft area under the curve.
        var area = new StreamGeometry();
        using (var g = area.Open())
        {
            g.BeginFigure(new Point(X(outline[0].Celsius), plot.Bottom), true, true);
            foreach (var (celsius, duty) in outline) g.LineTo(new Point(X(celsius), Y(duty)), false, true);
            g.LineTo(new Point(X(outline[^1].Celsius), plot.Bottom), false, true);
        }
        area.Freeze();
        var fill = Accent.CloneCurrentValue();
        fill.Opacity = 0.12;
        fill.Freeze();
        dc.DrawGeometry(fill, null, area);

        var line = new Pen(Accent, 2) { LineJoin = PenLineJoin.Round };
        line.Freeze();
        dc.DrawGeometry(null, line, geometry);

        DrawCurrentTemperature(dc, plot);

        // Lead-in handle: a small square on the left edge (the request below the first point).
        bool leadSelected = _selectedIndex == LeadInIndex;
        var lead = PointAt(LeadInIndex);
        double half = leadSelected ? 5 : 4;
        dc.DrawRoundedRectangle(leadSelected ? Accent : Surface, line,
            new Rect(lead.X - half, lead.Y - half, half * 2, half * 2), 2, 2);

        for (int i = 0; i < _points.Count; i++)
        {
            bool selected = i == _selectedIndex;
            double radius = selected ? 6 : i == _hoverIndex ? 5 : 4;
            dc.DrawEllipse(selected ? Accent : Surface, line, PointAt(i), radius, radius);
        }

        // Value bubble on the point being dragged or hovered (or the selected one while focused).
        int bubble = _dragging ? _selectedIndex : _hoverIndex != -1 ? _hoverIndex
            : IsKeyboardFocused ? _selectedIndex : -1;
        if (bubble == LeadInIndex) Bubble(dc, PointAt(LeadInIndex), $"< {FirstCelsius()}° · {LeadIn}%{RpmSuffix(LeadIn)}");
        else if (bubble >= 0 && bubble < _points.Count)
            Bubble(dc, PointAt(bubble),
                $"{_points[bubble].TemperatureC}° · {_points[bubble].DutyPercent}%{RpmSuffix(_points[bubble].DutyPercent)}");
    }

    private int FirstCelsius() => _points.Count > 0 ? _points[0].TemperatureC : MinCelsius;

    private void DrawCurrentTemperature(DrawingContext dc, Rect plot)
    {
        if (CurrentCelsius is not int celsius || celsius <= 0) return;
        double x = X(celsius);
        var dashed = new Pen(StrongTextBrush, 1) { DashStyle = new DashStyle(new double[] { 3, 3 }, 0) };
        dashed.Freeze();
        var marker = StrongTextBrush.CloneCurrentValue();
        marker.Opacity = 0.6;
        marker.Freeze();
        var markerPen = new Pen(marker, 1) { DashStyle = dashed.DashStyle };
        markerPen.Freeze();
        dc.DrawLine(markerPen, new(x, plot.Top), new(x, plot.Bottom));
        int request = FanCurveMath.RequestAt(_points, LeadIn, Interpolation, celsius);
        dc.DrawEllipse(StrongTextBrush, null, new Point(x, Y(request)), 3.5, 3.5);
        Text(dc, $"{celsius}°", x, plot.Top + 6, TextAlignment.Center, StrongTextBrush, 10, bold: true);
    }

    private void Bubble(DrawingContext dc, Point anchor, string text)
    {
        var formatted = Format(text, StrongTextBrush, 11, bold: true);
        double width = formatted.Width + 12, height = formatted.Height + 6;
        double left = Math.Clamp(anchor.X - width / 2, 0, Math.Max(0, ActualWidth - width));
        double top = anchor.Y - height - 10;
        if (top < 0) top = anchor.Y + 10;
        dc.DrawRoundedRectangle(BubbleBrush, null, new Rect(left, top, width, height), 4, 4);
        dc.DrawText(formatted, new Point(left + 6, top + 3));
    }

    private FormattedText Format(string text, Brush brush, double size, bool bold = false)
    {
        _typeface ??= new Typeface((FontFamily?)TryFindResource("MonoFontFamily") ?? new FontFamily("Consolas"),
            FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var face = bold ? new Typeface(_typeface.FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal) : _typeface;
        return new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, size, brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }

    private void Text(DrawingContext dc, string text, double x, double centerY, TextAlignment align, Brush brush,
        double size, bool bold = false)
    {
        var formatted = Format(text, brush, size, bold);
        double left = align switch
        {
            TextAlignment.Right => x - formatted.Width,
            TextAlignment.Center => x - formatted.Width / 2,
            _ => x
        };
        dc.DrawText(formatted, new Point(left, centerY - formatted.Height / 2));
    }

    // ── Input ───────────────────────────────────────────────────────────────────

    private int HitPoint(Point p)
    {
        int hit = -1;
        double best = 12 * 12;
        for (int i = 0; i < _points.Count; i++)
        {
            double d = (p - PointAt(i)).LengthSquared;
            if (d <= best) { hit = i; best = d; }
        }
        if (hit < 0 && (p - PointAt(LeadInIndex)).LengthSquared <= best) hit = LeadInIndex;
        return hit;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (!IsEnabled) return;
        Focus();
        var p = e.GetPosition(this);
        int hit = HitPoint(p);
        if (e.ClickCount == 2 && hit == -1)
        {
            if (Plot.Contains(p))
            {
                int index = AddPoint(_points, LeadIn, XToCelsius(p.X), YToDuty(p.Y));
                if (index >= 0)
                {
                    SelectedIndex = index;
                    Commit();
                }
            }
            e.Handled = true;
            return;
        }
        if (hit == -1)
        {
            SelectedIndex = -1;
            return;
        }
        SelectedIndex = hit;
        _dragOrigin = p;
        _dragStartDuty = hit == LeadInIndex ? LeadIn : _points[hit].DutyPercent;
        _dragStartCelsius = hit == LeadInIndex ? MinCelsius : _points[hit].TemperatureC;
        _editing = true;
        _dragging = false;
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!IsEnabled) { Cursor = Cursors.Arrow; return; }
        var p = e.GetPosition(this);
        if (!IsMouseCaptured || !_editing)
        {
            int hover = HitPoint(p);
            if (hover != _hoverIndex) { _hoverIndex = hover; InvalidateVisual(); }
            Cursor = hover == LeadInIndex ? Cursors.SizeNS : hover >= 0 ? Cursors.SizeAll : Cursors.Arrow;
            return;
        }
        double dx = p.X - _dragOrigin.X, dy = _dragOrigin.Y - p.Y;
        if (!_dragging && Math.Abs(dx) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(dy) < SystemParameters.MinimumVerticalDragDistance)
            return;
        _dragging = true;
        int duty = _dragStartDuty + (int)Math.Round(dy / Plot.Height * 100);
        if (_selectedIndex == LeadInIndex)
        {
            var (min, max) = DutyBounds(_points, LeadIn, LeadInIndex);
            int lead = Math.Clamp(duty, min, max);
            if (lead != LeadIn) { LeadIn = lead; Commit(); }
            else InvalidateVisual();
            return;
        }
        int celsius = XToCelsius(X(_dragStartCelsius) + dx);
        if (SetPoint(_points, LeadIn, _selectedIndex, celsius, duty)) Commit();
        else InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!IsMouseCaptured) return;
        _editing = _dragging = false;
        ReleaseMouseCapture();
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverIndex != -1) { _hoverIndex = -1; InvalidateVisual(); }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        _editing = _dragging = false;
        base.OnLostMouseCapture(e);
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnGotKeyboardFocus(e); InvalidateVisual(); }
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnLostKeyboardFocus(e); InvalidateVisual(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!IsEnabled || _editing) return;
        switch (e.Key)
        {
            case Key.Escape when _selectedIndex != -1:
                SelectedIndex = -1;
                break;
            case Key.Delete or Key.Back when CanRemoveSelected:
                RemoveSelected();
                break;
            case Key.Left or Key.Right when Keyboard.Modifiers == ModifierKeys.None:
                // Move the selection between the lead-in handle and the points.
                int order = _selectedIndex == LeadInIndex ? -1 : _selectedIndex;
                order = e.Key == Key.Left ? Math.Max(-1, order - 1) : Math.Min(_points.Count - 1, order + 1);
                SelectedIndex = order == -1 ? LeadInIndex : order;
                break;
            case Key.Left or Key.Right when Keyboard.Modifiers == ModifierKeys.Shift && _selectedIndex >= 0:
                if (SetPoint(_points, LeadIn, _selectedIndex,
                        _points[_selectedIndex].TemperatureC + (e.Key == Key.Right ? 1 : -1), _points[_selectedIndex].DutyPercent))
                    Commit();
                break;
            case Key.Up or Key.Down when _selectedIndex == LeadInIndex:
                var (min, max) = DutyBounds(_points, LeadIn, LeadInIndex);
                int lead = Math.Clamp(LeadIn + (e.Key == Key.Up ? 1 : -1), min, max);
                if (lead != LeadIn) { LeadIn = lead; Commit(); }
                break;
            case Key.Up or Key.Down when _selectedIndex >= 0:
                if (SetPoint(_points, LeadIn, _selectedIndex, _points[_selectedIndex].TemperatureC,
                        _points[_selectedIndex].DutyPercent + (e.Key == Key.Up ? 1 : -1)))
                    Commit();
                break;
            default:
                return;
        }
        e.Handled = true;
    }
}
