using System.Diagnostics;
using HidSharp;
using RGBlight.Core;

namespace RGBlight.Devices;

/// <summary>
/// ROG Strix Scope II 96 over the wireless Omni receiver, driven with ASUS's direct per-key command instead of
/// OpenRGB's LampArray path: 8 acknowledged packets / 32 ms per frame instead of 13 / 39 ms, and visibly smoother.
///   receiver 0B05:1ACE (the one with a LampArray interface), MI_02 COL02, 64-byte reports, report ID 0x02
///   <c>02 C0 81 count 00 (led R G B)…</c>, at most 14 LEDs; the keyboard answers <c>02 C0 82 …</c>
/// Colors are volatile. The save command (<c>50 55</c>) is never sent.
/// The command only shows while LampArray is in autonomous mode (OpenRGB switches that off while it detects devices).
/// </summary>
public sealed class ScopeKeyboardBackend : ILightBackend
{
    private const int AsusVid = 0x0B05, OmniPid = 0x1ACE, PerPacket = 14;

    /// <summary>LampArray LED number (our fixture order) → ASUS LED id. 0x88 = the top-right logo LED: not in
    /// G-Helper's table, found on this keyboard (next id after the top row's 0x80), 2026-12-07.</summary>
    private static readonly int[] Ids =
    {
        0x00, 0x08, 0x10, 0x18, 0x20, 0x28, 0x30, 0x38, 0x40, 0x48, 0x50, 0x58, 0x60, 0x68, 0x70, 0x78, 0x80, 0x88,
        0x01, 0x09, 0x11, 0x19, 0x21, 0x29, 0x31, 0x39, 0x41, 0x49, 0x51, 0x59, 0x61, 0x69, 0x79, 0x81, 0x89, 0x91,
        0x02, 0x0A, 0x12, 0x1A, 0x22, 0x2A, 0x32, 0x3A, 0x42, 0x4A, 0x52, 0x5A, 0x62, 0x7A, 0x82, 0x8A, 0x92,
        0x03, 0x0B, 0x13, 0x1B, 0x23, 0x2B, 0x33, 0x3B, 0x43, 0x4B, 0x53, 0x5B, 0x63, 0x6B, 0x7B, 0x83, 0x8B,
        0x04, 0x0C, 0x14, 0x1C, 0x24, 0x2C, 0x34, 0x3C, 0x44, 0x4C, 0x54, 0x5C, 0x64, 0x74, 0x7C, 0x84, 0x8C, 0x94,
        0x05, 0x0D, 0x15, 0x2D, 0x35, 0x3D, 0x55, 0x5D, 0x65, 0x6D, 0x75, 0x7D, 0x85, 0x8D,
    };

    private readonly Thread _thread;
    private readonly AutoResetEvent _signal = new(false);
    private readonly Fixture _fixture;
    private readonly Rgb[] _pending = new Rgb[102];
    private readonly Rgb[] _shown = new Rgb[102];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly List<double> _intervals = new();
    private volatile bool _running = true, _full = true, _release = true;
    private string _lampPath;
    private int _submitted, _flushed;
    private double _lastFull, _lastSend;
    private int _silent; // packets in a row without an answer
    private HidStream _stream;

    public string Name => L.T("Klavye");
    public string Status { get; private set; } = L.T("Aranıyor…");
    public IReadOnlyList<Fixture> Fixtures { get; private set; } = Array.Empty<Fixture>();
    public event Action FixturesChanged;

    // ---- battery (query only) ----------------------------------------------------------------------
    /// <param name="Sleep">Idle time before the keyboard turns its lights off / sleeps, as text.</param>
    public sealed record KeyboardInfo(int Battery, bool Charging, string Sleep);
    public KeyboardInfo Info { get; private set; }
    public event Action InfoChanged;
    private long _nextInfo;
    public void RequestInfo() { _nextInfo = 0; _signal.Set(); }

