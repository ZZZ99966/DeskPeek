using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;

sealed class Metrics
{
    [StructLayout(LayoutKind.Sequential)]
    struct Mem
    {
        public uint size, load;
        public ulong total, available, page, freePage, virtualSize, freeVirtual, extra;
    }

    [DllImport("kernel32.dll")]
    static extern bool GlobalMemoryStatusEx(ref Mem data);
    [DllImport("kernel32.dll")]
    static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    long idle, total;
    public int cpu = -1, ram = -1;
    public double free, capacity;
    public string drive = Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\');
    public readonly List<int> usage = new List<int>(), memory = new List<int>();
    public int generation;
    public void Sample()
    {
        long a, b, c;
        if (GetSystemTimes(out a, out b, out c))
        {
            long elapsed = b + c - total;
            if (total != 0 && elapsed > 0)
            {
                cpu = Math.Max(0, Math.Min(100, (int)Math.Round(100.0 * (1 - (a - idle) / (double)elapsed))));
                usage.Add(cpu);
                if (usage.Count > 36)
                    usage.RemoveAt(0);
            }

            idle = a;
            total = b + c;
        }

        var mem = new Mem
        {
            size = (uint)Marshal.SizeOf(typeof(Mem))
        };
        if (GlobalMemoryStatusEx(ref mem))
        {
            ram = (int)mem.load;
            memory.Add(ram);
            if (memory.Count > 36)
                memory.RemoveAt(0);
        }

        if (generation++ % 15 == 0)
            try
            {
                var d = new DriveInfo(drive);
                free = d.AvailableFreeSpace / 1073741824.0;
                capacity = d.TotalSize / 1073741824.0;
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
    }
}

sealed class Center
{
    public const int Width = 336, Full = 1030, Mini = 64;
    public readonly string[] names = new string[8];
    public readonly Entry[] apps = new Entry[8];
    public readonly Motion fx = new Motion();
    public readonly Metrics stats = new Metrics();
    public Music media;
    public int hover = -1;
    public bool expanded = true, online, editing;
    public int power = -1;
    public bool mains, sample;
    public int Height
    {
        get
        {
            return Math.Max(480, Screen.PrimaryScreen.WorkingArea.Height - 20);
        }
    }

    [DllImport("wininet.dll")]
    static extern bool InternetGetConnectedState(out int flags, int reserved);
    DateTime nextPoll;
    public void Status()
    {
        if (DateTime.UtcNow < nextPoll)
            return;
        nextPoll = DateTime.UtcNow.AddSeconds(10);
        var s = SystemInformation.PowerStatus;
        power = (s.BatteryChargeStatus == BatteryChargeStatus.NoSystemBattery || s.BatteryLifePercent < 0 || s.BatteryLifePercent > 1) ? -1 : (int)Math.Round(s.BatteryLifePercent * 100);
        mains = s.PowerLineStatus == PowerLineStatus.Online;
        try
        {
            int flags;
            online = InternetGetConnectedState(out flags, 0);
        }
        catch
        {
        }
    }

    static string Label(string s)
    {
        switch (s)
        {
            case "Google Chrome":
                return "Chrome";
            case "腾讯QQ":
                return "QQ";
            case "OBS Studio":
                return "OBS";
            case "WPS Office":
                return "WPS";
            case "Microsoft Edge":
                return "Edge";
        }

        return s.Replace(" - 快捷方式", "").Replace(".exe", "");
    }

    public void Match(List<Entry> list)
    {
        for (int i = 0; i < 8; i++)
        {
            int n = i;
            apps[i] = list.Find(e => String.Equals(e.name, names[n], StringComparison.OrdinalIgnoreCase));
        }
    }

    static string TimeAt(double value)
    {
        int t = (int)Math.Max(0, Math.Min(360000, value));
        return (t >= 3600 ? (t / 3600) + ":" + ((t / 60) % 60).ToString("00") : (t / 60).ToString()) + ":" + (t % 60).ToString("00");
    }

