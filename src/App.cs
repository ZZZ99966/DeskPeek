using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;

sealed class DeskPeek : Form
{
    const string Title = "DeskPeekLite.Controller.v2";
    const int PopMessage = 0x8110;
    readonly SearchPanel panel;
    readonly DesktopWidgets glass;
    readonly Timer clock = new Timer
    {
        Interval = 2500
    }, refresh = new Timer
    {
        Interval = 250
    };
    readonly List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
    readonly string startup = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "桌面速览.lnk");
    readonly string disabled = Path.Combine(Application.StartupPath, "DeskPeekStartup.off");
    readonly string[] dirs =
    {
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
    };
    readonly ContextMenuStrip menu = new ContextMenuStrip();
    readonly ToolStripMenuItem login = new ToolStripMenuItem("登录时启动");
    List<Entry> entries = new List<Entry>();
    bool keyM, keyI, keyO, iconsVisible, scanning, rescan;
    volatile bool quitting;
    List<Entry> tree = new List<Entry>();
    Point location;
    volatile int revision;
    public DeskPeek()
    {
        Text = Title;
        ShowInTaskbar = false;
        var h = Handle;
        panel = new SearchPanel(Toggle);
        glass = new DesktopWidgets(this, Open, MenuAtMouse, panel);
        glass.AttachMenu(menu);
        menu.Font = Theme.regular;
        menu.Items.Add("打开搜索    Ctrl + Alt + O", null, (s, e) => BeginInvoke((Action)Open));
        menu.Items.Add("切换图标    Ctrl + Alt + I", null, (s, e) => Toggle());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(login);
        login.Click += (s, e) =>
        {
            try
            {
                dynamic task = LoginTask();
                if (task != null)
                    task.Enabled = !(bool)task.Enabled;
                else if (File.Exists(startup))
                    File.Move(startup, disabled);
                else
                    File.Move(disabled, startup);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "无法更改登录设置");
            }
        };
        menu.Items.Add("退出桌面速览", null, (s, e) => BeginInvoke((Action)Application.ExitThread));
        clock.Tick += (s, e) => Place();
        refresh.Tick += (s, e) =>
        {
            refresh.Stop();
            Scan();
        };
    }

    // Only query Task Scheduler on demand, never on the login path.
    static dynamic LoginTask()
    {
        try
        {
            dynamic svc = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            svc.Connect();
            string sid = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
            dynamic task = svc.GetFolder(@"\").GetTask("DeskPeek - " + sid);
            dynamic actions = task.Definition.Actions;
            if (actions.Count == 1 && String.Equals((string)actions[1].Path, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) && (string)actions[1].Arguments == "--login")
                return task;
        }
        catch (Exception)
        {
        }

        return null;
    }

    readonly Stopwatch startupTime = Stopwatch.StartNew();
    void MenuAtMouse()
    {
        dynamic task = LoginTask();
        login.Checked = task != null ? (bool)task.Enabled : File.Exists(startup);
        login.Enabled = task != null || login.Checked || File.Exists(disabled);
        Native.SetForegroundWindow(Handle);
        menu.Show(Cursor.Position);
    }

    void Place()
    {
        IntPtr list;
        IntPtr parent = DesktopView.View(out list);
        // Explorer may still be creating the desktop or changing wallpaper hosts.
        int interval = startupTime.ElapsedMilliseconds < 45000 ? (parent == IntPtr.Zero ? 150 : 500) : 2500;
        if (clock.Interval != interval)
            clock.Interval = interval;
        iconsVisible = list != IntPtr.Zero && Native.IsWindowVisible(list);
        var area = Screen.PrimaryScreen.WorkingArea;
        location = new Point(area.Left + (area.Width - Theme.W) / 2, area.Top + Math.Max(0, Math.Min((int)(area.Height * .29), area.Height - panel.Height - 10)));
        try
        {
            glass.Place(iconsVisible ? IntPtr.Zero : parent);
            location = glass.Popup();
        }
        catch (System.ComponentModel.Win32Exception)
        {
        }

        if (!keyM)
            keyM = Native.RegisterHotKey(Handle, 3, 0x4003, 'M');
        if (!keyI)
            keyI = Native.RegisterHotKey(Handle, 1, 0x4003, 'I');
        if (!keyO)
            keyO = Native.RegisterHotKey(Handle, 2, 0x4003, 'O');
    }

    void Open()
    {
        panel.Pop(glass.Popup(), iconsVisible);
    }

    void Toggle()
    {
        if (panel.Visible)
            panel.Dismiss();
        if (!DesktopView.Toggle())
            MessageBox.Show("请右键桌面，在“查看”中切换“显示桌面图标”。", "桌面速览");
        Place();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 16)
        {
            Application.ExitThread();
            return;
        }

        if (panel != null && panel.Dragging && (m.Msg == 0x312 || m.Msg == PopMessage))
            return;
        if (m.Msg == 0x312)
        {
            if (m.WParam.ToInt32() == 3)
                glass.SwitchMode(!glass.center.game);
            if (m.WParam.ToInt32() == 1)
                Toggle();
            if (m.WParam.ToInt32() == 2)
            {
                if (panel.Visible && panel.ContainsFocus && !panel.IsCabinet)
                    panel.Dismiss();
                else
                    Open();
            }

            return;
        }

        if (m.Msg == PopMessage)
        {
            Open();
            return;
        }

        base.WndProc(ref m);
    }

    void QueueRefresh(object sender, EventArgs e)
    {
        refresh.Stop();
        refresh.Start();
    }

    void Scan()
    {
        if (scanning)
        {
            rescan = true;
            return;
        }

        scanning = true;
        var previous = tree;
        System.Threading.ThreadPool.QueueUserWorkItem(_ =>
        {
            var catalog = new Catalog();
            try
            {
                catalog.Scan(dirs, previous, () => quitting);
            }
            catch (Exception)
            {
                catalog.partialScan = true;
            }

            if (quitting)
                return;
            try
            {
                BeginInvoke((Action)(() =>
                {
                    scanning = false;
                    if (quitting)
                        return;
                    Publish(catalog);
                    if (rescan)
                    {
                        rescan = false;
                        Scan();
                    }
                }));
            }
            catch (InvalidOperationException)
            {
            }
        });
    }

    void Publish(Catalog catalog)
    {
        tree = catalog.items;
        var next = tree.FindAll(item => item.Top);
        next.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.name, b.name));
        foreach (var old in entries)
            if (!next.Contains(old) && old.icon != null)
                old.icon.Dispose();
        entries = next;
        panel.SetEntries(tree, catalog.partialScan);
        glass.Entries(entries);
        int version = ++revision;
        var loader = new System.Threading.Thread(() =>
        {
            foreach (Entry e in next)
            {
                if (quitting || revision != version)
                    return;
                if (e.icon != null)
                    continue;
                Bitmap img = null;
                try
                {
                    img = Native.ReadIcon(e.path);
                    if (img != null)
                        BeginInvoke((Action)(() =>
                        {
                            if (version == revision && !quitting)
                            {
                                e.icon = img;
                                panel.IconsReady();
                                if (Array.IndexOf(glass.center.apps, e) >= 0)
                                    glass.Entries(entries);
                            }
                            else
                                img.Dispose();
                        }));
                }
                catch (Exception)
                {
                    if (img != null)
                        img.Dispose();
                }
            }
        });
        loader.IsBackground = true;
        loader.Priority = System.Threading.ThreadPriority.BelowNormal;
        loader.SetApartmentState(System.Threading.ApartmentState.STA);
        loader.Start();
    }

    void Start(bool show)
    {
        foreach (var path in dirs)
        {
            try
            {
                var watcher = new FileSystemWatcher(path)
                {
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Attributes | NotifyFilters.LastWrite | NotifyFilters.Size,
                    IncludeSubdirectories = true,
                    SynchronizingObject = this
                };
                watcher.Created += QueueRefresh;
                watcher.Deleted += QueueRefresh;
                watcher.Renamed += QueueRefresh;
                watcher.Changed += QueueRefresh;
                watcher.Error += QueueRefresh;
                watcher.EnableRaisingEvents = true;
                watchers.Add(watcher);
            }
            catch (IOException)
            {
            }
            catch (ArgumentException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        Place();
        clock.Start();
        Scan();
        panel.preview = true;
        panel.Opacity = 0;
        panel.Pop(location, iconsVisible);
        panel.Dismiss();
        panel.Opacity = 1;
        panel.preview = false;
        if (show)
            Open();
    }

    void Stop()
    {
        quitting = true;
        clock.Dispose();
        refresh.Dispose();
        foreach (var w in watchers)
            w.Dispose();
        if (keyM)
            Native.UnregisterHotKey(Handle, 3);
        if (keyI)
            Native.UnregisterHotKey(Handle, 1);
        if (keyO)
            Native.UnregisterHotKey(Handle, 2);
        menu.Dispose();
        panel.Dispose();
        glass.Dispose();
        foreach (var e in entries)
            if (e.icon != null)
                e.icon.Dispose();
    }

    static int Test()
    {
        // Pure test tones in memory, no playback, no user files or media metadata.
        if (Spectrum.TestTone(0) != -1 || Spectrum.TestTone(80) != 1 || Spectrum.TestTone(440) != 4 || Spectrum.TestTone(1000) != 6 || Spectrum.TestTone(6000) != 10)
            return 2;
        var motion = new Motion();
        bool searchChanged;
        using (var sp = new Spectrum())
        {
            motion.over = true;
            motion.target = 11;
            motion.pressure[11] = 1;
            motion.Step(sp, false, true, 25, out searchChanged);
            if (!searchChanged || motion.hover[11] <= 0 || motion.hover[11] >= 1 || motion.pressure[11] >= 1)
                return 3;
            motion.over = false;
            motion.target = -1;
            motion.lines[0] = .85;
            for (int i = 0; i < 45; i++)
                motion.Step(sp, false, true, 25, out searchChanged);
            if (!motion.Settled || motion.search != 0 || motion.lines[0] != 0)
                return 4;
        }

        using (var c = new DeskPeek())
        {
            var p = c.panel;
            p.preview = true;
            p.Opacity = 0;
            p.SetEntries(new List<Entry> { new Entry { group = 1, name = "Sample Player", path = "player.lnk" }, new Entry { group = 2, name = "Sample", path = "sample" }, new Entry { group = 3, name = "Readme", path = "readme.txt" } });
            bool picked = false;
            p.Pick(new Point(300, 100), 0, app => picked = app.name == "Sample Player");
            p.Query("Player");
            if (p.Count == 1)
                p.CommitTest();
            else
                p.Dismiss();
            if (!picked)
                return 5;
            p.Pop(new Point(350, 230), false);
            Application.DoEvents();
            int sum = 0;
            for (int i = 1; i < 4; i++)
            {
                p.Category(i);
                sum += p.Count;
            }

            p.Dismiss();
            var center = c.glass.center;
            center.sample = true;
            center.expanded = true;
            var hits = new HashSet<int>();
            for (int y = 0; y < center.Height; y += 2)
                for (int x = 0; x < Center.Width; x += 2)
                    hits.Add(center.At(new Point(x, y)));
            if (hits.Count != (center.game ? 34 : 33) || sum != 3)
                return 6;
            using (var b = center.Draw(149))
                if (b.Height != center.Height || b.GetPixel(0, center.Height / 2).A != 0 || b.GetPixel(2, 2).A != 0)
                    return 7;
            using (var b = Glass.Search(149, 1, .25f))
                if (b.Width != Theme.W + 2 * Aurora.Pad || b.GetPixel(0, 0).A != 0)
                    return 8;
            using (var first = Glass.Canvas(336, 330))
            using (var second = Glass.Canvas(336, 330))
            using (var g1 = Glass.G(first))
            using (var g2 = Glass.G(second))
            {
                for (int j = 0; j < 12; j++)
                    center.fx.lines[j] = .55;
                center.fx.Waves(g1);
                center.fx.bend = 1.5;
                center.fx.Waves(g2);
                int differences = 0;
                for (int y = 265; y <= 315; y += 2)
                    for (int x = 32; x < 304; x += 3)
                        if (first.GetPixel(x, y) != second.GetPixel(x, y))
                            differences++;
                if (differences < 60)
                    return 9;
            }

            c.Stop();
        }

        return 0;
    }

    [STAThread]
    static int Main(string[] args)
    {
        Native.SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string mode = args.Length > 0 ? args[0] : "";
        if (mode == "--check")
            return Test();
        if (mode == "--toggle")
            return DesktopView.Toggle() ? 0 : 1;
        bool first;
        using (var mutex = new System.Threading.Mutex(true, @"Local\DeskPeekLite.Controller.v2", out first))
        {
            if (!first)
            {
                if (mode != "--login")
                {
                    IntPtr window = Native.FindWindow(null, Title);
                    int pid;
                    Native.GetWindowThreadProcessId(window, out pid);
                    if (window != IntPtr.Zero && pid > 0)
                    {
                        Native.AllowSetForegroundWindow(pid);
                        Native.PostMessage(window, PopMessage, IntPtr.Zero, IntPtr.Zero);
                    }
                }

                return 0;
            }

            using (var c = new DeskPeek())
            {
                c.Start(mode != "--login");
                try
                {
                    Application.Run();
                }
                finally
                {
                    c.Stop();
                }
            }
        }

        return 0;
    }
}
