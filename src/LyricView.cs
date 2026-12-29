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
    readonly FrameTimer frames = new FrameTimer();
    readonly LyricArt art = new LyricArt();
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
    double current, fade, goal, lastTime;
    int shiftMs;
    double Seconds
    {
        get
        {
            return Math.Max(0, media.LyricTime + shiftMs * .001);
        }
    }

    long frameTime, hideAt;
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
        var timing = new ToolStripMenuItem("本曲时间微调");
        foreach (int step in new[]
        {
            200,
            -200,
            1000,
            -1000,
            0
        }

        )
        {
            string label = step == 0 ? "恢复自动同步" : (step > 0 ? "提前 " : "延后 ") + (Math.Abs(step) / 1000d).ToString("0.#") + " 秒";
            timing.DropDownItems.Add(label, null, (s, e) =>
            {
                if (lines == null || key == "")
                    return;
                int value = step == 0 ? 0 : Math.Max(-5000, Math.Min(5000, shiftMs + step));
                try
                {
                    LyricTiming.Save(root, key, value);
                    shiftMs = value;
                    drawn = -1;
                    frames.Interval = 0;
                    Update();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "无法保存本曲时间");
                }
            });
        }

        lyrics.DropDownItems.Add(timing);
        lyrics.DropDownItems.Add("重新匹配", null, (s, e) => Reset());
#if WIN11
        var resync = lyrics.DropDownItems.Add("从头重新计时", null, (s, e) => media.RestartEstimate());
#endif
        lyrics.DropDownItems.Add(info);
        lyrics.DropDownOpening += (s, e) =>
        {
            enable.Checked = Enabled;
            network.Checked = Online;
            info.Text = status;
#if WIN11
            resync.Visible = media.Estimated;
            if (media.Estimated && media.Playing && Enabled)
                info.Text = status + " · 估算进度";
#endif
            timing.Enabled = lines != null && media.Playing;
            timing.Text = "本曲时间微调    ·    " + (shiftMs == 0 || !timing.Enabled ? "自动" : (shiftMs > 0 ? "提前 " : "延后 ") + (Math.Abs(shiftMs) * .001).ToString("0.#") + " 秒");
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

    public void Trim()
    {
        if (!shown)
        {
            art.Clear();
            view.Trim();
        }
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

        bool ready = media.Length > 0;
#if WIN11
        ready |= media.Estimated;
#endif
        if (!media.Playing || !media.HasSession || !ready || String.IsNullOrWhiteSpace(media.Title))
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
            else if (Math.Abs(Seconds - lastTime) > .35)
                frames.Start();
            status = matched;
            return;
        }

        if (next == key && DateTime.UtcNow < retry)
            return;
        int token = ++generation;
        key = next;
        shiftMs = LyricTiming.Load(root, key);
        art.Clear();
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
#if WIN11
        bool offline = !Online;
#endif
        System.Threading.ThreadPool.QueueUserWorkItem(_ =>
        {
            List<Verse> result = null;
            string label = "没有匹配的同步歌词";
            try
            {
                result = Lyrics.Local(Folder, song, artist);
#if WIN11
                if (result == null && offline) label = "本地无歌词 · 在线匹配未开启";
#endif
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

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr GetAncestor(IntPtr h, int flag);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr WindowFromPoint(Point pt);
    long probe;
    bool covered;
    bool Covered(long now)
    {
        if (now < probe)
            return covered;
        probe = now + 220;
        var foreground = Native.GetForegroundWindow();
        if (foreground == IntPtr.Zero || GetAncestor(parent, 2) == foreground)
            return covered = false;
        var area = Screen.PrimaryScreen.WorkingArea;
        foreach (int y in new[]
        {
            26,
            50,
            74
        }

        )
        {
            var p = new Point(area.Left + 150, area.Top + area.Height * y / 100);
            if (GetAncestor(WindowFromPoint(p), 2) != foreground)
                return covered = false;
        }

        return covered = true;
    }

    void Frame()
    {
        long now = clock.ElapsedMilliseconds;
        if (disposed || parent == IntPtr.Zero || lines == null)
        {
            Hide();
            return;
        }

        if (shown && hideAt == 0 && Covered(now))
        {
            frames.Interval = 110;
            return;
        }

        double sec = hideAt > 0 ? lastTime : Seconds;
        lastTime = sec;
        int index = active;
        if (index < 0 || index >= lines.Count || lines[index].at > sec || (index + 1 < lines.Count && lines[index + 1].at <= sec))
            index = LyricTiming.Index(lines, sec);
        bool pause = hideAt > 0;
        goal = (index < 0 || lines[index].text.Length == 0 || (pause && now >= hideAt)) ? 0 : 1;
        active = index;
        double dt = Math.Min(65, Math.Max(1, now - frameTime));
        frameTime = now;
        fade = smooth ? Math.Max(0, Math.Min(1, fade + (goal > 0 ? dt / 115 : -dt / 320))) : goal;
        if (fade <= 0)
        {
            Hide();
            if (!pause && media.Playing && index + 1 < lines.Count)
            {
                frames.Interval = 40;
                frames.Start();
            }

            return;
        }

        current = LyricTiming.Cursor(lines, index, sec, smooth);
        bool moving = current != index || fade != goal;
        bool tint = !pause && active >= 0 && goal > 0 && sec < Verse.Finish(lines, active, media.Length);
        frames.Interval = moving || tint ? 0 : pause ? 30 : 85;
        if (drawn != active || moving || tint || !shown || !pause && art.NeedsFinal)
        {
            art.Draw(view, lines, current, current > index ? index + 1 : index, sec, media.Length, Height, fade, moving);
            if (!shown)
            {
                Position();
                shown = true;
            }

            drawn = active;
        }
    }

    public static Bitmap Render(List<Verse> data, double position, double seconds, int height, double alpha)
    {
        using (var a = new LyricArt())
            return a.Render(data, position, seconds, height, alpha);
    }

    public void Dispose()
    {
        disposed = true;
        generation++;
        art.Dispose();
        frames.Dispose();
        view.Dispose();
    }
}
