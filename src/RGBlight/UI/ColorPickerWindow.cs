using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using RGBlight.Core;

namespace RGBlight.UI;

/// <summary>
/// Compact HSV color picker popup: saturation/value square, hue bar, presets and hex input.
/// Changes are reported live (so the hardware previews the color); Esc reverts, Enter or clicking away keeps it.
/// </summary>
public sealed class ColorPickerWindow : Window
{
    private static readonly string[] Presets =
    {
        "#FF0000", "#FF4000", "#FF8A00", "#FFD000", "#A0FF00", "#00FF40", "#00FFC0", "#00C8FF",
        "#0060FF", "#3A00FF", "#8A00FF", "#FF00C8", "#FF0060", "#FFFFFF", "#FFB070", "#70B0FF",
    };

    private readonly Action<Rgb> _onChange;
    private readonly Rgb _initial;
    private double _h, _s, _v;
    private bool _committed, _updating;

    private readonly Border _sv = new() { Width = 236, Height = 150, CornerRadius = new CornerRadius(6), ClipToBounds = true };
    private readonly Ellipse _svThumb = new() { Width = 14, Height = 14, Stroke = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false };
    private readonly Canvas _svCanvas = new() { Width = 236, Height = 150 };
    private readonly Border _hue = new() { Width = 236, Height = 14, CornerRadius = new CornerRadius(7), Margin = new Thickness(0, 10, 0, 0) };
    private readonly Canvas _hueCanvas = new() { Width = 236, Height = 14 };
    private readonly Border _hueThumb = new() { Width = 8, Height = 18, CornerRadius = new CornerRadius(3), BorderBrush = Brushes.White, BorderThickness = new Thickness(2), IsHitTestVisible = false };
    private readonly Border _swatch = new() { Width = 36, Height = 28, CornerRadius = new CornerRadius(5) };
    private readonly TextBox _hex = new() { Width = 110, Margin = new Thickness(8, 0, 0, 0), VerticalContentAlignment = VerticalAlignment.Center };

    public Rgb Result { get; private set; }

