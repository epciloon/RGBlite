using RGBlight.Core;

namespace RGBlight.UI;

/// <summary>Edits one <see cref="EffectSpec"/> in place. Raises <see cref="Changed"/> after every edit.</summary>
public sealed class EffectEditor : UserControl
{
    private static readonly (EffectType Type, string Label)[] Types =
    {
        (EffectType.Static, "Sabit renk"),
        (EffectType.Breathing, "Nefes"),
        (EffectType.Spectrum, "Renk döngüsü"),
        (EffectType.RainbowWave, "Gökkuşağı akışı"),
        (EffectType.GradientFlow, "Renk akışı (paletten)"),
        (EffectType.Off, "Kapalı"),
    };

    private readonly ComboBox _type = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly FlowLayoutPanel _colors = new() { AutoSize = true, WrapContents = true, MaximumSize = new Size(300, 0) };
    private readonly TrackBar _speed = new() { Minimum = 1, Maximum = 50, TickFrequency = 5, Width = 200 };
    private readonly TrackBar _scale = new() { Minimum = 2, Maximum = 50, TickFrequency = 5, Width = 200 };
    private readonly NumericUpDown _angle = new() { Minimum = 0, Maximum = 359, Increment = 15, Width = 70 };
    private readonly Label _colorsLabel = new() { Text = "Renkler (sağ tık: sil)", AutoSize = true };
    private readonly Label _speedLabel = new() { Text = "Hız", AutoSize = true };
    private readonly Label _scaleLabel = new() { Text = "Dalga sıklığı", AutoSize = true };
    private readonly Label _angleLabel = new() { Text = "Akış yönü (°)  0 = soldan sağa", AutoSize = true };
    private EffectSpec _spec;
    private bool _loading;

    public event Action Changed;

    public EffectEditor()
    {
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var flow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Dock = DockStyle.Fill };
        flow.Controls.AddRange(new Control[] { _type, _colorsLabel, _colors, _speedLabel, _speed, _scaleLabel, _scale, _angleLabel, _angle });
        Controls.Add(flow);

        foreach (var t in Types) _type.Items.Add(t.Label);
        _type.SelectedIndexChanged += (_, _) => { if (_loading || _spec == null) return; _spec.Type = Types[_type.SelectedIndex].Type; UpdateVisibility(); Raise(); };
        _speed.ValueChanged += (_, _) => { if (_loading || _spec == null) return; _spec.Speed = _speed.Value / 10.0; Raise(); };
        _scale.ValueChanged += (_, _) => { if (_loading || _spec == null) return; _spec.Scale = _scale.Value / 10.0; Raise(); };
        _angle.ValueChanged += (_, _) => { if (_loading || _spec == null) return; _spec.Angle = (double)_angle.Value; Raise(); };
    }

    public void Bind(EffectSpec spec)
    {
        _spec = spec;
        _loading = true;
        try
        {
            if (spec == null) { Enabled = false; return; }
            _type.SelectedIndex = Math.Max(0, Array.FindIndex(Types, t => t.Type == spec.Type));
            _speed.Value = Math.Clamp((int)Math.Round(spec.Speed * 10), _speed.Minimum, _speed.Maximum);
            _scale.Value = Math.Clamp((int)Math.Round(spec.Scale * 10), _scale.Minimum, _scale.Maximum);
            _angle.Value = (decimal)Math.Clamp(spec.Angle, 0, 359);
            RebuildColors();
            UpdateVisibility();
        }
        finally { _loading = false; }
    }

    private void UpdateVisibility()
    {
        if (_spec == null) return;
        var t = _spec.Type;
        bool colors = t is EffectType.Static or EffectType.Breathing or EffectType.GradientFlow;
        bool speed = t is EffectType.Breathing or EffectType.Spectrum or EffectType.RainbowWave or EffectType.GradientFlow;
        bool wave = t is EffectType.RainbowWave or EffectType.GradientFlow;
        _colorsLabel.Visible = _colors.Visible = colors;
        _speedLabel.Visible = _speed.Visible = speed;
        _scaleLabel.Visible = _scale.Visible = _angleLabel.Visible = _angle.Visible = wave;
    }

    private void RebuildColors()
    {
        _colors.SuspendLayout();
        foreach (Control c in _colors.Controls) c.Dispose();
        _colors.Controls.Clear();
        for (int i = 0; i < _spec.Colors.Count; i++)
        {
            int idx = i;
            var btn = new Button { Width = 32, Height = 26, FlatStyle = FlatStyle.Flat, BackColor = Rgb.FromHex(_spec.Colors[i]).ToColor() };
            btn.MouseUp += (_, e) =>
            {
                if (e.Button == MouseButtons.Right)
                {
                    if (_spec.Colors.Count > 1) { _spec.Colors.RemoveAt(idx); RebuildColors(); Raise(); }
                    return;
                }
                using var dlg = new ColorDialog { Color = btn.BackColor, FullOpen = true };
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _spec.Colors[idx] = Rgb.FromColor(dlg.Color).ToHex();
                    btn.BackColor = dlg.Color;
                    Raise();
                }
            };
            _colors.Controls.Add(btn);
        }
        if (_spec.Colors.Count < 8)
        {
            var add = new Button { Text = "+", Width = 32, Height = 26 };
            add.Click += (_, _) =>
            {
                using var dlg = new ColorDialog { FullOpen = true };
                if (dlg.ShowDialog(this) == DialogResult.OK) { _spec.Colors.Add(Rgb.FromColor(dlg.Color).ToHex()); RebuildColors(); Raise(); }
            };
            _colors.Controls.Add(add);
        }
        _colors.ResumeLayout();
    }

    private void Raise() => Changed?.Invoke();
}
