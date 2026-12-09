using HidSharp;
using RGBlight.Core;

namespace RGBlight.Devices;

/// <summary>
/// ASUS ROG Keris II Origin, driven directly over HID (OpenRGB 1.1 has no driver for it).
/// Protocol (see docs/keris2-protocol.md): payload <c>51 28 zone 00 mode brightness R G B</c>,
/// zones 0 logo / 1 scroll / 2 underglow / 3 all. Only the volatile "set" command is used —
/// the save command (<c>50 03</c>) is never sent, so nothing is written to the mouse's memory.
///   wired    0B05:1C0C, interface 0,           report ID 0x00, 65-byte reports
///   wireless 0B05:1ACE (mouse receiver), MI_02 COL03, report ID 0x03, 64-byte reports
/// </summary>
public sealed class KerisMouseBackend : ILightBackend
{
    private const int AsusVid = 0x0B05, WiredPid = 0x1C0C, OmniPid = 0x1ACE;

    private readonly Thread _thread;
    private readonly AutoResetEvent _signal = new(false);
    private volatile bool _running = true;
    private readonly Fixture _fixture;
    private readonly Rgb[] _pending = new Rgb[3];
    private Rgb[] _sent;
    private int _submitted, _flushed;   // frame counters, see Drain
    private volatile bool _forceResend;
    private HidStream _stream;
    private byte _reportId;
    private int _reportLen;
    private string _connection;

    public string Name => "Keris II Origin";
    public string Status { get; private set; } = L.T("Aranıyor…");
    public IReadOnlyList<Fixture> Fixtures { get; private set; } = Array.Empty<Fixture>();
    public event Action FixturesChanged;

    public KerisMouseBackend()
    {
        _fixture = new Fixture
        {
            Id = "keris2:mouse", Name = "ROG Keris II Origin", Kind = FixtureKind.Mouse, LedCount = 3,
            LedNames = new[] { "Logo", L.T("Tekerlek"), L.T("Alt ışık") }, Colors = new Rgb[3],
        };
        _thread = new Thread(Worker) { IsBackground = true, Name = "Keris backend" };
    }

    public void Start() => _thread.Start();

    public void Submit()
    {
        lock (Engine.Sync)
        {
            if (_fixture.Colors == null || _fixture.Colors.Length < 3) return;
            Array.Copy(_fixture.Colors, _pending, 3);
            _submitted++;
        }
        _signal.Set();
    }

    public bool Drain(int timeoutMs)
    {
        long end = Environment.TickCount64 + timeoutMs;
        int target = Volatile.Read(ref _submitted);
        while (_stream != null && Volatile.Read(ref _flushed) - target < 0)
        {
            if (Environment.TickCount64 > end) return false;
            Thread.Sleep(5);
        }
        return true;
    }

    public void ForceResend() => _forceResend = true;

    private void Worker()
    {
        int sentSeq = -10;
        while (_running)
        {
            try
            {
                if (_stream == null && !Open()) { _signal.WaitOne(5000); continue; }
                // Same rhythm as the keyboard: every second engine frame, or the last one when no more arrive.
                bool more = _signal.WaitOne(60);
                if (Environment.TickCount64 >= _nextBattery) { _nextBattery = Environment.TickCount64 + 60_000; _infoWanted = true; } // battery for the main window
                if (!_running) break;
                if (Interlocked.Exchange(ref _dpiWanted, null) is int[] dpi) WriteDpi(dpi);
                int level = Interlocked.Exchange(ref _levelWanted, -1);
                if (level >= 0)
                {
                    // 51 31 09 00 n switches the active level; n counts from 1 (0 is refused). Verified 2026-12-07. Not saved.
                    var b = new byte[_reportLen];
                    b[0] = _reportId; b[1] = 0x51; b[2] = 0x31; b[3] = 0x09; b[4] = 0; b[5] = (byte)(level + 1);
                    Command(b);
                    Log.Info($"Mouse: active DPI level -> {level + 1}");
                }
                if (_infoWanted)
                {
                    _infoWanted = false;
                    Info = ReadInfo();
                    InfoChanged?.Invoke();
                }

                if (more && Volatile.Read(ref _submitted) - sentSeq < 2) continue;

                Rgb[] frame;
                int batch;
                lock (Engine.Sync) { frame = (Rgb[])_pending.Clone(); batch = _submitted; }
                sentSeq = batch;
                if (_forceResend) { _forceResend = false; _sent = null; }
                if (_sent != null && frame.AsSpan().SequenceEqual(_sent)) { Volatile.Write(ref _flushed, batch); continue; }

                if (frame[0] == frame[1] && frame[1] == frame[2]) SendZone(3, frame[0]);
                else for (byte z = 0; z < 3; z++) if (_sent == null || frame[z] != _sent[z]) SendZone(z, frame[z]);
                _sent = frame;
                Volatile.Write(ref _flushed, batch);
            }
            catch (Exception ex)
            {
                Log.Warn($"Keris: {ex.GetType().Name}: {ex.Message} — reconnecting");
                Close();
                Status = L.T("Bağlantı koptu, yeniden aranıyor…");
                _signal.WaitOne(1000);
            }
        }
        Close();
    }

