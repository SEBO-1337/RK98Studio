using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RK98Studio.Core.Menu;

namespace RK98Studio.App.Services;

/// <summary>
/// Symbole von Programmen, Ordnern und Startmenue-Apps, so wie der Explorer sie zeigt.
/// Die Shell arbeitet auf einem eigenen STA-Thread; die Bilder sind eingefroren und auf jedem Thread nutzbar.
/// </summary>
public static class ShellIcons
{
    /// <summary>Kantenlaenge in Pixeln; gross genug fuer 200 % Anzeigeskalierung bei 24 px Darstellung.</summary>
    private const int Size = 48;
    private const int IconOnly = 0x4;      // SIIGBF_ICONONLY: keine Vorschaubilder von Dateiinhalten
    private const int BiRgb = 0, DibRgbColors = 0;

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(NativeSize size, int flags, out nint bitmap);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize { public int Cx, Cy; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeBitmap
    {
        public int Type, Width, Height, WidthBytes;
        public ushort Planes, BitsPixel;
        public nint Bits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public int Size, Width, Height;
        public ushort Planes, BitCount;
        public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, nint bindCtx, [In] ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out object item);

    [DllImport("gdi32.dll")]
    private static extern int GetObjectW(nint h, int size, out NativeBitmap bm);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(nint dc, nint bitmap, uint start, uint lines, [Out] byte[] bits, ref BitmapInfoHeader info, uint usage);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint h);

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint hwnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint hwnd, nint dc);

    private static readonly ConcurrentDictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly BlockingCollection<Action> Queue = [];

    static ShellIcons()
    {
        var t = new Thread(() =>
        {
            foreach (var work in Queue.GetConsumingEnumerable()) work();
        }) { IsBackground = true, Name = "Shell-Symbole" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    /// <summary>Schon geladenes Symbol oder null.</summary>
    public static ImageSource? Cached(string target) => Cache.TryGetValue(target, out var img) ? img : null;

    /// <summary>Symbol fuer ein Ziel des Knopf-Menues; null, wenn es keines gibt (z. B. Webseite).</summary>
    public static Task<ImageSource?> GetAsync(string target)
    {
        if (Cache.TryGetValue(target, out var img)) return Task.FromResult(img);
        var tcs = new TaskCompletionSource<ImageSource?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Queue.Add(() =>
        {
            try { tcs.SetResult(Cache.GetOrAdd(target, Load)); }
            catch (Exception ex) { tcs.SetException(ex); }
        });
        return tcs.Task;
    }

    private static ImageSource? Load(string target)
    {
        if (MenuItemConfig.IsWebAddress(target)) return null;
        if (!MenuItemConfig.IsAppsFolder(target) && !File.Exists(target) && !Directory.Exists(target)) return null;
        nint hbm = 0;
        try
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            SHCreateItemFromParsingName(target, 0, ref iid, out var obj);
            var factory = (IShellItemImageFactory)obj;
            try
            {
                if (factory.GetImage(new NativeSize { Cx = Size, Cy = Size }, IconOnly, out hbm) != 0 || hbm == 0) return null;
            }
            finally
            {
                Marshal.ReleaseComObject(factory);
            }
            return ToImage(hbm);
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or InvalidCastException or FileNotFoundException)
        {
            return null;
        }
        finally
        {
            if (hbm != 0) DeleteObject(hbm);
        }
    }

    /// <summary>GDI-Bild mit Alphakanal in ein WPF-Bild umwandeln (CreateBitmapSourceFromHBitmap verliert die Transparenz).</summary>
    private static BitmapSource? ToImage(nint hbm)
    {
        if (GetObjectW(hbm, Marshal.SizeOf<NativeBitmap>(), out var bm) == 0) return null;
        int w = bm.Width, h = Math.Abs(bm.Height);
        var info = new BitmapInfoHeader
        {
            Size = Marshal.SizeOf<BitmapInfoHeader>(), Width = w, Height = -h, // negativ = von oben nach unten
            Planes = 1, BitCount = 32, Compression = BiRgb,
        };
        var bits = new byte[w * h * 4];
        var dc = GetDC(0);
        try
        {
            if (GetDIBits(dc, hbm, 0, (uint)h, bits, ref info, DibRgbColors) == 0) return null;
        }
        finally
        {
            ReleaseDC(0, dc);
        }
        // Manche Symbole haben gar keinen Alphakanal: dann ist alles deckend
        var hasAlpha = false;
        for (var i = 3; i < bits.Length && !hasAlpha; i += 4) hasAlpha = bits[i] != 0;
        var img = BitmapSource.Create(w, h, 96, 96, hasAlpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, bits, w * 4);
        img.Freeze();
        return img;
    }

    /// <summary>Fuer Tests und den Programmwaehler: Arbeit auf dem Shell-Thread ausfuehren.</summary>
    internal static Task<T> RunAsync<T>(Func<T> work)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Queue.Add(() =>
        {
            try { tcs.SetResult(work()); }
            catch (Exception ex) { tcs.SetException(ex); }
        });
        return tcs.Task;
    }
}
