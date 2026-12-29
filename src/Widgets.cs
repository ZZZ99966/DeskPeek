using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;

sealed partial class DesktopWidgets : IDisposable
{
    readonly Spectrum analyzer = new Spectrum();
    readonly FrameTimer animation = new FrameTimer();
    readonly Stopwatch animationClock = Stopwatch.StartNew();
    long lastTick, lastProbe;
    bool spectrumOn = true, effectsOn = true, canSee;
    [DllImport("user32.dll")]
    static extern IntPtr WindowFromPoint(Point xy);
    bool Exposed()
    {
        if (parent == IntPtr.Zero || side.Handle == IntPtr.Zero || !center.expanded)
            return false;
        var pt = Corner;
        pt.Offset(245, center.Height * 224 / Center.Full);
        return WindowFromPoint(pt) == side.Handle;
    }

    void PlayState()
    {
        if (resting)
            return;
        if (lyrics != null)
            lyrics.Update();
        if (center.expanded)
            RefreshSide();
        if (center.media.Playing && spectrumOn && center.expanded)
            Kick();
        else
            analyzer.Enable(false);
    }

    void Kick()
    {
        if (resting)
            return;
        if (animation.Enabled && animation.Interval > 32)
            animation.Interval = 0;
        if (!animation.Enabled)
        {
            lastTick = animationClock.ElapsedMilliseconds - 18;
            lastProbe = -1000;
            animation.Interval = 0;
            animation.Start();
        }
    }

    void Animate()
    {
        long now = animationClock.ElapsedMilliseconds;
        double dt = Math.Min(48, Math.Max(1, now - lastTick));
        lastTick = now;
        if (resting || animate || parent == IntPtr.Zero)
        {
            analyzer.Enable(false);
            animation.Stop();
            return;
        }

        var fx = center.fx;
        bool requested = !center.game && spectrumOn && center.media.Playing && center.expanded && !Endpoint.Muted && Endpoint.Level != 0;
        if (requested && now - lastProbe >= 350)
        {
            canSee = Exposed();
            lastProbe = now;
        }

        bool live = requested && canSee;
        analyzer.Enable(live);
        bool searchChanged;
        bool redraw = fx.Step(analyzer, live, effectsOn, dt, out searchChanged);
        if (searchChanged)
            DrawBar();
        if (redraw)
        {
            paintSide = true;
            if (lastHover != center.hover || lastMotion != MotionKey())
                rebuild = true;
        }

        int next = 0;
        if (fx.Settled && fx.hold < 0 && !fx.press)
        {
            if (!requested)
            {
                animation.Stop();
                return;
            }

            if (!live)
                next = 320;
        }

        if (animation.Interval != next)
            animation.Interval = next;
    }

    void MotionMenu(ContextMenuStrip strip)
    {
        var sound = new ToolStripMenuItem("播放时显示频谱")
        {
            Checked = spectrumOn,
            CheckOnClick = true
        };
        sound.Click += (s, e) =>
        {
            spectrumOn = sound.Checked;
            Save();
            PlayState();
            Kick();
        };
        var effects = new ToolStripMenuItem("界面动效")
        {
            Checked = effectsOn,
            CheckOnClick = true
        };
        effects.Click += (s, e) =>
        {
            effectsOn = effects.Checked;
            picker.effects = effectsOn;
            lyrics.Place(resting ? IntPtr.Zero : parent, effectsOn);
            drift.Enabled = !resting && effectsOn && parent != IntPtr.Zero;
            if (!effectsOn)
            {
                center.phase = 0;
                DrawBar();
                DrawSide();
            }

            Save();
            Kick();
        };
        strip.Items.Add(sound);
        strip.Items.Add(effects);
        var rate = new ToolStripMenuItem("动画帧率");
        foreach (int choice in new[]
        {
            120,
            0,
            60
        }

        )
        {
            var option = new ToolStripMenuItem(choice == 0 ? "匹配屏幕  ·  " + FrameTimer.Automatic + " FPS" : choice + " FPS");
            option.Click += (s, e) =>
            {
                FrameTimer.Preference = choice;
                Save();
                Kick();
            };
            rate.DropDownOpening += (s, e) => option.Checked = FrameTimer.Preference == choice;
            rate.DropDownItems.Add(option);
        }

        strip.Items.Add(rate);
    }

