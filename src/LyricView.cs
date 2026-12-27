using System;
using System.IO;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;

sealed class LyricView : IDisposable
{
    readonly Control host;
    readonly Music media;
    readonly Pane view = new Pane("DeskPeek · 同步歌词", true);
    readonly Timer frames = new Timer
    {
        Interval = 25
    };
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskPeekLite");
    public string Folder
    {
        get
        {
            return Path.Combine(root, "Lyrics");
        }
    }

    bool Online
    {
        get
        {
            return File.Exists(Path.Combine(root, "lyrics-online.on"));
        }
    }

    bool Enabled
    {
        get
        {
            return !File.Exists(Path.Combine(root, "lyrics.off"));
        }
    }

    string key = "";
    volatile int generation;
    internal bool Showing
    {
        get
        {
            return shown && view.Handle != IntPtr.Zero;
        }
    }

    bool disposed, shown, smooth = true;
    IntPtr parent;
    List<Verse> lines;
    int active = -1, drawn = -1;
    double from, current, fade, goal, lastTime;
    long start, frameTime, hideAt, check;
    DateTime retry;
    string status = "等待播放", matched = "";
    readonly ToolStripMenuItem info = new ToolStripMenuItem("等待播放")
    {
        Enabled = false
    };
    public LyricView(Control h, Music m, string localRoot = null)
    {
        if (localRoot != null)
            root = localRoot;
        host = h;
        media = m;
        frames.Tick += (s, e) => Frame();
    }