    public int At(Point p)
    {
        if (!expanded)
            return 1;
        int x = p.X, y = (int)Math.Round(p.Y * (double)Full / Height);
        if (x < 0 || x >= Width || y < 0 || y >= Full)
            return -1;
        if (y < 101)
        {
            if (y < 20 && x > 115 && x < 221)
                return 1;
            return x < 204 ? 18 : 19;
        }

        if (y < 181)
            return x < 168 ? 20 : 21;
        if (y < 328)
            return 22;
        if (y < 398)
            return x < 133 ? 2 : x < 203 ? 3 : 4;
        if (y < 461)
            return x < 62 ? 5 : x > 262 ? 23 : 6;
        if (y < 507)
            return 7;
        if (y < 676)
            return 10 + Math.Max(0, Math.Min(3, (x - 16) / 76)) + Math.Min(1, (y - 507) / 82) * 4;
        if (y < 726)
            return 24;
        if (y < 844)
            return x < 168 ? 24 : 25;
        if (y < 932)
            return 26;
        if (y >= 1003)
            return x < 168 ? -2 : -3;
        return 27 + Math.Max(0, Math.Min(3, (x - 16) / 76));
    }

    static readonly Color light = Glass.bright, gray = Glass.quiet, dim = Glass.dim, accent = Glass.mint, ink = Color.FromArgb(26, 26, 31);
    static readonly Font timeFace = new Font("Segoe UI Semilight", 62, GraphicsUnit.Pixel), dateFace = new Font("Microsoft YaHei UI", 16, FontStyle.Bold, GraphicsUnit.Pixel), number = new Font("Segoe UI Semibold", 26, GraphicsUnit.Pixel), medium = new Font("Segoe UI Semibold", 14, GraphicsUnit.Pixel), symbols = new Font("Segoe MDL2 Assets", 21, GraphicsUnit.Pixel);
    static Color A(int alpha)
    {
        return Color.FromArgb(alpha, accent);
    }

    static Color White(int alpha)
    {
        return Glass.W(alpha);
    }

    static void Arrow(Graphics g, int x, int y, Color c)
    {
        Glass.Line(g, c, 1.3f, x - 4, y + 4, x + 4, y - 4);
        Glass.Line(g, c, 1.3f, x - 3, y - 4, x + 4, y - 4);
        Glass.Line(g, c, 1.3f, x + 4, y - 4, x + 4, y + 3);
    }

    static void T(Graphics g, string s, Font f, Color c, int x, int y, int w, int h, int align = 0)
    {
        Glass.Text(g, s, f, c, x, y, w, h, align);
    }

    void Card(Graphics g, int id, int x, int y, int w, int h, int r)
    {
        Glass.Rect(g, x, y, w, h, r, hover == id ? A(25) : White(13), hover == id ? 58 : 24);
    }

    void Header(Graphics g)
    {
        var now = DateTime.Now;
        Glass.Rect(g, 146, 12, 44, 4, 2, hover == 1 ? accent : White(75));
        if (hover == 18)
            Glass.Rect(g, 13, 22, 181, 74, 19, White(12));
        if (hover == 19)
            Glass.Rect(g, 202, 22, 120, 74, 19, White(12));
        T(g, now.ToString("HH"), timeFace, light, 2, 14, 112, 82, 1);
        T(g, now.ToString("mm"), timeFace, light, 91, 14, 112, 82, 1);
        Glass.Dot(g, 99, 48, 6, accent);
        Glass.Dot(g, 99, 69, 6, accent);
        T(g, now.ToString("M月d日"), dateFace, light, 195, 33, 115, 26, 2);
        T(g, now.ToString("dddd", new System.Globalization.CultureInfo("zh-CN")), Glass.small, hover == 19 ? accent : gray, 202, 61, 107, 21, 2);
        Card(g, 20, 17, 106, 146, 62, 19);
        Card(g, 21, 173, 106, 146, 62, 19);
        Glass.Dot(g, 28, 120, 34, online ? A(26) : White(18));
        T(g, "\uE839", Glass.glyph, online ? accent : gray, 28, 119, 34, 36, 1);
        T(g, "网络", Glass.small, gray, 69, 113, 77, 21);
        T(g, online ? "已连接" : "离线", Glass.text, light, 68, 134, 82, 24);
        Glass.Dot(g, 185, 120, 34, White(17));
        Glass.Rect(g, 192, 132, 18, 10, 3, Color.Transparent, 184);
        Glass.Rect(g, 194, 134, Math.Max(1, 14 * Math.Max(power, 0) / 100), 6, 1, light);
        Glass.Line(g, light, 1.5f, 212, 136, 212, 138);
        T(g, mains ? "已接电源" : "电池", Glass.small, gray, 226, 113, 83, 21);
        T(g, power < 0 ? "交流电" : power + "%", medium, light, 226, 133, 80, 25);
    }

