// Erzeugt das Programmsymbol von RK98 Studio: eine Taste mit Regenbogen-Leuchten auf dunkler Kachel.
// Jede Groesse wird einzeln gezeichnet (nicht skaliert), damit auch 16 px scharf bleiben.
//
// Aufruf: dotnet run --project tools/IconGen -- <Ziel.ico> [Vorschau.png]

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

var icoPath = args.Length > 0 ? args[0] : "RK98Studio.ico";
var previewPath = args.Length > 1 ? args[1] : null;

int[] sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
var images = sizes.Select(IconArt.Render).ToList();
IcoWriter.Write(icoPath, images);
Console.WriteLine($"Symbol geschrieben: {icoPath} ({string.Join(", ", sizes)} px)");

if (previewPath != null)
{
    IconArt.Preview(images, previewPath);
    Console.WriteLine($"Vorschau: {previewPath}");
}

internal static class IconArt
{
    // Alle Masse im 256er-Raster, werden je Groesse umgerechnet
    private const float TileInset = 8, TileRadius = 56;
    private static readonly RectangleF KeyRect = new(50, 58, 156, 144);
    private const float KeyRadius = 30, RingWidth = 11;

    private static readonly Color TileTop = Color.FromArgb(46, 51, 62);
    private static readonly Color TileBottom = Color.FromArgb(17, 19, 25);
    private static readonly Color KeyBase = Color.FromArgb(34, 38, 46);
    private static readonly Color KeyFaceTop = Color.FromArgb(92, 100, 116);
    private static readonly Color KeyFaceBottom = Color.FromArgb(58, 64, 77);

    public static Bitmap Render(int size)
    {
        var u = size / 256f;
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        Setup(g);
        g.Clear(Color.Transparent);

        // 1) Kachel
        using var tile = RoundRect(Scale(new RectangleF(TileInset, TileInset, 256 - 2 * TileInset, 256 - 2 * TileInset), u), TileRadius * u);
        using (var b = new LinearGradientBrush(new PointF(0, 0), new PointF(0, size), TileTop, TileBottom))
            g.FillPath(b, tile);

        // 2) Regenbogen-Leuchten rund um die Taste (weicher Schein + scharfer Ring)
        var key = Scale(KeyRect, u);
        using var ring = RainbowRing(size, key, KeyRadius * u, Math.Max(1.2f, RingWidth * u));
        using var glow = Blur(RainbowRing(size, key, KeyRadius * u, Math.Max(2f, RingWidth * 3f * u)), size >= 128 ? 4 : size >= 40 ? 3 : 1);
        g.SetClip(tile);
        DrawWithAlpha(g, glow, size, size >= 32 ? 0.7f : 0.9f);
        DrawWithAlpha(g, ring, size, 0.95f);

        // 3) Taste: dunkler Sockel, hellere Oberseite
        using (var basePath = RoundRect(key, KeyRadius * u))
        using (var b = new SolidBrush(KeyBase))
            g.FillPath(b, basePath);

        var face = new RectangleF(key.X + 16 * u, key.Y + 10 * u, key.Width - 32 * u, key.Height - 40 * u);
        using (var facePath = RoundRect(face, 20 * u))
        using (var b = new LinearGradientBrush(new PointF(0, face.Top), new PointF(0, face.Bottom), KeyFaceTop, KeyFaceBottom))
            g.FillPath(b, facePath);

        // 4) Lichtkante oben auf der Taste (erst ab 32 px sichtbar)
        if (size >= 32)
        {
            using var pen = new Pen(Color.FromArgb(70, 255, 255, 255), Math.Max(1f, 3 * u)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(pen, face.Left + 22 * u, face.Top + 7 * u, face.Right - 22 * u, face.Top + 7 * u);
        }

        g.ResetClip();
        return bmp;
    }

    /// <summary>Alle Groessen nebeneinander, auf hellem und dunklem Grund.</summary>
    public static void Preview(IReadOnlyList<Bitmap> images, string path)
    {
        var w = images.Sum(i => i.Width + 16) + 16;
        var h = (images.Max(i => i.Height) + 32) * 2;
        using var bmp = new Bitmap(w, h);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.FromArgb(243, 243, 243));
        using (var dark = new SolidBrush(Color.FromArgb(32, 32, 32))) g.FillRectangle(dark, 0, h / 2, w, h / 2);
        for (var row = 0; row < 2; row++)
        {
            var x = 16;
            foreach (var img in images)
            {
                g.DrawImageUnscaled(img, x, row * h / 2 + 16);
                x += img.Width + 16;
            }
        }
        bmp.Save(path, ImageFormat.Png);
    }

    private static void Setup(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.CompositingQuality = CompositingQuality.HighQuality;
    }

    private static RectangleF Scale(RectangleF r, float u) => new(r.X * u, r.Y * u, r.Width * u, r.Height * u);

