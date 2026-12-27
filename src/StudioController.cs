using System;
using System.IO;
using System.Windows.Forms;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Diagnostics;

sealed partial class DesktopWidgets
{
    readonly string studioPath = Path.Combine(Application.StartupPath, "studio.json");
    readonly Runner runner = new Runner();
    readonly FrameTimer morph = new FrameTimer();
    readonly Timer progress = new Timer
    {
        Interval = 100
    };
    Studio studio;
    LyricView lyrics;
    bool resting;
    float origin;
    long started, ended;
    int playing;
    long playingSince;
    void InitializeStudio()
    {
        lyrics = new LyricView(host, center.media);
        studio = Studio.Load(studioPath);
        studio.Leisure = (string[])center.names.Clone();
        center.plans = studio.Plans;
        center.game = studio.Gaming;
        center.mix = center.game ? 1 : 0;
        if (center.game)
            Array.Copy(studio.Games, center.names, 8);
        morph.Tick += (s, e) =>
        {
            double t = effectsOn ? Math.Min(1, (animationClock.ElapsedMilliseconds - started) / 340d) : 1;
            float goal = center.game ? 1 : 0;
            center.mix = goal + (origin - goal) * (float)Math.Pow(1 - t, 4);
            if (t >= 1)
                morph.Stop();
            tabsDirty = paintSide = true;
        };
        progress.Tick += (s, e) =>
        {
            long now = animationClock.ElapsedMilliseconds;
            string before = runner.status;
            runner.Tick(now);
            if (!runner.Running)
            {
                if (ended == 0)
                {
                    ended = now;
                    DrawBar();
                }

                if (now - ended > 2400)
                {
                    progress.Stop();
                    DrawBar();
                }
            }
            else if (before != runner.status)
                DrawBar();
        };
    }

    void DisposeStudio()
    {
        morph.Dispose();
        progress.Dispose();
        lyrics.Dispose();
    }

    void SaveStudio()
    {
        studio.Gaming = center.game;
        Array.Copy(center.names, center.game ? studio.Games : studio.Leisure, 8);
        try
        {
            studio.Save(studioPath);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "无法保存启动方案");
        }
    }

    public void SwitchMode(bool game)
    {
        if (center.game == game)
            return;
        if (picker.Visible)
            picker.Dismiss();
        Array.Copy(center.names, center.game ? studio.Games : studio.Leisure, 8);
        center.editing = false;
        center.game = game;
        Array.Copy(game ? studio.Games : studio.Leisure, center.names, 8);
        center.Match(items);
        center.session = "";
        playing = 0;
        SaveStudio();
        Save();
        origin = center.mix;
        started = animationClock.ElapsedMilliseconds;
        morph.Start();
        SetRest(false);
        if (game)
        {
            analyzer.Enable(false);
            center.hardware.Sample();
        }

        Kick();
        DrawSide();
    }

    void StudioMenu(ContextMenuStrip strip)
    {
        strip.Items.Add("切换休闲 / 游戏    Ctrl + Alt + M", null, (s, e) => SwitchMode(!center.game));
        var edit = new ToolStripMenuItem("编辑启动方案");
        for (int i = 0; i < 3; i++)
        {
            int n = i;
            edit.DropDownItems.Add("", null, (s, e) => host.BeginInvoke((Action)(() => EditPlan(n))));
        }

        edit.DropDownOpening += (s, e) =>
        {
            for (int i = 0; i < 3; i++)
                edit.DropDownItems[i].Text = studio.Plans[i].Name;
        };
        strip.Items.Add(edit);
        var cancel = strip.Items.Add("取消后续启动", null, (s, e) => runner.Cancel());
        strip.Opening += (s, e) => cancel.Visible = runner.Running;
    }

    bool editingPlan;
    void EditPlan(int n)
    {
        if (editingPlan)
            return;
        editingPlan = true;
        try
        {
            using (var dialog = new PlanEditor(studio.Plans[n], n > 0, items))
            {
                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    studio.Plans[n] = dialog.plan;
                    SaveStudio();
                    DrawSide();
                }
            }
        }
        finally
        {
            editingPlan = false;
        }
    }

    void RunPlan(int n)
    {
        if (runner.Running || editingPlan || morph.Enabled)
            return;
        var p = studio.Plans[n];
        if (p.Steps.Count == 0)
        {
            EditPlan(n);
            return;
        }

        ended = 0;
        runner.Begin(p.Copy());
        progress.Start();
        DrawBar();
    }

    void DrawProgress()
    {
        var image = bar.Surface(Theme.W + 2 * Aurora.Pad, Theme.H + 2 * Aurora.Pad);
        using (var g = Glass.G(image))
        {
            g.Clear(Color.Transparent);
            g.TranslateTransform(Aurora.Pad, Aurora.Pad);
            Aurora.SearchRim(g, Alpha, center.phase, .8f, 0);
            Glass.Text(g, runner.status, Glass.bold, Glass.bright, 27, 1, 336, 53);
            if (runner.Running)
            {
                Glass.Text(g, runner.index + " / " + runner.plan.Steps.Count + "    点击取消", Glass.small, Glass.mint, 365, 1, 132, 53, 2);
                Glass.Rect(g, 29, 53, Math.Max(2, 470 * runner.index / runner.plan.Steps.Count), 2, 1, Glass.mint);
            }
        }

        bar.Present();
    }

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    static extern int GetWindowThreadProcessId(IntPtr window, out int id);
    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr window, out Rectangle r);
    static bool FullGame(LaunchItem item)
    {
        try
        {
            var w = GetForegroundWindow();
            Rectangle rect;
            if (!GetWindowRect(w, out rect))
                return false;
            var b = Screen.FromHandle(w).Bounds;
            // Native RECT stores right and bottom in the last two slots.
            if (rect.Left > b.Left || rect.Top > b.Top || rect.Width < b.Right || rect.Height < b.Bottom)
                return false;
            int pid;
            GetWindowThreadProcessId(w, out pid);
            using (var proc = Process.GetProcessById(pid))
                foreach (string name in item.ProcessName.Split('|'))
                {
                    string n = name.Trim();
                    if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        n = n.Substring(0, n.Length - 4);
                    if (String.Equals(proc.ProcessName, n, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
        }
        catch (Exception)
        {
        }

        return false;
    }

    void SetRest(bool value)
    {
        if (resting == value)
            return;
        resting = value;
        ticker.Interval = value ? 3000 : 1000;
        lyrics.Place(value ? IntPtr.Zero : parent, effectsOn);
        drift.Enabled = !value && effectsOn && parent != IntPtr.Zero;
        if (value)
        {
            analyzer.Enable(false);
            animation.Stop();
        }
        else
        {
            Kick();
            DrawSide();
        }
    }

    void StudioTick()
    {
        if (!center.game)
            return;
        int found = 0;
        bool full = false;
        for (int i = 1; i <= 2; i++)
        {
            var main = studio.Plans[i].Steps.Find(x => x.Main);
            if (main != null && main.Alive())
            {
                found = i;
                full = FullGame(main);
                if (full)
                    break;
            }
        }

        if (playing != 0 && found == 0 && studio.Plans[playing].Return)
        {
            SwitchMode(false);
            return;
        }

        if (playing != found)
            playingSince = animationClock.ElapsedMilliseconds;
        playing = found;
        center.session = found == 0 ? "" : "本局  " + TimeSpan.FromMilliseconds(animationClock.ElapsedMilliseconds - playingSince).ToString(@"hh\:mm\:ss");
        SetRest(full);
        if (!resting && center.expanded && tick % 2 == 0)
            center.hardware.Sample();
    }
}
