using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;

// Per-pixel alpha is independent of the system's transparency preference.
sealed class Pane : NativeWindow, IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dc, IntPtr dest, ref Size size, IntPtr source, ref Point origin, uint color, ref Blend blend, int flags);
    [DllImport("gdi32.dll")]
    static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")]
    static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")]
    static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32.dll")]
    static extern IntPtr SetCapture(IntPtr hwnd);
    [DllImport("user32.dll")]
    static extern bool ReleaseCapture();
    [DllImport("user32.dll")]
    static extern bool TrackMouseEvent(ref Track info);
    [StructLayout(LayoutKind.Sequential)]
    struct Track
    {
        public int size, flags;
        public IntPtr handle;
        public int ms;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Blend
    {
        public byte operation, flags, alpha, format;
    }

    public Action<Point> down, move, up, right;
    public Action leave, cancel;
    public Action<Point, int> wheel;
    public bool held, tracking;
    public Point origin;
    string caption;
    Bitmap art;
    bool fallback;
    readonly bool passive;
    public Pane(string title, bool transparent = false)
    {
        passive = transparent;
        caption = title;
    }

    public void Set(Bitmap b)
    {
        if (art != null)
            art.Dispose();
        art = b;
        if (Handle != IntPtr.Zero)
            Paint();
    }

    public void Flow(Center center, Bitmap scene, bool full = false)
    {
        if (art == null || art.Size != scene.Size)
        {
            if (!full)
                return;
            if (art != null)
                art.Dispose();
            art = Glass.Canvas(scene.Width, scene.Height);
        }

        using (var g = Glass.G(art))
        {
            if (!full)
            {
                int top = art.Height * 273 / Center.Full;
                g.SetClip(new Rectangle(20, top, 296, art.Height * 64 / Center.Full + 3));
            }

            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImageUnscaled(scene, 0, 0);
            g.CompositingMode = CompositingMode.SourceOver;
            if (center.expanded)
                center.Curves(g);
        }

        if (Handle != IntPtr.Zero)
            Paint();
    }

    public void Place(IntPtr parent, Point pt)
    {
        if (Handle != IntPtr.Zero && (!Native.IsWindow(Handle) || Native.GetParent(Handle) != parent))
        {
            if (Native.IsWindow(Handle))
                DestroyHandle();
            else
                ReleaseHandle();
            held = false;
            tracking = false;
        }

        if (parent == IntPtr.Zero || art == null)
            return;
        origin = pt;
        Native.ScreenToClient(parent, ref pt);
        if (Handle == IntPtr.Zero)
        {
            fallback = false;
            CreateHandle(new CreateParams { Caption = caption, Parent = parent, Style = 0x44000000, ExStyle = passive ? 0x080800A0 : 0x08080080, X = pt.X, Y = pt.Y, Width = art.Width, Height = art.Height });
            Paint();
        }

        Native.SetWindowPos(Handle, IntPtr.Zero, pt.X, pt.Y, art.Width, art.Height, 0x50);
    }

    internal static bool Upload(IntPtr handle, Bitmap art, byte opacity)
    {
        var dc = CreateCompatibleDC(IntPtr.Zero);
        var bmp = art.GetHbitmap(Color.FromArgb(0));
        var old = SelectObject(dc, bmp);
        var origin0 = Point.Empty;
        var size = art.Size;
        var blend = new Blend
        {
            alpha = opacity,
            format = 1
        };
        try
        {
            return UpdateLayeredWindow(handle, IntPtr.Zero, IntPtr.Zero, ref size, dc, ref origin0, 0, ref blend, 2);
        }
        finally
        {
            SelectObject(dc, old);
            DeleteObject(bmp);
            DeleteDC(dc);
        }
    }

    void Paint()
    {
        if (!fallback)
            fallback = !Upload(Handle, art, 255);
        if (fallback)
        {
            SetWindowLong(Handle, -20, 0x08000080);
            Native.SetWindowRgn(Handle, Native.CreateRoundRectRgn(0, 0, art.Width, art.Height, 54, 54), true);
            using (var g = Graphics.FromHwnd(Handle))
            {
                g.Clear(Theme.bg);
                g.DrawImageUnscaled(art, 0, 0);
            }
        }
    }

    [DllImport("user32.dll")]
    static extern int SetWindowLong(IntPtr h, int index, int val);
    protected override void WndProc(ref Message m)
    {
        if (passive && m.Msg == 0x84)
        {
            m.Result = new IntPtr(-1);
            return;
        }

        int pos = unchecked((int)m.LParam.ToInt64());
        Point p = new Point((short)(pos & 65535), (short)(pos >> 16));
        switch (m.Msg)
        {
            case 15:
                base.WndProc(ref m);
                if (fallback && Handle != IntPtr.Zero)
                    using (var g = Graphics.FromHwnd(Handle))
                    {
                        g.Clear(Theme.bg);
                        g.DrawImageUnscaled(art, 0, 0);
                    }

                return;
            case 0x318:
                if (m.WParam != IntPtr.Zero)
                    using (var g = Graphics.FromHdc(m.WParam))
                    {
                        g.Clear(Color.Black);
                        g.DrawImageUnscaled(art, 0, 0);
                    }

                return;
            case 20:
                m.Result = (IntPtr)1;
                return;
            case 32:
                Cursor.Current = Cursors.Hand;
                m.Result = (IntPtr)1;
                return;
            case 33:
                m.Result = (IntPtr)3;
                return;
            case 0x20A:
                if (wheel != null)
                    wheel(new Point(p.X, p.Y), (short)(m.WParam.ToInt64() >> 16));
                return;
            case 0x201:
                held = true;
                SetCapture(Handle);
                down(p);
                return;
            case 0x202:
                if (held)
                {
                    held = false;
                    ReleaseCapture();
                    up(p);
                }

                return;
            case 0x215:
                if (held && cancel != null)
                    cancel();
                held = false;
                return;
            case 0x200:
                if (!tracking)
                {
                    var t = new Track
                    {
                        size = Marshal.SizeOf(typeof(Track)),
                        flags = 2,
                        handle = Handle
                    };
                    tracking = TrackMouseEvent(ref t);
                }

                move(p);
                return;
            case 0x2A3:
                tracking = false;
                if (leave != null)
                    leave();
                return;
            case 0x205:
                right(p);
                return;
        }

        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (Handle != IntPtr.Zero)
            DestroyHandle();
        if (art != null)
            art.Dispose();
    }
}
