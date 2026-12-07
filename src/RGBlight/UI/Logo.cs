using System.Drawing.Text;
using SD = System.Drawing;

namespace RGBlight.UI;

/// <summary>
/// The RGBlite logo, drawn in code so no image files are needed: three overlapping translucent circles
/// (blue, yellow, pink) on a transparent background, colors multiplied where they overlap, the name in the middle.
/// Small sizes leave the text out (unreadable below ~48 px).
/// </summary>
public static class Logo
{
    public const string AppName = "RGBlite";

    public static SD.Bitmap Draw(int size, bool withText)
    {
        var bmp = new SD.Bitmap(size, size, SD.Imaging.PixelFormat.Format32bppArgb);
        float s = size;
        PaintCircles(bmp, s);

        if (withText)
        {
            using var g = SD.Graphics.FromImage(bmp);
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using var font = new SD.Font("Segoe UI Semibold", s * 0.125f, SD.FontStyle.Bold, SD.GraphicsUnit.Pixel);
            using var white = new SD.SolidBrush(SD.Color.White);
            var fmt = new SD.StringFormat { Alignment = SD.StringAlignment.Center, LineAlignment = SD.StringAlignment.Center };
            g.DrawString(AppName, font, white, new SD.RectangleF(0, 0, s * 1.0f, s * 1.0f), fmt);
        }
        return bmp;
    }

    // Circle centers (fraction of the size), shared radius. Where they overlap the colors multiply, like stacked colored
    // film: blue × yellow = green, blue × pink = navy, yellow × pink = orange, all three = very dark green (behind the name).
    private static readonly (float X, float Y, float R, float G, float B)[] Circles =
    {
        (0.463f, 0.448f, 0.00f, 0.51f, 0.87f), // blue, upper left
        (0.576f, 0.452f, 1.00f, 0.97f, 0.00f), // yellow, right
        (0.423f, 0.552f, 1.00f, 0.29f, 0.41f), // pink, lower left
    };
    private const float Radius = 0.392f;

    /// <summary>Paints the circles pixel by pixel (the bitmap starts transparent), 4×4 samples per pixel for smooth edges.</summary>
    private static void PaintCircles(SD.Bitmap bmp, float s)
    {
        int n = bmp.Width;
        var rect = new SD.Rectangle(0, 0, n, n);
        var data = bmp.LockBits(rect, SD.Imaging.ImageLockMode.ReadWrite, SD.Imaging.PixelFormat.Format32bppArgb);
        var px = new byte[data.Stride * n];
        System.Runtime.InteropServices.Marshal.Copy(data.Scan0, px, 0, px.Length);
        const int ss = 4;
        float r2 = Radius * Radius;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int i = y * data.Stride + x * 4;
                float sr = 0, sg = 0, sb = 0, cover = 0;
                for (int sy = 0; sy < ss; sy++)
                    for (int sx = 0; sx < ss; sx++)
                    {
                        float fx = (x + (sx + 0.5f) / ss) / s, fy = (y + (sy + 0.5f) / ss) / s;
                        float cr = 1, cg = 1, cb = 1; bool any = false;
                        foreach (var c in Circles)
                        {
                            float dx = fx - c.X, dy = fy - c.Y;
                            if (dx * dx + dy * dy > r2) continue;
                            cr *= c.R; cg *= c.G; cb *= c.B; any = true;
                        }
                        if (any) { sr += cr * 255; sg += cg * 255; sb += cb * 255; cover++; }
                    }
                if (cover == 0) continue;
                // straight (non-premultiplied) alpha: color = average of the covered samples, alpha = coverage
                px[i] = (byte)(sb / cover); px[i + 1] = (byte)(sg / cover); px[i + 2] = (byte)(sr / cover);
                px[i + 3] = (byte)(255 * cover / (ss * ss));
            }
        System.Runtime.InteropServices.Marshal.Copy(px, 0, data.Scan0, px.Length);
        bmp.UnlockBits(data);
    }

    /// <summary>Tray icon (no text).</summary>
    public static SD.Icon TrayIcon()
    {
        using var bmp = Draw(32, withText: false);
        return SD.Icon.FromHandle(bmp.GetHicon());
    }

    /// <summary>WPF image of the logo, for window and title bar icons.</summary>
    public static System.Windows.Media.ImageSource Image(int size, bool withText)
    {
        using var bmp = Draw(size, withText);
        using var ms = new MemoryStream();
        bmp.Save(ms, SD.Imaging.ImageFormat.Png);
        ms.Position = 0;
        var img = new System.Windows.Media.Imaging.BitmapImage();
        img.BeginInit();
        img.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
        img.StreamSource = ms;
        img.EndInit();
        img.Freeze();
        return img;
    }

    /// <summary>Writes a multi-size .ico (16–256 px; text from 64 px up), e.g. for the program file.</summary>
    public static void SaveIco(string path)
    {
        int[] sizes = { 16, 24, 32, 48, 64, 128, 256 };
        var pngs = sizes.Select(sz =>
        {
            using var b = Draw(sz, withText: sz >= 64);
            using var ms = new MemoryStream();
            b.Save(ms, SD.Imaging.ImageFormat.Png);
            return ms.ToArray();
        }).ToList();
        using var fs = File.Create(path);
        using var w = new BinaryWriter(fs);
        w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
        int offset = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
            w.Write(pngs[i].Length); w.Write(offset);
            offset += pngs[i].Length;
        }
        foreach (var p in pngs) w.Write(p);
    }
}