    void Switch(string name)
    {
        try
        {
            string p = Path.Combine(root, name);
            Directory.CreateDirectory(root);
            if (File.Exists(p))
                File.Delete(p);
            else
                File.WriteAllText(p, "1");
            Reset();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "歌词设置");
        }
    }

    void Reset()
    {
        generation++;
        key = "";
        lines = null;
        active = -1;
        fade = 0;
        Hide();
        Update();
    }

    public void Menu(ContextMenuStrip menu)
    {
        var lyrics = new ToolStripMenuItem("桌面歌词");
        var enable = new ToolStripMenuItem("播放时显示");
        var network = new ToolStripMenuItem("在线匹配 · LRCLIB");
        lyrics.DropDownItems.Add(enable);
        lyrics.DropDownItems.Add(network);
        enable.Click += (s, e) => Switch("lyrics.off");
        network.Click += (s, e) =>
        {
            if (Online || MessageBox.Show("缺少本地歌词时，允许发送歌名、歌手和时长到 LRCLIB 匹配同步歌词？", "在线歌词", MessageBoxButtons.YesNo) == DialogResult.Yes)
                Switch("lyrics-online.on");
        };
        lyrics.DropDownItems.Add("打开本地歌词目录", null, (s, e) =>
        {
            try
            {
                Directory.CreateDirectory(Folder);
                Process.Start("explorer.exe", "\"" + Folder + "\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        });
        lyrics.DropDownItems.Add("重新匹配", null, (s, e) => Reset());
        lyrics.DropDownItems.Add(info);
        lyrics.DropDownOpening += (s, e) =>
        {
            enable.Checked = Enabled;
            network.Checked = Online;
            info.Text = status;
        };
        menu.Items.Add(lyrics);
    }

    public void Place(IntPtr p, bool effects)
    {
        smooth = effects;
        if (parent != p)
        {
            Hide();
            parent = p;
            drawn = -1;
            fade = 0;
            if (parent != IntPtr.Zero)
                Update();
        }

        if (shown)
            Position();
    }

    int Height
    {
        get
        {
            return (int)Math.Round(Screen.PrimaryScreen.WorkingArea.Height * .65);
        }
    }

    void Position()
    {
        var area = Screen.PrimaryScreen.WorkingArea;
        view.Place(parent, new Point(area.Left, area.Top + (area.Height - Height) / 2));
    }

    void Hide()
    {
        frames.Stop();
        view.Place(IntPtr.Zero, Point.Empty);
        shown = false;
        drawn = -1;
    }

    public void Update()
    {
        if (disposed)
            return;
        bool enabled = Enabled;
        if (parent == IntPtr.Zero || !enabled)
        {
            Hide();
            status = enabled ? "等待播放" : "已关闭";
            return;
        }

        if (!media.Playing || !media.HasSession || media.Length <= 0 || String.IsNullOrWhiteSpace(media.Title))
        {
            status = "等待播放";
            if (!shown)
                frames.Stop();
            if (shown && hideAt == 0)
            {
                hideAt = clock.ElapsedMilliseconds + (smooth ? 450 : 1);
                frames.Start();
            }

            return;
        }

        hideAt = 0;
        string song = media.Title, artist = media.Singer, source = media.Source;
        double duration = media.Length;
        string next = source + "\n" + artist + "\n" + song + "\n" + Math.Round(duration);
        if (next == key && lines != null)
        {
            if (!shown || drawn < 0)
                frames.Start();
            else if (Math.Abs(media.Now - lastTime) > .35)
                frames.Start();
            status = matched;
            return;
        }

        if (next == key && DateTime.UtcNow < retry)
            return;
        int token = ++generation;
        key = next;
        active = -1;
        lines = null;
        retry = DateTime.UtcNow.AddMinutes(3);
        if (shown)
        {
            goal = 0;
            frames.Start();
        }

        status = "正在匹配…";
        bool web = Online && Lyrics.Supported(source);
        System.Threading.ThreadPool.QueueUserWorkItem(_ =>
        {
            List<Verse> result = null;
            string label = "没有匹配的同步歌词";
            try
            {
                result = Lyrics.Local(Folder, song, artist);
                if (result != null)
                    label = "本地同步歌词";
                else if (web && generation == token && media.Playing)
                {
                    result = Lyrics.Online(song, artist, duration);
                    if (result != null)
                        label = "LRCLIB · 同步歌词";
                }
            }
            catch (WebException ex)
            {
                using (var resp = ex.Response as HttpWebResponse)
                {
                    if (resp == null || resp.StatusCode != HttpStatusCode.NotFound)
                        label = "匹配暂时不可用";
                }
            }
            catch (Exception)
            {
                label = "无法读取歌词";
            }

            if (token != generation)
                return;
            try
            {
                host.BeginInvoke((Action)(() =>
                {
                    if (token != generation || disposed)
                        return;
                    matched = status = label;
                    lines = result;
                    if (lines != null && media.Playing && parent != IntPtr.Zero)
                    {
                        fade = 0;
                        drawn = -1;
                        frames.Start();
                    }
                    else
                        Hide();
                }));
            }
            catch (InvalidOperationException)
            {
            }
        });
    }

    void Frame()
    {
        long now = clock.ElapsedMilliseconds;
        if (disposed || parent == IntPtr.Zero || lines == null)
        {
            Hide();
            return;
        }

        double sec = lastTime = media.Now;
        int index = lines.FindLastIndex(l => l.at <= sec);
        bool pause = hideAt > 0;
        goal = (index < 0 || lines[index].text.Length == 0 || (pause && now >= hideAt)) ? 0 : 1;
        if (index != active)
        {
            from = active < 0 || Math.Abs(index - current) > 2 ? index : current;
            active = index;
            start = now;
        }

        double dt = Math.Min(65, Math.Max(1, now - frameTime));
        frameTime = now;
        fade = smooth ? Math.Max(0, Math.Min(1, fade + (goal > 0 ? dt / 340 : -dt / 320))) : goal;
        if (fade <= 0)
        {
            Hide();
            if (!pause && media.Playing && index + 1 < lines.Count)
            {
                frames.Interval = 100;
                frames.Start();
            }

            return;
        }

        double t = smooth ? Math.Min(1, (now - start) / 490d) : 1;
        current = from + (active - from) * (1 - Math.Pow(1 - t, 4));
        bool moving = (t < 1 && from != active) || fade != goal;
        bool word = active >= 0 && lines[active].times != null && smooth;
        int pace = moving ? 22 : word ? 43 : 96;
        if (frames.Interval != pace)
            frames.Interval = pace;
        if (drawn != active || moving || word || now - check < 160 || !shown)
        {
            view.Set(Render(lines, current, sec, Height, fade));
            if (!shown)
            {
                Position();
                shown = true;
            }

            drawn = active;
            if (moving)
                check = now;
        }
    }

    static void Text(Graphics g, string value, float x, float y, float size, float maxWidth, Color color, bool bold, double progress)
    {
        if (String.IsNullOrWhiteSpace(value))
            return;
        using (var path = new GraphicsPath())
        using (var format = (StringFormat)StringFormat.GenericTypographic.Clone())
        {
            format.FormatFlags |= StringFormatFlags.NoWrap;
            path.AddString(value, Glass.text.FontFamily, (int)(bold ? FontStyle.Bold : FontStyle.Regular), size, Point.Empty, format);
            var bounds = path.GetBounds();
            if (bounds.Width <= 0)
                return;
            float scale = Math.Min(1, maxWidth / bounds.Width);
            var state = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(scale, scale);
            g.TranslateTransform(-bounds.Left - bounds.Width / 2, -bounds.Top - bounds.Height / 2);
            using (var shadow = new Pen(Color.FromArgb(color.A / 3, 17, 3, 32), 1.8f))
                g.DrawPath(shadow, path);
            using (var ink = new SolidBrush(color))
                g.FillPath(ink, path);
            if (bold && progress > 0)
            {
                float end = bounds.Left + bounds.Width * (float)progress;
                using (var ink = new LinearGradientBrush(new PointF(end - 13, 0), new PointF(end + 7, 0), Color.FromArgb(color.A, 214, 133, 255), Color.FromArgb(0, 214, 133, 255)))
                {
                    ink.WrapMode = WrapMode.TileFlipX;
                    var clip = g.Save();
                    g.SetClip(new RectangleF(bounds.Left - 1, bounds.Top - 1, Math.Max(1, end - 13 - bounds.Left + 1), bounds.Height + 2));
                    using (var b = new SolidBrush(Color.FromArgb(color.A, 215, 145, 255)))
                        g.FillPath(b, path);
                    g.Restore(clip);
                    g.SetClip(new RectangleF(end - 13, bounds.Top - 1, 20, bounds.Height + 2));
                    g.FillPath(ink, path);
                }
            }

            g.Restore(state);
        }
    }

    public static Bitmap Render(List<Verse> data, double position, double seconds, int height, double alpha)
    {
        var bmp = Glass.Canvas(Center.Width, height);
        using (var g = Glass.G(bmp))
        {
            float step = height / 11.7f;
            float s = Math.Min(1, step / 52);
            if (alpha > 0)
            {
                var st = g.Save();
                g.TranslateTransform(0, height * .5f);
                g.ScaleTransform(1, (float)Math.Max(.01, alpha));
                Aurora.Pulse(g, 150, 0, 161, step * 1.32, true);
                Aurora.Pulse(g, 90, 1, 98, step * .75, false);
                g.Restore(st);
            }

            int pivot = (int)Math.Round(position);
            for (int i = Math.Max(0, pivot - 5); i <= Math.Min(data.Count - 1, pivot + 5); i++)
            {
                Verse v = data[i];
                if (String.IsNullOrWhiteSpace(v.text))
                    continue;
                double d = i - position, u = Math.Abs(d), weight = Math.Pow(Math.Max(0, 1 - u), 2);
                double outer = Math.Min(1, u / 5.53);
                float y = height * .5f + step * (float)(d * .946 + .32 * Math.Tanh(d));
                float x = (float)(169 - 94 * outer * outer);
                float size = s * (float)(23 - 10 * outer + 8 * weight);
                float width = Math.Min(318, 2 * (x - 8));
                int opacity = (int)(alpha * (35 + 211 * Math.Pow(1 - outer, 1.13) + 8 * weight));
                bool focus = weight > .25;
                var ink = Color.FromArgb(Math.Min(255, opacity), focus ? Glass.bright : Color.FromArgb(210, 196, 228));
                double progress = v.Progress(seconds);
                if (progress < 0)
                    progress = .42;
                bool dual = !String.IsNullOrWhiteSpace(v.translation) && u < 2.8;
                bool split = focus && !dual && v.text.Length > 13 && g.MeasureString(v.text, Glass.bold).Width * size / 15 > width * 1.35;
                if (split)
                {
                    int mid = v.text.Length / 2;
                    int space = v.text.LastIndexOf(' ', mid);
                    if (space > mid / 2)
                        mid = space;
                    if (char.IsLowSurrogate(v.text[mid]))
                        mid++;
                    mid = Math.Max(1, Math.Min(v.text.Length - 1, mid));
                    double cut = mid / (double)v.text.Length;
                    Text(g, v.text.Substring(0, mid), x, y - step * .23f, size * .8f, width, ink, true, Math.Min(1, progress / cut));
                    Text(g, v.text.Substring(mid).Trim(), x, y + step * .23f, size * .8f, width, ink, true, Math.Max(0, (progress - cut) / (1 - cut)));
                }
                else
                {
                    Text(g, v.text, x, y - (dual ? step * .14f : 0), size, width, ink, focus, progress);
                    if (dual)
                        Text(g, v.translation, x, y + step * .30f, size * .55f, width, Color.FromArgb(opacity * 3 / 4, 226, 197, 248), false, 0);
                }
            }
        }

        return bmp;
    }

    public void Dispose()
    {
        disposed = true;
        generation++;
        frames.Dispose();
        view.Dispose();
    }
}
