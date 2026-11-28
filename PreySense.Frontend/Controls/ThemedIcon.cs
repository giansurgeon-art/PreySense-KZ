using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PreySense.Frontend.Controls;

/// <summary>
/// Theme-coloured icon. Set <see cref="Glyph"/> (Material Symbols, see <see cref="Glyphs"/>) or
/// <see cref="Source"/> (legacy image used as a mask). Both render in <see cref="Control.Foreground"/>.
/// </summary>
public sealed class ThemedIcon : Control
{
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

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0) return;

        if (!string.IsNullOrEmpty(Glyph))
        {
            var text = new FormattedText(Glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                GlyphTypeface, size * Glyphs.OpticalScale, Foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            drawingContext.DrawText(text, new Point((ActualWidth - text.Width) / 2, (ActualHeight - text.Height) / 2));
            return;
        }

        if (_cachedMask == null) return;
        drawingContext.PushOpacityMask(_cachedMask);
        drawingContext.DrawRectangle(Foreground, null, new Rect(0, 0, ActualWidth, ActualHeight));
        drawingContext.Pop();
    }
}
