using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;

class Entry
{
    public string path, name;
    public int group;
    public long stamp;
    public Bitmap icon;
    public override string ToString()
    {
        return name;
    }
}

sealed class Results : ListBox
{
    public Results()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
    }
}

sealed class SearchPanel : Form
{
    readonly TextBox input = new TextBox();
    public bool effects = true;
    readonly Timer highlight = new Timer
    {
        Interval = 16
    };
    readonly Stopwatch focusTime = new Stopwatch();
    float reveal;
    void Shine()
    {
        if (preview || !effects || !Visible)
            return;
        focusTime.Restart();
        reveal = 0;
        highlight.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            highlight.Dispose();
        base.Dispose(disposing);
    }

    readonly Results rows = new Results();
    readonly Label status = new Label();
    readonly Button[] filters = new Button[4];
    readonly string[] titles =
    {
        "全部",
        "快捷方式",
        "文件夹",
        "文件"
    };
    readonly Action toggle;
    readonly Button icons;
    List<Entry> all = new List<Entry>();
    int group;
    bool suspended, composing;
    public bool preview;
    Action<Entry> chosen;
    int slot;
    public void Pick(Point location, int n, Action<Entry> action)
    {
        if (Visible)
            Dismiss();
        chosen = action;
        slot = n;
        group = 0;
        Filter();
        Pop(location, false);
        Native.SendMessage(input.Handle, 0x1501, (IntPtr)1, "搜索并替换第 " + (n + 1) + " 个应用");
    }

    public bool Ready
    {
        get
        {
            return input.Focused;
        }
    }

    public int Count
    {
        get
        {
            return rows.Items.Count;
        }
    }

    public void Query(string s)
    {
        input.Text = s;
    }

    public void Category(int i)
    {
        filters[i].PerformClick();
    }

    public void SetEntries(List<Entry> list)
    {
        all = list;
        Filter();
    }

    public void IconsReady()
    {
        if (Visible)
            rows.Invalidate();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x10)
        {
            Dismiss();
            return;
        }