    // ---- reading settings (queries only; nothing here changes the mouse) --------------------------
    /// <param name="ActiveLevel">0-based DPI level the mouse is using (profile reply byte 12 minus one).</param>
    /// <param name="LevelColors">Indicator color of each DPI level.</param>
    public sealed record MouseInfo(int Battery, bool Charging, string Sleep, int[] Dpi, int PollingHz, int ActiveLevel, Rgb[] LevelColors);
    public MouseInfo Info { get; private set; }
    public event Action InfoChanged;
    private volatile bool _infoWanted;

    public void RequestInfo() { _infoWanted = true; _signal.Set(); }

    // ---- changing DPI ------------------------------------------------------------------------------
    // Verified on this mouse (2026-12-07): 51 31 sets a level, 50 03 stores it so it survives switching off.
    private int[] _dpiWanted;
    private long _nextBattery;
    private int _levelWanted = -1;

    /// <summary>Makes the mouse use DPI level <paramref name="level"/> (0-based), like pressing its DPI button.</summary>
    public void SetActiveLevel(int level)
    {
        Interlocked.Exchange(ref _levelWanted, Math.Clamp(level, 0, 3));
        _infoWanted = true;
        _signal.Set();
    }
    public const int MinDpi = 100, MaxDpi = 42000, DpiStep = 50;

    /// <summary>Writes the DPI levels that differ, saves them in the mouse, then reads everything back.</summary>
    public void SetDpi(int[] levels)
    {
        Interlocked.Exchange(ref _dpiWanted, (int[])levels.Clone());
        _infoWanted = true;
        _signal.Set();
    }

    private void WriteDpi(int[] wanted)
    {
        var now = Query(0x12, 0x04, 0x02);
        var colors = Query(0x12, 0x04, 0x03); // each level has its own indicator color; write it back unchanged
        if (now == null || colors == null) { Log.Warn("Mouse: DPI not changed, no answer"); return; }
        bool changed = false;
        for (int i = 0; i < wanted.Length && i < 4; i++)
        {
            int dpi = Math.Clamp(wanted[i] / DpiStep * DpiStep, MinDpi, MaxDpi);
            int raw = (dpi - 50) / 50;
            if ((now[5 + 4 * i] | now[6 + 4 * i] << 8) == raw) continue;
            var b = new byte[_reportLen];
            b[0] = _reportId; b[1] = 0x51; b[2] = 0x31; b[3] = (byte)i; b[4] = 0;
            b[5] = (byte)raw; b[6] = (byte)(raw >> 8);
            b[7] = colors[5 + 3 * i]; b[8] = colors[6 + 3 * i]; b[9] = colors[7 + 3 * i];
            Command(b);
            Log.Info($"Mouse: DPI level {i + 1} -> {dpi}");
            changed = true;
        }
        if (!changed) return;
        var save = new byte[_reportLen];
        save[0] = _reportId; save[1] = 0x50; save[2] = 0x03;
        Command(save);
        Log.Info("Mouse: settings saved in the mouse");
    }

    private void Command(byte[] b)
    {
        _stream.Write(b);
        for (int i = 0; i < 6; i++)
        {
            var r = new byte[_reportLen];
            try { _stream.Read(r); } catch (TimeoutException) { continue; }
            if (r[1] == b[1] && r[2] == b[2]) return;
        }
        Log.Warn($"Mouse: no answer to {b[1]:X2} {b[2]:X2}");
    }

    private byte[] Query(byte a, byte b, byte c = 0)
    {
        var buf = new byte[_reportLen];
        buf[0] = _reportId; buf[1] = a; buf[2] = b; buf[3] = c;
        _stream.Write(buf);
        for (int i = 0; i < 6; i++)
        {
            var r = new byte[_reportLen];
            try { _stream.Read(r); } catch (TimeoutException) { continue; }
            if (r[1] == a && r[2] == b && r[3] == c) return r; // skip late echoes of color commands
        }
        return null;
    }

