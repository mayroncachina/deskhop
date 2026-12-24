// Deskhop - tiny monitors on the Windows 11 taskbar, one per virtual desktop.
// https://github.com/mayroncachina/deskhop - Apache License 2.0
// Build: .\build.ps1  (or: csc /target:winexe /out:Deskhop.exe src\Deskhop.cs)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("Deskhop")]
[assembly: System.Reflection.AssemblyProduct("Deskhop")]
[assembly: System.Reflection.AssemblyDescription("Tiny monitors on the Windows 11 taskbar, one per virtual desktop.")]
[assembly: System.Reflection.AssemblyCopyright("Apache License 2.0")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.0.0")]

// ---------- Public, documented API ----------
[ComImport, Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IVirtualDesktopManager
{
    [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr topLevelWindow, out int onCurrentDesktop);
    [PreserveSig] int GetWindowDesktopId(IntPtr topLevelWindow, out Guid desktopId);
    [PreserveSig] int MoveWindowToDesktop(IntPtr topLevelWindow, [In] ref Guid desktopId);
}

[ComImport, Guid("aa509086-5ca9-4c25-8f95-589d3c07b48a")]
class VirtualDesktopManagerClass { }

// ---------- Undocumented Explorer API (Windows 11 24H2+), used to move other programs' windows and to jump straight to a desktop ----------
[ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IShellServiceProvider { [PreserveSig] int QueryService(ref Guid service, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object obj); }

[ComImport, Guid("92CA9DCD-5622-4BBA-A805-5E9F541BD8C9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IObjectArray { [PreserveSig] int GetCount(out int c); [PreserveSig] int GetAt(int i, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object obj); }

[ComImport, Guid("3F07F4BE-B107-441A-AF0F-39D82529072C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IVirtualDesktop { [PreserveSig] int IsViewVisible(IntPtr view, out int v); [PreserveSig] int GetId(out Guid id); }

[ComImport, Guid("53F5CA0B-158F-4124-900C-057158060B27"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IVirtualDesktopManagerInternal
{
    [PreserveSig] int GetCount(out int c);
    [PreserveSig] int MoveViewToDesktop(IntPtr view, IVirtualDesktop d);
    [PreserveSig] int CanViewMoveDesktops(IntPtr view, out int can);
    [PreserveSig] int GetCurrentDesktop(out IVirtualDesktop d);
    [PreserveSig] int GetDesktops(out IObjectArray a);
    [PreserveSig] int GetAdjacentDesktop(IVirtualDesktop from, int direction, out IVirtualDesktop d);
    [PreserveSig] int SwitchDesktop(IVirtualDesktop d);
}

[ComImport, Guid("1841C6D7-4F9D-42C0-AF41-8747538F10E5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IApplicationViewCollection
{
    [PreserveSig] int GetViews(out IntPtr a);
    [PreserveSig] int GetViewsByZOrder(out IntPtr a);
    [PreserveSig] int GetViewsByAppUserModelId([MarshalAs(UnmanagedType.LPWStr)] string id, out IntPtr a);
    [PreserveSig] int GetViewForHwnd(IntPtr hwnd, out IntPtr view);
}

// ---------- App icons ----------
[ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IShellItemImageFactory { [PreserveSig] int GetImage(Native.SIZE size, int flags, out IntPtr phbm); }

static class WindowMover
{
    static IVirtualDesktopManagerInternal vdmi;
    static IApplicationViewCollection views;

    static bool Init()
    {
        if (vdmi != null && views != null) return true;
        try
        {
            var shell = (IShellServiceProvider)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("C2F03A33-21F5-47FA-B4BB-156362A2F239")));
            Guid svc = new Guid("C5E0CDCA-7B6E-41B2-9FC4-D93975CC467B"), iid = typeof(IVirtualDesktopManagerInternal).GUID;
            object o;
            if (shell.QueryService(ref svc, ref iid, out o) != 0 || o == null) return false;
            vdmi = (IVirtualDesktopManagerInternal)o;
            Guid s2 = typeof(IApplicationViewCollection).GUID, i2 = s2;
            if (shell.QueryService(ref s2, ref i2, out o) != 0 || o == null) { vdmi = null; return false; }
            views = (IApplicationViewCollection)o;
            return true;
        }
        catch { vdmi = null; views = null; return false; }
    }

    public static bool Move(IntPtr hwnd, Guid desktopId)
    {
        return WithDesktop(desktopId, delegate (IVirtualDesktop desk)
        {
            IntPtr view;
            if (views.GetViewForHwnd(hwnd, out view) != 0 || view == IntPtr.Zero) return false;
            try { return vdmi.MoveViewToDesktop(view, desk) == 0; }
            finally { Marshal.Release(view); }
        });
    }

    // Shows a desktop right away, without passing through the ones in between.
    public static bool Switch(Guid desktopId)
    {
        return WithDesktop(desktopId, delegate (IVirtualDesktop desk) { return vdmi.SwitchDesktop(desk) == 0; });
    }

    static bool WithDesktop(Guid desktopId, Func<IVirtualDesktop, bool> action)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (!Init()) return false;
            try
            {
                IObjectArray arr;
                if (vdmi.GetDesktops(out arr) != 0) throw new Exception();
                int n; arr.GetCount(out n);
                Guid vdIid = typeof(IVirtualDesktop).GUID;
                for (int i = 0; i < n; i++)
                {
                    object d;
                    if (arr.GetAt(i, ref vdIid, out d) != 0) continue;
                    var desk = (IVirtualDesktop)d;
                    Guid id; desk.GetId(out id);
                    if (id == desktopId) return action(desk);
                }
                return false;
            }
            catch { vdmi = null; views = null; } // Explorer restarted: try once more
        }
        return false;
    }
}

static class Native
{
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] public static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] public static extern IntPtr GetDesktopWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
    [DllImport("user32.dll")] public static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int index);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] public static extern bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT wp);
    [DllImport("user32.dll")] public static extern bool SetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT wp);
    [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hWnd, int attr, out int value, int size);
    [DllImport("user32.dll")] public static extern bool ReleaseCapture();
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hWnd, int attr, ref int value, int size);

    [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int flags);
    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] public static extern int GetObject(IntPtr h, int size, ref DIBSECTION ds);

    [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder sb, ref int size);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);

    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    public delegate void WinEventProc(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int CX, CY; }
    [StructLayout(LayoutKind.Sequential)] public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

    [StructLayout(LayoutKind.Sequential)]
    public struct WINDOWPLACEMENT
    {
        public int length, flags, showCmd;
        public int minX, minY, maxX, maxY;
        public RECT normal;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }
    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFOHEADER
    {
        public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount;
        public uint biCompression, biSizeImage; public int biXPelsPerMeter, biYPelsPerMeter; public uint biClrUsed, biClrImportant;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct DIBSECTION { public BITMAP dsBm; public BITMAPINFOHEADER dsBmih; public uint f0, f1, f2; public IntPtr dshSection; public uint dsOffset; }

    public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
    public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10;
}

// ---------- Colors, taken from the Windows theme ----------
class Theme
{
    public bool Light;
    public Color Ink;           // white in dark mode, black in light mode: the bar is drawn with it plus alpha
    public Color Accent, OnAccent;
    public Color PopBack, PopBorder, PopText, PopMuted;
    public Color PopFooter, ButtonFill, ButtonHover, ButtonBorder;

