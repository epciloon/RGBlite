using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using RGBlight.Core;

namespace RGBlight.UI;

public static class MediaColors
{
    public static Color ToMedia(this Rgb c) => Color.FromRgb(c.R, c.G, c.B);
    public static Rgb ToRgb(this Color c) => new(c.R, c.G, c.B);
    public static SolidColorBrush Brush(Rgb c, byte alpha = 255)
    {
        var b = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
        b.Freeze();
        return b;
    }
}

/// <summary>
/// Small animated strip that shows what an effect looks like (used in effect and theme cards).
/// Renders the effect along x as a row of soft glowing dots.
/// </summary>
public sealed class EffectPreview : FrameworkElement
{
    private static readonly Stopwatch Clock = Stopwatch.StartNew();

    public static readonly DependencyProperty SpecProperty = DependencyProperty.Register(
        nameof(Spec), typeof(EffectSpec), typeof(EffectPreview),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DotsProperty = DependencyProperty.Register(
        nameof(Dots), typeof(int), typeof(EffectPreview), new FrameworkPropertyMetadata(24, FrameworkPropertyMetadataOptions.AffectsRender));

    public EffectSpec Spec { get => (EffectSpec)GetValue(SpecProperty); set => SetValue(SpecProperty, value); }
    public int Dots { get => (int)GetValue(DotsProperty); set => SetValue(DotsProperty, value); }

    private long _lastFrame;

    public EffectPreview()
    {
        Height = 18;
        IsHitTestVisible = false;
        Loaded += (_, _) => CompositionTarget.Rendering += OnFrame;
        Unloaded += (_, _) => CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object sender, EventArgs e)
    {
        long now = Clock.ElapsedMilliseconds;
        if (now - _lastFrame < 50 || !IsVisible) return; // ~20 fps is plenty for previews
        _lastFrame = now;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var spec = Spec;
        double w = ActualWidth, h = ActualHeight;
        if (spec == null || w <= 0 || h <= 0) return;
        int n = Math.Max(4, Dots);
        double t = Clock.Elapsed.TotalSeconds;
        double step = w / n, r = Math.Min(step, h) * 0.32;
        for (int i = 0; i < n; i++)
        {
            float x = (float)(100.0 * (i + 0.5) / n);
            var c = Effects.Render(spec, t, x, 30f, i * 7919);
            var center = new Point(step * (i + 0.5), h / 2);
            if (c.R + c.G + c.B > 30)
            {
                var glow = new RadialGradientBrush(Color.FromArgb(150, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B));
                glow.Freeze();
                dc.DrawEllipse(glow, null, center, r * 2.4, r * 2.4);
            }
            dc.DrawEllipse(MediaColors.Brush(c.R + c.G + c.B < 30 ? new Rgb(40, 40, 46) : c), null, center, r, r);
        }
    }
}