    readonly Control host;
    readonly Action open, menu;
    readonly string file = Path.Combine(Application.StartupPath, "layout.txt");
    readonly Pane bar = new Pane("桌面速览搜索框"), side = new Pane("桌面速览控制中心");
    public readonly Center center = new Center();
    readonly Timer ticker = new Timer
    {
        Interval = 1000
    };
    readonly FrameTimer slide = new FrameTimer();
    readonly Stopwatch watch = new Stopwatch();
    readonly SearchPanel picker;
    List<Entry> items = new List<Entry>();
    IntPtr parent;
    bool ready, opening, animate;
    int hit, level = 1, frame, tick;
    Point anchor, location = new Point(-1, -1), press;
    Bitmap full, mini;
    public Point Position
    {
        get
        {
            return location;
        }
    }

    int Alpha
    {
        get
        {
            return new int[]
            {
                94,
                149,
                199
            }[level];
        }
    }

    readonly FrameTimer paging = new FrameTimer();
    readonly Stopwatch turn = new Stopwatch();
    float from;
    int page;
    void Page(int target)
    {
        if (animate || !center.expanded || page == target)
            return;
        if (picker.Visible)
            picker.Dismiss();
        from = center.toolsPage;
        page = target;
        turn.Restart();
        paging.Start();
        PageFrame();
    }

    void PageFrame()
    {
        double t = effectsOn ? Math.Min(1, turn.ElapsedMilliseconds / 245d) : 1;
        center.toolsPage = (float)(page + (from - page) * Math.Pow(1 - t, 3));
        if (t >= 1)
            paging.Stop();
        toolsDirty = paintSide = true;
        if (!FrameTimer.InFrame)
            Flush();
    }