    private MouseInfo ReadInfo()
    {
        var bat = Query(0x12, 0x07);
        var dpi = Query(0x12, 0x04, 0x02);
        var pol = Query(0x12, 0x04);
        var prof = Query(0x12, 0x00);
        if (bat == null || dpi == null || pol == null) return null;
        int slots = prof != null && prof[19] is >= 2 and <= 4 ? prof[19] : 4;
        var values = Enumerable.Range(0, slots).Select(i => (dpi[5 + 4 * i] | dpi[6 + 4 * i] << 8) * 50 + 50).ToArray();
        string[] sleep = { L.T("1 dakika"), L.T("2 dakika"), L.T("3 dakika"), L.T("5 dakika"), L.T("10 dakika") };
        int[] hz = { 125, 250, 500, 1000 };
        int h = pol[13] & 7;
        var col = Query(0x12, 0x04, 0x03);
        var colors = Enumerable.Range(0, slots).Select(i => col == null ? Rgb.Black : new Rgb(col[5 + 3 * i], col[6 + 3 * i], col[7 + 3 * i])).ToArray();
        // Byte 12 counts levels from 1 on this mouse (seen 3 → 4 → 1 while pressing the DPI button, 2026-12-07).
        int active = prof != null && prof[12] >= 1 && prof[12] <= slots ? prof[12] - 1 : -1;
        return new MouseInfo(bat[5], bat[10] > 0, bat[6] < sleep.Length ? sleep[bat[6]] : L.T("kapalı"), values, h < hz.Length ? hz[h] : 0, active, colors);
    }

    private void SendZone(byte zone, Rgb c)
    {
        var buf = new byte[_reportLen];
        buf[0] = _reportId;
        buf[1] = 0x51; buf[2] = 0x28; buf[3] = zone; buf[4] = 0x00;
        buf[5] = 0x00;  // static
        buf[6] = 100;   // brightness 0..100 (color is already scaled by the engine)
        buf[7] = c.R; buf[8] = c.G; buf[9] = c.B;
        _stream.Write(buf);
        // The device echoes each command; reading it keeps the input queue empty and paces our writes.
        try { _stream.Read(new byte[_reportLen]); } catch (TimeoutException) { }
    }

    private bool Open()
    {
        var all = DeviceList.Local.GetHidDevices(AsusVid).ToList();

        // Prefer the cable when it's plugged in.
        var wired = all.FirstOrDefault(d => d.ProductID == WiredPid && d.DevicePath.Contains("mi_00", StringComparison.OrdinalIgnoreCase)
                                            && SafeMaxOut(d) == 65);
        HidDevice target = wired;
        if (target != null) { _reportId = 0x00; _reportLen = 65; _connection = L.T("kablolu"); }
        else
        {
            // Two Omni receivers share the PID; the keyboard's one exposes a LampArray (MI_04) interface.
            var omni = all.Where(d => d.ProductID == OmniPid).ToList();
            var keyboardSerials = omni.Where(d => d.DevicePath.Contains("mi_04", StringComparison.OrdinalIgnoreCase))
                                      .Select(SafeSerial).Where(s => s != null).ToHashSet();
            var candidates = omni.Where(d => d.DevicePath.Contains("mi_02&col03", StringComparison.OrdinalIgnoreCase)).ToList();
            target = candidates.FirstOrDefault(d => SafeSerial(d) is string s && !keyboardSerials.Contains(s));
            if (target == null && candidates.Count == 1 && keyboardSerials.Count == 0) target = candidates[0];
            if (target != null) { _reportId = 0x03; _reportLen = SafeMaxOut(target) > 0 ? SafeMaxOut(target) : 64; _connection = L.T("kablosuz"); }
        }

        if (target == null)
        {
            if (Fixtures.Count != 0) { Fixtures = Array.Empty<Fixture>(); FixturesChanged?.Invoke(); }
            Status = L.T("Fare bulunamadı");
            return false;
        }

        if (!target.TryOpen(out _stream)) { Status = L.T("Fare açılamadı (başka bir program kullanıyor olabilir)"); _stream = null; return false; }
        _stream.ReadTimeout = 50;
        _stream.WriteTimeout = 500;
        _sent = null;
        Status = L.F("Bağlı ({0})", _connection);
        Log.Info($"Keris connected via {_connection}: {target.DevicePath}");
        if (Fixtures.Count == 0) { lock (Engine.Sync) Fixtures = new[] { _fixture }; FixturesChanged?.Invoke(); }
        return true;
    }

    private static int SafeMaxOut(HidDevice d) { try { return d.GetMaxOutputReportLength(); } catch { return 0; } }
    private static string SafeSerial(HidDevice d) { try { return d.GetSerialNumber(); } catch { return null; } }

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