        base.WndProc(ref m);
    }

    protected override bool ShowWithoutActivation
    {
        get
        {
            return preview;
        }
    }

    Button Make(string caption, int x, int y, int width, EventHandler click)
    {
        var b = new Button
        {
            Text = caption,
            Bounds = new Rectangle(x, y, width, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.bg,
            ForeColor = Theme.muted,
            Font = Theme.small,
            TabStop = false,
            Cursor = Cursors.Hand
        };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = Theme.selected;
        b.Click += click;
        Controls.Add(b);
        return b;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        Theme.Glass(g);
        using (var pen = new Pen(Theme.edge))
        using (var r = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), 32))
        {
            g.DrawPath(pen, r);
            pen.Color = Color.FromArgb(51, 52, 56);
            g.DrawLine(pen, 18, 57, Width - 18, 57);
            g.DrawLine(pen, 18, Height - 43, Width - 18, Height - 43);
        }

        if (reveal > 0 && reveal < 1)
        {
            int x = 20 + (int)(reveal * (Width - 40));
            int l = Math.Max(18, x - 90), r = Math.Min(x + 90, Width - 18);
            using (var b = new LinearGradientBrush(new Point(l, 57), new Point(r, 57), Color.Transparent, Glass.mint))
            {
                b.InterpolationColors = new ColorBlend
                {
                    Positions = new float[]
                    {
                        0,
                        .5f,
                        1
                    },
                    Colors = new[]
                    {
                        Color.FromArgb(0, Glass.mint),
                        Color.FromArgb((int)(210 * Math.Sin(Math.PI * reveal)), Glass.mint),
                        Color.FromArgb(0, Glass.mint)
                    }
                };
                using (var pen = new Pen(b, 2))
                    g.DrawLine(pen, l, 57, r, 57);
            }
        }
    }

    public SearchPanel(Action toggle)
    {
        this.toggle = toggle;
        highlight.Tick += (s, e) =>
        {
            reveal = Math.Min(1, focusTime.ElapsedMilliseconds / 320f);
            if (reveal >= 1 || !Visible)
                highlight.Stop();
            Invalidate(new Rectangle(16, 54, Width - 32, 7));
        };
        Font = Theme.regular;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        Text = "桌面速览";
        BackColor = Theme.bg;
        ForeColor = Theme.white;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        ClientSize = new Size(Theme.W, 447);
        using (var p = Theme.Round(ClientRectangle, 32))
            Region = new Region(p);
        input.BorderStyle = BorderStyle.None;
        input.BackColor = Theme.bg;
        input.ForeColor = Theme.white;
        input.Font = Theme.large;
        input.SetBounds(57, 17, 410, 26);
        input.AccessibleName = "搜索桌面项目";
        Controls.Add(input);
        input.TextChanged += (s, e) =>
        {
            if (!suspended)
            {
                Filter();
                Shine();
            }
        };
        ime = new ImeWatcher(v => composing = v);
        input.HandleCreated += (s, e) =>
        {
            Native.SendMessage(input.Handle, 0x1501, (IntPtr)1, "搜索桌面上的应用和文件");
            ime.AssignHandle(input.Handle);
        };
        var close = Make("×", 476, 12, 38, (s, e) => Dismiss());
        close.Font = new Font("Segoe UI", 15);
        for (int i = 0; i < 4; i++)
        {
            int k = i;
            filters[i] = Make(titles[i], 14 + i * 78, 66, 74, (s, e) =>
            {
                group = k;
                Filter();
                Shine();
                input.Focus();
            });
        }

        icons = Make("显示桌面图标", 395, 66, 117, (s, e) =>
        {
            Dismiss();
            this.toggle();
        });
        rows.BorderStyle = BorderStyle.None;
        rows.BackColor = Theme.bg;
        rows.ForeColor = Theme.white;
        rows.Font = Theme.regular;
        rows.DrawMode = DrawMode.OwnerDrawFixed;
        rows.IntegralHeight = false;
        rows.ItemHeight = 42;
        rows.SetBounds(14, 103, 500, 294);
        rows.DrawItem += (s, e) =>
        {
            if (e.Index < 0 || e.Index >= rows.Items.Count)
                return;
            var item = (Entry)rows.Items[e.Index];
            var area = e.Bounds;
            using (var brush = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? Theme.selected : Theme.bg))
                e.Graphics.FillRectangle(brush, area);
            var img = item.icon;
            if (img != null)
            {
                e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                e.Graphics.DrawImage(img, area.X + 10, area.Y + 8, 26, 26);
            }

            var tf = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(e.Graphics, item.name, Theme.regular, new Rectangle(45, area.Y, area.Width - 130, 42), Theme.white, tf);
            TextRenderer.DrawText(e.Graphics, titles[item.group], Theme.small, new Rectangle(area.Right - 86, area.Y, 75, 42), Theme.muted, tf | TextFormatFlags.Right);
        };
        rows.MouseDoubleClick += (s, e) =>
        {
            if (e.Button == MouseButtons.Left && rows.IndexFromPoint(e.Location) >= 0)
                Launch();
        };
        Controls.Add(rows);
        status.SetBounds(19, 405, 498, 40);
        status.Font = Theme.small;
        status.ForeColor = Theme.muted;
        status.TextAlign = ContentAlignment.MiddleLeft;
        Controls.Add(status);
        Deactivate += (s, e) =>
        {
            if (!preview && Visible)
                BeginInvoke((Action)(() =>
                {
                    if (Visible && Native.GetForegroundWindow() != Handle && !ContainsFocus)
                        Dismiss();
                }));
        };
        FormClosing += (s, e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Dismiss();
            }
        };
    }

    readonly ImeWatcher ime;
    sealed class ImeWatcher : NativeWindow
    {
        Action<bool> f;
        public ImeWatcher(Action<bool> f)
        {
            this.f = f;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x10D)
                f(true);
            if (m.Msg == 0x10E)
                f(false);
            base.WndProc(ref m);
        }
    }

    void Filter()
    {
        rows.BeginUpdate();
        rows.Items.Clear();
        string q = input.Text.Trim();
        foreach (var e in all)
            if ((chosen == null || e.group == 1 || e.path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) && (group == 0 || group == e.group) && e.name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0)
                rows.Items.Add(e);
        if (rows.Items.Count > 0)
            rows.SelectedIndex = 0;
        rows.EndUpdate();
        for (int i = 0; i < 4; i++)
        {
            filters[i].BackColor = i == group ? Theme.selected : Theme.bg;
            filters[i].ForeColor = i == group ? Glass.mint : Theme.muted;
        }

        status.Text = chosen != null ? "位置 " + (slot + 1) + "    ·    回车或双击替换     Esc 取消" : (rows.Items.Count == 0 ? "没有匹配项" : rows.Items.Count + " 项") + "      ·      ↑ ↓ 选择       回车或双击打开       Esc 收起";
    }

    public void Dismiss()
    {
        Hide();
        if (chosen != null)
        {
            chosen = null;
            Native.SendMessage(input.Handle, 0x1501, (IntPtr)1, "搜索桌面上的应用和文件");
        }

        suspended = true;
        input.Clear();
        suspended = false;
        composing = false;
        group = 0;
        Filter();
    }

    public void Pop(Point pos, bool desktopVisible)
    {
        Location = pos;
        icons.Visible = chosen == null;
        for (int i = 0; i < 4; i++)
        {
            filters[i].Visible = chosen == null || i == 0;
        }

        filters[0].Text = chosen == null ? "全部" : "选择应用";
        icons.Text = desktopVisible ? "隐藏桌面图标" : "显示桌面图标";
        if (!Visible)
            Show();
        if (!preview)
        {
            Native.SetForegroundWindow(Handle);
            input.Focus();
            input.SelectAll();
            Shine();
        }

        Update();
    }

    public void CommitTest()
    {
        if (preview && chosen != null)
            Launch();
    }

    void Launch()
    {
        var e = rows.SelectedItem as Entry;
        if (e == null)
            return;
        if (chosen != null)
        {
            var callback = chosen;
            Dismiss();
            callback(e);
            return;
        }

        try
        {
            Dismiss();
            Process.Start(new ProcessStartInfo(e.path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(e.path) });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "无法打开");
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        if (composing)
            return base.ProcessCmdKey(ref msg, key);
        if (key == Keys.Escape)
        {
            Dismiss();
            return true;
        }

        if (key == Keys.Enter)
        {
            Launch();
            return true;
        }

        if (key == Keys.Up || key == Keys.Down)
        {
            if (rows.Items.Count > 0)
                rows.SelectedIndex = Math.Max(0, Math.Min(rows.Items.Count - 1, rows.SelectedIndex + (key == Keys.Up ? -1 : 1)));
            return true;
        }

        if (key == (Keys.Control | Keys.F))
        {
            input.Focus();
            input.SelectAll();
            return true;
        }

        return base.ProcessCmdKey(ref msg, key);
    }
}