    public DesktopWidgets(Control c, Action search, Action context, SearchPanel selector)
    {
        picker = selector;
        host = c;
        open = search;
        menu = context;
        center.media = new Music(c, PlayState);
        Load();
        InitializeStudio();
        visibility.Tick += (s, e) => ProbeDesktop();
        FrameTimer.Present += Flush;
        bar.Opacity = 0;
        edgeWatch.Tick += (s, e) => { if (!edgeFrames.Enabled) PollSearch(); };
        edgeFrames.Tick += (s, e) => PollSearch();
        DrawBar();
        drift.Tick += (s, e) => Drift();
        animation.Tick += (sender, args) => Animate();
        picker.effects = effectsOn;
        bar.down = p =>
        {
            if (resting)
                SetRest(false);
            anchor = p;
            center.fx.press = true;
            center.fx.click = effectsOn ? 1 : 0;
            Kick();
        };
        bar.move = p =>
        {
            if (!center.fx.over)
            {
                center.fx.over = true;
                Kick();
            }
        };
        bar.leave = () =>
        {
            center.fx.over = false;
            Kick();
        };
        bar.cancel = () =>
        {
            center.fx.press = false;
            Kick();
        };
        bar.up = p =>
        {
            center.fx.press = false;
            Kick();
            if (runner.Running)
            {
                runner.Cancel();
                return;
            }

            if (Math.Abs(p.X - anchor.X) + Math.Abs(p.Y - anchor.Y) < 8)
                open();
        };
        bar.right = p => menu();
        paging.Tick += (s, e) => PageFrame();
        side.wheel = (p, delta) =>
        {
            var corner = Corner;
            p.Offset(-corner.X, -corner.Y);
            int zone = center.At(p);
            if (zone >= 27 && zone <= 30 || zone <= -2)
                Page(delta < 0 ? 1 : 0);
        };
        side.cancel = () =>
        {
            center.fx.hold = -1;
            Kick();
        };
        side.down = p =>
        {
            if (picker.Visible)
                picker.Dismiss();
            if (resting)
                SetRest(false);
            press = p;
            hit = center.At(p);
            center.fx.hold = hit;
            if (hit > 0)
                center.fx.pressure[hit] = effectsOn ? 1 : 0;
            Kick();
            if (hit == 6)
                SetVolume(p);
        };
        side.move = p =>
        {
            if (side.held && hit == 6)
            {
                SetVolume(p);
                return;
            }

            var hover = center.At(p);
            if (hover != center.hover)
            {
                center.hover = hover;
                center.fx.target = hover;
                Kick();
            }
        };
        side.leave = () =>
        {
            if (center.hover != -1)
            {
                center.hover = -1;
                center.fx.target = -1;
                Kick();
            }
        };
        side.up = p =>
        {
            center.fx.hold = -1;
            Kick();
            if (animate)
                return;
            if (hit == 1 || hit == 18 || hit == 19)
            {
                int dy = p.Y - press.Y;
                if (Math.Abs(dy) > 14)
                {
                    if ((dy < 0) == center.expanded)
                        Flip();
                    return;
                }

                if (hit == 1)
                {
                    Flip();
                    return;
                }
            }

            if (hit >= 31)
            {
                if (hit == center.At(p))
                {
                    if (hit <= 32)
                        SwitchMode(hit == 32);
                    else
                        RunPlan(hit - 33);
                }

                return;
            }

            if ((hit >= 27 || hit <= -2) && Math.Abs(p.X - press.X) > 35)
            {
                Page(p.X < press.X ? 1 : 0);
                return;
            }

            if (hit != center.At(p))
                return;
            if (hit <= -2)
            {
                Page(hit == -2 ? 0 : 1);
                return;
            }

            if (hit >= 27)
            {
                if (paging.Enabled)
                    return;
                if (page == 0)
                {
                    picker.Cabinet(new Point(Math.Max(Area.Left, Corner.X - Theme.W - 12), Area.Bottom - 10 - SearchPanel.PanelHeight), hit - 27);
                    return;
                }
            }

            if (hit >= 18)
            {
                Jump.Go(center.game && hit == 26 ? 24 : hit, center.media, items);
                return;
            }

            if (hit >= 2 && hit <= 4)
            {
                if (center.media.HasSession)
                    center.media.Press(hit - 2);
                else
                    Jump.Go(22, center.media, items);
                return;
            }

            if (hit == 5)
            {
                Endpoint.Update(-2);
                DrawSide();
            }

            if (hit == 7)
                Edit(-1);
            if (hit >= 10 && hit < 18)
            {
                var app = center.apps[hit - 10];
                if (app == null || center.editing)
                    Edit(hit - 10);
                else
                    Launch(app);
            }
        };
        side.right = p =>
        {
            int k = center.At(p);
            if (k >= 33)
            {
                EditPlan(k - 33);
                return;
            }

            if (k >= 10 && k < 18)
                Edit(k - 10);
            else
                menu();
        };
        ticker.Tick += (s, e) =>
        {
            if (parent == IntPtr.Zero || animate)
                return;
            StudioTick();
            if (resting)
                return;
            center.Status();
            center.media.Refresh();
            if (center.expanded)
            {
                ReadVolume();
                if (++tick % 2 == 0)
                    center.stats.Sample();
            }

            RefreshSide();
        };
        slide.Tick += (s, e) => Step();
    }

    public void AttachMenu(ContextMenuStrip strip)
    {
        strip.Opened += (s, e) => menuOpen = bar.Opacity > 0;
        strip.Closed += (s, e) => menuOpen = false;
        strip.Items.Add("日期和时间设置", null, (s, e) => Jump.Go(31, center.media, items));
#if WIN11
        PlayerChoice.Menu(strip);
        Endpoint.Menu(strip, ReadVolume);
#endif
        var choices = new ToolStripMenuItem("紫色光晕");
        for (int i = 0; i < 3; i++)
        {
            int n = i;
            var item = new ToolStripMenuItem(new[] { "微光", "柔光", "浓光" }[i]);
            item.Click += (s, e) =>
            {
                level = n;
                DrawBar();
                DrawSide();
                Save();
            };
            choices.DropDownItems.Add(item);
        }

        choices.DropDownOpening += (s, e) =>
        {
            for (int j = 0; j < 3; j++)
                ((ToolStripMenuItem)choices.DropDownItems[j]).Checked = j == level;
        };
        strip.Items.Add(choices);
        MotionMenu(strip);
        lyrics.Menu(strip);
        StudioMenu(strip);
        strip.Items.Add("展开 / 收起控制中心", null, (s, e) => Flip());
        strip.Items.Add("编辑常用应用", null, (s, e) => host.BeginInvoke((Action)(() => Edit(-1))));
        strip.Items.Add(new ToolStripSeparator());
    }