    static void Tri(Graphics g, int x, int y, int d, int dir, Color c)
    {
        using (var b = new SolidBrush(c))
            g.FillPolygon(b, new[] { new Point(x - dir * d / 2, y - d), new Point(x + dir * d, y), new Point(x - dir * d / 2, y + d) });
    }

    void Transport(Graphics g, int x, int id)
    {
        int y = 360 - (int)(2 * fx.hover[id]) + (int)(3 * fx.pressure[id]);
        if (id == 3)
        {
            Glass.Dot(g, x - 23, y - 23, 46, hover == 3 ? accent : light);
            if (!sample && media.Playing)
            {
                Glass.Rect(g, x - 7, y - 9, 5, 18, 2, ink);
                Glass.Rect(g, x + 2, y - 9, 5, 18, 2, ink);
            }
            else
                Tri(g, x, y, 10, 1, ink);
        }
        else
        {
            if (hover == id)
                Glass.Dot(g, x - 19, y - 19, 38, White(25));
            int d = id == 2 ? -1 : 1;
            Tri(g, x - d * 5, y, 7, d, light);
            Tri(g, x + d * 4, y, 7, d, light);
        }
    }

    void Player(Graphics g)
    {
        var bounds = new Rectangle(17, 184, 302, 269);
        using (var outline = Theme.Round(bounds, 46))
        {
            var state = g.Save();
            g.SetClip(outline);
            using (var bg = new LinearGradientBrush(bounds, Color.FromArgb(110, 12, 13, 21), Color.FromArgb(70, 13, 14, 18), 82f))
                g.FillRectangle(bg, bounds);
            g.Restore(state);
            using (var pen = new Pen(hover == 22 ? A(132) : White(31), 1))
                g.DrawPath(pen, outline);
        }

        var artBox = new Rectangle(33, 202, 71, 71);
        using (var mask = Theme.Round(artBox, 29))
        {
            var st = g.Save();
            g.SetClip(mask);
            if (!sample && media.Cover != null)
                g.DrawImage(media.Cover, artBox);
            else
            {
                using (var grad = new LinearGradientBrush(artBox, Color.FromArgb(97, 91, 125), Color.FromArgb(45, 46, 59), 46f))
                    g.FillRectangle(grad, artBox);
                for (int i = 0; i < 8; i++)
                    using (var p = new Pen(A(84), 1))
                        g.DrawBezier(p, 25, 249 + i * 4, 50, 198 + i * 6, 84, 274 - i * 2, 106, 211 + i * 5);
                T(g, "\uE8D6", symbols, light, 33, 202, 71, 71, 1);
            }

            g.Restore(st);
        }

        T(g, sample ? "Apple Music" : Jump.PlayerLabel(media.Source), Glass.num, gray, 116, 200, 148, 21);
        Arrow(g, 294, 211, hover == 22 ? accent : gray);
        T(g, sample ? "暂无播放" : media.Title, dateFace, light, 115, 223, 184, 26);
        T(g, sample ? "打开播放器，开始聆听" : media.Artist, Glass.small, gray, 116, 251, 183, 22);
        double elapsed = sample ? 0 : media.Now, length = sample ? 0 : media.Length;
        Glass.Rect(g, 34, 292, 268, 4, 2, White(42));
        if (length > 0)
        {
            int done = (int)(268 * elapsed / length);
            if (done > 0)
                Glass.Rect(g, 34, 292, done, 4, 2, light);
            Glass.Dot(g, 30 + done, 290, 8, accent);
            T(g, TimeAt(elapsed), Glass.tiny, gray, 32, 298, 100, 20);
            T(g, TimeAt(length), Glass.tiny, gray, 205, 298, 99, 20, 2);
        }

        Transport(g, 99, 2);
        Transport(g, 168, 3);
        Transport(g, 237, 4);
        int v = Endpoint.Level;
        string sound = Endpoint.Muted || v <= 0 ? "\uE74F" : v < 30 ? "\uE993" : v < 66 ? "\uE994" : "\uE995";
        T(g, sound, Glass.glyph, hover == 5 ? accent : light, 24, 399, 38, 36, 1);
        Glass.Rect(g, 68, 414, 187, 6, 3, White(47));
        int fill = Math.Max(0, v) * 187 / 100;
        if (fill > 0)
            Glass.Rect(g, 68, 414, fill, 6, 3, Endpoint.Muted ? dim : light);
        Glass.Dot(g, 62 + fill, 411, 12, hover == 6 ? accent : light);
        T(g, v < 0 ? "—" : v + "%", Glass.num, hover == 23 ? accent : gray, 261, 402, 47, 30, 1);
    }

