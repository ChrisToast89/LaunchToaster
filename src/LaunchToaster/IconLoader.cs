using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LaunchToaster;

/// <summary>
/// Loads app icons through the shell (IShellItemImageFactory), the same source Explorer uses, so
/// shortcuts, Store apps and exes all get their real icon. Icons are fetched once at a large size
/// and scaled down by WPF, so changing the icon size never re-fetches.
/// </summary>
static class IconLoader
{
    /// <summary>
    /// Pixels icons load at: 128 covers icons up to 64 px at 200 % scaling; bigger icons (up to
    /// 128 px) load at 256 so they stay sharp. Small sizes don't pay for the bigger bitmaps.
    /// </summary>
    public static int PixelSize { get; private set; } = 128;

    /// <summary>Picks the load size for the largest icon shown (in physical pixels). True when it changed and icons must reload.</summary>
    public static bool SetPixelSize(double largestPixels)
    {
        int px = largestPixels > 128 ? 256 : 128;
        if (px == PixelSize) return false;
        PixelSize = px;
        Cache.Clear();
        return true;
    }

    /// <summary>Sub-folder list icons load just big enough for the list's size on this screen.</summary>
    public static void SetEntryPixelSize(double pixels) =>
        _entryPixels = pixels <= 48 ? 48 : pixels <= 128 ? 128 : 256;

    static int _entryPixels = 48;

