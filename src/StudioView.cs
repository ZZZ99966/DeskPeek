using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

sealed partial class Center
{
    static readonly Font icons = new Font("Segoe UI Symbol", 21, GraphicsUnit.Pixel);
    public bool game;
    public float mix;
    public LaunchPlan[] plans = new Studio().Plans;
    public readonly Hardware hardware = new Hardware();
    public string session = "";
    Color Tint
    {
        get
        {
            return game ? Color.FromArgb(175, 160, 255) : Glass.mint;
        }
    }

    public int StudioAt(int x, int y)
    {
        if (y < 145)
            return x < 168 ? 31 : 32;
        if (y < 203)
            return x < 168 ? 20 : 21;
        if (game && y < 461)
        {
            if (y < 313)
            {
                if (y < 265)
                    return 22;
                return x < 64 ? 2 : x < 112 ? 3 : x < 157 ? 4 : x < 194 ? 5 : x <= 277 ? 6 : 23;
            }

            return y < 389 ? 34 : 35;
        }

        if (y < 461)
        {
            if (y < 338)
                return 22;
            if (y < 405)
                return x < 133 ? 2 : x < 203 ? 3 : 4;
            return x < 62 ? 5 : x > 262 ? 23 : 6;
        }

        if (y < 507)
            return 7;
        if (y < 676)
            return 10 + Math.Max(0, Math.Min(3, (x - 16) / 76)) + Math.Min(1, (y - 507) / 82) * 4;
        if (!game && y < 741)
            return 33;
        if (game)
            return y < 803 ? 24 : y < 860 ? 25 : 26;
        if (y < 843)
            return x < 168 ? 24 : 25;
        return 26;
    }

    void Tabs(Graphics g)
    {
        Glass.Rect(g, 17, 101, 302, 39, 19, White(10), 27);
        int left = 20 + (int)(148 * mix);
        Glass.Rect(g, left, 104, 148, 33, 16, Color.FromArgb(48, Tint), 38);
        Glass.Line(g, Color.FromArgb(172, Tint), 1.35f, left + 57, 136, left + 91, 136);
        for (int i = 0; i < 2; i++)
        {
            int x = 18 + i * 148;
            Color c = (game == (i == 1)) ? light : gray;
            if (hover == 31 + i)
                c = Tint;
            T(g, i == 0 ? "\uE708" : "\uE7FC", Glass.glyph, c, x + 29, 104, 27, 32, 1);
            T(g, i == 0 ? "休闲" : "游戏", Glass.text, c, x + 59, 104, 64, 32);
        }
    }

    void Modes(Graphics g)
    {
        Tabs(g);
        Card(g, 20, 17, 151, 146, 43, 15);
        Card(g, 21, 173, 151, 146, 43, 15);
        T(g, "\uE839", Glass.glyph, online ? Tint : dim, 29, 151, 28, 43, 1);
        T(g, online ? "已连接" : "未连接", Glass.text, light, 69, 151, 83, 43);
        Glass.Rect(g, 187, 167, 18, 10, 3, Color.Transparent, 185);
        Glass.Line(g, light, 1.5f, 207, 171, 207, 174);
        Glass.Rect(g, 189, 169, Math.Max(1, 14 * Math.Max(power, 0) / 100), 6, 1, mains ? Tint : light);
        T(g, power < 0 ? "交流电" : (mains ? (power == 100 ? "满电  " : "充电  ") : "") + power + "%", Glass.text, light, 218, 151, 89, 43, 2);
    }

    void Shortcut(Graphics g, int n, int y)
    {
        LaunchPlan p = plans[n];
        int id = 33 + n;
        int dy = (int)(2 * fx.pressure[id] - 2 * fx.hover[id]);
        y += dy;
        var rect = new Rectangle(17, y, 302, 55);
        using (var shape = Theme.Round(rect, 31))
        using (var brush = new LinearGradientBrush(rect, Color.FromArgb(45 + (int)(31 * fx.hover[id]), Tint), White(9), 10f))
        using (var pen = new Pen(Color.FromArgb(62 + (int)(95 * fx.hover[id]), Tint)))
        {
            g.FillPath(brush, shape);
            g.DrawPath(pen, shape);
        }

        Glass.Rect(g, 28, y + 10, 35, 35, 12, Color.FromArgb(25, Tint), 32);
        T(g, p.Icon, icons, Tint, 27, y + 8, 37, 37, 1);
        T(g, p.Name, Glass.bold, light, 74, y + 5, 190, 24);
        string summary = p.Steps.Count == 0 ? "点击配置启动项" : hover == id ? "点击启动    ·    右键编辑" : n == 0 ? "工作空间    /    " + p.Steps.Count + " 个应用" : "游戏方案  0" + n + "     ·     " + p.Steps.Count + " 项";
        T(g, summary, Glass.small, gray, 74, y + 27, 196, 21);
        int x = 287 + (int)(3 * fx.hover[id]);
        Glass.Line(g, Tint, 1.6f, x - 6, y + 27, x + 7, y + 27);
        Glass.Line(g, Tint, 1.6f, x + 2, y + 22, x + 7, y + 27);
        Glass.Line(g, Tint, 1.6f, x + 2, y + 32, x + 7, y + 27);
    }