    void Apps(Graphics g)
    {
        T(g, editing ? "点选要替换的图标" : "常用应用", Glass.bold, light, 23, 468, 206, 32);
        T(g, editing ? "完成" : "编辑", Glass.small, hover == 7 || editing ? accent : gray, 242, 468, 70, 32, 2);
        for (int i = 0; i < 8; i++)
        {
            int x = 16 + i % 4 * 76, y = 507 + i / 4 * 82;
            var app = apps[i];
            bool over = hover == 10 + i;
            Glass.Rect(g, x + 12, y + 3, 52, 51, 16, over ? A(37) : White(14), over ? 85 : 20);
            if (app != null && app.icon != null)
                g.DrawImage(app.icon, x + 22, y + 12 - (int)(3 * fx.hover[10 + i]) + (int)(3 * fx.pressure[10 + i]), 32, 32);
            else
                T(g, app == null ? "+" : "…", Glass.text, gray, x + 12, y + 3, 52, 51, 1);
            if (editing)
            {
                Glass.Dot(g, x + 50, y, 16, accent);
                Glass.Line(g, ink, 1.5f, x + 54, y + 8, x + 62, y + 8);
                Glass.Line(g, ink, 1.5f, x + 58, y + 4, x + 58, y + 12);
            }

            T(g, app == null ? "添加" : Label(app.name), Glass.small, over ? light : gray, x + 1, y + 56, 74, 22, 1);
        }
    }

    void Graph(Graphics g, int id, int x, string label, int value, List<int> history)
    {
        Card(g, id, x, 726, 146, 102, 18);
        T(g, label, Glass.small, gray, x + 11, 733, 79, 23);
        T(g, value >= 0 ? value + "%" : "—", number, light, x + 10, 750, 124, 36);
        Arrow(g, x + 125, 745, hover == id ? accent : dim);
        Glass.Line(g, White(26), 1, x + 14, 813, x + 132, 813);
        if (history.Count > 0)
        {
            var points = new List<PointF>();
            for (int i = 0; i < history.Count; i++)
                points.Add(new PointF(x + 132 - (history.Count - 1 - i) * 118f / 35, 812 - 23 * history[i] / 100f));
            var end = points[points.Count - 1];
            if (points.Count > 1)
            {
                using (var pen = new Pen(hover == id ? accent : White(192), 1.4f))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, points.ToArray());
                }

                points.Add(new PointF(x + 132, 813));
                points.Add(new PointF(points[0].X, 813));
                using (var grad = new LinearGradientBrush(new Point(x, 788), new Point(x, 814), A(54), A(0)))
                    g.FillPolygon(grad, points.ToArray());
            }

