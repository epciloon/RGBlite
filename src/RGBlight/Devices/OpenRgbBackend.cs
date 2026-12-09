using System.Diagnostics;
using System.Net.Sockets;
using OpenRGB.NET;
using RGBlight.Core;
using Color = OpenRGB.NET.Color;

namespace RGBlight.Devices;

/// <summary>
/// Talks to an OpenRGB SDK server (started headless by us if it isn't running) and exposes every
/// zone of every OpenRGB device as a fixture. All SDK calls happen on one worker thread.
/// </summary>
public sealed class OpenRgbBackend : ILightBackend
{
    private sealed record ZoneTag(int DeviceIndex, int ZoneIndex, int LedOffset, string DeviceName, string ZoneName, string DevKey);

    private readonly AppConfig _cfg;
    private readonly Thread _thread;
    private readonly AutoResetEvent _signal = new(false);
    private volatile bool _running = true;
    private volatile bool _frameReady;
    private OpenRgbClient _client;
    private Process _server;           // only set when we started the server ourselves
    private Device[] _devices = Array.Empty<Device>();
    private IReadOnlyList<Fixture> _fixtures = Array.Empty<Fixture>();
    private Color[][] _pending = Array.Empty<Color[]>();  // per device, latest frame
    private Color[][] _sent = Array.Empty<Color[]>();     // per device, last frame sent
    private readonly Queue<(string Device, string Zone, int Size)> _resizeQueue = new();
    private long _lastCountCheck;
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private double[] _lastSend = Array.Empty<double>();
    private bool[] _isLampArray = Array.Empty<bool>();
    private string[] _devKeys = Array.Empty<string>();
    private int[] _defaultFps = Array.Empty<int>();
    private int _retryMs;
    private int _submitted, _flushed;   // frame counters, see Drain
    private volatile bool _forceResend;

    public string Name => "OpenRGB";
    public string Status { get; private set; } = L.T("Başlatılıyor…");
    public IReadOnlyList<Fixture> Fixtures => _fixtures;
    public event Action FixturesChanged;

    public OpenRgbBackend(AppConfig cfg)
    {
        _cfg = cfg;
        _thread = new Thread(Worker) { IsBackground = true, Name = "OpenRGB backend" };
    }

    public void Start() => _thread.Start();

    /// <summary>Queue an ARGB header resize. Needs a server restart (the SDK can't resize zones).</summary>
    public void RequestResize(Fixture f, int size)
    {
        if (f.Tag is not ZoneTag z) return;
        lock (_resizeQueue) _resizeQueue.Enqueue((z.DeviceName, z.ZoneName, size));
        _signal.Set();
    }

    public void Submit()
    {
        var fixtures = _fixtures;
        var pending = _pending;
        lock (Engine.Sync)
        {
            foreach (var f in fixtures)
            {
                if (f.Tag is not ZoneTag z || f.Colors == null || z.DeviceIndex >= pending.Length) continue;
                var dst = pending[z.DeviceIndex];
                for (int i = 0; i < f.LedCount && z.LedOffset + i < dst.Length; i++)
                {
                    var c = f.Colors[i];
                    dst[z.LedOffset + i] = new Color(c.R, c.G, c.B);
                }
            }
        }
        Interlocked.Increment(ref _submitted);
        _frameReady = true;
        _signal.Set();
    }

    public bool Drain(int timeoutMs)
    {
        long end = Environment.TickCount64 + timeoutMs;
        int target = Volatile.Read(ref _submitted);
        while (Volatile.Read(ref _flushed) - target < 0)
        {
            if (Environment.TickCount64 > end) return false;
            Thread.Sleep(5);
        }
        return true;
    }

    public void ForceResend() => _forceResend = true;

