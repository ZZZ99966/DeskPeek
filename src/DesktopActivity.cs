using System;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.Runtime.InteropServices;

// Visibility is independent of the selected layout. No global hooks, process
// control or automatic launching are needed when a game takes the screen.
sealed partial class DesktopWidgets
{
    [DllImport("user32.dll")]
    static extern IntPtr GetAncestor(IntPtr window, int flag);
    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr window, out Bounds rect);
    [DllImport("user32.dll")]
    static extern int GetWindowThreadProcessId(IntPtr window, out int id);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr w, System.Text.StringBuilder name, int size);
    [StructLayout(LayoutKind.Sequential)]
    struct Bounds
    {
        public int left, top, right, bottom;
    }

    readonly Timer visibility = new Timer
    {
        Interval = 240
    };
    long asleepAt, nextScan, nextHardware;
    bool trimmed, scanningGames, ending;
    int epoch;
    IntPtr lastFull;
    internal static bool Covers(Rectangle primary, Rectangle window)
    {
        return window.Left <= primary.Left && window.Top <= primary.Top && window.Right >= primary.Right && window.Bottom >= primary.Bottom;
    }

    static bool Shell(IntPtr w, IntPtr desktop)
    {
        if (w == IntPtr.Zero || w == desktop)
            return true;
        var name = new System.Text.StringBuilder(64);
        GetClassName(w, name, name.Capacity);
        string text = name.ToString();
        return text == "Progman" || text == "WorkerW" || text == "SHELLDLL_DefView";
    }

    static bool DesktopAt(IntPtr desktop, Point pt)
    {
        IntPtr hit = WindowFromPoint(pt);
        return hit != IntPtr.Zero && Shell(GetAncestor(hit, 2), desktop);
    }

    static IntPtr Fullscreen(IntPtr desktop)
    {
        IntPtr w = Native.GetForegroundWindow();
        Bounds r;
        if (w == IntPtr.Zero || w == desktop || !GetWindowRect(w, out r))
            return IntPtr.Zero;
        if (!Covers(Screen.PrimaryScreen.Bounds, Rectangle.FromLTRB(r.left, r.top, r.right, r.bottom)) || Shell(w, desktop))
            return IntPtr.Zero;
        return w;
    }

    void ProbeDesktop()
    {
        if (ending || animate || parent == IntPtr.Zero)
            return;
        IntPtr root = GetAncestor(parent, 2);
        var full = Fullscreen(root);
        var corner = Corner;
        int h = center.Height;
        seeBar = VisibleAt(bar, location, Theme.W / 2, Theme.H / 2) || VisibleAt(bar, location, 38, 28) || VisibleAt(bar, location, Theme.W - 38, 28);
        if (!seeBar && full == IntPtr.Zero && (AtEdge() || progress.Enabled && DesktopAt(root, new Point(location.X + Theme.W / 2, location.Y + 28))))
            seeBar = true;
        seeSide = VisibleAt(side, corner, 134, 40) || VisibleAt(side, corner, 254, 40);
        if (center.expanded && !seeSide)
        {
            for (int row = 110; row < Center.Full; row += 110)
            {
                if (VisibleAt(side, corner, 65, h * row / Center.Full) || VisibleAt(side, corner, 255, h * row / Center.Full))
                {
                    seeSide = true;
                    break;
                }
            }
        }

        var area = Area;
        bool left = false;
        if (!seeBar && !seeSide && full == IntPtr.Zero)
        {
            for (int y = 25; y <= 75; y += 25)
            {
                if (DesktopAt(root, new Point(area.Left + 150, area.Top + area.Height * y / 100)))
                {
                    left = true;
                    break;
                }
            }
        }

        ApplyVisibility(full, seeBar, seeSide, left);
    }

    void ApplyVisibility(IntPtr full, bool search, bool rail, bool left)
    {
        seeBar = search;
        seeSide = rail;
        // Ignore a transparent fullscreen overlay when the desktop still wins
        // hit testing. A game on another monitor does not hide this desktop.
        bool hidden = !search && !rail && (full != IntPtr.Zero || !left);
        if (full != lastFull)
        {
            lastFull = full;
            if (center.game && full != IntPtr.Zero)
                ObserveForeground(full);
        }

        SetRest(hidden);
        if (!center.game || !center.expanded || !rail || hidden)
        {
            center.hardware.Pause();
            nextHardware = 0;
        }

        if (hidden)
        {
            if (!trimmed && animationClock.ElapsedMilliseconds - asleepAt >= 4000)
                TrimCaches();
            return;
        }

        drift.Enabled = effectsOn && parent != IntPtr.Zero && (search || rail);
        if (rail && center.expanded && center.game && nextHardware == 0)
            SampleHardware();
    }

    void TrimCaches()
    {
        trimmed = true;
        if (controls != null)
        {
            controls.Dispose();
            controls = null;
        }

        field.Trim();
        lyrics.Trim();
    }

    void SetRest(bool value)
    {
        if (resting == value)
            return;
        resting = value;
        epoch++;
        center.media.Suspended = value;
        if (value)
        {
            asleepAt = animationClock.ElapsedMilliseconds;
            trimmed = false;
            SleepSearch();
            ticker.Stop();
            drift.Stop();
            animation.Stop();
            analyzer.Enable(false);
            center.hardware.Pause();
            nextHardware = 0;
            lyrics.Place(IntPtr.Zero, effectsOn);
            paintBar = paintSide = rebuild = false;
            canSee = false;
            lastProbe = -1000;
            return;
        }

        if (parent == IntPtr.Zero)
            return;
        edgeWatch.Start();
        ticker.Start();
        center.media.Refresh();
        lyrics.Place(parent, effectsOn);
        drift.Enabled = effectsOn && (seeBar || seeSide);
        nextScan = 0;
        center.Status();
        center.stats.Sample();
        ReadVolume();
        DrawBar();
        DrawSide();
        Kick();
    }

    void SampleHardware()
    {
        nextHardware = animationClock.ElapsedMilliseconds + 1900;
        center.hardware.Sample();
    }

    void ObserveForeground(IntPtr w)
    {
        int pid;
        GetWindowThreadProcessId(w, out pid);
        try
        {
            using (var p = Process.GetProcessById(pid))
            {
                string name = p.ProcessName;
                for (int i = 1; i <= 2; i++)
                {
                    var item = studio.Plans[i].Steps.Find(x => x.Main);
                    if (item != null && item.MatchesProcess(name))
                    {
                        RecordGame(i);
                        break;
                    }
                }
            }
        }
        catch (Exception)
        {
        }
    }

    void RecordGame(int found)
    {
        if (playing != 0 && found == 0 && studio.Plans[playing].Return)
        {
            SwitchMode(false);
            return;
        }

        if (playing != found)
            playingSince = animationClock.ElapsedMilliseconds;
        playing = found;
    }

    void StudioTick()
    {
        if (!center.game || resting)
            return;
        long now = animationClock.ElapsedMilliseconds;
        if (!scanningGames && now >= nextScan)
        {
            nextScan = now + 3000;
            scanningGames = true;
            int token = epoch;
            var first = studio.Plans[1].Steps.Find(x => x.Main);
            var second = studio.Plans[2].Steps.Find(x => x.Main);
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                int found = first != null && first.Alive() ? 1 : second != null && second.Alive() ? 2 : 0;
                try
                {
                    host.BeginInvoke((Action)(() =>
                    {
                        scanningGames = false;
                        if (token == epoch && !ending && center.game && !resting)
                            RecordGame(found);
                    }));
                }
                catch (InvalidOperationException)
                {
                }
            });
        }

        center.session = playing == 0 ? "" : "本局  " + TimeSpan.FromMilliseconds(now - playingSince).ToString(@"hh\:mm\:ss");
        if (seeSide && center.expanded && now >= nextHardware)
            SampleHardware();
    }
}
