using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PreySense.Frontend.Controls;

/// <summary>
/// Theme-coloured icon. Set one of: <see cref="Glyph"/> (Fluent icon font, see <see cref="Glyphs"/>),
/// <see cref="Data"/> (outline geometry on a 24 px grid, stroked like Fluent icons), or
/// <see cref="Source"/> (legacy image used as a mask). All render in <see cref="Control.Foreground"/>.
/// </summary>
public sealed class ThemedIcon : Control
{
    private const double DesignSize = 24.0;
    private const double DesignStroke = 1.5;

    static ThemedIcon()
    {
        ForegroundProperty.OverrideMetadata(typeof(ThemedIcon),
            new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));
    }

    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
        nameof(Source), typeof(ImageSource), typeof(ThemedIcon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnSourceChanged));

    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(string), typeof(ThemedIcon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
        nameof(Data), typeof(Geometry), typeof(ThemedIcon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Typeface GlyphTypeface = new(Glyphs.FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private ImageBrush? _cachedMask;

    private static void OnSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var icon = (ThemedIcon)d;
        if (e.NewValue is ImageSource source)
        {
            if (source.CanFreeze && !source.IsFrozen) source.Freeze();
            var brush = new ImageBrush(source) { Stretch = Stretch.Uniform };
            if (brush.CanFreeze) brush.Freeze();
            icon._cachedMask = brush;
        }
        else
        {
            icon._cachedMask = null;
        }
    }

    public ImageSource? Source
    {
        get => (ImageSource?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    /// <summary>A character from <see cref="Glyphs"/>.</summary>
    public string? Glyph
    {
        get => (string?)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    /// <summary>Outline geometry designed on a 24 × 24 grid.</summary>
    public Geometry? Data
    {
        get => (Geometry?)GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0) return;

        if (!string.IsNullOrEmpty(Glyph))
        {
            var text = new FormattedText(Glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                GlyphTypeface, size, Foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            drawingContext.DrawText(text, new Point((ActualWidth - text.Width) / 2, (ActualHeight - text.Height) / 2));
            return;
        }

        if (Data != null)
        {
            double scale = size / DesignSize;
            var pen = new Pen(Foreground, DesignStroke)
            {
                StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round
            };
            drawingContext.PushTransform(new TranslateTransform((ActualWidth - size) / 2, (ActualHeight - size) / 2));
            drawingContext.PushTransform(new ScaleTransform(scale, scale));
            drawingContext.DrawGeometry(null, pen, Data);
            drawingContext.Pop();
            drawingContext.Pop();
            return;
        }

        if (_cachedMask == null) return;
        drawingContext.PushOpacityMask(_cachedMask);
        drawingContext.DrawRectangle(Foreground, null, new Rect(0, 0, ActualWidth, ActualHeight));
        drawingContext.Pop();
    }
}
