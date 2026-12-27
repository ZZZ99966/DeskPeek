using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;

sealed class PlanEditor : Form
{
    public readonly LaunchPlan plan;
    readonly ListBox list = new ListBox();
    readonly TextBox name = new TextBox(), process = new TextBox();
    readonly ComboBox wait = new DarkChoice(), icon = new DarkChoice(), pick = new DarkChoice();
    readonly CheckBox main = new CheckBox(), skip = new CheckBox(), restore = new CheckBox(), mini = new CheckBox();
    readonly NumericUpDown delay = new NumericUpDown();
    readonly Dictionary<string, LaunchItem> choices = new Dictionary<string, LaunchItem>(StringComparer.CurrentCultureIgnoreCase);
    readonly Label path = new Label();
    readonly bool game;
    bool loading;
    int dragging = -1;
    Point start;
    LaunchItem Item
    {
        get
        {
            return list.SelectedIndex < 0 || list.SelectedIndex >= plan.Steps.Count ? null : plan.Steps[list.SelectedIndex];
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        using (var pen = new Pen(Color.FromArgb(95, 75, 111)))
            g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        Glass.Line(g, Glass.W(25), 1, 22, 550, 544, 550);
        Glass.Line(g, Glass.mint, 2, 245, 1, 321, 1);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool ReleaseCapture();
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            ReleaseCapture();
            SendMessage(Handle, 161, (IntPtr)2, IntPtr.Zero);
        }
    }

    void Add(Control c, int x, int y, int w, int h, string title)
    {
        if (c.Font == Control.DefaultFont)
            c.Font = Glass.text;
        c.Bounds = new Rectangle(x, y, w, h);
        c.BackColor = c is Label || c is CheckBox ? Theme.bg : Color.FromArgb(42, 39, 51);
        c.ForeColor = Theme.white;
        c.Text = title;
        if (c is ComboBox)
        {
            var cb = (ComboBox)c;
            cb.FlatStyle = FlatStyle.Flat;
            cb.DropDownStyle = ComboBoxStyle.DropDownList;
        }

        if (c is TextBox)
            ((TextBox)c).BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(c);
    }

    void ButtonAt(string label, int x, int y, int w, Action handler, bool bright = false)
    {
        var b = new Button
        {
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand
        };
        Add(b, x, y, w, 33, label);
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = Color.FromArgb(78, 52, 94);
        if (bright)
            b.BackColor = Color.FromArgb(69, 47, 82);
        b.ForeColor = bright ? Glass.mint : Glass.quiet;
        b.Click += (s, e) => handler();
    }

    void RefreshList(int index)
    {
        loading = true;
        list.Items.Clear();
        foreach (var i in plan.Steps)
            list.Items.Add(i.Name);
        list.SelectedIndex = Math.Max(-1, Math.Min(index, plan.Steps.Count - 1));
        loading = false;
        LoadRow();
    }

    void LoadRow()
    {
        loading = true;
        var item = Item;
        foreach (Control c in new Control[]
        {
            delay,
            process,
            wait,
            main,
            mini
        }

        )
            c.Enabled = item != null;
        delay.Value = item == null ? 1 : Math.Max(0, Math.Min(120, item.Delay));
        wait.SelectedIndex = item == null ? 0 : Math.Max(0, Math.Min(item.Wait, 2));
        process.Text = item == null ? "" : item.ProcessName;
        main.Checked = item != null && item.Main;
        mini.Checked = item != null && item.Minimize;
        path.Text = item == null ? "选择启动项以设置等待和运行方式" : item.Target.StartsWith("app:") ? "Windows 应用    /    " + item.Name : item.Target;
        loading = false;
        list.Invalidate();
    }

    void Apply()
    {
        if (loading || Item == null)
            return;
        if (main.Checked)
            foreach (var it in plan.Steps)
                it.Main = false;
        Item.Main = main.Checked;
        Item.Minimize = mini.Checked;
        Item.ProcessName = process.Text.Trim();
        Item.Delay = (int)delay.Value;
        Item.Wait = wait.SelectedIndex;
        list.Invalidate();
    }

    void Insert(LaunchItem item)
    {
        if (item == null)
            return;
        int old = plan.Steps.FindIndex(i => Catalog.Same(i.Target, item.Target));
        if (old >= 0)
        {
            RefreshList(old);
            return;
        }

        if (game && String.Equals(item.ProcessName, "cs2", StringComparison.OrdinalIgnoreCase) && !plan.Steps.Exists(x => x.Main))
            item.Main = true;
        plan.Steps.Add(item);
        RefreshList(plan.Steps.Count - 1);
    }