    private void Worker()
    {
        while (_running)
        {
            try
            {
                if (_client == null || !_client.Connected)
                {
                    if (!Connect()) { _signal.WaitOne(3000); continue; }
                }

                if (HasResizeWork()) { DoResizes(); continue; }

                _signal.WaitOne(_retryMs > 0 ? _retryMs : 1000);
                if (!_running) break;
                if (HasResizeWork()) continue;

                // Devices can appear later (late detection, USB re-plug): rebuild when the count changes.
                if (Environment.TickCount64 - _lastCountCheck > 5000)
                {
                    _lastCountCheck = Environment.TickCount64;
                    if (_client.GetControllerCount() != _devices.Length)
                    {
                        Log.Info("OpenRGB device list changed, reloading");
                        DisposeClient();
                        continue;
                    }
                }
                if (Environment.TickCount64 >= _nextReclaim) ReclaimRam();

                if (_frameReady || _retryMs > 0)
                {
                    _frameReady = false;
                    int batch = Volatile.Read(ref _submitted);
                    if (_forceResend) { _forceResend = false; Array.Clear(_sent); }
                    _retryMs = Flush();   // > 0 when a capped device still has a newer frame waiting
                    if (_retryMs == 0) Volatile.Write(ref _flushed, batch);
                }
            }
            catch (Exception ex)
            {
                Log.Error("OpenRGB backend error", ex);
                Status = L.T("Bağlantı koptu, yeniden deneniyor…");
                DisposeClient();
                _signal.WaitOne(2000);
            }
        }
        DisposeClient();
        StopServer();
    }

    // Vendor software (GIGABYTE Control Center) may put the RAM back into its own lighting mode after we took
    // control, most likely while it starts up at logon. OpenRGB can't see that, so take control again: quickly
    // at first, then every 5 minutes. Goes through OpenRGB like everything else that touches SMBus.
    private static readonly int[] ReclaimDelays = { 10_000, 20_000, 30_000, 60_000 };
    private int _reclaims;
    private long _nextReclaim = long.MaxValue;

    private void ScheduleReclaim() =>
        _nextReclaim = Environment.TickCount64 + (_reclaims < ReclaimDelays.Length ? ReclaimDelays[_reclaims] : 300_000);

    private bool IsDirectKeyboard(Device dev) =>
        _cfg.DirectKeyboard && dev.Name == "ROG OMNI RECEIVER" && (dev.Description ?? "").Contains("LampArray", StringComparison.OrdinalIgnoreCase);

    private void ReclaimRam()
    {
        for (int d = 0; d < _devices.Length; d++)
        {
            if (_devices[d].Type != DeviceType.Dram) continue;
            _client.SetCustomMode(d);
            _sent[d] = null; // resend the current frame
        }
        _frameReady = true;
        if (_reclaims < ReclaimDelays.Length) Log.Info("RAM control re-taken");
        _reclaims++;
        ScheduleReclaim();
    }

    private bool HasResizeWork() { lock (_resizeQueue) return _resizeQueue.Count > 0; }

