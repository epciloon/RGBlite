using System.Diagnostics;
using RGBlight.Devices;

namespace RGBlight.Core;

/// <summary>
/// Renders the active theme into every fixture at a fixed frame rate and hands frames to the backends.
/// Static themes are rendered once and then the loop idles (near-zero CPU).
/// </summary>
public sealed class Engine : IDisposable
{
    /// <summary>Guards config/theme/fixture state shared between the UI and the render thread.</summary>
    public static readonly object Sync = new();

    private readonly AppConfig _cfg;
    private readonly List<ILightBackend> _backends;
    private readonly Thread _thread;
    private readonly AutoResetEvent _wake = new(false);
    private volatile bool _running = true;
    private volatile bool _dirty = true;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public bool Paused { get; set; }
    private volatile bool _blackout;
    private double _lastT;
    public IReadOnlyList<ILightBackend> Backends => _backends;

    /// <summary>Raised after fixtures were added/removed (editor refreshes its scene).</summary>
    public event Action FixturesChanged;

    public Engine(AppConfig cfg, IEnumerable<ILightBackend> backends)
    {
        _cfg = cfg;
        _backends = backends.ToList();
        foreach (var b in _backends) b.FixturesChanged += OnFixturesChanged;
        _thread = new Thread(Loop) { IsBackground = true, Name = "RGBlight render" };
    }

    public void Start()
    {
        foreach (var b in _backends) b.Start();
        _thread.Start();
    }

    public IEnumerable<Fixture> AllFixtures => _backends.SelectMany(b => b.Fixtures);

    /// <summary>Call after any theme/layout change so static themes are re-sent.</summary>
    public void Invalidate() { _dirty = true; _wake.Set(); }

    /// <summary>Turns every LED off and waits until the hardware got it. The motherboard keeps powering the
    /// ARGB headers after shutdown and keeps showing the last frame, so that frame must be black.</summary>
    public void Blackout()
    {
        lock (Sync)
        {
            _blackout = true;
            foreach (var f in AllFixtures) if (f.Colors != null) Array.Clear(f.Colors);
        }
        foreach (var b in _backends) b.Submit();
        bool ok = true;
        foreach (var b in _backends) ok &= b.Drain(1200);
        Thread.Sleep(400); // OpenRGB hands frames to its own per-device threads; give them time to finish
        Log.Info(ok ? "Blackout sent" : "Blackout timed out on at least one device");
    }

    /// <summary>Undoes <see cref="Blackout"/> (after resume from sleep).</summary>
    public void EndBlackout()
    {
        _blackout = false;
        foreach (var b in _backends) b.ForceResend();
        Invalidate();
    }

    private void OnFixturesChanged()
    {
        lock (Sync)
        {
            foreach (var f in AllFixtures) EnsureLayout(f);
        }
        Invalidate();
        FixturesChanged?.Invoke();
    }

    /// <summary>Creates a default layout entry for new fixtures and computes LED positions.</summary>
    public void EnsureLayout(Fixture f)
    {
        if (!_cfg.Layout.TryGetValue(f.Id, out var l))
        {
            l = DefaultLayouts.For(f, _cfg.Layout.Count);
            _cfg.Layout[f.Id] = l;
            _cfg.Save();
        }
        f.ComputePositions(l);
    }

    private void Loop()
    {
        using var timer = new PreciseTimer(_wake);
        double next = _clock.Elapsed.TotalMilliseconds;
        while (_running)
        {
            bool animated = false;
            try
            {
                if (!Paused && !_blackout)
                {
                    lock (Sync)
                    {
                        if (_blackout) continue;
                        var theme = _cfg.CurrentTheme;
                        animated = RenderAll(theme, _clock.Elapsed.TotalSeconds);
                    }
                    if (animated || _dirty)
                    {
                        _dirty = false;
                        foreach (var b in _backends) b.Submit();
                    }
                }
            }
            catch (Exception ex) { Log.Error("Render loop error", ex); }

            if (animated)
            {
                // Fixed grid of frame times: a late frame doesn't shift the ones after it.
                next += 1000.0 / Math.Clamp(_cfg.FrameRate, 5, 60);
                double now = _clock.Elapsed.TotalMilliseconds;
                if (now - next > 100) next = now;
                while (_running && !timer.Wait(next - _clock.Elapsed.TotalMilliseconds)) { }
            }
            else
            {
                // Static scene: idle until something changes (re-render every 2 s just in case).
                _wake.WaitOne(2000);
                next = _clock.Elapsed.TotalMilliseconds;
            }
        }
    }

    /// <summary>Renders every fixture. Returns true if anything is animated.</summary>
    private bool RenderAll(Theme theme, double t)
    {
        bool animated = false;
        double bright = Math.Clamp(theme.Brightness, 0, 100) / 100.0;
        double dt = Math.Clamp(t - _lastT, 0, 0.2);
        _lastT = t;
        foreach (var f in AllFixtures)
        {
            if (f.Colors == null || f.Colors.Length != f.LedCount) f.Colors = new Rgb[f.LedCount];
            theme.Fixtures.TryGetValue(f.Id, out var ft);
            var effect = ft != null && ft.UseOwnEffect ? ft.Effect : theme.Global;
            animated |= effect.IsAnimated;
            var pos = f.Positions;
            bool screen = effect.Type == EffectType.Screen;
            if (screen) Effects.RenderScreen(effect, f, _cfg.Layout.GetValueOrDefault(f.Id), dt);
            for (int i = 0; i < f.LedCount; i++)
            {
                Rgb c;
                if (ft != null && ft.Painted.TryGetValue(i, out var hex)) c = Rgb.FromHex(hex);
                else if (screen) c = f.Colors[i];
                else
                {
                    var p = i < pos.Length ? pos[i] : default;
                    c = Effects.Render(effect, t, p.X, p.Y, unchecked(f.Seed + i * 7919));
                }
                f.Colors[i] = bright >= 0.999 ? c : c.Scale(bright);
            }
        }
        return animated;
    }

    public void Dispose()
    {
        _running = false;
        _wake.Set();
        _thread.Join(1000);
        foreach (var b in _backends) b.Dispose();
    }
}