            Glass.Dot(g, (int)end.X - 2, (int)end.Y - 2, 5, accent);
        }
    }

    void Resources(Graphics g)
    {
        Glass.Line(g, White(25), 1, 23, 682, 312, 682);
        T(g, "系统状态", Glass.bold, light, 23, 688, 152, 34);
        T(g, "任务管理器", Glass.small, hover == 24 ? accent : gray, 195, 688, 102, 34, 2);
        Arrow(g, 305, 706, hover == 24 ? accent : gray);
        Graph(g, 24, 17, "CPU", stats.cpu, stats.usage);
        Graph(g, 25, 173, "内存", stats.ram, stats.memory);
        Card(g, 26, 17, 840, 302, 77, 18);
        T(g, "系统盘 " + stats.drive, Glass.text, light, 30, 848, 126, 30);
        T(g, stats.capacity > 0 ? "可用 " + stats.free.ToString("0.#") + " GB" : "存储设置", Glass.small, hover == 26 ? accent : gray, 142, 849, 162, 30, 2);
        double ratio = stats.capacity > 0 ? Math.Max(0, Math.Min(1, 1 - stats.free / stats.capacity)) : 0;
        for (int i = 0; i < 54; i++)
            Glass.Rect(g, 34 + i * 5, 886, 3, 13, 1, i >= ratio * 54 ? White(40) : i + 1 >= ratio * 54 ? accent : White(184));
    }

    public int[] counts = new int[4];
    public float toolsPage;
    void Tools(Graphics g)
    {
        var state = g.Save();
        g.SetClip(new Rectangle(12, 932, 312, 73), CombineMode.Intersect);
        int shift = (int)Math.Round(toolsPage * 320);
        if (shift < 320)
            ToolRow(g, false, -shift);
        if (shift > 0)
            ToolRow(g, true, 320 - shift);
        g.Restore(state);
        Glass.Dot(g, 154, 1011, 5, White(95));
        Glass.Dot(g, 177, 1011, 5, White(95));
        Glass.Rect(g, 148 + (int)(23 * toolsPage), 1011, 17, 5, 3, accent);
    }

    static readonly Font badge = new Font("Segoe UI Semibold", 11, GraphicsUnit.Pixel);
    void ToolRow(Graphics g, bool tools, int offset)
    {
        string[] icons = new[]
        {
            "\uE896",
            "\uE8EF",
            "\uE74D",
            "\uE713"
        };
        string[] labels = tools ? new[]
        {
            "下载",
            "计算器",
            "回收站",
            "设置"
        }

        : Catalog.Labels;
        for (int i = 0; i < 4; i++)
        {
            int x = 16 + i * 76 + offset;
            bool over = hover == 27 + i;
            int y = 941 - (int)(3 * fx.hover[27 + i]) + (int)(3 * fx.pressure[27 + i]);
            if (tools)
                T(g, icons[i], symbols, over ? accent : light, x, y, 76, 30, 1);
            else
                Glass.FileSymbol(g, i, x + 20, y + 4, over ? accent : light);
            if (!tools)
            {
                int w = counts[i] < 10 ? 16 : counts[i] < 100 ? 21 : 29;
                Glass.Rect(g, x + 45, y - 1, w, 16, 8, Color.FromArgb(255, 62, 44, 74), 17);
                T(g, counts[i] > 999 ? "999+" : counts[i].ToString(), badge, Color.FromArgb(232, 180, 255), x + 45, y - 2, w, 17, 1);
            }

            T(g, labels[i], Glass.small, over ? accent : gray, x, 973, 76, 24, 1);
        }
    }

    public void Curves(Graphics g)
    {
        var st = g.Save();
        if (Height != Full)
            g.ScaleTransform(1, Height / (float)Full);
        using (var mask = Theme.Round(new Rectangle(18, 185, 300, 264), 45))
        {
            g.SetClip(mask, CombineMode.Intersect);
            fx.Waves(g);
        }

        g.Restore(st);
    }

    public Bitmap Draw(int opacity, bool noWaves = false)
    {
        int h = expanded ? Height : Mini;
        int strength = Math.Min(226, opacity + 29);
        var b = Glass.Canvas(Width, h);
        using (var g = Glass.G(b))
        {
            Glass.Surface(g, Width, h, 27, strength);
            if (expanded)
            {
                if (h != Full)
                    g.ScaleTransform(1, h / (float)Full);
                Header(g);
                Player(g);
                Apps(g);
                Resources(g);
                Tools(g);
                if (!noWaves)
                {
                    var clip = g.Save();
                    using (var mask = Theme.Round(new Rectangle(18, 185, 300, 264), 45))
                    {
                        g.SetClip(mask);
                        fx.Waves(g);
                    }

                    g.Restore(clip);
                }
            }
            else
            {
                T(g, DateTime.Now.ToString("HH:mm"), dateFace, light, 18, 0, 85, 64);
                Glass.Dot(g, 107, 29, 6, online ? accent : dim);
                T(g, online ? "已连接" : "离线", Glass.small, gray, 118, 0, 73, 64);
                T(g, "\uE83F", Glass.glyph, light, 193, 1, 30, 64, 1);
                T(g, power < 0 ? "电源" : power + "%", medium, light, 225, 0, 65, 64);
                Glass.Chevron(g, 304, 31, false);
            }

            fx.Feedback(g, expanded);
        }

        return b;
    }
}