    void Launch(Entry app)
    {
        try
        {
            Process.Start(new ProcessStartInfo(app.path) { WorkingDirectory = Path.GetDirectoryName(app.path), UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "无法打开");
        }
    }

    void Edit(int n)
    {
        if (n < 0)
        {
            if (!center.expanded)
            {
                center.editing = true;
                Flip();
            }
            else
            {
                center.editing = !center.editing;
                DrawSide();
            }

            return;
        }

        center.editing = false;
        DrawSide();
        picker.Pick(Popup(), n, chosen =>
        {
            int old = Array.IndexOf(center.names, chosen.name);
            if (old >= 0)
                center.names[old] = center.names[n];
            center.names[n] = chosen.name;
            SaveStudio();
            center.Match(items);
            Save();
            DrawSide();
        });
    }

    void ReadVolume()
    {
#if WIN11
        if (!side.held)
            Endpoint.Poll(host, () => { if (!ending && !resting) RefreshSide(); });
#else
        Endpoint.Update(-1);
#endif
    }

    void SetVolume(Point p)
    {
        int v = Math.Max(0, Math.Min(100, (int)Math.Round(center.game ? (p.X - 198) * 100.0 / 76 : (p.X - 68) * 100.0 / 187)));
        if (v != Endpoint.Level)
        {
            Endpoint.Update(v);
            DrawSide();
        }
    }

    public void Entries(List<Entry> list)
    {
        items = list;
        Array.Clear(center.counts, 0, 4);
        foreach (var file in list)
            if (file.Cabinet >= 0)
                center.counts[file.Cabinet]++;
        if (Array.TrueForAll(center.names, String.IsNullOrEmpty))
        {
            int slot = 0;
            foreach (var entry in list)
                if (entry.group == 1 && slot < 8)
                    center.names[slot++] = entry.name;
        }

        center.Match(list);
        if (ready)
            DrawSide();
    }

    void Load()
    {
        try
        {
            string[] a = File.ReadAllLines(file);
            if (a.Length < 12)
                return;
            if (a.Length >= 14)
            {
                spectrumOn = a[12] == "1";
                effectsOn = a[13] == "1";
                int mode;
                if (a.Length >= 15 && int.TryParse(a[14], out mode))
                    FrameTimer.Preference = mode;
            }

            level = Math.Max(0, Math.Min(2, int.Parse(a[2])));
            center.expanded = a[3] == "1";
            Array.Copy(a, 4, center.names, 0, 8);
        }
        catch
        {
        }
    }

    void Save()
    {
        try
        {
            var a = new List<string>
            {
                location.X.ToString(),
                location.Y.ToString(),
                level.ToString(),
                center.expanded ? "1" : "0"
            };
            a.AddRange(center.game ? studio.Leisure : center.names);
            a.Add(spectrumOn ? "1" : "0");
            a.Add(effectsOn ? "1" : "0");
            if (FrameTimer.Preference != 120)
                a.Add(FrameTimer.Preference.ToString());
            File.WriteAllLines(file, a.ToArray());
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    static Rectangle Area
    {
        get
        {
            return Screen.PrimaryScreen.WorkingArea;
        }
    }

    public Point Corner
    {
        get
        {
            var a = Area;
            return new Point(a.Right - Center.Width - 12, a.Top + 10);
        }
    }

    public void Place(IntPtr parent)
    {
        if (parent == IntPtr.Zero && picker.IsCabinet && picker.Visible)
            picker.Dismiss();
        this.parent = parent;
        lyrics.Place(resting ? IntPtr.Zero : parent, effectsOn);
        var a = Area;
        location = new Point(a.Left + (a.Width - Theme.W) / 2, a.Top + Aurora.Pad);
        if (!ready)
        {
#if WIN11
            PlayerChoice.Prepare();
#endif
            center.Status();
            center.stats.Sample();
            ReadVolume();
            ready = true;
            DrawSide();
            center.media.Refresh();
            ticker.Start();
        }

        drift.Enabled = !resting && effectsOn && parent != IntPtr.Zero;
        bar.Place(parent, new Point(location.X - Aurora.Pad, location.Y - Aurora.Pad));
        side.Place(parent, Corner);
        visibility.Enabled = parent != IntPtr.Zero;
        if (parent == IntPtr.Zero)
        {
            SetRest(true);
            if (!trimmed && animationClock.ElapsedMilliseconds - asleepAt >= 4000)
                TrimCaches();
            return;
        }

        ProbeDesktop();
        edgeWatch.Enabled = !resting;
    }

    public Point Popup()
    {
        var a = Area;
        var pos = location;
        if (pos.Y + SearchPanel.PanelHeight > a.Bottom)
            pos.Y = Math.Max(a.Top, pos.Y + Theme.H - SearchPanel.PanelHeight);
        if (center.expanded && pos.X + Theme.W > Corner.X && pos.Y < Corner.Y + center.Height)
            pos.X = Math.Max(a.Left, Corner.X - Theme.W - 10);
        return pos;
    }

    string previous = "";
    string State()
    {
        var m = center.media;
        return String.Join("|", new object[] { DateTime.Now.Minute, center.session, center.hardware.load, center.hardware.Route, center.hardware.temp, center.power, center.mains, center.online, center.expanded, m.Playing, m.Source, m.Title, m.Artist, (int)m.Now, m.Length, center.stats.generation, Endpoint.Level, Endpoint.Muted, center.apps[0] == null ? 0 : (center.apps[0].icon == null ? 0 : 1) });
    }

    void RefreshSide()
    {
        if (State() != previous)
            DrawSide();
    }

    readonly FrameTimer drift = new FrameTimer();
    Bitmap controls;
    bool seeSide, seeBar;
    void DrawBar()
    {
        if (resting)
            return;
        if (FrameTimer.InFrame)
        {
            paintBar = true;
            return;
        }

        if (progress.Enabled)
        {
            bar.Opacity = 255;
            DrawProgress();
            return;
        }

        double amount = reveal.Amount;
        byte opacity = (byte)Math.Round(255 * amount);
        var surface = bar.Surface(Theme.W + 2 * Aurora.Pad, Theme.H + 2 * Aurora.Pad);
        if (opacity > 0)
            Glass.PaintSearch(surface, Alpha, center.fx.search, center.fx.click, center.phase, amount);
        bar.Opacity = opacity;
        if (opacity == 0) return;
        bar.Present();
    }

    bool VisibleAt(Pane pane, Point pt, int dx, int dy)
    {
        pt.Offset(dx, dy);
        return pane.Handle != IntPtr.Zero && WindowFromPoint(pt) == pane.Handle;
    }

    void Drift()
    {
        if (resting || !effectsOn || animate || parent == IntPtr.Zero)
            return;
        long now = animationClock.ElapsedMilliseconds;
        if (!seeBar && !seeSide)
            return;
        center.phase = now * .00037;
        if (seeBar && bar.Opacity > 0)
            DrawBar();
        if (seeSide && controls != null)
            paintSide = true;
    }

    readonly LightField field = new LightField();
    bool paintBar, paintSide, rebuild, tabsDirty, toolsDirty;
    int lastHover = -1, lastMotion;
    int MotionKey()
    {
        int value = 0;
        for (int i = 2; i < 36; i++)
        {
            float h = center.fx.hover[i], p = center.fx.pressure[i];
            if (h == 0 && p == 0)
                continue;
            if (i <= 4 || i >= 10 && i <= 17 || i >= 27 && i <= 30)
                value = unchecked(value * 31 + i * 10 + (int)(3 * h) - (int)(3 * p));
            if (i >= 33)
                value = unchecked(value * 31 + i * 10 + (int)(4 * h) - (int)(2 * p));
        }

        return value;
    }

    void Flush()
    {
        if (resting)
            return;
        if (paintBar)
        {
            paintBar = false;
            DrawBar();
        }

        if (animate)
            return;
        if (rebuild)
        {
            rebuild = false;
            DrawSide();
            return;
        }

        if (paintSide && controls != null)
            Compose();
    }

    void Compose()
    {
        paintSide = false;
        if (center.expanded)
        {
            if (tabsDirty)
                center.RepaintStrip(controls, true);
            if (toolsDirty)
                center.RepaintStrip(controls, false);
        }

        tabsDirty = toolsDirty = false;
        var image = side.Surface(controls.Width, controls.Height);
        field.Paint(image, Alpha, center.phase);
        using (var g = Glass.G(image))
        {
            int offset = morph.Enabled && center.expanded ? (int)Math.Round(15 * (center.game ? 1 - center.mix : -center.mix)) : 0;
            if (offset != 0)
            {
                int a = 198 * image.Height / Center.Full, b = 926 * image.Height / Center.Full;
                g.ExcludeClip(new Rectangle(0, a, image.Width, b - a));
                g.DrawImageUnscaled(controls, 0, 0);
                g.SetClip(new Rectangle(0, a, image.Width, b - a));
                g.DrawImageUnscaled(controls, offset, 0);
                g.ResetClip();
            }
            else
                g.DrawImageUnscaled(controls, 0, 0);
            if (center.expanded && !center.game)
            {
                if (offset != 0)
                    g.TranslateTransform(offset, 0);
                center.Curves(g);
                if (offset != 0)
                    g.ResetTransform();
            }

            if (center.expanded && image.Height != Center.Full)
                g.ScaleTransform(1, image.Height / (float)Center.Full);
            center.fx.Feedback(g, center.expanded);
        }

        side.Present();
    }

    void DrawSide()
    {
        if (animate || resting)
            return;
        if (FrameTimer.InFrame)
        {
            rebuild = true;
            return;
        }

        if (controls != null)
            controls.Dispose();
        controls = center.Draw(Alpha, true);
        lastMotion = MotionKey();
        lastHover = center.hover;
        tabsDirty = toolsDirty = false;
        Compose();
        previous = State();
    }

    void Flip()
    {
        if (animate)
            return;
        analyzer.Enable(false);
        animation.Stop();
        center.fx.hold = center.fx.target = -1;
        Array.Clear(center.fx.hover, 0, 40);
        Array.Clear(center.fx.pressure, 0, 40);
        Array.Clear(center.fx.lines, 0, 12);
        center.hover = -1;
        if (center.expanded)
            center.editing = false;
        opening = !center.expanded;
        center.expanded = true;
        full = center.Draw(Alpha);
        center.expanded = false;
        mini = center.Draw(Alpha);
        center.expanded = opening;
        Save();
        animate = true;
        watch.Restart();
        slide.Start();
        Step();
    }

    void Step()
    {
        double t = Math.Min(1, watch.ElapsedMilliseconds / 205d);
        double f = opening ? 1 - Math.Pow(1 - t, 3) : Math.Pow(1 - t, 3);
        if (t >= 1)
        {
            slide.Stop();
            watch.Stop();
            animate = false;
            mini.Dispose();
            full.Dispose();
            mini = full = null;
            DrawSide();
            if (center.expanded)
                center.media.Refresh();
            return;
        }

        int h = Center.Mini + (int)((center.Height - Center.Mini) * f);
        if (h == frame)
            return;
        frame = h;
        var b = Glass.Canvas(Center.Width, h);
        using (var g = Glass.G(b))
        using (var path = Theme.Round(new Rectangle(0, 0, b.Width - 1, h - 1), 55))
        {
            g.SetClip(path);
            g.DrawImageUnscaled(f < .04 ? mini : full, 0, 0);
        }

        side.Set(b);
    }

    public void Dispose()
    {
        FrameTimer.Present -= Flush;
        edgeWatch.Dispose();
        edgeFrames.Dispose();
        DisposeStudio();
        drift.Dispose();
        if (controls != null)
            controls.Dispose();
        paging.Dispose();
        ticker.Dispose();
        slide.Dispose();
        animation.Dispose();
        analyzer.Dispose();
        bar.Dispose();
        side.Dispose();
        center.media.Dispose();
        if (full != null)
            full.Dispose();
        if (mini != null)
            mini.Dispose();
    }
}