    public static Theme Read()
    {
        var t = new Theme();
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                if (k != null) { object v = k.GetValue("SystemUsesLightTheme"); t.Light = v is int && (int)v == 1; }
        }
        catch { }

        Color accent = Color.Empty;
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
            {
                var pal = k == null ? null : k.GetValue("AccentPalette") as byte[];
                if (pal != null && pal.Length >= 32)
                {
                    int i = (t.Light ? 4 : 1) * 4; // light mode: darker accent shade; dark mode: lighter shade
                    accent = Color.FromArgb(pal[i], pal[i + 1], pal[i + 2]);
                }
            }
        }
        catch { }
        if (accent == Color.Empty) accent = t.Light ? Color.FromArgb(0, 95, 184) : Color.FromArgb(76, 194, 255);
        return Build(t.Light, accent);
    }

    // A theme from fixed values (the demo animation uses the Windows defaults).
    public static Theme Build(bool light, Color accent)
    {
        var t = new Theme();
        t.Light = light;
        t.Accent = accent;
        double lum = (0.299 * accent.R + 0.587 * accent.G + 0.114 * accent.B) / 255;
        t.OnAccent = lum > 0.55 ? Color.FromArgb(0, 0, 0) : Color.White;
        t.Ink = t.Light ? Color.Black : Color.White;

        if (t.Light)
        {
            t.PopBack = Color.FromArgb(249, 249, 249);
            t.PopBorder = Color.FromArgb(222, 222, 222);
            t.PopText = Color.FromArgb(26, 26, 26);
            t.PopMuted = Color.FromArgb(96, 96, 96);
            t.PopFooter = Color.FromArgb(243, 243, 243);
            t.ButtonFill = Color.FromArgb(251, 251, 251);
            t.ButtonHover = Color.FromArgb(240, 240, 240);
            t.ButtonBorder = Color.FromArgb(214, 214, 214);
        }
        else
        {
            t.PopBack = Color.FromArgb(44, 44, 44);
            t.PopBorder = Color.FromArgb(64, 64, 64);
            t.PopText = Color.FromArgb(255, 255, 255);
            t.PopMuted = Color.FromArgb(170, 170, 170);
            t.PopFooter = Color.FromArgb(32, 32, 32);
            t.ButtonFill = Color.FromArgb(55, 55, 55);
            t.ButtonHover = Color.FromArgb(62, 62, 62);
            t.ButtonBorder = Color.FromArgb(72, 72, 72);
        }
        return t;
    }

    public Color InkA(int alpha) { return Color.FromArgb(alpha, Ink); }

    public bool SameAs(Theme o) { return o != null && o.Light == Light && o.Accent == Accent; }
}

static class T
{
    static readonly bool Pt = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pt";
    static string L(string pt, string en) { return Pt ? pt : en; }

    public static string NewDesktop { get { return L("Nova área de trabalho", "New desktop"); } }
    public static string CloseDesktop { get { return L("Fechar a área de trabalho atual", "Close current desktop"); } }
    public static string StartWithWindows { get { return L("Iniciar com o Windows", "Start with Windows"); } }
    public static string ResetPosition { get { return L("Voltar para a posição padrão", "Reset position"); } }
    public static string Quit { get { return L("Sair", "Quit"); } }
    public static string FileExplorer { get { return L("Arquivos", "File Explorer"); } }
    public static string EmptyDesktop { get { return L("Nenhuma janela aberta. Arraste uma janela até este monitor para trazê-la para cá.",
                                                       "No open windows. Drag a window onto this monitor to send it here."); } }
    public static string Desktop(int n) { return L("Área de trabalho ", "Desktop ") + n; }
    public static string About { get { return L("Sobre o Deskhop", "About Deskhop"); } }
    public static string Version(string v) { return L("Versão ", "Version ") + v; }
    public static string License { get { return L("Código aberto sob a licença Apache 2.0", "Open source under the Apache License 2.0"); } }
    public static string OpenGitHub { get { return L("Abrir no GitHub", "Open on GitHub"); } }
    public static string Close { get { return L("Fechar", "Close"); } }
    public static string CouldNotMove(int n) { return L("Não consegui mover essa janela para a área de trabalho " + n + ".",
                                                        "Couldn't move that window to desktop " + n + "."); }
}


class WinInfo { public IntPtr Hwnd; public string Title; }

class AppEntry { public string Name; public Bitmap Icon; public int Count; }

// ---------- Finds the program, name and icon behind each window ----------
static class Apps
{
    static readonly Dictionary<string, Bitmap> iconCache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, string> nameCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    static string ProcessPath(uint pid)
    {
        IntPtr h = Native.OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024); int size = sb.Capacity;
            return Native.QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
        }
        finally { Native.CloseHandle(h); }
    }

    public static string ExeFor(IntPtr hwnd)
    {
        uint pid; Native.GetWindowThreadProcessId(hwnd, out pid);
        string path = ProcessPath(pid);
        if (path != null && Path.GetFileName(path).Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
        {
            // Store apps: the real program lives in a child window owned by another process.
            string inner = null;
            Native.EnumChildWindows(hwnd, delegate (IntPtr c, IntPtr l)
            {
                uint cpid; Native.GetWindowThreadProcessId(c, out cpid);
                if (cpid != pid) { inner = ProcessPath(cpid); return inner == null; }
                return true;
            }, IntPtr.Zero);
            return inner;
        }
        return path;
    }

    public static string NameFor(string exe, string title)
    {
        if (exe == null) return title;
        string n;
        if (nameCache.TryGetValue(exe, out n)) return n;
        string file = Path.GetFileNameWithoutExtension(exe);
        if (file.Equals("explorer", StringComparison.OrdinalIgnoreCase)) n = T.FileExplorer;
        else
        {
            try { n = FileVersionInfo.GetVersionInfo(exe).FileDescription; } catch { n = null; }
            if (string.IsNullOrEmpty(n) || n.Trim().Length == 0) n = file;
            n = n.Trim();
            // short names fit under the icon: "Google Chrome" becomes "Chrome"
            foreach (var prefix in new[] { "Google ", "Microsoft ", "Mozilla ", "Windows " })
                if (n.Length > prefix.Length + 2 && n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { n = n.Substring(prefix.Length); break; }
        }
        nameCache[exe] = n;
        return n;
    }

    public static Bitmap IconFor(string exe, int size)
    {
        if (exe == null) return null;
        Bitmap b;
        string key = exe + "|" + size;
        if (iconCache.TryGetValue(key, out b)) return b;
        b = null;
        try
        {
            Guid iid = typeof(IShellItemImageFactory).GUID;
            IShellItemImageFactory f;
            if (Native.SHCreateItemFromParsingName(exe, IntPtr.Zero, ref iid, out f) == 0 && f != null)
            {
                IntPtr hbm;
                var sz = new Native.SIZE { CX = size, CY = size };
                if (f.GetImage(sz, 0x1 | 0x4, out hbm) == 0 && hbm != IntPtr.Zero) // BIGGERSIZEOK | ICONONLY
                {
                    try { b = FromHBitmap(hbm); } finally { Native.DeleteObject(hbm); }
                }
                Marshal.ReleaseComObject(f);
            }
        }
        catch { b = null; }
        iconCache[key] = b;
        return b;
    }

    static Bitmap FromHBitmap(IntPtr hbm)
    {
        var ds = new Native.DIBSECTION();
        if (Native.GetObject(hbm, Marshal.SizeOf(typeof(Native.DIBSECTION)), ref ds) == 0 || ds.dsBm.bmBits == IntPtr.Zero || ds.dsBm.bmBitsPixel != 32)
            return Image.FromHbitmap(hbm);
        int w = ds.dsBm.bmWidth, h = Math.Abs(ds.dsBm.bmHeight), stride = ds.dsBm.bmWidthBytes;
        bool bottomUp = ds.dsBmih.biHeight > 0;
        var bytes = new byte[stride * h];
        Marshal.Copy(ds.dsBm.bmBits, bytes, 0, bytes.Length);
        bool hasAlpha = false;
        for (int i = 3; i < bytes.Length; i += 4) if (bytes[i] != 0) { hasAlpha = true; break; }
        if (!hasAlpha) for (int i = 3; i < bytes.Length; i += 4) bytes[i] = 255;

        var result = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        var data = result.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        for (int y = 0; y < h; y++)
        {
            int src = (bottomUp ? h - 1 - y : y) * stride;
            Marshal.Copy(bytes, src, new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), w * 4);
        }
        result.UnlockBits(data);
        return result;
    }

    public static List<AppEntry> Group(List<WinInfo> windows, int iconSize)
    {
        var order = new List<AppEntry>();
        var byKey = new Dictionary<string, AppEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var w in windows)
        {
            string exe = ExeFor(w.Hwnd);
            string key = exe ?? ("janela:" + w.Title);
            AppEntry e;
            if (!byKey.TryGetValue(key, out e))
            {
                e = new AppEntry { Name = NameFor(exe, w.Title), Icon = IconFor(exe, iconSize) };
                byKey[key] = e;
                order.Add(e);
            }
            e.Count++;
        }
        return order;
    }
}

