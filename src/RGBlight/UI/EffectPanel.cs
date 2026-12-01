using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RGBlight.Core;
using WpfUi = Wpf.Ui.Controls;

namespace RGBlight.UI;

/// <summary>
/// Effect gallery (cards with live previews) + parameters (colors and sliders) for one <see cref="EffectSpec"/>.
/// Edits the spec in place under <see cref="Engine.Sync"/> and raises <see cref="Changed"/>.
/// </summary>
public sealed class EffectPanel : UserControl
{
    private readonly WrapPanel _gallery = new() { Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBlock _desc = new() { TextWrapping = TextWrapping.Wrap, Opacity = 0.7, Margin = new Thickness(2, 2, 2, 10), FontSize = 12 };
    private readonly StackPanel _colorsSection = new();
    private readonly WrapPanel _colors = new();
    private readonly StackPanel _params = new();
    private readonly Dictionary<EffectType, Border> _cards = new();
    private EffectSpec _spec;
    private bool _loading;

    public event Action Changed;

    public EffectPanel()
    {
        foreach (var info in EffectCatalog.All) _gallery.Children.Add(MakeCard(info));

        _colorsSection.Children.Add(SectionLabel("Renkler"));
        _colorsSection.Children.Add(_colors);

        var root = new StackPanel();
        root.Children.Add(_gallery);
        root.Children.Add(_desc);
        root.Children.Add(_colorsSection);
        root.Children.Add(_params);
        Content = root;
    }

    public static TextBlock SectionLabel(string text) => new()
    {
        Text = text, FontSize = 12, FontWeight = FontWeights.SemiBold, Opacity = 0.75, Margin = new Thickness(2, 6, 0, 6),
    };

    private Border MakeCard(EffectInfo info)
    {
        var preview = new EffectPreview { Spec = PreviewSpec(info), Dots = 10, Height = 14, Margin = new Thickness(0, 0, 0, 6) };
        var stack = new StackPanel();
        stack.Children.Add(preview);
        stack.Children.Add(new TextBlock { Text = info.Name, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis });
        var card = new Border
        {
            Width = 98, Padding = new Thickness(8, 8, 8, 7), Margin = new Thickness(0, 0, 6, 6),
            CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.5), Cursor = Cursors.Hand,
            Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
            BorderBrush = Brushes.Transparent, Child = stack, ToolTip = info.Description,
        };
        card.MouseLeftButtonUp += (_, _) => SelectType(info.Type);
        _cards[info.Type] = card;
        return card;
    }

    private static EffectSpec PreviewSpec(EffectInfo info) => new()
    {
        Type = info.Type, Colors = info.DefaultColors.ToList(), Speed = 1.2, Scale = 1, Angle = 0,
    };

    public void Bind(EffectSpec spec)
    {
        _spec = spec;
        IsEnabled = spec != null;
        if (spec == null) return;
        _loading = true;
        try { Refresh(); }
        finally { _loading = false; }
    }

    private void Refresh()
    {
        var info = EffectCatalog.Get(_spec.Type);
        foreach (var (t, card) in _cards)
        {
            bool sel = t == _spec.Type;
            card.BorderBrush = sel ? (Brush)TryFindResource("SystemAccentColorPrimaryBrush") ?? Brushes.DodgerBlue : Brushes.Transparent;
            card.Background = new SolidColorBrush(Color.FromArgb(sel ? (byte)36 : (byte)20, 255, 255, 255));
        }
        _desc.Text = info.Description;
        RebuildColors(info);
        RebuildParams(info);
    }

    private void SelectType(EffectType t)
    {
        if (_spec == null || _spec.Type == t) return;
        lock (Engine.Sync) EffectCatalog.ChangeType(_spec, t);
        _loading = true;
        try { Refresh(); } finally { _loading = false; }
        Changed?.Invoke();
    }

    private void RebuildColors(EffectInfo info)
    {
        _colors.Children.Clear();
        _colorsSection.Visibility = info.MaxColors > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (info.MaxColors == 0) return;

        for (int i = 0; i < _spec.Colors.Count; i++)
        {
            int idx = i;
            var sw = new Border
            {
                Width = 34, Height = 34, Margin = new Thickness(0, 0, 8, 8), CornerRadius = new CornerRadius(17),
                Background = MediaColors.Brush(Rgb.FromHex(_spec.Colors[i])), Cursor = Cursors.Hand,
                BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), BorderThickness = new Thickness(1.5),
                ToolTip = _spec.Colors.Count > info.MinColors ? "Tıkla: değiştir · Sağ tık: kaldır" : "Tıkla: değiştir",
            };
            sw.MouseLeftButtonUp += (_, _) => EditColor(idx, sw);
            sw.MouseRightButtonUp += (_, _) =>
            {
                if (_spec.Colors.Count <= Math.Max(1, info.MinColors)) return;
                lock (Engine.Sync) _spec.Colors.RemoveAt(idx);
                RebuildColors(info);
                Changed?.Invoke();
            };
            _colors.Children.Add(sw);
        }
        if (_spec.Colors.Count < info.MaxColors)
        {
            var add = new WpfUi.Button
            {
                Icon = new WpfUi.SymbolIcon(WpfUi.SymbolRegular.Add24), Width = 34, Height = 34, Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 8, 8), ToolTip = "Renk ekle",
            };
            add.Click += (_, _) =>
            {
                var last = Rgb.FromHex(_spec.Colors.LastOrDefault() ?? "#FFFFFF");
                lock (Engine.Sync) _spec.Colors.Add(last.ToHex());
                RebuildColors(info);
                Changed?.Invoke();
                EditColor(_spec.Colors.Count - 1, (Border)_colors.Children[_spec.Colors.Count - 1]);
            };
            _colors.Children.Add(add);
        }
    }

    private void EditColor(int idx, Border swatch)
    {
        var initial = Rgb.FromHex(_spec.Colors[idx]);
        ColorPickerWindow.Pick(Window.GetWindow(this), initial, c =>
        {
            lock (Engine.Sync) { if (idx < _spec.Colors.Count) _spec.Colors[idx] = c.ToHex(); }
            swatch.Background = MediaColors.Brush(c);
            Changed?.Invoke();
        });
    }

    private void RebuildParams(EffectInfo info)
    {
        _params.Children.Clear();
        foreach (var p in info.Params)
        {
            var value = new TextBlock { FontSize = 12, Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Right };
            var header = new Grid { Margin = new Thickness(2, 6, 2, 0) };
            header.Children.Add(new TextBlock { Text = p.Label, FontSize = 12, FontWeight = FontWeights.SemiBold, Opacity = 0.75 });
            header.Children.Add(value);
            double v = EffectCatalog.GetParam(_spec, p.Key);
            var slider = new Slider { Minimum = p.Min, Maximum = p.Max, SmallChange = p.Step, LargeChange = p.Step * 5, TickFrequency = p.Step, IsSnapToTickEnabled = true };
            value.Text = v.ToString(p.Format);
            var spec = _spec;
            // Attach the handler only after the template is applied: applying the slider style can
            // re-coerce Value, which must not be written back into the theme.
            bool wired = false;
            slider.Loaded += (_, _) =>
            {
                slider.Value = v;
                if (wired) return;
                wired = true;
                slider.ValueChanged += (_, e) =>
                {
                    value.Text = e.NewValue.ToString(p.Format);
                    if (_loading || !ReferenceEquals(spec, _spec)) return;
                    lock (Engine.Sync) EffectCatalog.SetParam(spec, p.Key, e.NewValue);
                    Changed?.Invoke();
                };
            };
            _params.Children.Add(header);
            _params.Children.Add(slider);
        }
    }
}