    /// <summary>02 12 01 → [6] battery %, [9] 1 = charging, [7] sleep setting (same table as the mouse).</summary>
    private void ReadInfo()
    {
        var b = new byte[64];
        b[0] = 0x02; b[1] = 0x12; b[2] = 0x01;
        _stream.Write(b);
        for (int i = 0; i < 6; i++)
        {
            byte[] r;
            try { r = _stream.Read(); } catch (TimeoutException) { continue; }
            if (r.Length < 10 || r[1] != 0x12 || r[2] != 0x01) continue; // late answers to color packets
            string[] sleep = { L.T("1 dakika"), L.T("2 dakika"), L.T("3 dakika"), L.T("5 dakika"), L.T("10 dakika") };
            Info = new KeyboardInfo(r[6], r[9] == 1, r[7] < sleep.Length ? sleep[r[7]] : L.T("kapalı"));
            InfoChanged?.Invoke();
            return;
        }
    }

    public ScopeKeyboardBackend()
    {
        var names = new string[102];
        foreach (var k in KeyboardLayout.Scope96) foreach (int led in k.Leds) names[led] = k.Label;
        names[53] = "Caps Lock"; // marks the fixture for KeyboardLayout.For
        _fixture = new Fixture
        {
            Id = "orgb:ROG OMNI RECEIVER:Keyboard", // same id as through OpenRGB: keeps position and painted keys
            Name = "ROG Strix Scope II 96", Kind = FixtureKind.Matrix, LedCount = 102, LedNames = names, Colors = new Rgb[102],
        };
        _thread = new Thread(Worker) { IsBackground = true, Name = "Scope backend" };
    }

    public void Start() => _thread.Start();

    public void Submit()
    {
        lock (Engine.Sync)
        {
            if (_fixture.Colors is not { Length: 102 }) return;
            Array.Copy(_fixture.Colors, _pending, 102);
            _submitted++;
        }
        _signal.Set();
    }

    public bool Drain(int timeoutMs)
    {
        long end = Environment.TickCount64 + timeoutMs;
        int target = Volatile.Read(ref _submitted);
        while (_stream != null && _silent == 0 && Volatile.Read(ref _flushed) - target < 0)
        {
            if (Environment.TickCount64 > end) return false;
            Thread.Sleep(5);
        }
        return true;
    }

    public void ForceResend() { _release = true; _full = true; }

    /// <summary>Call after OpenRGB (re)connected: its detection takes the keyboard into host-controlled mode.</summary>
    public void Release() { ForceResend(); _signal.Set(); }

    /// <summary>Standard LampArrayControl report: let the keyboard firmware (and thus the direct command) own the LEDs.</summary>
    private void SetAutonomous()
    {
        try
        {
            var dev = DeviceList.Local.GetHidDevices(AsusVid, OmniPid).FirstOrDefault(d => d.DevicePath == _lampPath);
            if (dev == null || !dev.TryOpen(out var s)) { Log.Warn("Keyboard: LampArray interface not available"); return; }
            using (s)
            {
                var b = new byte[dev.GetMaxFeatureReportLength()];
                b[0] = 6; b[1] = 1;
                s.SetFeature(b);
            }
            Log.Info("Keyboard set to autonomous mode");
        }
        catch (Exception ex) { Log.Error("Keyboard: autonomous mode failed", ex); }
    }

    private void Worker()
    {
        int sentSeq = -10;
        while (_running)
        {
            try
            {
                if (_stream == null && !Open()) { _signal.WaitOne(5000); continue; }

                if (_release) { _release = false; SetAutonomous(); _full = true; _bindingsDirty = true; }
                if (_silent == 0 && _bindingsDirty) { _bindingsDirty = false; SendBindings(); }
                if (_silent == 0 && Environment.TickCount64 >= _nextInfo) { _nextInfo = Environment.TickCount64 + 60_000; ReadInfo(); }

                // Asleep, switched off or on the cable: ask only now and then.
                if (_silent >= 4) { Status = L.T("Yanıt yok (uyuyor ya da kabloda)"); Thread.Sleep(700); _full = true; }

                // Engine frames come twice as often as the keyboard can show them: take every second one,
                // or whatever is there when no more arrive (static theme).
                bool more = _signal.WaitOne(60);
                if (!_running) break;
                if (more && Volatile.Read(ref _submitted) - sentSeq < 2) continue;

                Rgb[] frame; int seq;
                lock (Engine.Sync) { frame = (Rgb[])_pending.Clone(); seq = _submitted; }
                if (seq == 0) continue;
                double now = _clock.Elapsed.TotalMilliseconds;
                bool full = _full || now - _lastFull > 5000;
                _full = false;
                if (full) _lastFull = now;
                if (Send(frame, full)) RecordInterval(now);
                sentSeq = seq;
                Volatile.Write(ref _flushed, seq);
            }
            catch (Exception ex)
            {
                Log.Warn($"Keyboard: {ex.GetType().Name}: {ex.Message} — reconnecting");
                Close();
                Status = L.T("Bağlantı koptu, yeniden aranıyor…");
                _signal.WaitOne(1500);
            }
        }
        Close();
    }