// ---------- Popup above a monitor showing the open apps ----------
class AppsPopup : Form
{
    readonly float scale;
    Theme theme;
    string title, hint, empty;
    List<AppEntry> apps = new List<AppEntry>();
    readonly Font titleFont, hintFont, labelFont, badgeFont;

    const int Cols = 5;

    public AppsPopup(float scale)
    {
        this.scale = scale;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        titleFont = new Font("Segoe UI Variable Text Semibold", S(13), GraphicsUnit.Pixel);
        hintFont = new Font("Segoe UI Variable Small", S(11), GraphicsUnit.Pixel);
        labelFont = new Font("Segoe UI Variable Small", S(11), GraphicsUnit.Pixel);
        badgeFont = new Font("Segoe UI Variable Small Semibol", S(10), GraphicsUnit.Pixel);
    }

    int S(float v) { return (int)Math.Round(v * scale); }
    int Pad { get { return S(14); } }
    int Header { get { return S(40); } }
    int CellW { get { return S(76); } }
    int CellH { get { return S(72); } }
    int IconSize { get { return S(32); } }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00000008; // NOACTIVATE | TOOLWINDOW | TOPMOST
            cp.ClassStyle |= 0x00020000;                          // CS_DROPSHADOW
            return cp;
        }
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int round = 2; // DWMWCP_ROUND: Windows 11 rounded corners
        Native.DwmSetWindowAttribute(Handle, 33, ref round, 4);
    }

    public void SetContent(Theme t, string title, string hint, List<AppEntry> apps, string empty)
    {
        theme = t; this.title = title; this.hint = hint; this.apps = apps ?? new List<AppEntry>(); this.empty = empty;
        BackColor = t.PopBack;
        if (IsHandleCreated)
        {
            int border = t.PopBorder.R | (t.PopBorder.G << 8) | (t.PopBorder.B << 16); // DWMWA_BORDER_COLOR (COLORREF)
            Native.DwmSetWindowAttribute(Handle, 34, ref border, 4);
        }

        int w, h;
        if (this.apps.Count > 0)
        {
            int cols = Math.Min(Cols, this.apps.Count);
            int rows = (this.apps.Count + Cols - 1) / Cols;
            w = Math.Max(S(200), Pad * 2 - S(8) + cols * CellW);
            h = Header + rows * CellH + S(10);
        }
        else if (empty != null)
        {
            w = S(250);
            h = Header + S(44);
        }
        else
        {
            w = Math.Max(S(120), TextRenderer.MeasureText(title, titleFont).Width + Pad * 2);
            h = S(38);
        }
        Size = new Size(w, h);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e) { Render(e.Graphics); }

    // Draws the popup's content at (0,0); also used by the demo animation.
    public void Render(Graphics g)
    {
        if (theme == null) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.Clear(theme.PopBack);

        bool onlyTitle = apps.Count == 0 && empty == null;
        int titleH = onlyTitle ? Height : Header;
        var titleRect = new Rectangle(Pad, 0, Width - Pad * 2, titleH);
        TextRenderer.DrawText(g, title, titleFont, titleRect, theme.PopText,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        if (!string.IsNullOrEmpty(hint))
            TextRenderer.DrawText(g, hint, hintFont, titleRect, theme.PopMuted,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

        if (apps.Count == 0)
        {
            if (empty != null)
                TextRenderer.DrawText(g, empty, labelFont, new Rectangle(Pad, Header - S(4), Width - Pad * 2, S(40)), theme.PopMuted,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);
            return;
        }

        for (int i = 0; i < apps.Count; i++)
        {
            var a = apps[i];
            int col = i % Cols, row = i / Cols;
            var cell = new Rectangle(Pad - S(4) + col * CellW, Header + row * CellH, CellW, CellH);
            var iconRect = new Rectangle(cell.X + (cell.Width - IconSize) / 2, cell.Y + S(4), IconSize, IconSize);

            if (a.Icon != null) g.DrawImage(a.Icon, iconRect);
            else DrawLetterIcon(g, iconRect, a.Name);

            if (a.Count > 1)
            {
                string txt = a.Count.ToString();
                int bh = S(16), bw = Math.Max(bh, TextRenderer.MeasureText(txt, badgeFont).Width + S(6));
                var br = new Rectangle(iconRect.Right - bw + S(6), iconRect.Y - S(5), bw, bh);
                using (var ring = new SolidBrush(theme.PopBack))
                using (var path = Pill(Rectangle.Inflate(br, S(2), S(2))))
                    g.FillPath(ring, path);
                using (var fill = new SolidBrush(theme.Accent))
                using (var path = Pill(br))
                    g.FillPath(fill, path);
                TextRenderer.DrawText(g, txt, badgeFont, br, theme.OnAccent,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }

            var labelRect = new Rectangle(cell.X + S(2), iconRect.Bottom + S(6), cell.Width - S(4), S(18));
            TextRenderer.DrawText(g, a.Name, labelFont, labelRect, theme.PopText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }
    }

    void DrawLetterIcon(Graphics g, Rectangle r, string name)
    {
        using (var path = RoundedRect(r, S(6)))
        using (var b = new SolidBrush(Color.FromArgb(theme.Light ? 30 : 50, theme.Light ? Color.Black : Color.White)))
            g.FillPath(b, path);
        string letter = string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1).ToUpperInvariant();
        TextRenderer.DrawText(g, letter, titleFont, r, theme.PopText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    static GraphicsPath Pill(Rectangle r) { return RoundedRect(r, r.Height / 2); }

    public static GraphicsPath RoundedRect(Rectangle r, int rad)
    {
        var p = new GraphicsPath();
        int d = Math.Max(1, rad * 2);
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static GraphicsPath RoundedRectF(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = Math.Max(1f, rad * 2);
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

// ---------- About window ----------
// Laid out like a Windows 11 dialog: content on top, a command band with the buttons at the bottom.
class AboutWindow : Form
{
    const string RepoUrl = "https://github.com/mayroncachina/deskhop";
    const string SiteUrl = "http://cachina.dev";
    const string SiteName = "Cachina.dev";
    static AboutWindow open;
    Rectangle linkRect;
    bool linkHover;

    readonly float scale;
    readonly Theme theme;
    readonly Image logo;
    readonly Font nameFont, versionFont, bodyFont, smallFont, buttonFont;
    readonly string version;
    readonly DialogButton github, close;

    // Deskhop.exe --about opens only this window (handy for screenshots and testing).
    public static Form Standalone()
    {
        var f = new AboutWindow(Theme.Read());
        var area = Screen.PrimaryScreen.WorkingArea;
        f.Location = new Point(area.Left + (area.Width - f.Width) / 2, area.Top + (area.Height - f.Height) / 2);
        return f;
    }

    public static void ShowFor(Form owner, Theme theme)
    {
        if (open != null && !open.IsDisposed) { open.Activate(); return; }
        open = new AboutWindow(theme);
        var area = Screen.FromControl(owner).WorkingArea;
        open.Location = new Point(area.Left + (area.Width - open.Width) / 2, area.Top + (area.Height - open.Height) / 2);
        open.Show();
        open.Activate();
    }

    AboutWindow(Theme theme)
    {
        this.theme = theme;
        scale = Native.GetDpiForSystem() / 96f;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = true;
        TopMost = true;
        KeyPreview = true;
        DoubleBuffered = true;
        Text = T.About;
        BackColor = theme.PopBack;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        nameFont = new Font("Segoe UI Variable Display Semib", S(24), GraphicsUnit.Pixel);
        versionFont = new Font("Segoe UI Variable Text", S(13), GraphicsUnit.Pixel);
        bodyFont = new Font("Segoe UI Variable Text", S(14), GraphicsUnit.Pixel);
        smallFont = new Font("Segoe UI Variable Small", S(12), GraphicsUnit.Pixel);
        buttonFont = new Font("Segoe UI Variable Text", S(14), GraphicsUnit.Pixel);

        var v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
        version = v.Major + "." + v.Minor + "." + v.Build;
        logo = LoadLogo();

        ClientSize = new Size(S(400), S(364));

        int footerTop = ClientSize.Height - FooterH;
        int bw = (ClientSize.Width - S(24) * 2 - S(8)) / 2, bh = S(32);
        github = new DialogButton(theme, T.OpenGitHub, true, buttonFont, scale);
        github.Bounds = new Rectangle(S(24), footerTop + (FooterH - bh) / 2, bw, bh);
        github.Click += delegate { try { Process.Start(RepoUrl); } catch { } };
        close = new DialogButton(theme, T.Close, false, buttonFont, scale);
        close.Bounds = new Rectangle(S(24) + bw + S(8), footerTop + (FooterH - bh) / 2, bw, bh);
        close.Click += delegate { Close(); };
        Controls.Add(github);
        Controls.Add(close);
        AcceptButton = null;
    }

    int S(float v) { return (int)Math.Round(v * scale); }
    int FooterH { get { return S(80); } }

    static Image LoadLogo()
    {
        try
        {
            var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("Deskhop.logo.png");
            if (s != null) return Image.FromStream(s);
        }
        catch { }
        try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath).ToBitmap(); } catch { return null; }
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int round = 2;
        Native.DwmSetWindowAttribute(Handle, 33, ref round, 4);
        int border = theme.PopBorder.R | (theme.PopBorder.G << 8) | (theme.PopBorder.B << 16);
        Native.DwmSetWindowAttribute(Handle, 34, ref border, 4);
    }

    protected override void OnShown(EventArgs e) { base.OnShown(e); close.Focus(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape) Close();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        open = null;
        base.OnFormClosed(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool over = linkRect.Contains(e.Location);
        if (over != linkHover)
        {
            linkHover = over;
            Cursor = over ? Cursors.Hand : Cursors.Default;
            Invalidate(linkRect);
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (linkHover) { linkHover = false; Cursor = Cursors.Default; Invalidate(linkRect); }
    }

    // a click on the link opens the site; anywhere else drags the window, since it has no title bar
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (linkRect.Contains(e.Location)) { try { Process.Start(SiteUrl); } catch { } return; }
        Native.ReleaseCapture();
        Native.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero); // WM_NCLBUTTONDOWN, HTCAPTION
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(theme.PopBack);

        int w = ClientSize.Width;
        int y = S(36);
        int logoSize = S(96);
        if (logo != null) g.DrawImage(logo, new Rectangle((w - logoSize) / 2, y, logoSize, logoSize));
        y += logoSize + S(14);

        var center = TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.NoPadding;
        TextRenderer.DrawText(g, "Deskhop", nameFont, new Rectangle(0, y, w, S(32)), theme.PopText, center | TextFormatFlags.SingleLine);
        y += S(34);
        TextRenderer.DrawText(g, T.Version(version), versionFont, new Rectangle(0, y, w, S(20)), theme.PopMuted, center | TextFormatFlags.SingleLine);
        y += S(34);

        // "Powered by Cachina.dev", with the site name as a link
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        const string lead = "Powered by ";
        int leadW = TextRenderer.MeasureText(g, lead, bodyFont, Size.Empty, flags).Width;
        int linkW = TextRenderer.MeasureText(g, SiteName, bodyFont, Size.Empty, flags).Width;
        int lineH = S(20);
        int x = (w - leadW - linkW) / 2;
        TextRenderer.DrawText(g, lead, bodyFont, new Rectangle(x, y, leadW, lineH), theme.PopMuted, flags);
        linkRect = new Rectangle(x + leadW, y, linkW, lineH);
        using (var linkFont = new Font(bodyFont, linkHover ? FontStyle.Underline : FontStyle.Regular))
            TextRenderer.DrawText(g, SiteName, linkFont, linkRect, theme.Accent, flags);
        y += S(28);
        TextRenderer.DrawText(g, T.License, smallFont, new Rectangle(0, y, w, S(18)), theme.PopMuted, center | TextFormatFlags.SingleLine);

        int footerTop = ClientSize.Height - FooterH;
        using (var b = new SolidBrush(theme.PopFooter)) g.FillRectangle(b, 0, footerTop, w, FooterH);
        using (var p = new Pen(theme.PopBorder)) g.DrawLine(p, 0, footerTop, w, footerTop);
    }
}

// A Windows 11 style button: accent (filled) or standard (subtle fill with a hairline border).
class DialogButton : Control
{
    readonly Theme theme;
    readonly bool accent;
    readonly float scale;
    bool hover, pressed;

    public DialogButton(Theme theme, string text, bool accent, Font font, float scale)
    {
        this.theme = theme; this.accent = accent; this.scale = scale;
        Text = text; Font = font;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        TabStop = true;
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; pressed = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { pressed = true; Focus(); Invalidate(); } }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override bool IsInputKey(Keys k) { return k == Keys.Enter || k == Keys.Space || base.IsInputKey(k); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) OnClick(EventArgs.Empty);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color parentBack = Parent != null ? theme.PopFooter : theme.PopBack;
        g.Clear(parentBack);

        int r = (int)Math.Round(4 * scale);
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        Color fill, text, border;
        if (accent)
        {
            fill = pressed ? Blend(theme.Accent, parentBack, 0.8) : hover ? Blend(theme.Accent, parentBack, 0.9) : theme.Accent;
            text = theme.OnAccent;
            border = fill;
        }
        else
        {
            fill = pressed ? theme.PopFooter : hover ? theme.ButtonHover : theme.ButtonFill;
            text = pressed ? theme.PopMuted : theme.PopText;
            border = theme.ButtonBorder;
        }
        using (var path = AppsPopup.RoundedRect(rect, r))
        {
            using (var b = new SolidBrush(fill)) g.FillPath(b, path);
            using (var p = new Pen(border)) g.DrawPath(p, path);
        }
        if (Focused && ShowFocusCues)
            using (var path = AppsPopup.RoundedRect(Rectangle.Inflate(rect, -2, -2), Math.Max(1, r - 1)))
            using (var p = new Pen(theme.PopText, 1.5f))
                g.DrawPath(p, path);

        TextRenderer.DrawText(g, Text, Font, ClientRectangle, text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
    }

    static Color Blend(Color a, Color b, double t)
    {
        return Color.FromArgb((int)(a.R * t + b.R * (1 - t)), (int)(a.G * t + b.G * (1 - t)), (int)(a.B * t + b.B * (1 - t)));
    }
}

// ---------- The monitor drawing, shared by the bar and the demo animation ----------
enum MonitorState { Current, Lit, Dark, Plus, Drop }

static class MonitorArt
{
    public const float ScreenW = 26, ScreenH = 17, BarH = 40;

    // hover highlight, matching the taskbar's own buttons
    public static void DrawHover(Graphics g, Rectangle c, Theme theme, float scale)
    {
        Func<float, int> S = v => (int)Math.Round(v * scale);
        using (var path = AppsPopup.RoundedRect(new Rectangle(c.X + S(1), c.Y + S(4), c.Width - S(2), c.Height - S(8)), S(4)))
        using (var b = new SolidBrush(theme.InkA(theme.Light ? 16 : 20)))
            g.FillPath(b, path);
    }

    // A tiny monitor: screen, neck and foot.
    // Accent screen = you are here; lit screen = has windows; dark screen = empty.
    public static void Draw(Graphics g, Rectangle cell, float screenW, string label, MonitorState st, Theme theme, float scale, Font font)
    {
        Func<float, float> SF = v => v * scale;
        float sw = screenW, sh = (float)Math.Round(ScreenH * scale);
        float neckH = SF(3), footH = SF(2);
        float total = sh + neckH + footH;
        float cx = cell.X + cell.Width / 2f;
        float top = cell.Y + (cell.Height - total) / 2f;
        var screen = new RectangleF(cx - sw / 2f, top, sw, sh);
        float stroke = SF(1.5f);

        Color frame, fill, text;
        switch (st)
        {
            case MonitorState.Current: frame = theme.Accent; fill = theme.Accent; text = theme.OnAccent; break;
            case MonitorState.Drop: frame = theme.Accent; fill = Color.FromArgb(90, theme.Accent); text = theme.InkA(255); break;
            case MonitorState.Plus: frame = theme.InkA(110); fill = Color.Transparent; text = theme.InkA(170); break;
            case MonitorState.Lit: frame = theme.InkA(200); fill = theme.InkA(theme.Light ? 40 : 52); text = theme.InkA(245); break;
            default: frame = theme.InkA(120); fill = Color.Transparent; text = theme.InkA(150); break;
        }

        var inner = RectangleF.Inflate(screen, -stroke / 2f, -stroke / 2f);
        using (var path = AppsPopup.RoundedRectF(inner, SF(3)))
        {
            if (fill.A > 0)
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
            using (var pen = new Pen(frame, st == MonitorState.Drop ? SF(2) : stroke))
            {
                if (st == MonitorState.Plus) pen.DashPattern = new float[] { 2f, 1.6f };
                g.DrawPath(pen, path);
            }
        }

        // neck and foot
        using (var b = new SolidBrush(frame))
        {
            g.FillRectangle(b, cx - SF(1.5f), screen.Bottom, SF(3), neckH);
            using (var foot = AppsPopup.RoundedRectF(new RectangleF(cx - SF(6), screen.Bottom + neckH, SF(12), footH), footH / 2f))
                g.FillPath(b, foot);
        }

        using (var sf = new StringFormat(StringFormatFlags.NoWrap))
        using (var b = new SolidBrush(text))
        {
            sf.Alignment = StringAlignment.Center;
            sf.LineAlignment = StringAlignment.Center;
            sf.Trimming = StringTrimming.EllipsisCharacter;
            var tr = new RectangleF(screen.X + SF(2), screen.Y + SF(0.5f), screen.Width - SF(4), screen.Height);
            g.DrawString(label, font, b, tr, sf);
        }
    }
}

// ---------- The bar of monitors ----------
class Bar : Form
{
    const string RegDesktops = @"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops";
    const string RegRun = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName = "Deskhop";
    const string OldRunName = "AreasDeTrabalho"; // name used before the project was called Deskhop
    const int WM_HOTKEY = 0x0312;
    const int MaxHotkeys = 9;

    readonly float scale;
    readonly IVirtualDesktopManager vdm;
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly System.Windows.Forms.Timer popupTimer = new System.Windows.Forms.Timer();
    readonly string settingsPath;
    readonly uint myPid;
    readonly Font numberFont;
    readonly AppsPopup popup;

    Theme theme;
    List<Guid> desktops = new List<Guid>();
    List<string> names = new List<string>();
    List<List<WinInfo>> windowsPerDesktop = new List<List<WinInfo>>();
    List<Rectangle> cells = new List<Rectangle>();
    int current = -1;
    int hover = -1;            // index under the mouse; desktops.Count = the "+" monitor
    int popupFor = -1;
    volatile bool switching;
    int tickCount;

    Point downPoint; bool mouseDown; bool dragging; Point formStart;
    bool hiddenForFullscreen;

    // dragging a window onto a monitor
    Native.WinEventProc winEventProc;
    IntPtr winEventHook;
    IntPtr movingWindow = IntPtr.Zero;
    Native.WINDOWPLACEMENT movingPlacement;
    int dropHover = -1;

    public Bar()
    {
        scale = Native.GetDpiForSystem() / 96f;
        settingsPath = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "deskhop-position.txt");
        myPid = (uint)Process.GetCurrentProcess().Id;
        try { vdm = (IVirtualDesktopManager)new VirtualDesktopManagerClass(); } catch { vdm = null; }

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Text = "Deskhop";
        numberFont = new Font("Segoe UI Variable Small Semibol", S(11), GraphicsUnit.Pixel);
        popup = new AppsPopup(scale);
        theme = Theme.Read();

        var menu = new ContextMenuStrip();
        menu.Items.Add(T.NewDesktop, null, delegate { SendCombo(0x44); });            // Win+Ctrl+D
        menu.Items.Add(T.CloseDesktop, null, delegate { SendCombo(0x73); }); // Win+Ctrl+F4
        menu.Items.Add(new ToolStripSeparator());
        var startup = new ToolStripMenuItem(T.StartWithWindows);
        startup.Checked = IsStartupEnabled();
        startup.Click += delegate { SetStartup(!startup.Checked); startup.Checked = IsStartupEnabled(); };
        menu.Items.Add(startup);
        menu.Items.Add(T.ResetPosition, null, delegate {
            try { File.Delete(settingsPath); } catch { }
            Location = DefaultPos();
            Redraw();
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(T.About, null, delegate { AboutWindow.ShowFor(this, theme); });
        menu.Items.Add(T.Quit, null, delegate { Close(); });
        menu.Opening += delegate { HidePopup(); };
        ContextMenuStrip = menu;

        ReadDesktops();
        ReadWindows();
        Relayout();
        Location = LoadPos();

        timer.Interval = 250;
        timer.Tick += delegate { Tick(); };
        timer.Start();

        popupTimer.Interval = 300;
        popupTimer.Tick += delegate { popupTimer.Stop(); ShowPopupFor(hover); };

        winEventProc = OnWinEvent;
        // EVENT_SYSTEM_MOVESIZESTART (0x0A) .. EVENT_SYSTEM_MOVESIZEEND (0x0B), out of context, skipping our own process
        winEventHook = Native.SetWinEventHook(0x0A, 0x0B, IntPtr.Zero, winEventProc, 0, 0, 0x0000 | 0x0002);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE: clicking doesn't steal focus
            cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW: kept out of Alt+Tab
            cp.ExStyle |= 0x00000008; // WS_EX_TOPMOST
            cp.ExStyle |= 0x00080000; // WS_EX_LAYERED: per-pixel alpha, drawn straight over the taskbar
            return cp;
        }
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Alt+1 .. Alt+9 (MOD_ALT | MOD_NOREPEAT). If another program already owns a combo, it is skipped.
        for (int i = 0; i < MaxHotkeys; i++)
            Native.RegisterHotKey(Handle, i + 1, 0x0001 | 0x4000, (uint)('1' + i));
        Redraw();
    }

    protected override void OnShown(EventArgs e) { base.OnShown(e); Redraw(); }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        for (int i = 0; i < MaxHotkeys; i++) Native.UnregisterHotKey(Handle, i + 1);
        if (winEventHook != IntPtr.Zero) Native.UnhookWinEvent(winEventHook);
        popup.Close();
        base.OnFormClosed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY)
        {
            int idx = m.WParam.ToInt32() - 1;
            ReadDesktops();
            if (idx >= 0 && idx < desktops.Count) GoTo(idx);
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnMove(EventArgs e) { base.OnMove(e); Redraw(); }

    int S(float v) { return (int)Math.Round(v * scale); }
    float SF(float v) { return v * scale; }
    int BarH { get { return S(40); } }
    int ScreenW { get { return S(26); } }
    int ScreenH { get { return S(17); } }

    string Label(int i)
    {
        if (i == desktops.Count) return "+";
        return string.IsNullOrEmpty(names[i]) ? (i + 1).ToString() : names[i];
    }

    int ScreenWidthFor(int i)
    {
        if (i < desktops.Count && !string.IsNullOrEmpty(names[i]))
        {
            var sz = TextRenderer.MeasureText(names[i], numberFont);
            return Math.Max(ScreenW, Math.Min(S(120), sz.Width + S(10)));
        }
        return ScreenW;
    }

    void Relayout()
    {
        cells.Clear();
        int x = S(2);
        for (int i = 0; i <= desktops.Count; i++)
        {
            int w = ScreenWidthFor(i) + S(14);
            cells.Add(new Rectangle(x, 0, w, BarH));
            x += w;
        }
        var newSize = new Size(x + S(2), BarH);
        if (newSize != Size)
        {
            int right = Right;
            bool placed = Visible;
            Size = newSize;
            if (placed) Left = right - Width; // grow to the left, away from the clock
        }
        Redraw();
    }

    // ---------- Desktop state (read from Explorer's registry keys) ----------
    bool ReadDesktops()
    {
        var list = new List<Guid>();
        var nm = new List<string>();
        int cur = -1;
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RegDesktops))
            {
                if (k != null)
                {
                    var ids = k.GetValue("VirtualDesktopIDs") as byte[];
                    var c = k.GetValue("CurrentVirtualDesktop") as byte[];
                    if (ids != null)
                        for (int i = 0; i + 16 <= ids.Length; i += 16)
                        {
                            var b = new byte[16];
                            Array.Copy(ids, i, b, 0, 16);
                            list.Add(new Guid(b));
                        }
                    if (c != null && c.Length == 16) cur = list.IndexOf(new Guid(c));
                }
            }
            foreach (var g in list)
            {
                string name = null;
                using (var k = Registry.CurrentUser.OpenSubKey(RegDesktops + @"\Desktops\" + g.ToString("B")))
                    if (k != null) name = k.GetValue("Name") as string;
                nm.Add(string.IsNullOrEmpty(name) || name.Trim().Length == 0 ? null : name.Trim());
            }
        }
        catch { }
        if (list.Count == 0) { list.Add(Guid.Empty); cur = 0; nm.Add(null); }
        if (cur < 0) cur = 0;

        bool changed = cur != current || list.Count != desktops.Count;
        if (!changed) for (int i = 0; i < list.Count; i++) if (list[i] != desktops[i] || nm[i] != names[i]) { changed = true; break; }
        desktops = list; names = nm; current = cur;
        return changed;
    }

    // ---------- Open windows on each desktop ----------
    bool ReadWindows()
    {
        var result = new List<List<WinInfo>>();
        for (int i = 0; i < desktops.Count; i++) result.Add(new List<WinInfo>());
        if (vdm != null)
        {
            var index = new Dictionary<Guid, int>();
            for (int i = 0; i < desktops.Count; i++) index[desktops[i]] = i;
            Native.EnumWindows(delegate (IntPtr h, IntPtr l)
            {
                string title = AppWindowTitle(h);
                if (title == null) return true;
                Guid id;
                int pos;
                if (vdm.GetWindowDesktopId(h, out id) == 0 && index.TryGetValue(id, out pos))
                    result[pos].Add(new WinInfo { Hwnd = h, Title = title });
                return true;
            }, IntPtr.Zero);
        }

        bool changed = result.Count != windowsPerDesktop.Count;
        if (!changed)
            for (int i = 0; i < result.Count && !changed; i++)
                if ((result[i].Count == 0) != (windowsPerDesktop[i].Count == 0)) changed = true;
        windowsPerDesktop = result;
        return changed;
    }

    // Title of a "real" window (the kind Alt+Tab shows); null for anything else.
    string AppWindowTitle(IntPtr h)
    {
        if (!Native.IsWindowVisible(h)) return null;
        if (Native.GetWindow(h, 4) != IntPtr.Zero) return null;          // GW_OWNER: dialogs
        int ex = Native.GetWindowLong(h, -20);                          // GWL_EXSTYLE
        if ((ex & 0x00000080) != 0) return null;                        // WS_EX_TOOLWINDOW
        uint pid; Native.GetWindowThreadProcessId(h, out pid);
        if (pid == myPid) return null;
        int cloaked;
        if (Native.DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && (cloaked & ~2) != 0) return null; // cloaked by the app itself
        var cls = new StringBuilder(64);
        Native.GetClassName(h, cls, 64);
        string c = cls.ToString();
        if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd" || c == "Windows.UI.Core.CoreWindow") return null;
        int len = Native.GetWindowTextLength(h);
        if (len == 0) return null;
        var sb = new StringBuilder(len + 1);
        Native.GetWindowText(h, sb, sb.Capacity);
        return sb.ToString();
    }

    void Tick()
    {
        tickCount++;
        bool repaint = false, layout = false;

        if (ReadDesktops()) { repaint = true; layout = true; }
        if (tickCount % 4 == 0 && ReadWindows()) repaint = true; // every ~1s

        if (tickCount % 4 == 0)
        {
            var t = Theme.Read();
            if (!t.SameAs(theme)) { theme = t; repaint = true; }
        }

        if (movingWindow != IntPtr.Zero)
        {
            int h = HitTest(PointToClient(Cursor.Position));
            if (h == desktops.Count) h = -1;
            if (h != dropHover) { dropHover = h; repaint = true; }
        }

        if (layout) { HidePopup(); Relayout(); }
        else if (repaint) Redraw();

        // Stay visible on every desktop: if Windows left the bar behind, bring it to the current one.
        if (vdm != null && desktops[current] != Guid.Empty)
        {
            int on;
            if (vdm.IsWindowOnCurrentVirtualDesktop(Handle, out on) == 0 && on == 0)
            {
                var g = desktops[current];
                vdm.MoveWindowToDesktop(Handle, ref g);
            }
        }

        // Hide while an app is full screen (video, game, presentation).
        bool fs = movingWindow == IntPtr.Zero && ForegroundIsFullscreen();
        if (fs != hiddenForFullscreen)
        {
            hiddenForFullscreen = fs;
            if (fs) { HidePopup(); Hide(); } else { Show(); Redraw(); }
        }

        if (!hiddenForFullscreen && !mouseDown)
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    bool ForegroundIsFullscreen()
    {
        IntPtr fg = Native.GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == Handle || fg == popup.Handle || fg == Native.GetShellWindow() || fg == Native.GetDesktopWindow()) return false;
        var sb = new StringBuilder(64);
        Native.GetClassName(fg, sb, 64);
        string cls = sb.ToString();
        if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd") return false;
        Native.RECT r;
        if (!Native.GetWindowRect(fg, out r)) return false;
        var scr = Screen.FromHandle(fg).Bounds;
        return r.Left <= scr.Left && r.Top <= scr.Top && r.Right >= scr.Right && r.Bottom >= scr.Bottom;
    }

    // ---------- Dragging a window onto a monitor ----------
    void OnWinEvent(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0 || hwnd == IntPtr.Zero) return; // OBJID_WINDOW
        IntPtr top = Native.GetAncestor(hwnd, 2);         // GA_ROOT
        if (top == IntPtr.Zero) top = hwnd;
        if (top == Handle) return;

        if (evt == 0x0A) // move started
        {
            movingWindow = top;
            movingPlacement = new Native.WINDOWPLACEMENT();
            movingPlacement.length = Marshal.SizeOf(typeof(Native.WINDOWPLACEMENT));
            Native.GetWindowPlacement(top, ref movingPlacement);
            dropHover = -1;
            HidePopup();
            timer.Interval = 50;
        }
        else if (evt == 0x0B && movingWindow != IntPtr.Zero) // dropped
        {
            IntPtr w = movingWindow;
            movingWindow = IntPtr.Zero;
            timer.Interval = 250;
            int target = HitTest(PointToClient(Cursor.Position));
            dropHover = -1;
            Redraw();
            if (!Visible || target < 0 || target >= desktops.Count || target == current) return;

            var place = movingPlacement;
            Native.SetWindowPlacement(w, ref place); // put it back where it was before the drag
            if (WindowMover.Move(w, desktops[target]))
            {
                ReadWindows();
                Redraw();
            }
            else
            {
                MessageBox.Show(this, T.CouldNotMove(target + 1),
                    "Deskhop", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }

    // ---------- Switching desktops ----------
    const byte VK_LWIN = 0x5B, VK_CONTROL = 0x11, VK_LEFT = 0x25, VK_RIGHT = 0x27;
    const uint KEYUP = 0x2, EXTENDED = 0x1;

    static void SendCombo(byte key)
    {
        bool ext = key == VK_LEFT || key == VK_RIGHT;
        Native.keybd_event(VK_LWIN, 0, EXTENDED, UIntPtr.Zero);
        Native.keybd_event(VK_CONTROL, 0, 0, UIntPtr.Zero);
        Native.keybd_event(key, 0, ext ? EXTENDED : 0, UIntPtr.Zero);
        Native.keybd_event(key, 0, (ext ? EXTENDED : 0) | KEYUP, UIntPtr.Zero);
        Native.keybd_event(VK_CONTROL, 0, KEYUP, UIntPtr.Zero);
        Native.keybd_event(VK_LWIN, 0, EXTENDED | KEYUP, UIntPtr.Zero);
    }

    void GoTo(int target)
    {
        if (switching) return;
        ReadDesktops();
        int delta = target - current;
        if (delta == 0) return;
        // Win+Ctrl+arrow only moves one desktop at a time, so longer jumps go straight to the target.
        // If the internal API is unavailable, fall back to stepping with the shortcut.
        if (Math.Abs(delta) > 1 && JumpTo(target)) return;
        switching = true;
        byte key = delta > 0 ? VK_RIGHT : VK_LEFT;
        int steps = Math.Abs(delta);
        var t = new Thread(delegate ()
        {
            // With Alt+number, wait for Alt to be released so Windows reads a clean Win+Ctrl+arrow.
            for (int w = 0; w < 75 && (Native.GetAsyncKeyState(0x12) & 0x8000) != 0; w++) Thread.Sleep(20);
            for (int i = 0; i < steps; i++)
            {
                SendCombo(key);
                Thread.Sleep(60);
            }
            switching = false;
        });
        t.IsBackground = true;
        t.Start();
        current = target; // highlight right away; Tick confirms from the registry
        Redraw();
    }

    bool JumpTo(int target)
    {
        // Take the focus off the old desktop's window first; otherwise it keeps the keyboard while hidden.
        Native.SetForegroundWindow(Native.GetShellWindow());
        if (!WindowMover.Switch(desktops[target])) return false;
        current = target;
        ReadWindows();
        if (target < windowsPerDesktop.Count)
            foreach (var w in windowsPerDesktop[target]) // front to back
                if (!Native.IsIconic(w.Hwnd)) { Native.SetForegroundWindow(w.Hwnd); break; }
        Redraw();
        return true;
    }

    // ---------- Drawing: per-pixel alpha, the monitors sit on the taskbar ----------
    void Redraw()
    {
        if (!IsHandleCreated || Width <= 0 || Height <= 0) return;
        using (var bmp = new Bitmap(Width, Height, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bmp))
                PaintBar(g);

            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr hbm = bmp.GetHbitmap(Color.FromArgb(0));
            IntPtr old = Native.SelectObject(memDc, hbm);
            try
            {
                var size = new Native.SIZE { CX = Width, CY = Height };
                var src = new Native.POINT();
                var dst = new Native.POINT { X = Left, Y = Top };
                var blend = new Native.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
                Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2); // ULW_ALPHA
            }
            finally
            {
                Native.SelectObject(memDc, old);
                Native.DeleteObject(hbm);
                Native.DeleteDC(memDc);
                Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }
    }

    void PaintBar(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        // near-invisible background: it must exist for the bar to receive mouse input
        g.Clear(Color.FromArgb(1, 0, 0, 0));

        for (int i = 0; i <= desktops.Count && i < cells.Count; i++)
        {
            var c = cells[i];
            bool plus = i == desktops.Count;

            if (i == hover && !mouseDown) MonitorArt.DrawHover(g, c, theme, scale);

            MonitorState st;
            if (plus) st = MonitorState.Plus;
            else if (i == current) st = MonitorState.Current;
            else if (i == dropHover) st = MonitorState.Drop;
            else if (i < windowsPerDesktop.Count && windowsPerDesktop[i].Count > 0) st = MonitorState.Lit;
            else st = MonitorState.Dark;
            MonitorArt.Draw(g, c, ScreenWidthFor(i), Label(i), st, theme, scale, numberFont);
        }
    }

    int HitTest(Point p)
    {
        for (int i = 0; i < cells.Count; i++) if (cells[i].Contains(p)) return i;
        return -1;
    }

    // ---------- Apps popup ----------
    void ShowPopupFor(int h)
    {
        if (h < 0 || h >= cells.Count || mouseDown || movingWindow != IntPtr.Zero || hiddenForFullscreen) { HidePopup(); return; }
        popupFor = h;
        if (h == desktops.Count)
            popup.SetContent(theme, T.NewDesktop, null, null, null);
        else
        {
            ReadWindows();
            string title = string.IsNullOrEmpty(names[h]) ? T.Desktop(h + 1) : names[h];
            string hint = h < MaxHotkeys ? "Alt+" + (h + 1) : null;
            var apps = Apps.Group(windowsPerDesktop[h], S(32));
            popup.SetContent(theme, title, hint, apps, T.EmptyDesktop);
        }

        var cell = cells[h];
        var scr = Screen.FromHandle(Handle).WorkingArea;
        var bounds = Screen.FromHandle(Handle).Bounds;
        int x = Left + cell.X + cell.Width / 2 - popup.Width / 2;
        x = Math.Max(bounds.Left + S(8), Math.Min(x, bounds.Right - popup.Width - S(8)));
        int y = Top - popup.Height - S(10);
        if (y < bounds.Top) y = Bottom + S(10); // bar at the top of the screen
        popup.Location = new Point(x, y);

        if (!popup.Visible)
        {
            popup.Show();
            if (vdm != null && desktops[current] != Guid.Empty)
            {
                var g = desktops[current];
                vdm.MoveWindowToDesktop(popup.Handle, ref g);
            }
        }
        Native.SetWindowPos(popup.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        popup.Invalidate();
    }

    void HidePopup()
    {
        popupTimer.Stop();
        popupFor = -1;
        if (popup.Visible) popup.Hide();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (mouseDown)
        {
            var scr = Cursor.Position;
            if (!dragging && (Math.Abs(scr.X - downPoint.X) > S(5) || Math.Abs(scr.Y - downPoint.Y) > S(5)))
            {
                dragging = true;
                HidePopup();
            }
            if (dragging)
                Location = new Point(formStart.X + scr.X - downPoint.X, formStart.Y + scr.Y - downPoint.Y);
            return;
        }
        int h = HitTest(e.Location);
        if (h != hover)
        {
            hover = h;
            Redraw();
            if (h < 0) HidePopup();
            else if (popup.Visible) ShowPopupFor(h);   // already open: switch instantly
            else { popupTimer.Stop(); popupTimer.Start(); }
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hover = -1;
        HidePopup();
        Redraw();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        mouseDown = true; dragging = false;
        downPoint = Cursor.Position; formStart = Location;
        HidePopup();
        Redraw();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || !mouseDown) return;
        mouseDown = false;
        if (dragging) { dragging = false; SavePos(); Redraw(); return; }
        int h = HitTest(e.Location);
        if (h == desktops.Count) SendCombo(0x44);
        else if (h >= 0) GoTo(h);
        Redraw();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        HidePopup();
        int t = current + (e.Delta < 0 ? 1 : -1);
        if (t >= 0 && t < desktops.Count) GoTo(t);
    }

    // ---------- Position ----------
    Point DefaultPos()
    {
        IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
        Native.RECT tb;
        if (tray != IntPtr.Zero && Native.GetWindowRect(tray, out tb) && tb.Bottom - tb.Top < tb.Right - tb.Left)
        {
            int rightEdge = tb.Right - S(320);
            IntPtr notify = Native.FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null);
            Native.RECT nr;
            if (notify != IntPtr.Zero && Native.GetWindowRect(notify, out nr) && nr.Right > nr.Left)
                rightEdge = nr.Left - S(8);
            int y = tb.Top + (tb.Bottom - tb.Top - Height) / 2;
            return new Point(rightEdge - Width, y);
        }
        var wa = Screen.PrimaryScreen.WorkingArea;
        return new Point(wa.Right - Width - S(16), wa.Bottom - Height - S(16));
    }

    // Stores the right edge, so the bar grows to the left when names or desktops are added.
    Point LoadPos()
    {
        try
        {
            var parts = File.ReadAllText(settingsPath).Split(',');
            int right = int.Parse(parts[0]), centerY = int.Parse(parts[1]);
            if (parts.Length < 3) centerY += S(18); // older format stored the top of a 36px bar
            var p = new Point(right - Width, centerY - Height / 2);
            foreach (var s in Screen.AllScreens)
                if (s.Bounds.Contains(new Point(right - 1, centerY))) return p;
        }
        catch { }
        return DefaultPos();
    }

    void SavePos()
    {
        try { File.WriteAllText(settingsPath, Right + "," + (Top + Height / 2) + ",center"); } catch { }
    }

    // ---------- Start with Windows ----------
    static bool IsStartupEnabled()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(RegRun))
            return k != null && k.GetValue(RunName) != null;
    }

    static void SetStartup(bool on)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(RegRun))
        {
            if (on) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
            else k.DeleteValue(RunName, false);
        }
    }

    // Keeps "Start with Windows" pointing at this exe, also after a move or the rename from the old name.
    static void RefreshStartup()
    {
        try
        {
            bool wanted;
            using (var k = Registry.CurrentUser.OpenSubKey(RegRun))
                wanted = k != null && (k.GetValue(RunName) != null || k.GetValue(OldRunName) != null);
            if (!wanted) return;
            using (var k = Registry.CurrentUser.CreateSubKey(RegRun))
                k.DeleteValue(OldRunName, false);
            SetStartup(true);
        }
        catch { }
    }

    [STAThread]
    static void Main(string[] args)
    {
        if (Array.IndexOf(args, "--about") >= 0)
        {
            try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
            Application.EnableVisualStyles();
            Application.Run(AboutWindow.Standalone());
            return;
        }

        bool created;
        using (new Mutex(true, "Deskhop_SingleInstance", out created))
        {
            if (!created) return; // already running
            try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
            RefreshStartup();
            Application.EnableVisualStyles();
            Application.Run(new Bar());
        }
    }
}