    void CompactPlayer(Graphics g)
    {
        Card(g, 22, 17, 206, 302, 101, 19);
        var cover = new Rectangle(32, 218, 40, 40);
        if (!sample && media.Cover != null)
        {
            var st = g.Save();
            using (var mask = Theme.Round(cover, 17))
                g.SetClip(mask);
            g.DrawImage(media.Cover, cover);
            g.Restore(st);
        }
        else
            T(g, "\uE8D6", symbols, Tint, 32, 218, 40, 40, 1);
        T(g, sample ? "暂无播放" : media.Title, Glass.bold, light, 83, 215, 211, 24);
        T(g, sample ? "打开播放器" : media.Artist, Glass.small, gray, 83, 238, 206, 21);
        Arrow(g, 297, 229, dim);
        T(g, "\uE892", Glass.glyph, hover == 2 ? Tint : gray, 27, 265, 34, 33, 1);
        T(g, (!sample && media.Playing) ? "\uE769" : "\uE768", Glass.glyph, hover == 3 ? Tint : light, 71, 265, 34, 33, 1);
        T(g, "\uE893", Glass.glyph, hover == 4 ? Tint : gray, 114, 265, 34, 33, 1);
        T(g, Endpoint.Muted ? "\uE74F" : "\uE767", Glass.glyph, hover == 5 ? Tint : gray, 158, 265, 34, 33, 1);
        Glass.Rect(g, 198, 280, 76, 4, 2, White(48));
        int n = Math.Max(0, Endpoint.Level);
        Glass.Rect(g, 198, 280, 76 * n / 100, 4, 2, Tint);
        Glass.Dot(g, 194 + 76 * n / 100, 278, 8, light);
        T(g, n.ToString(), Glass.tiny, gray, 277, 265, 33, 33, 1);
    }

    void Gauge(Graphics g, int x, int y, int value, string title, int id)
    {
        Card(g, id, x, y, 146, 79, 17);
        T(g, title, Glass.small, gray, x + 13, y + 6, 115, 22);
        T(g, value < 0 ? "—" : value + "%", number, light, x + 11, y + 23, 94, 37);
        Arrow(g, x + 125, y + 18, dim);
        Glass.Rect(g, x + 14, y + 64, 118, 3, 2, White(34));
        Glass.Rect(g, x + 14, y + 64, 118 * Math.Max(0, value) / 100, 3, 2, value > 90 ? Color.FromArgb(255, 186, 132) : Tint);
    }

    void StudioBody(Graphics g, bool plain)
    {
        Modes(g);
        var m = g.Save();
        if (!plain)
            g.TranslateTransform((float)(game ? 15 * (1 - mix) : -15 * mix), 0);
        if (game)
        {
            CompactPlayer(g);
            Shortcut(g, 1, 324);
            Shortcut(g, 2, 396);
        }
        else
        {
            var st = g.Save();
            PlayerTransform(g);
            Player(g);
            if (!plain)
                fx.Waves(g);
            g.Restore(st);
            Shortcut(g, 0, 679);
        }

        Apps(g);
        if (game)
        {
            T(g, "性能监测", Glass.bold, light, 22, 678, 147, 30);
            T(g, session == "" ? "实时" : session, Glass.small, Tint, 162, 678, 150, 30, 2);
            Gauge(g, 17, 714, stats.cpu, "CPU", 24);
            Gauge(g, 173, 714, hardware.load, "GPU", 24);
            Card(g, 25, 17, 803, 302, 51, 15);
            T(g, "内存 " + stats.ram + "%", Glass.text, light, 29, 803, 106, 51);
            T(g, "显存  " + hardware.Memory, Glass.small, gray, 126, 803, 179, 51, 2);
            Card(g, 26, 17, 865, 302, 51, 15);
            T(g, "GPU  " + hardware.Temp, Glass.text, hardware.temp > 85 ? Color.Orange : light, 29, 865, 119, 51);
            T(g, "网关  " + hardware.Route, Glass.small, gray, 141, 865, 164, 51, 2);
        }
        else
        {
            Gauge(g, 17, 750, stats.cpu, "CPU", 24);
            Gauge(g, 173, 750, stats.ram, "内存", 25);
            Card(g, 26, 17, 842, 302, 76, 18);
            T(g, "系统盘 " + stats.drive, Glass.text, light, 30, 849, 112, 30);
            T(g, stats.capacity > 0 ? "可用 " + stats.free.ToString("0.#") + " GB" : "存储设置", Glass.small, gray, 140, 849, 166, 30, 2);
            double ratio = stats.capacity > 0 ? 1 - stats.free / stats.capacity : 0;
            for (int i = 0; i < 54; i++)
                Glass.Rect(g, 34 + i * 5, 887, 3, 13, 1, i >= ratio * 54 ? White(40) : i + 1 >= ratio * 54 ? Tint : White(184));
        }

        g.Restore(m);
    }

    static void PlayerTransform(Graphics g)
    {
        g.TranslateTransform(0, 205);
        g.ScaleTransform(1, 250f / 269);
        g.TranslateTransform(0, -184);
    }
}