    /// <summary>Sends changed keys (or all of them). Returns false when nothing had to be sent.</summary>
    private bool Send(Rgb[] frame, bool full)
    {
        var leds = new List<int>(102);
        for (int i = 0; i < 102; i++) if (Ids[i] >= 0 && (full || frame[i] != _shown[i])) leds.Add(i);
        for (int s = 0; s < leds.Count; s += PerPacket)
        {
            int n = Math.Min(PerPacket, leds.Count - s);
            var b = new byte[64];
            b[0] = 0x02; b[1] = 0xC0; b[2] = 0x81; b[3] = (byte)n;
            for (int i = 0; i < n; i++)
            {
                int led = leds[s + i];
                b[5 + 4 * i] = (byte)Ids[led]; b[6 + 4 * i] = frame[led].R; b[7 + 4 * i] = frame[led].G; b[8 + 4 * i] = frame[led].B;
            }
            _stream.Write(b);
            if (!Answered())
            {
                _silent++;
                _full = true;
                return false;
            }
            if (_silent >= 4) _release = true; // woke up or came back from the cable
            if (_silent > 0) { _silent = 0; _full = true; }
            Status = L.T("Bağlı (kablosuz)");
            for (int i = 0; i < n; i++) _shown[leds[s + i]] = frame[leds[s + i]];
        }
        return leds.Count > 0;
    }

    private bool Answered()
    {
        for (int i = 0; i < 4; i++)
        {
            byte[] r;
            try { r = _stream.Read(); } catch (TimeoutException) { return false; }
            if (r.Length > 2 && r[1] == 0xC0) return true;
            if (r.Length > 2 && r[1] == 0xFF && r[2] == 0xAA) return false;
        }
        return false;
    }

    private bool Open()
    {
        var omni = DeviceList.Local.GetHidDevices(AsusVid, OmniPid).ToList();
        var lamp = omni.FirstOrDefault(d => d.DevicePath.Contains("mi_04", StringComparison.OrdinalIgnoreCase));
        string serial = Serial(lamp);
        var target = serial == null ? null : omni.FirstOrDefault(d => d.DevicePath.Contains("mi_02&col02", StringComparison.OrdinalIgnoreCase) && Serial(d) == serial);
        if (target == null)
        {
            Status = L.T("Alıcı bulunamadı");
            if (Fixtures.Count > 0) { lock (Engine.Sync) Fixtures = Array.Empty<Fixture>(); FixturesChanged?.Invoke(); }
            return false;
        }
        if (!target.TryOpen(out _stream)) { Status = L.T("Klavye açılamadı"); _stream = null; return false; }
        _stream.ReadTimeout = 100;
        _stream.WriteTimeout = 500;
        _lampPath = lamp.DevicePath;
        _release = true; _full = true; _silent = 0; _intervals.Clear();
        Log.Info("Keyboard connected via receiver: " + target.DevicePath);
        if (Fixtures.Count == 0) { lock (Engine.Sync) Fixtures = new[] { _fixture }; FixturesChanged?.Invoke(); }
        return true;
    }

    private static string Serial(HidDevice d) { try { return d?.GetSerialNumber(); } catch { return null; } }

    private void RecordInterval(double now)
    {
        double ms = now - _lastSend;
        _lastSend = now;
        if (_intervals.Count >= 300 || ms > 500) return;
        _intervals.Add(ms);
        if (_intervals.Count < 300) return;
        var s = _intervals.OrderBy(x => x).ToList();
        Log.Info($"Keyboard frame interval ms: p5 {s[15]:F1}, median {s[150]:F1}, p95 {s[285]:F1}, max {s[299]:F1}");
    }