    private bool Connect()
    {
        if (!PortOpen())
        {
            if (!StartServer()) return false;
            for (int i = 0; i < 40 && !PortOpen(); i++) Thread.Sleep(250);
            if (!PortOpen()) { Status = L.T("OpenRGB sunucusu açılmadı"); return false; }
            Thread.Sleep(1500); // let detection finish
        }

        DisposeClient();
        _client = new OpenRgbClient("127.0.0.1", _cfg.OpenRgbPort, "RGBlite", true, 2000);

        // The server accepts connections while device detection is still running (an elevated server
        // probing SMBus takes a few seconds), so wait until the device count stops changing.
        Status = L.T("Cihazlar aranıyor…");
        int last = -1, stable = 0;
        for (int i = 0; i < 30 && stable < 3; i++)
        {
            int n = _client.GetControllerCount();
            stable = n == last && n > 0 ? stable + 1 : 0;
            last = n;
            if (stable < 3) Thread.Sleep(700);
        }
        _lastCountCheck = Environment.TickCount64;
        _devices = _client.GetAllControllerData();

        var list = new List<Fixture>();
        _pending = new Color[_devices.Length][];
        _sent = new Color[_devices.Length][];
        _lastSend = new double[_devices.Length];
        _isLampArray = new bool[_devices.Length];
        _intervals.Clear();
        _devKeys = new string[_devices.Length];
        _defaultFps = new int[_devices.Length];
        for (int d = 0; d < _devices.Length; d++)
        {
            var dev = _devices[d];
            // Identical devices (e.g. two RAM sticks both called "ENE DRAM") get their bus address appended,
            // so each keeps its own layout and theme settings.
            string devKey = dev.Name, devLabel = dev.Name;
            if (IsDirectKeyboard(dev))
            {
                _pending[d] = Array.Empty<Color>(); // never sent, see Flush
                _devKeys[d] = dev.Name;
                _defaultFps[d] = 22;
                continue; // ScopeKeyboardBackend owns this keyboard
            }
            if (_devices.Count(x => x.Name == dev.Name) > 1)
            {
                var m = System.Text.RegularExpressions.Regex.Match(dev.Location ?? "", @"address (0x[0-9A-Fa-f]+)");
                string suffix = m.Success ? m.Groups[1].Value.ToLowerInvariant() : $"#{d}";
                devKey = $"{dev.Name}@{suffix}";
                devLabel = $"{dev.Name} ({suffix})";
            }
            _pending[d] = new Color[dev.Leds.Length];
            _sent[d] = null;
            _devKeys[d] = devKey;
            // Measured: one full frame (13 HID reports) takes 39 ms on the wireless Scope II 96, so 25 fps is its ceiling;
            // FpsLimit caps it there. RAM stays at half rate to keep SMBus traffic low.
            _isLampArray[d] = (dev.Description ?? "").Contains("LampArray", StringComparison.OrdinalIgnoreCase);
            _defaultFps[d] = _isLampArray[d] || dev.Type == DeviceType.Dram ? 28 : 56;
            try { _client.SetCustomMode(d); } catch (Exception ex) { Log.Warn($"SetCustomMode({dev.Name}) failed: {ex.Message}"); }

            int offset = 0;
            for (int z = 0; z < dev.Zones.Length; z++)
            {
                var zone = dev.Zones[z];
                int count = (int)zone.LedCount;
                if (count > 0)
                {
                    var names = new string[count];
                    for (int i = 0; i < count; i++) names[i] = offset + i < dev.Leds.Length ? dev.Leds[offset + i].Name : $"LED {i + 1}";
                    list.Add(new Fixture
                    {
                        Id = $"orgb:{devKey}:{zone.Name}",
                        Name = dev.Zones.Length > 1 ? $"{devLabel} – {zone.Name}" : devLabel,
                        Kind = zone.Type switch { ZoneType.Matrix => FixtureKind.Matrix, ZoneType.Linear => FixtureKind.Linear, _ => count == 1 ? FixtureKind.Single : FixtureKind.Linear },
                        LedCount = count,
                        LedNames = names,
                        Matrix = ToMatrix(zone),
                        Resizable = zone.Type == ZoneType.Linear && zone.LedsMax > zone.LedsMin,
                        MaxLeds = (int)zone.LedsMax,
                        Tag = new ZoneTag(d, z, offset, dev.Name, zone.Name, devKey),
                        Colors = new Rgb[count],
                    });
                }
                else if (zone.Type == ZoneType.Linear && zone.LedsMax > 0)
                {
                    // Unsized ARGB header: show it so the user can set its LED count.
                    list.Add(new Fixture
                    {
                        Id = $"orgb:{devKey}:{zone.Name}", Name = L.F("{0} – {1} (LED sayısı 0)", devLabel, zone.Name),
                        Kind = FixtureKind.Linear, LedCount = 0, LedNames = Array.Empty<string>(), Resizable = true,
                        MaxLeds = (int)zone.LedsMax, Tag = new ZoneTag(d, z, offset, dev.Name, zone.Name, devKey), Colors = Array.Empty<Rgb>(),
                    });
                }
                offset += count;
            }
        }

        lock (Engine.Sync) _fixtures = list;
        Status = L.F("Bağlı: {0} cihaz", _devices.Length);
        Log.Info($"OpenRGB connected, devices: {string.Join(", ", _devices.Select(x => $"{x.Name} ({x.Leds.Length} LED)"))}");
        _reclaims = 0;
        ScheduleReclaim();
        FixturesChanged?.Invoke();
        return true;
    }

