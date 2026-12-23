using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace RK98Studio.Core.Hid;

/// <summary>Eine HID-Schnittstelle (Collection), wie Windows sie auflistet.</summary>
public sealed record HidInterfaceInfo(string Path, ushort VendorId, ushort ProductId, ushort UsagePage, ushort Usage,
    int InputLength, int OutputLength, int FeatureLength);

/// <summary>Minimaler HID-Zugriff ueber Feature-Reports. Nicht thread-sicher – Aufrufer serialisiert.</summary>
public sealed class HidDevice : IDisposable
{
    private readonly SafeFileHandle _handle;

    public string Path { get; }

    private HidDevice(string path, SafeFileHandle handle)
    {
        Path = path;
        _handle = handle;
    }

    /// <summary>Listet alle HID-Schnittstellen eines Herstellers/Produkts mit ihren Report-Laengen.</summary>
    public static List<HidInterfaceInfo> Enumerate(ushort vendorId, ushort productId)
    {
        var result = new List<HidInterfaceInfo>();
        var tag = $"vid_{vendorId:x4}&pid_{productId:x4}";
        foreach (var path in EnumeratePaths())
        {
            if (!path.Contains(tag, StringComparison.OrdinalIgnoreCase)) continue;
            // Zugriff 0: nur Attribute abfragen, das geht auch bei exklusiv geoeffneten Tastatur-Collections.
            using var h = HidNative.CreateFileW(path, 0, HidNative.FileShareReadWrite, 0, HidNative.OpenExisting, 0, 0);
            if (h.IsInvalid) continue;
            var attr = new HidNative.HiddAttributes { Size = Marshal.SizeOf<HidNative.HiddAttributes>() };
            if (!HidNative.HidD_GetAttributes(h, ref attr)) continue;
            if (!HidNative.HidD_GetPreparsedData(h, out var pp)) continue;
            try
            {
                HidNative.HidP_GetCaps(pp, out var caps);
                result.Add(new HidInterfaceInfo(path, attr.VendorId, attr.ProductId, caps.UsagePage, caps.Usage,
                    caps.InputReportByteLength, caps.OutputReportByteLength, caps.FeatureReportByteLength));
            }
            finally
            {
                HidNative.HidD_FreePreparsedData(pp);
            }
        }
        return result;
    }

    public static HidDevice Open(string path)
    {
        var h = HidNative.CreateFileW(path, HidNative.GenericRead | HidNative.GenericWrite, HidNative.FileShareReadWrite, 0,
            HidNative.OpenExisting, 0, 0);
        if (h.IsInvalid)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "HID-Geraet konnte nicht geoeffnet werden");
        return new HidDevice(path, h);
    }

    public void SetFeature(byte[] report)
    {
        if (!HidNative.HidD_SetFeature(_handle, report, report.Length))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "HidD_SetFeature fehlgeschlagen");
    }

    public byte[] GetFeature(byte reportId, int length)
    {
        var buf = new byte[length];
        buf[0] = reportId;
        if (!HidNative.HidD_GetFeature(_handle, buf, length))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "HidD_GetFeature fehlgeschlagen");
        return buf;
    }

    public void Dispose() => _handle.Dispose();

    private static IEnumerable<string> EnumeratePaths()
    {
        HidNative.HidD_GetHidGuid(out var guid);
        var set = HidNative.SetupDiGetClassDevsW(ref guid, 0, 0, HidNative.DigcfPresent | HidNative.DigcfDeviceInterface);
        if (set == -1 || set == 0) yield break;
        try
        {
            for (var i = 0; ; i++)
            {
                var did = new HidNative.SpDeviceInterfaceData { CbSize = Marshal.SizeOf<HidNative.SpDeviceInterfaceData>() };
                if (!HidNative.SetupDiEnumDeviceInterfaces(set, 0, ref guid, i, ref did)) yield break;
                HidNative.SetupDiGetDeviceInterfaceDetailW(set, ref did, 0, 0, out var size, 0);
                if (size <= 0) continue;
                var mem = Marshal.AllocHGlobal(size);
                string? path = null;
                try
                {
                    // cbSize der SP_DEVICE_INTERFACE_DETAIL_DATA_W: 8 bei 64 Bit, 6 bei 32 Bit
                    Marshal.WriteInt32(mem, IntPtr.Size == 8 ? 8 : 6);
                    if (HidNative.SetupDiGetDeviceInterfaceDetailW(set, ref did, mem, size, out _, 0))
                        path = Marshal.PtrToStringUni(mem + 4);
                }
                finally
                {
                    Marshal.FreeHGlobal(mem);
                }
                if (path != null) yield return path;
            }
        }
        finally
        {
            HidNative.SetupDiDestroyDeviceInfoList(set);
        }
    }
}