    /// <summary>Ring entlang des Tastenrands; der Farbton folgt dem Winkel um die Mitte.</summary>
    private static Bitmap RainbowRing(int size, RectangleF r, float radius, float width)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        Setup(g);
        using var path = RoundRect(r, radius);
        path.Flatten(null, 0.1f);
        var pts = path.PathPoints;
        var cx = r.X + r.Width / 2;
        var cy = r.Y + r.Height / 2;
        for (var i = 0; i < pts.Length; i++)
        {
            var a = pts[i];
            var b = pts[(i + 1) % pts.Length];
            var angle = Math.Atan2((a.Y + b.Y) / 2 - cy, (a.X + b.X) / 2 - cx) * 180 / Math.PI;
            using var pen = new Pen(Hue((angle + 450) % 360), width) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(pen, a, b);
        }
        return bmp;
    }

    /// <summary>Weichzeichnen: schrittweise halbieren und wieder verdoppeln (wirkt wie ein weicher Schein).</summary>
    private static Bitmap Blur(Bitmap src, int steps)
    {
        var size = src.Width;
        var cur = src;
        var w = size;
        for (var i = 0; i < steps && w > 2; i++)
        {
            w /= 2;
            cur = Resize(cur, w);
        }
        while (w < size)
        {
            w = Math.Min(size, w * 2);
            cur = Resize(cur, w);
        }
        return cur;
    }

    private static Bitmap Resize(Bitmap src, int size)
    {
        var dst = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(dst))
        {
            Setup(g);
            using var attr = new ImageAttributes();
            attr.SetWrapMode(WrapMode.TileFlipXY); // keine dunklen Raender beim Skalieren
            g.DrawImage(src, new Rectangle(0, 0, size, size), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, attr);
        }
        src.Dispose();
        return dst;
    }

    private static void DrawWithAlpha(Graphics g, Image img, int size, float alpha)
    {
        using var attr = new ImageAttributes();
        attr.SetColorMatrix(new ColorMatrix { Matrix33 = alpha });
        g.DrawImage(img, new Rectangle(0, 0, size, size), 0, 0, size, size, GraphicsUnit.Pixel, attr);
    }

    private static Color Hue(double h)
    {
        var x = 1 - Math.Abs(h / 60 % 2 - 1);
        var (r, g, b) = (int)(h / 60) switch
        {
            0 => (1d, x, 0d),
            1 => (x, 1d, 0d),
            2 => (0d, 1d, x),
            3 => (0d, x, 1d),
            4 => (x, 0d, 1d),
            _ => (1d, 0d, x),
        };
        // leicht entsaettigt, damit es leuchtet statt zu schreien
        const double soften = 0.12;
        int C(double v) => (int)Math.Round((v * (1 - soften) + soften) * 255);
        return Color.FromArgb(C(r), C(g), C(b));
    }

    private static GraphicsPath RoundRect(RectangleF r, float rad)
    {
        var d = rad * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

/// <summary>
/// Schreibt eine .ico-Datei. Bis 64 px als klassische 32-Bit-Bitmap (versteht jedes Programm),
/// groessere als PNG (spart Platz, ab Windows Vista ueblich).
/// </summary>
internal static class IcoWriter
{
    public static void Write(string path, IReadOnlyList<Bitmap> images)
    {
        var blobs = images.Select(i => i.Width > 64 ? Png(i) : Dib(i)).ToList();
        using var fs = File.Create(path);
        using var w = new BinaryWriter(fs);
        w.Write((ushort)0);            // reserviert
        w.Write((ushort)1);            // Typ: Symbol
        w.Write((ushort)images.Count);
        var offset = 6 + 16 * images.Count;
        for (var i = 0; i < images.Count; i++)
        {
            var s = images[i].Width;
            w.Write((byte)(s >= 256 ? 0 : s));
            w.Write((byte)(s >= 256 ? 0 : s));
            w.Write((byte)0);           // keine Palette
            w.Write((byte)0);
            w.Write((ushort)1);         // Ebenen
            w.Write((ushort)32);        // Bit pro Pixel
            w.Write(blobs[i].Length);
            w.Write(offset);
            offset += blobs[i].Length;
        }
        foreach (var b in blobs) w.Write(b);
    }

    private static byte[] Png(Bitmap bmp)
    {
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }

    /// <summary>BITMAPINFOHEADER + BGRA-Pixel (von unten nach oben) + 1-Bit-Maske.</summary>
    private static byte[] Dib(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        var maskStride = (w + 31) / 32 * 4;
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write(40); bw.Write(w); bw.Write(h * 2);
        bw.Write((ushort)1); bw.Write((ushort)32);
        bw.Write(0); bw.Write(w * h * 4 + maskStride * h);
        bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);

        var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var pixels = new byte[data.Stride * h];
        System.Runtime.InteropServices.Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
        bmp.UnlockBits(data);

        for (var y = h - 1; y >= 0; y--) bw.Write(pixels, y * data.Stride, w * 4);
        for (var y = h - 1; y >= 0; y--)
        {
            var row = new byte[maskStride];
            for (var x = 0; x < w; x++)
                if (pixels[y * data.Stride + x * 4 + 3] == 0) row[x / 8] |= (byte)(0x80 >> (x % 8));
            bw.Write(row);
        }
        return ms.ToArray();
    }
}
