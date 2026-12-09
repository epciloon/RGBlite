using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RGBlight.Core;

namespace RGBlight.UI;

/// <summary>Compact effect chooser: one drop-down, colors, and only the sliders the chosen effect uses.</summary>
public sealed class EffectPanel : UserControl
{
    private readonly ComboBox _combo = new();
    private readonly StackPanel _body = new();
    private readonly string _inheritLabel;
    private EffectSpec _spec;
    private bool _loading;

    public event Action Changed;
    /// <summary>Only with an inherit entry: true = follow the theme, false = own effect.</summary>
    public event Action<bool> InheritChanged;

    /// <param name="inheritLabel">When set, adds a first entry meaning "no own effect".</param>
    public EffectPanel(string inheritLabel = null)
    {
        _inheritLabel = inheritLabel;
        if (inheritLabel != null) _combo.Items.Add(inheritLabel);
        foreach (var e in EffectCatalog.All) _combo.Items.Add(e.Name);
        _combo.SelectionChanged += (_, _) => OnPick();
        var root = new StackPanel();
        root.Children.Add(Ui.Row(L.T("Efekt"), _combo));
        root.Children.Add(_body);
        Content = root;
    }

    private int Offset => _inheritLabel == null ? 0 : 1;

    public void Bind(EffectSpec spec, bool inherit = false)
    {
        _spec = spec;
        _loading = true;
        try
        {
            _combo.SelectedIndex = inherit ? 0 : Array.FindIndex(EffectCatalog.All, e => e.Type == spec.Type) + Offset;
            Rebuild(inherit);
        }
        finally { _loading = false; }
    }

    private void OnPick()
    {
        if (_loading || _spec == null || _combo.SelectedIndex < 0) return;
        if (_combo.SelectedIndex < Offset)
        {
            InheritChanged?.Invoke(true);
            Rebuild(true);
            return;
        }
        lock (Engine.Sync) EffectCatalog.ChangeType(_spec, EffectCatalog.All[_combo.SelectedIndex - Offset].Type);
        if (_inheritLabel != null) InheritChanged?.Invoke(false);
        Rebuild(false);
        Changed?.Invoke();
    }

    private void Rebuild(bool inherit)
    {
        _body.Children.Clear();
        if (inherit) return;
        var info = EffectCatalog.Get(_spec.Type);
        _combo.ToolTip = info.Description;
        if (info.MaxColors > 0) _body.Children.Add(Ui.Row(L.T("Renk"), ColorRow(info)));
        var spec = _spec;
        foreach (var p in info.Params)
        {
            double start = p.ToSlider(EffectCatalog.GetParam(spec, p.Key));
            var value = Ui.Text(start.ToString(p.Format), 12, 0.7);
            value.Width = 36; value.TextAlignment = TextAlignment.Right;
            var dock = new DockPanel();
            DockPanel.SetDock(value, Dock.Right);
            dock.Children.Add(value);
            dock.Children.Add(Ui.Slider(p.Min, p.Max, p.Step, start, v =>
            {
                value.Text = v.ToString(p.Format);
                lock (Engine.Sync) EffectCatalog.SetParam(spec, p.Key, p.FromSlider(v));
                Changed?.Invoke();
            }));
            _body.Children.Add(Ui.Row(p.Label, dock));
        }
    }

    private FrameworkElement ColorRow(EffectInfo info)
    {
        var wrap = new WrapPanel();
        for (int i = 0; i < _spec.Colors.Count; i++)
        {
            int idx = i;
            var sw = Swatch(Rgb.FromHex(_spec.Colors[i]), 28);
            sw.ToolTip = _spec.Colors.Count > info.MinColors ? L.T("Tıkla: değiştir · Sağ tık: kaldır") : L.T("Tıkla: değiştir");
            sw.MouseLeftButtonUp += (_, _) => Edit(idx, sw);
            sw.MouseRightButtonUp += (_, _) =>
            {
                if (_spec.Colors.Count <= Math.Max(1, info.MinColors)) return;
                lock (Engine.Sync) _spec.Colors.RemoveAt(idx);
                Rebuild(false);
                Changed?.Invoke();
            };
            wrap.Children.Add(sw);
        }
        if (_spec.Colors.Count < info.MaxColors)
        {
            var add = Ui.Button("+", null, () =>
            {
                lock (Engine.Sync) _spec.Colors.Add(_spec.Colors.LastOrDefault() ?? "#FFFFFF");
                Rebuild(false);
                Changed?.Invoke();
            });
            add.Width = 28; add.Height = 28; add.Padding = new Thickness(0); add.ToolTip = L.T("Renk ekle");
            wrap.Children.Add(add);
        }
        return wrap;
    }

    public static Border Swatch(Rgb c, double size) => new()
    {
        Width = size, Height = size, Margin = new Thickness(0, 0, 5, 0), CornerRadius = new CornerRadius(4), Background = MediaColors.Brush(c),
        BorderBrush = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), BorderThickness = new Thickness(1), Cursor = Cursors.Hand,
    };

    private void Edit(int idx, Border sw)
    {
        var spec = _spec;
        ColorPickerWindow.Pick(Window.GetWindow(this), Rgb.FromHex(spec.Colors[idx]), c =>
        {
            lock (Engine.Sync) { if (idx < spec.Colors.Count) spec.Colors[idx] = c.ToHex(); }
            sw.Background = MediaColors.Brush(c);
            Changed?.Invoke();
        });
    }
}