    private static int[,] ToMatrix(Zone zone)
    {
        var mm = zone.MatrixMap;
        if (zone.Type != ZoneType.Matrix || mm == null || mm.Height == 0 || mm.Width == 0) return null;
        int rows = (int)mm.Height, cols = (int)mm.Width;
        var m = new int[rows, cols];
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                uint v = mm.Matrix[r, c];
                m[r, c] = v == uint.MaxValue ? -1 : (int)v;
            }
        return m;
    }

    /// <summary>Sends changed frames, respecting each device's frame-rate cap.
    /// Returns ms until a held-back frame is due (0 when nothing is waiting).</summary>
    private int Flush()
    {
        double now = Clock.Elapsed.TotalMilliseconds;
        int retry = 0;
        for (int d = 0; d < _pending.Length; d++)
        {
            var frame = _pending[d];
            if (frame.Length == 0) continue;
            var last = _sent[d];
            if (last != null && frame.AsSpan().SequenceEqual(last)) continue;

            double due = _lastSend[d] + 1000.0 / Math.Clamp(MaxFps(d), 1, 60) - 6; // a little early is fine: frames come on a grid
            if (now < due)
            {
                int wait = (int)(due - now) + 1;
                retry = retry == 0 ? wait : Math.Min(retry, wait);
                continue;
            }
            _client.UpdateLeds(d, frame);
            _sent[d] = (Color[])frame.Clone();
            if (_isLampArray[d]) RecordInterval(now - _lastSend[d]);
            _lastSend[d] = now;
        }
        return retry;
    }

    // Logs once per connection how evenly frames reach the keyboard, to judge smoothness with numbers.
    private readonly List<double> _intervals = new();
    private void RecordInterval(double ms)
    {
        if (_intervals.Count >= 300 || ms > 500) return;
        _intervals.Add(ms);
        if (_intervals.Count < 300) return;
        var s = _intervals.OrderBy(x => x).ToList();
        Log.Info($"Keyboard frame interval ms: p5 {s[15]:F1}, median {s[150]:F1}, p95 {s[285]:F1}, max {s[299]:F1}");
    }

    // ---- per-device frame-rate caps -------------------------------------------------------------
    private int MaxFps(int d)
    {
        if (d < _devKeys.Length && _cfg.DeviceFps.TryGetValue(_devKeys[d], out int fps)) return Math.Min(fps, FpsLimit(d));
        return d < _defaultFps.Length ? _defaultFps[d] : 56;
    }

    /// <summary>What the device can physically show; more only makes it drop frames.</summary>
    private int FpsLimit(int d) => d < _isLampArray.Length && _isLampArray[d] ? 25 : 60;
    public int GetFpsLimit(Fixture f) => f.Tag is ZoneTag z ? FpsLimit(z.DeviceIndex) : 60;

    /// <summary>Frame-rate cap for the OpenRGB device behind a fixture, or null if it isn't an OpenRGB fixture.</summary>
    public int? GetMaxFps(Fixture f) => f.Tag is ZoneTag z ? MaxFps(z.DeviceIndex) : null;

    public void SetMaxFps(Fixture f, int fps)
    {
        if (f.Tag is not ZoneTag z) return;
        lock (Engine.Sync) _cfg.DeviceFps[z.DevKey] = Math.Clamp(fps, 1, 60);
    }

    private void DoResizes()
    {
        var items = new List<(string Device, string Zone, int Size)>();
        lock (_resizeQueue) while (_resizeQueue.Count > 0) items.Add(_resizeQueue.Dequeue());

        string exe = ResolveOpenRgbPath();
        if (_server == null && PortOpen() && TaskExists()) { EndTask(); WaitPortClosed(); }
        if (exe != null && _server == null && PortOpen())
        {
            // A server from our own OpenRGB copy (e.g. left over from a previous run) may be killed safely.
            foreach (var p in Process.GetProcessesByName("OpenRGB"))
            {
                try
                {
                    if (string.Equals(p.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(3000); }
                }
                catch { }
            }
        }
        if (exe == null || (_server == null && PortOpen()))
        {
            Status = L.T("LED sayısı değiştirilemedi: OpenRGB başka bir yerden çalışıyor");
            Log.Warn(Status);
            return;
        }

        Status = L.T("LED sayıları ayarlanıyor…");
        // Map names to the current device/zone indices before the client goes away.
        var args = new List<string> { "--noautoconnect" };
        foreach (var it in items)
        {
            int d = Array.FindIndex(_devices, x => x.Name == it.Device);
            if (d < 0) continue;
            int z = Array.FindIndex(_devices[d].Zones, x => x.Name == it.Zone);
            if (z < 0) continue;
            args.AddRange(new[] { "--device", d.ToString(), "--zone", z.ToString(), "--size", it.Size.ToString() });
            Log.Info($"Resize {it.Device}/{it.Zone} → {it.Size}");
        }

        DisposeClient();
        StopServer();
        RunOpenRgb(exe, args, waitMs: 30000);
        // Next loop iteration reconnects (and restarts the server).
    }

    private bool PortOpen()
    {
        try
        {
            using var c = new TcpClient();
            var t = c.ConnectAsync("127.0.0.1", _cfg.OpenRgbPort);
            return t.Wait(300) && c.Connected;
        }
        catch { return false; }
    }

    // RAM (SMBus via PawnIO) only works when OpenRGB runs elevated. tools/install.ps1 registers
    // this task once (admin) with "run with highest privileges"; the app itself stays unprivileged and just
    // starts/ends the task, so there is no UAC prompt on every launch.
    private const string ServerTask = @"\RGBlite\OpenRGB Server";
    private bool _startedViaTask;

    private bool StartServer()
    {
        if (TaskExists())
        {
            Status = L.T("OpenRGB sunucusu (yönetici) başlatılıyor…");
            if (Schtasks("/Run", "/TN", ServerTask) == 0) { _startedViaTask = true; Log.Info("OpenRGB server started via scheduled task (elevated)"); return true; }
            Log.Warn("Starting OpenRGB task failed, falling back to an unprivileged server (no RAM)");
        }
        string exe = ResolveOpenRgbPath();
        if (exe == null) { Status = L.T("OpenRGB.exe bulunamadı"); Log.Warn("OpenRGB.exe not found"); return false; }
        Status = L.T("OpenRGB sunucusu başlatılıyor…");
        _server = RunOpenRgb(exe, new[] { "--server", "--noautoconnect", "--server-port", _cfg.OpenRgbPort.ToString() }, waitMs: 0);
        return _server != null;
    }

    private static bool TaskExists() => Schtasks("/Query", "/TN", ServerTask) == 0;
    private static void EndTask() => Schtasks("/End", "/TN", ServerTask);

    private void WaitPortClosed()
    {
        for (int i = 0; i < 40 && PortOpen(); i++) Thread.Sleep(250);
    }

    private static int Schtasks(params string[] args)
    {
        var psi = new ProcessStartInfo("schtasks.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        try
        {
            using var p = Process.Start(psi);
            p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
            p.WaitForExit(10000);
            return p.ExitCode;
        }
        catch (Exception ex) { Log.Error("schtasks failed", ex); return -1; }
    }

    private static Process RunOpenRgb(string exe, IEnumerable<string> args, int waitMs)
    {
        var psi = new ProcessStartInfo(exe)
        {
            WorkingDirectory = Path.GetDirectoryName(exe),
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        try
        {
            var p = Process.Start(psi);
            if (waitMs > 0 && p != null && !p.WaitForExit(waitMs)) { p.Kill(); Log.Warn("OpenRGB CLI timed out"); }
            return p;
        }
        catch (Exception ex) { Log.Error("Starting OpenRGB failed", ex); return null; }
    }

    private void StopServer()
    {
        if (_startedViaTask)
        {
            EndTask();
            WaitPortClosed();
            _startedViaTask = false;
        }
        if (_server == null) return;
        try { if (!_server.HasExited) { _server.Kill(); _server.WaitForExit(3000); } } catch { }
        _server.Dispose();
        _server = null;
    }

    private void DisposeClient()
    {
        try { _client?.Dispose(); } catch { }
        _client = null;
    }

    /// <summary>Config path, then "OpenRGB" next to our exe, then the repo's tools folder.</summary>
    public string ResolveOpenRgbPath()
    {
        if (!string.IsNullOrEmpty(_cfg.OpenRgbPath) && File.Exists(_cfg.OpenRgbPath)) return _cfg.OpenRgbPath;
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string[] rel = { Path.Combine("OpenRGB", "OpenRGB.exe"), Path.Combine("tools", "OpenRGB", "OpenRGB Windows 64-bit", "OpenRGB.exe") };
        for (int up = 0; dir != null && up < 7; up++, dir = dir.Parent)
            foreach (var r in rel)
            {
                string p = Path.Combine(dir.FullName, r);
                if (File.Exists(p)) return p;
            }
        return null;
    }

    public void Dispose()
    {
        _running = false;
        _signal.Set();
        _thread.Join(3000);
    }
}