    static readonly ConcurrentDictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);
    static readonly BlockingCollection<(string Key, Func<ImageSource?> Load, Action<ImageSource?> Done, Dispatcher Ui)> Queue = new();
    static Thread? _worker;

    /// <summary>Loads asynchronously on a background STA thread; the callback runs on the UI thread.</summary>
    public static void Request(string path, Action<ImageSource?> done) => Enqueue(path, () => Load(path), done);

    /// <summary>Loads on the calling thread (used for off-screen rendering).</summary>
    public static ImageSource? LoadNow(string path) => Cache.GetOrAdd(path, p => Load(p));

    /// <summary>File types whose every file has its own icon; other types share one icon per extension.</summary>
    static readonly System.Collections.Generic.HashSet<string> OwnIconTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".lnk", ".url", ".ico", ".appref-ms", ".cpl", ".msc", ".scr",
    };

    static string EntryKey(string path, bool isFolder)
    {
        var ext = System.IO.Path.GetExtension(path);
        var key = !isFolder && ext.Length > 0 && !OwnIconTypes.Contains(ext) ? "type|" + ext.ToLowerInvariant() : "entry|" + path;
        return key + "|" + _entryPixels;
    }

    /// <summary>A file's or folder's own icon for a sub-folder list. Never an icon-pack match.</summary>
    public static void RequestEntry(string path, bool isFolder, Action<ImageSource?> done)
    {
        int px = _entryPixels;
        Enqueue(EntryKey(path, isFolder), () => FromShell(path, px), done);
    }

    public static ImageSource? LoadEntryNow(string path, bool isFolder) =>
        Cache.GetOrAdd(EntryKey(path, isFolder), _ => FromShell(path, _entryPixels));

    static void Enqueue(string key, Func<ImageSource?> load, Action<ImageSource?> done)
    {
        if (Cache.TryGetValue(key, out var cached)) { done(cached); return; }
        EnsureWorker();
        Queue.Add((key, load, done, Dispatcher.CurrentDispatcher));
    }

    public static void Forget(string path) => Cache.TryRemove(path, out _);

    public static void ForgetAll() => Cache.Clear();

    /// <summary>How many icons are held in memory (for diagnostics).</summary>
    public static int CachedCount => Cache.Count;

    static void EnsureWorker()
    {
        if (_worker != null) return;
        _worker = new Thread(() =>
        {
            foreach (var job in Queue.GetConsumingEnumerable())
            {
                var img = Cache.GetOrAdd(job.Key, _ => job.Load());
                job.Ui.BeginInvoke(DispatcherPriority.Background, () => job.Done(img));
            }
        }) { IsBackground = true, Name = "IconLoader" };
        _worker.SetApartmentState(ApartmentState.STA);
        _worker.Start();
    }

    static ImageSource? Load(string path) =>
        (IconSources.For(path) is { } spec ? FromSpec(spec, PixelSize) : null) ?? FromIconFile(path) ?? FromShell(path);

    /// <summary>The app's own icon, ignoring any chosen or icon-pack one (not cached).</summary>
    public static ImageSource? LoadOwn(string path) => FromIconFile(path) ?? FromShell(path);

    /// <summary>An icon from an image file, an .ico, or one icon in a library ("file,index").</summary>
    public static ImageSource? FromSpec(string spec, int size)
    {
        var (file, index) = LaunchToaster.Core.IconSpec.Parse(spec);
        if (!System.IO.File.Exists(file)) return null;
        if (LaunchToaster.Core.IconSpec.IsImage(file)) return FromImage(file, size);
        return Extract(file, index, size);
    }

    static ImageSource? FromImage(string file, int size)
    {
        try
        {
            var img = new BitmapImage();
            img.BeginInit();
            img.UriSource = new Uri(file);
            img.CacheOption = BitmapCacheOption.OnLoad;            // don't keep the file open
            img.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            img.DecodePixelWidth = size;
            img.EndInit();
            img.Freeze();
            return img;
        }
        catch (Exception) { return null; }
    }

    /// <summary>How many icons a file holds (an .ico counts as one).</summary>
    public static int IconCount(string file)
    {
        try { return (int)PrivateExtractIcons(file, 0, 0, 0, null, null, 0, 0); }
        catch (Exception) { return 0; }
    }

    /// <summary>
    /// Pulls the icon straight from its .exe/.ico/.dll at the largest size it has. The shell route
    /// draws old low-res icons small inside a frame at large sizes; this scales them up instead.
    /// </summary>
    static ImageSource? FromIconFile(string path)
    {
        return LaunchToaster.Core.ShellLink.ReadIconLocation(path) is { } loc ? Extract(loc.File, loc.Index, PixelSize) : null;
    }

    /// <summary>One icon from an .ico/.exe/.dll/.icl at the given size (scaled up from its largest if smaller).</summary>
    public static ImageSource? Extract(string file, int index, int size)
    {
        var icons = new IntPtr[1];
        var ids = new uint[1];
        try
        {
            if (PrivateExtractIcons(file, index, size, size, icons, ids, 1, 0) != 1 || icons[0] == IntPtr.Zero)
                return null;
            var src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icons[0], System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            if (icons[0] != IntPtr.Zero) DestroyIcon(icons[0]);
        }
    }

    static ImageSource? FromShell(string path, int size = 0)
    {
        if (size <= 0) size = PixelSize;
        IntPtr hbmp = IntPtr.Zero;
        try
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var factory) != 0 || factory == null)
                return null;
            try
            {
                // ICONONLY: we want the app's icon, not a thumbnail preview of a document.
                if (factory.GetImage(new SIZE { cx = size, cy = size }, SIIGBF_BIGGERSIZEOK | SIIGBF_ICONONLY, out hbmp) != 0)
                    return null;
            }
            finally { Marshal.ReleaseComObject(factory); }
            return ToBitmapSource(hbmp);
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            if (hbmp != IntPtr.Zero) DeleteObject(hbmp);
        }
    }

    /// <summary>Copies a 32-bit premultiplied-alpha HBITMAP into a frozen WPF bitmap, top-down.</summary>
    static BitmapSource? ToBitmapSource(IntPtr hbmp)
    {
        var bm = new BITMAP();
        if (GetObject(hbmp, Marshal.SizeOf<BITMAP>(), ref bm) == 0) return null;
        int w = bm.bmWidth, h = Math.Abs(bm.bmHeight);
        var bi = new BITMAPINFOHEADER { biSize = Marshal.SizeOf<BITMAPINFOHEADER>(), biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        var pixels = new byte[w * h * 4];
        var dc = GetDC(IntPtr.Zero);
        try
        {
            if (GetDIBits(dc, hbmp, 0, (uint)h, pixels, ref bi, 0) == 0) return null;
        }
        finally { ReleaseDC(IntPtr.Zero, dc); }

        bool hasAlpha = false;
        for (int i = 3; i < pixels.Length; i += 4)
            if (pixels[i] != 0) { hasAlpha = true; break; }

        var src = BitmapSource.Create(w, h, 96, 96, hasAlpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, pixels, w * 4);
        src.Freeze();
        return src;
    }

    const int SIIGBF_BIGGERSIZEOK = 0x1, SIIGBF_ICONONLY = 0x4;

    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr phbm);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory factory);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[]? icons, uint[]? ids, uint count, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int size, ref BITMAP bm);
    [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr hdc, IntPtr hbmp, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER bi, uint usage);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
}