    void AddFile(string file)
    {
        if (!File.Exists(file) || !System.Text.RegularExpressions.Regex.IsMatch(file, @"(?i)\.(exe|lnk|url)$"))
            return;
        Insert(LaunchItem.FileItem(file));
    }

    void MoveItem(int a, int b)
    {
        if (a < 0 || b < 0 || a == b || b >= plan.Steps.Count)
            return;
        var e = plan.Steps[a];
        plan.Steps.RemoveAt(a);
        plan.Steps.Insert(b, e);
        RefreshList(b);
    }

    void Populate(List<Entry> entries)
    {
        foreach (var e in entries)
            if (e.group == 1 || e.path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                choices[e.name] = new LaunchItem
                {
                    Name = e.name,
                    Target = e.path
                };
        foreach (var app in plan.Steps)
            choices[app.Name] = app;
        foreach (var p in Process.GetProcesses())
        {
            using (p)
                try
                {
                    if (p.MainWindowHandle == IntPtr.Zero || p.ProcessName == "DeskPeek")
                        continue;
                    var key = "运行中 · " + p.ProcessName;
                    choices[key] = new LaunchItem
                    {
                        Name = p.ProcessName,
                        ProcessName = p.ProcessName,
                        Target = p.MainModule.FileName
                    };
                }
                catch (Exception)
                {
                }
        }

        var known = Studio.Load(Path.Combine(Application.StartupPath, "studio.json"));
        foreach (var p in new[]
        {
            "Outlook",
            "ChatGPT",
            "Apple Music",
            "微信",
            "WPS Office"
        }

        )
        {
            var app = known.Plans[0].Steps.Find(a => a.Name == p);
            if (app != null)
                choices[p] = app;
        }

        if (!choices.ContainsKey("Apple Music"))
            choices.Add("Apple Music", new LaunchItem { Name = "Apple Music", Target = "app:" + Jump.Apple, ProcessName = "AppleMusic" });
        var names = new List<string>(choices.Keys);
        names.Sort();
        pick.Items.AddRange(names.ToArray());
        pick.DropDownStyle = ComboBoxStyle.DropDown;
        pick.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
        pick.AutoCompleteSource = AutoCompleteSource.ListItems;
    }

    public PlanEditor(LaunchPlan original, bool game, List<Entry> entries)
    {
        this.game = game;
        plan = original.Copy();
        Text = game ? "DeskPeek    /    游戏编排" : "DeskPeek    /    干活";
        Font = Glass.text;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Theme.bg;
        ForeColor = Theme.white;
        DoubleBuffered = true;
        FormBorderStyle = FormBorderStyle.None;
        KeyPreview = true;
        KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Escape)
                Close();
        };
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(566, 626);
        Add(new Label { Font = Glass.bold }, 22, 25, 109, 27, game ? "游戏方案" : "工作方案");
        Add(icon, 134, 20, 62, 32, "");
        icon.Items.AddRange(new[] { "✧", "◈", "✦", "◎", "▷", "✚", "◇" });
        icon.SelectedIndex = Math.Max(0, icon.Items.IndexOf(plan.Icon));
        Add(name, 206, 20, 338, 31, plan.Name);
        name.MaxLength = 24;
        name.ReadOnly = !game;
        Add(list, 22, 65, 522, 204, "");
        list.DrawMode = DrawMode.OwnerDrawFixed;
        list.ItemHeight = 40;
        list.IntegralHeight = false;
        list.BorderStyle = BorderStyle.None;
        list.DrawItem += (s, e) =>
        {
            if (e.Index < 0 || e.Index >= plan.Steps.Count)
                return;
            var row = plan.Steps[e.Index];
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int y = e.Bounds.Y;
            using (var brush = new SolidBrush(list.BackColor))
                g.FillRectangle(brush, e.Bounds);
            if ((e.State & DrawItemState.Selected) != 0)
                Glass.Rect(g, 2, y + 1, e.Bounds.Width - 5, 38, 10, Color.FromArgb(73, 50, 86));
            for (int i = 0; i < 6; i++)
                Glass.Dot(g, 14 + (i % 2) * 5, y + 14 + i / 2 * 5, 2, Glass.dim);
            Glass.Text(g, (e.Index + 1).ToString("00"), Glass.num, Glass.mint, 35, y, 34, 40);
            Glass.Text(g, row.Name, Glass.text, Glass.bright, 69, y, 230, 40);
            Glass.Text(g, (row.Main ? "主程序    " : "") + (row.Wait == 2 ? "手动确认" : row.Wait == 1 ? "等待进程" : row.Delay + " 秒"), Glass.small, Glass.quiet, 293, y, e.Bounds.Width - 313, 40, 2);
        };
        list.SelectedIndexChanged += (s, e) =>
        {
            if (!loading)
                LoadRow();
        };
        list.MouseDown += (s, e) =>
        {
            start = e.Location;
            dragging = list.IndexFromPoint(e.Location);
        };
        list.MouseUp += (s, e) =>
        {
            if (Math.Abs(e.Y - start.Y) > 9)
                MoveItem(dragging, list.IndexFromPoint(e.Location));
            dragging = -1;
        };
        AllowDrop = true;
        DragEnter += (s, e) =>
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
        };
        DragDrop += (s, e) =>
        {
            foreach (string f in (string[])e.Data.GetData(DataFormats.FileDrop))
                AddFile(f);
        };
        Add(pick, 22, 283, 253, 32, "");
        Populate(entries);
        pick.Text = "";
        ButtonAt("添加", 284, 280, 68, () =>
        {
            LaunchItem item;
            if (choices.TryGetValue(pick.Text, out item))
            {
                if (item.Target.StartsWith("app:") || !String.IsNullOrEmpty(item.ProcessName))
                    Insert(new LaunchItem { Name = item.Name, Target = item.Target, ProcessName = item.ProcessName });
                else
                    AddFile(item.Target);
            }
            else
                pick.DroppedDown = true;
        }, true);
        ButtonAt("浏览…", 362, 280, 85, () =>
        {
            using (var dlg = new OpenFileDialog
            {
                Filter = "应用及快捷方式|*.exe;*.lnk;*.url",
                Multiselect = true,
                DereferenceLinks = false
            }

            )
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    foreach (var f in dlg.FileNames)
                        AddFile(f);
        });
        ButtonAt("移除", 457, 280, 87, () =>
        {
            int i = list.SelectedIndex;
            if (i >= 0)
            {
                plan.Steps.RemoveAt(i);
                RefreshList(i);
            }
        });
        path.AutoEllipsis = true;
        Add(path, 22, 325, 522, 24, "");
        path.ForeColor = Glass.dim;
        path.Font = Glass.small;
        Add(new Label { TextAlign = ContentAlignment.MiddleLeft }, 22, 365, 86, 27, "间隔（秒）");
        Add(delay, 111, 361, 66, 27, "");
        delay.Maximum = 120;
        Add(wait, 195, 361, 155, 31, "");
        wait.Items.AddRange(new[] { "按间隔启动", "等待进程出现", "等我确认" });
        Add(mini, 374, 359, 160, 29, "尝试最小化");
        Add(new Label { TextAlign = ContentAlignment.MiddleLeft }, 22, 409, 92, 31, "识别进程");
        Add(process, 111, 405, 239, 28, "");
        Add(main, 374, 402, 160, 29, "设为游戏主程序");
        main.Visible = game;
        Add(skip, 22, 450, 230, 31, "跳过已运行的程序");
        skip.Checked = plan.Skip;
        Add(restore, 258, 450, 290, 31, "主程序退出后返回休闲模式");
        restore.Checked = plan.Return;
        restore.Visible = game;
        delay.ValueChanged += (s, e) => Apply();
        wait.SelectedIndexChanged += (s, e) => Apply();
        process.TextChanged += (s, e) => Apply();
        mini.CheckedChanged += (s, e) => Apply();
        main.CheckedChanged += (s, e) => Apply();
        Add(new Label { Font = Glass.small }, 22, 492, 524, 49, "输入应用名称，或拖入程序和快捷方式。上下拖动条目调整顺序。\n若通过启动器进入游戏，请填写实际游戏的进程名。");
        ButtonAt("取消", 317, 564, 90, () => Close());
        ButtonAt("保存方案", 420, 564, 124, () =>
        {
            if (string.IsNullOrWhiteSpace(name.Text) || plan.Steps.Exists(e => (e.Wait == 1 || e.Main && restore.Checked) && String.IsNullOrWhiteSpace(e.ProcessName)) || (restore.Checked && !plan.Steps.Exists(a => a.Main)))
            {
                MessageBox.Show(this, "请检查方案名称、主程序和识别进程。");
                return;
            }

            plan.Name = name.Text.Trim();
            plan.Icon = icon.Text;
            plan.Skip = skip.Checked;
            plan.Return = restore.Checked;
            DialogResult = DialogResult.OK;
        }, true);
        RefreshList(0);
    }
}
