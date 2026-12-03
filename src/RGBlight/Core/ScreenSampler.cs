using System.Diagnostics;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace RGBlight.Core;

/// <summary>
/// Reads the main screen as a tiny picture (about 80 × 45) through Windows' Desktop Duplication.
/// The GPU does the shrinking, nothing is injected into games, and only average colors stay in memory.
/// Runs only while an effect asks for it (<see cref="Request"/>).
/// </summary>
public sealed class ScreenSampler
{
    public static readonly ScreenSampler Shared = new();

    private sealed record Picture(byte[] Rgb, int W, int H, double Top, double Bottom);

    private readonly object _gate = new();
    private Thread _thread;
    private long _wantedUntil;
    private volatile Picture _picture;
    private double _cropTop, _cropBottom;   // black bars, as a fraction of the height

    public bool HasPicture => _picture != null;

    /// <summary>Keeps the capture running for the next two seconds.</summary>
    public void Request()
    {
        Volatile.Write(ref _wantedUntil, Environment.TickCount64 + 2000);
        if (_thread != null) return;
        lock (_gate)
        {
            if (_thread != null) return;
            _thread = new Thread(Run) { IsBackground = true, Name = "Screen sampler" };
            _thread.Start();
        }
    }

    /// <summary>Average color (favoring colorful spots) around (u, v) in 0..1 of the visible picture (black bars excluded).</summary>
    public (double R, double G, double B) Sample(double u, double v, double radius)
    {
        var p = _picture;
        if (p == null) return (0, 0, 0);
        v = p.Top + Math.Clamp(v, 0, 1) * (1 - p.Top - p.Bottom);
        double cx = Math.Clamp(u, 0, 1) * (p.W - 1), cy = v * (p.H - 1), r = Math.Max(0.5, radius * p.W);
        int x0 = Math.Max(0, (int)(cx - r)), x1 = Math.Min(p.W - 1, (int)Math.Ceiling(cx + r));
        int y0 = Math.Max((int)(p.Top * p.H), (int)(cy - r)), y1 = Math.Min(p.H - 1 - (int)(p.Bottom * p.H), (int)Math.Ceiling(cy + r));
        double sr = 0, sg = 0, sb = 0, n = 0;
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                int i = (y * p.W + x) * 3;
                int cr = p.Rgb[i], cg = p.Rgb[i + 1], cb = p.Rgb[i + 2];
                // Colorful spots count more than gray ones, otherwise everything averages to mud.
                double weight = 0.2 + (Math.Max(cr, Math.Max(cg, cb)) - Math.Min(cr, Math.Min(cg, cb))) / 255.0;
                sr += cr * weight; sg += cg * weight; sb += cb * weight; n += weight;
            }
        return n == 0 ? (0, 0, 0) : (sr / n, sg / n, sb / n);
    }

    private void Run()
    {
        while (Environment.TickCount64 < Volatile.Read(ref _wantedUntil))
        {
            try { Capture(); }
            catch (Exception ex)
            {
                // Expected on resolution changes, full-screen switches, the lock screen and UAC prompts.
                Log.Info($"Screen capture restarting: {ex.Message.Split('\n')[0].Trim()}");
                Thread.Sleep(700);
            }
        }
        lock (_gate) _thread = null;
        _picture = null;
    }

    private void Capture()
    {
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        IDXGIAdapter1 adapter = null;
        IDXGIOutput output = null;
        for (uint a = 0; output == null && factory.EnumAdapters1(a, out adapter).Success; a++)
        {
            for (uint o = 0; adapter.EnumOutputs(o, out var candidate).Success; o++)
            {
                var c = candidate.Description.DesktopCoordinates;
                if (c.Left <= 0 && c.Top <= 0 && c.Right > 0 && c.Bottom > 0) { output = candidate; break; } // the primary screen
                candidate.Dispose();
            }
            if (output == null) adapter.Dispose();
        }
        if (output == null) throw new InvalidOperationException("no primary screen");

        using (adapter)
        using (output)
        using (var output1 = output.QueryInterface<IDXGIOutput1>())
        {
            D3D11.D3D11CreateDevice(adapter, DriverType.Unknown, DeviceCreationFlags.BgraSupport, Array.Empty<FeatureLevel>(),
                out ID3D11Device device, out ID3D11DeviceContext ctx).CheckError();
            using (device)
            using (ctx)
            using (var dup = output1.DuplicateOutput(device))
                Loop(device, ctx, dup);
        }
    }

    private void Loop(ID3D11Device device, ID3D11DeviceContext ctx, IDXGIOutputDuplication dup)
    {
        ID3D11Texture2D mipped = null, staging = null;
        ID3D11ShaderResourceView srv = null;
        uint level = 0; int w = 0, h = 0;
        double spent = 0; int frames = 0;
        try
        {
            while (Environment.TickCount64 < Volatile.Read(ref _wantedUntil))
            {
                var sw = Stopwatch.StartNew();
                var hr = dup.AcquireNextFrame(200, out var info, out var resource);
                if (hr.Code == unchecked((int)0x887A0027)) continue; // timeout: the picture didn't change
                hr.CheckError();
                double waited = sw.Elapsed.TotalMilliseconds;
                using (resource)
                {
                    if (info.LastPresentTime != 0)
                    {
                        using var screen = resource.QueryInterface<ID3D11Texture2D>();
                        var d = screen.Description;
                        if (mipped == null)
                        {
                            while ((d.Width >> (int)(level + 1)) >= 64) level++;
                            w = (int)(d.Width >> (int)level); h = (int)Math.Max(1, d.Height >> (int)level);
                            var md = new Texture2DDescription
                            {
                                Width = d.Width, Height = d.Height, MipLevels = level + 1, ArraySize = 1, Format = d.Format,
                                SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Default,
                                BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource, MiscFlags = ResourceOptionFlags.GenerateMips,
                            };
                            mipped = device.CreateTexture2D(md);
                            srv = device.CreateShaderResourceView(mipped);
                            md.Width = (uint)w; md.Height = (uint)h; md.MipLevels = 1; md.Usage = ResourceUsage.Staging;
                            md.BindFlags = BindFlags.None; md.MiscFlags = ResourceOptionFlags.None; md.CPUAccessFlags = CpuAccessFlags.Read;
                            staging = device.CreateTexture2D(md);
                            Log.Info($"Screen capture: {d.Width}x{d.Height} {d.Format}, reading {w}x{h}");
                        }
                        ctx.CopySubresourceRegion(mipped, 0, 0, 0, 0, screen, 0);
                    }
                }
                dup.ReleaseFrame();
                if (info.LastPresentTime != 0)
                {
                    ctx.GenerateMips(srv);
                    ctx.CopySubresourceRegion(staging, 0, 0, 0, 0, mipped, level);
                    Publish(ctx, staging, w, h);
                    spent += sw.Elapsed.TotalMilliseconds - waited;
                    if (++frames == 200) Log.Info($"Screen capture: {spent / frames:F2} ms per picture");
                }
                int rest = 36 - (int)sw.ElapsedMilliseconds; // at most 28 pictures a second
                if (rest > 0) Thread.Sleep(rest);
            }
        }
        finally
        {
            srv?.Dispose(); staging?.Dispose(); mipped?.Dispose();
        }
    }

    private void Publish(ID3D11DeviceContext ctx, ID3D11Texture2D staging, int w, int h)
    {
        var rgb = new byte[w * h * 3];
        var map = ctx.Map(staging, 0, MapMode.Read);
        try
        {
            var row = new byte[w * 4];
            for (int y = 0; y < h; y++)
            {
                Marshal.Copy(map.DataPointer + y * (int)map.RowPitch, row, 0, row.Length); // BGRA
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 3;
                    rgb[i] = row[x * 4 + 2]; rgb[i + 1] = row[x * 4 + 1]; rgb[i + 2] = row[x * 4];
                }
            }
        }
        finally { ctx.Unmap(staging, 0); }

        // Black bars of wide films: ignore up to a quarter at the top and bottom, adapting slowly.
        bool Dark(int y) { for (int x = 0; x < w; x++) { int i = (y * w + x) * 3; if (rgb[i] + rgb[i + 1] + rgb[i + 2] > 36) return false; } return true; }
        int top = 0, bottom = 0, max = h / 4;
        while (top < max && Dark(top)) top++;
        while (bottom < max && Dark(h - 1 - bottom)) bottom++;
        if (top == max || bottom == max) top = bottom = 0; // a dark scene, not bars
        _cropTop += ((double)top / h - _cropTop) * 0.05;
        _cropBottom += ((double)bottom / h - _cropBottom) * 0.05;
        _picture = new Picture(rgb, w, h, _cropTop, _cropBottom);
    }
}