    // ---- key bindings ------------------------------------------------------------------------------
    // The keyboard forgets bindings when switched off (tested 2026-12-07), and nothing is saved in it on
    // purpose: the app sends them after every (re)connect and wake-up.
    /// <summary>Supplies the bindings to send (source wire code → binding).</summary>
    public Func<IReadOnlyDictionary<int, KeyBinding>> Bindings;
    private volatile bool _bindingsDirty = true;
    private readonly HashSet<int> _bound = new();          // keys we changed on the keyboard
    private readonly List<int> _resets = new();            // keys to put back to themselves

    /// <summary>Send the bindings again; <paramref name="reset"/> are keys whose binding was removed.</summary>
    public void UpdateBindings(IEnumerable<int> reset = null)
    {
        if (reset != null) lock (_resets) _resets.AddRange(reset);
        _bindingsDirty = true;
        _signal.Set();
    }

    private void SendBindings()
    {
        List<int> resets;
        lock (_resets) { resets = _resets.Distinct().ToList(); _resets.Clear(); }
        foreach (int src in resets) { Remap(src, src); _bound.Remove(src); }
        var all = Bindings?.Invoke();
        if (all == null) return;
        foreach (var (src, b) in all)
        {
            bool ok = b.Type == "combo" ? Combo(src, b.Keys) : Remap(src, b.Code);
            if (ok) _bound.Add(src);
        }
        if (all.Count + resets.Count > 0) Log.Info($"Keyboard: {all.Count} key binding(s) sent, {resets.Count} reset");
    }

    /// <summary>02 51 20 src 00 lo hi — the key now acts as <paramref name="code"/> (same code = default).</summary>
    private bool Remap(int src, int code)
    {
        if (src <= 0 || code <= 0) return false;
        return Command(new byte[] { 0x02, 0x51, 0x20, (byte)src, 0x00, (byte)code, (byte)(code >> 8) });
    }

    /// <summary>Key combo in the key's macro slot: header 51 18 02 00 src, then 53-records (code, 2=down / 1=up)
    /// for every key down in order, up in reverse order, ending with FF. Format from G-Helper; not saved.</summary>
    private bool Combo(int src, List<int> keys)
    {
        if (keys == null || keys.Count == 0) return false;
        if (!Command(new byte[] { 0x02, 0x51, 0x18, 0x02, 0x00, (byte)src })) return false;
        var records = new List<byte[]>();
        foreach (int k in keys) records.Add(new byte[] { (byte)k, 2, 0, 0 });
        for (int i = keys.Count - 1; i >= 0; i--) records.Add(new byte[] { (byte)keys[i], 1, 0, 0 });
        records.Add(new byte[] { 0xFF, 0, 0, 0 });
        for (int s = 0; s < records.Count; s += 4)
        {
            int n = Math.Min(4, records.Count - s);
            var p = new List<byte> { 0x02, 0x53, (byte)src, (byte)n, (byte)(s == 0 ? 0 : 1) };
            for (int i = 0; i < n; i++) p.AddRange(records[s + i]);
            if (!Command(p.ToArray())) return false;
        }
        return true;
    }

    /// <summary>Writes one packet and waits for the keyboard's answer to it.</summary>
    private bool Command(byte[] data)
    {
        var b = new byte[64];
        Array.Copy(data, b, data.Length);
        _stream.Write(b);
        for (int i = 0; i < 6; i++)
        {
            byte[] r;
            try { r = _stream.Read(); } catch (TimeoutException) { continue; }
            if (r.Length < 3) continue;
            if (r[1] == 0xFF && r[2] == 0xAA) { Log.Warn($"Keyboard refused {data[1]:X2} {data[2]:X2}"); return false; }
            if (r[1] == data[1] && (data[1] == 0x53 || r[2] == data[2])) return true;
        }
        Log.Warn($"Keyboard: no answer to {data[1]:X2} {data[2]:X2}");
        return false;
    }

    private void Close()
    {
        try { _stream?.Dispose(); } catch { }
        _stream = null;
    }

    public void Dispose()
    {
        _running = false;
        _signal.Set();
        _thread.Join(2000);
    }
}
