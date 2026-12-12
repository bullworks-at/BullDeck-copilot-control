using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace CopilotControl;

/// <summary>
/// Programmsymbol direkt aus der .exe des Programms lesen (lokal, zur Laufzeit) und als PNG liefern.
/// Die Symbole von Office, Edge und Copilot werden so nie mit dem Plugin ausgeliefert.
/// </summary>
public static class AppIcons
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern uint PrivateExtractIconsW(string file, int index, int cx, int cy, IntPtr[] icons, IntPtr[]? ids, uint n, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr h, out ICONINFO info);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    [DllImport("gdi32.dll")] static extern int GetObjectW(IntPtr h, int size, out BITMAP bmp);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER bi, uint usage);

    [StructLayout(LayoutKind.Sequential)] struct ICONINFO { public bool fIcon; public int x, y; public IntPtr hbmMask, hbmColor; }
    [StructLayout(LayoutKind.Sequential)] struct BITMAP { public int type, width, height, widthBytes; public ushort planes, bitsPixel; public IntPtr bits; }
    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight; public ushort biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
        public int pad0, pad1, pad2, pad3;   // Platz für Farbtabelle (wird bei 32 bpp nicht benutzt)
    }

    static readonly Dictionary<string, string?> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>PNG des Programmsymbols als Data-URL, null wenn nicht lesbar. Zwischengespeichert je Datei.</summary>
    public static string? ForExe(string? exePath, int size = 96)
    {
        if (string.IsNullOrEmpty(exePath)) return null;
        lock (Cache)
        {
            if (Cache.TryGetValue(exePath, out var c)) return c;
            string? url = null;
            try { if (Extract(exePath, size) is { } png) url = "data:image/png;base64," + Convert.ToBase64String(png); }
            catch (Exception e) { Log.Debug($"Symbol aus {exePath}: {e.Message}"); }
            return Cache[exePath] = url;
        }
    }

    /// <summary>Pfad der .exe eines Prozesses (null, wenn nicht zugänglich).</summary>
    public static string? ExePath(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return p.MainModule?.FileName; }
        catch (Exception) { return null; }
    }

    /// <summary>Pfad der .exe eines laufenden Prozesses mit einem der Namen.</summary>
    public static string? ExePathOf(IEnumerable<string> processNames)
    {
        foreach (var n in processNames)
            foreach (var p in Process.GetProcessesByName(n))
                using (p) { try { if (p.MainModule?.FileName is { } f) return f; } catch (Exception) { } }
        return null;
    }

    static byte[]? Extract(string file, int size)
    {
        var icons = new IntPtr[1];
        if (PrivateExtractIconsW(file, 0, size, size, icons, null, 1, 0) == 0 || icons[0] == IntPtr.Zero) return null;
        try { return ToPng(icons[0]); }
        finally { DestroyIcon(icons[0]); }
    }

    static byte[]? ToPng(IntPtr icon)
    {
        if (!GetIconInfo(icon, out var ii)) return null;
        try
        {
            if (ii.hbmColor == IntPtr.Zero) return null;
            GetObjectW(ii.hbmColor, Marshal.SizeOf<BITMAP>(), out var bm);
            int w = bm.width, h = bm.height;
            var bgra = Bits(ii.hbmColor, w, h);
            if (bgra == null) return null;
            // Ältere Symbole ohne Alphakanal: Transparenz aus der Maske übernehmen
            bool hasAlpha = false;
            for (int i = 3; i < bgra.Length; i += 4) if (bgra[i] != 0) { hasAlpha = true; break; }
            if (!hasAlpha)
            {
                var mask = ii.hbmMask != IntPtr.Zero ? Bits(ii.hbmMask, w, h) : null;
                for (int i = 0; i < bgra.Length; i += 4) bgra[i + 3] = (byte)(mask != null && mask[i] != 0 ? 0 : 255);
            }
            // BGRA → RGBA
            for (int i = 0; i < bgra.Length; i += 4) (bgra[i], bgra[i + 2]) = (bgra[i + 2], bgra[i]);
            return Png.Encode(w, h, bgra);
        }
        finally
        {
            if (ii.hbmColor != IntPtr.Zero) DeleteObject(ii.hbmColor);
            if (ii.hbmMask != IntPtr.Zero) DeleteObject(ii.hbmMask);
        }
    }

    static byte[]? Bits(IntPtr bmp, int w, int h)
    {
        var bi = new BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };   // -h: von oben nach unten
        var buf = new byte[w * h * 4];
        var dc = CreateCompatibleDC(IntPtr.Zero);
        try { return GetDIBits(dc, bmp, 0, (uint)h, buf, ref bi, 0) == h ? buf : null; }
        finally { DeleteDC(dc); }
    }
}

/// <summary>Minimaler PNG-Schreiber (RGBA, 8 Bit je Kanal).</summary>
public static class Png
{
    public static byte[] Encode(int w, int h, byte[] rgba)
    {
        using var ms = new MemoryStream();
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var ihdr = new byte[13];
        BE(ihdr, 0, w); BE(ihdr, 4, h);
        ihdr[8] = 8; ihdr[9] = 6;   // 8 Bit, RGBA
        Chunk(ms, "IHDR", ihdr);
        using (var raw = new MemoryStream())
        {
            using (var z = new ZLibStream(raw, CompressionLevel.Optimal, leaveOpen: true))
                for (int y = 0; y < h; y++) { z.WriteByte(0); z.Write(rgba, y * w * 4, w * 4); }
            Chunk(ms, "IDAT", raw.ToArray());
        }
        Chunk(ms, "IEND", []);
        return ms.ToArray();
    }

    static void BE(byte[] b, int o, int v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }

    static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4]; BE(len, 0, data.Length); s.Write(len);
        var t = System.Text.Encoding.ASCII.GetBytes(type);
        s.Write(t); s.Write(data);
        var crc = new byte[4]; BE(crc, 0, (int)Crc(t, data)); s.Write(crc);
    }

    static readonly uint[] Table = Enumerable.Range(0, 256).Select(n =>
    {
        uint c = (uint)n;
        for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    static uint Crc(byte[] a, byte[] b)
    {
        uint c = 0xFFFFFFFF;
        foreach (var x in a) c = Table[(c ^ x) & 0xFF] ^ (c >> 8);
        foreach (var x in b) c = Table[(c ^ x) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFF;
    }
}