    private ColorPickerWindow(Rgb initial, Action<Rgb> onChange)
    {
        _initial = initial;
        _onChange = onChange;
        Result = initial;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        ShowInTaskbar = false;
        Topmost = true;

        var hueGrad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        for (int i = 0; i <= 6; i++) hueGrad.GradientStops.Add(new GradientStop(Rgb.FromHsv(i / 6.0, 1, 1).ToMedia(), i / 6.0));
        _hue.Background = hueGrad;
        _hueCanvas.Children.Add(_hueThumb);
        _hue.Child = _hueCanvas;

        // SV square = hue color, overlaid with white→transparent (left→right) and transparent→black (top→bottom)
        var svGrid = new Grid();
        svGrid.Children.Add(new Rectangle { Fill = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0) });
        svGrid.Children.Add(new Rectangle { Fill = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90) });
        svGrid.Children.Add(_svCanvas);
        _svCanvas.Children.Add(_svThumb);
        _sv.Child = svGrid;

        var presets = new WrapPanel { Width = 240, Margin = new Thickness(0, 10, 0, 0) };
        foreach (var p in Presets)
        {
            var c = Rgb.FromHex(p);
            var b = new Border { Width = 22, Height = 22, Margin = new Thickness(0, 0, 8, 6), CornerRadius = new CornerRadius(11), Background = MediaColors.Brush(c), Cursor = Cursors.Hand, ToolTip = p };
            b.MouseLeftButtonDown += (_, _) => SetRgb(c);
            presets.Children.Add(b);
        }

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        row.Children.Add(_swatch);
        row.Children.Add(_hex);
        var ok = new Wpf.Ui.Controls.Button { Content = L.T("Tamam"), Appearance = Wpf.Ui.Controls.ControlAppearance.Primary, Margin = new Thickness(8, 0, 0, 0) };
        ok.Click += (_, _) => Commit();
        row.Children.Add(ok);

        var panel = new StackPanel();
        panel.Children.Add(_sv);
        panel.Children.Add(_hue);
        panel.Children.Add(presets);
        panel.Children.Add(row);
        Content = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(36, 36, 42)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14),
            Child = panel,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.5 },
            Margin = new Thickness(16),
        };

        _svCanvas.MouseLeftButtonDown += (_, e) => { _svCanvas.CaptureMouse(); PickSv(e.GetPosition(_svCanvas)); };
        _svCanvas.MouseMove += (_, e) => { if (_svCanvas.IsMouseCaptured) PickSv(e.GetPosition(_svCanvas)); };
        _svCanvas.MouseLeftButtonUp += (_, _) => _svCanvas.ReleaseMouseCapture();
        _svCanvas.Background = Brushes.Transparent;
        _hueCanvas.Background = Brushes.Transparent;
        _hueCanvas.MouseLeftButtonDown += (_, e) => { _hueCanvas.CaptureMouse(); PickHue(e.GetPosition(_hueCanvas)); };
        _hueCanvas.MouseMove += (_, e) => { if (_hueCanvas.IsMouseCaptured) PickHue(e.GetPosition(_hueCanvas)); };
        _hueCanvas.MouseLeftButtonUp += (_, _) => _hueCanvas.ReleaseMouseCapture();
        _hex.TextChanged += (_, _) =>
        {
            if (_updating) return;
            var t = _hex.Text.Trim().TrimStart('#');
            if (t.Length == 6 && uint.TryParse(t, System.Globalization.NumberStyles.HexNumber, null, out _)) SetRgb(Rgb.FromHex(t), updateText: false);
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { Result = _initial; _onChange?.Invoke(_initial); _committed = true; Close(); }
            else if (e.Key == Key.Enter) Commit();
        };
        Deactivated += (_, _) => { if (!_committed) Commit(); };

        SetRgb(initial);
    }

    /// <summary>Shows the picker next to the mouse. <paramref name="onChange"/> fires on every change.</summary>
    public static Rgb Pick(Window owner, Rgb initial, Action<Rgb> onChange)
    {
        var w = new ColorPickerWindow(initial, onChange) { Owner = owner, WindowStartupLocation = WindowStartupLocation.Manual };
        var p = owner != null ? Mouse.GetPosition(owner) : new Point(200, 200);
        var screen = owner != null ? owner.PointToScreen(p) : p;
        var src = PresentationSource.FromVisual(owner);
        double sx = src?.CompositionTarget?.TransformFromDevice.M11 ?? 1, sy = src?.CompositionTarget?.TransformFromDevice.M22 ?? 1;
        w.Left = screen.X * sx - 40;
        w.Top = screen.Y * sy - 40;
        w.ShowDialog();
        return w.Result;
    }

    private void Commit()
    {
        if (_committed) return;
        _committed = true;
        _onChange?.Invoke(Result);
        Close();
    }

    private void PickSv(Point p)
    {
        _s = Math.Clamp(p.X / _svCanvas.Width, 0, 1);
        _v = 1 - Math.Clamp(p.Y / _svCanvas.Height, 0, 1);
        Apply();
    }

    private void PickHue(Point p)
    {
        _h = Math.Clamp(p.X / _hueCanvas.Width, 0, 0.999);
        Apply();
    }

    private void SetRgb(Rgb c, bool updateText = true)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        _v = max;
        _s = max == 0 ? 0 : d / max;
        if (d > 0)
        {
            double h = max == r ? (g - b) / d % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
            _h = (h / 6 + 1) % 1;
        }
        Apply(updateText);
    }

    private void Apply(bool updateText = true)
    {
        var c = Rgb.FromHsv(_h, _s, _v);
        Result = c;
        _sv.Background = new SolidColorBrush(Rgb.FromHsv(_h, 1, 1).ToMedia());
        Canvas.SetLeft(_svThumb, _s * _svCanvas.Width - 7);
        Canvas.SetTop(_svThumb, (1 - _v) * _svCanvas.Height - 7);
        Canvas.SetLeft(_hueThumb, _h * _hueCanvas.Width - 4);
        Canvas.SetTop(_hueThumb, -2);
        _swatch.Background = MediaColors.Brush(c);
        if (updateText) { _updating = true; _hex.Text = c.ToHex(); _updating = false; }
        _onChange?.Invoke(c);
    }
}
