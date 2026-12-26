using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;

static class DesktopView
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string name, string title);
    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")]
    static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr param, IntPtr data, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll")]
    static extern IntPtr GetShellWindow();
    public static IntPtr View(out IntPtr list)
    {
        list = IntPtr.Zero;
        int shell;
        GetWindowThreadProcessId(GetShellWindow(), out shell);
        foreach (string cls in new string[]
        {
            "Progman",
            "WorkerW"
        }

        )
        {
            IntPtr parent = IntPtr.Zero;
            while ((parent = FindWindowEx(IntPtr.Zero, parent, cls, null)) != IntPtr.Zero)
            {
                var v = FindWindowEx(parent, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (v == IntPtr.Zero)
                    continue;
                int pid;
                GetWindowThreadProcessId(v, out pid);
                if (pid != shell || pid == 0)
                    continue;
                list = FindWindowEx(v, IntPtr.Zero, "SysListView32", null);
                if (list != IntPtr.Zero)
                    return v;
            }
        }

        return IntPtr.Zero;
    }

    public static bool Visible()
    {
        IntPtr list;
        return View(out list) != IntPtr.Zero && IsWindowVisible(list);
    }

    public static bool Toggle()
    {
        IntPtr list, result;
        var v = View(out list);
        if (v == IntPtr.Zero)
            return false;
        bool before = IsWindowVisible(list);
        // Explorer's View > Show desktop icons menu command on Windows 10.
        if (SendMessageTimeout(v, 0x111, (IntPtr)0x7402, IntPtr.Zero, 2, 1800, out result) == IntPtr.Zero)
            return false;
        for (int i = 0; i < 20; i++)
        {
            if (IsWindowVisible(list) != before)
                return true;
            System.Threading.Thread.Sleep(25);
        }

        return false;
    }
}

static class Native
{
    [DllImport("user32.dll")]
    internal static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    internal static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")]
    internal static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")]
    internal static extern IntPtr GetParent(IntPtr h);
    [DllImport("user32.dll")]
    internal static extern bool RegisterHotKey(IntPtr h, int id, int mod, int key);
    [DllImport("user32.dll")]
    internal static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")]
    internal static extern bool ScreenToClient(IntPtr h, ref Point p);
    [DllImport("user32.dll")]
    internal static extern bool SetWindowPos(IntPtr h, IntPtr z, int x, int y, int w, int height, int flags);
    [DllImport("user32.dll")]
    internal static extern int SetWindowRgn(IntPtr h, IntPtr r, bool repaint);
    [DllImport("gdi32.dll")]
    internal static extern IntPtr CreateRoundRectRgn(int x, int y, int r, int b, int w, int h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, string l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")]
    internal static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")]
    internal static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("user32.dll")]
    internal static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll")]
    internal static extern bool SetProcessDPIAware();
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct FileIcon
    {
        public IntPtr icon;
        public int index;
        public uint attr;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string display;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string type;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SHGetFileInfo(string p, uint a, out FileIcon i, uint size, uint flags);
    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr h);
    [DllImport("comctl32.dll")]
    static extern IntPtr ImageList_GetIcon(IntPtr list, int index, int flags);
    public static Bitmap ReadIcon(string path)
    {
        FileIcon s;
        var list = SHGetFileInfo(path, 0, out s, (uint)Marshal.SizeOf(typeof(FileIcon)), 0x4000);
        s.icon = list == IntPtr.Zero ? IntPtr.Zero : ImageList_GetIcon(list, s.index, 1);
        if (s.icon != IntPtr.Zero)
        {
            try
            {
                using (var icon = Icon.FromHandle(s.icon))
                    return icon.ToBitmap();
            }
            catch (ArgumentException)
            {
            }
            finally
            {
                DestroyIcon(s.icon);
            }
        }

        return null;
    }
}

static class Theme
{
    public const int W = 528, H = 58;
    public static readonly Font small = new Font("Microsoft YaHei UI", 9f), regular = new Font("Microsoft YaHei UI", 10.5f), large = new Font("Microsoft YaHei UI", 12f), key = new Font("Segoe UI", 9f);
    public static readonly Color bg = Color.FromArgb(24, 25, 28), muted = Color.FromArgb(179, 182, 189), selected = Color.FromArgb(48, 51, 57), edge = Color.FromArgb(79, 81, 88), white = Color.FromArgb(236, 237, 240);
    public static GraphicsPath Round(Rectangle r, int d)
    {
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Glass(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var pen = new Pen(Color.FromArgb(213, 124, 250), 1.8f))
        {
            pen.EndCap = LineCap.Round;
            g.DrawEllipse(pen, 21, 19, 15, 15);
            g.DrawLine(pen, 34, 32, 40, 38);
        }
    }
}
