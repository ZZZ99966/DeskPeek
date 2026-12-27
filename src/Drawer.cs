using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

sealed partial class SearchPanel
{
    static readonly string[] tabs =
    {
        "全部",
        "应用",
        "文件夹",
        "文件",
        "文档",
        "压缩包",
        "最近",
        "收藏"
    };
    static readonly string[] order =
    {
        "修改时间",
        "名称",
        "大小"
    };
    static readonly int[] widths =
    {
        54,
        54,
        70,
        54,
        54,
        70,
        54,
        54
    };
    static readonly int[] sortX =
    {
        276,
        369,
        439,
        510
    };
    static readonly Color violet = Color.FromArgb(224, 159, 255), soft = Color.FromArgb(49, 38, 58);
    readonly ToolTip tip = new ToolTip
    {
        InitialDelay = 550,
        ReshowDelay = 250,
        AutoPopDelay = 6000,
        ShowAlways = false
    };
    Point target;
    long started, flash, hovered;
    float glow;
    int hover;
    bool opening;
    void Shine()
    {
        flash = clock.ElapsedMilliseconds;
        if (effects && !preview)
            frames.Start();
        Invalidate();
    }

    void Frame()
    {
        long now = clock.ElapsedMilliseconds;
        if (Dragging)
        {
            DragFrame(now);
            return;
        }

        bool activePress = PressFrame(now);
        if (opening)
        {
            double r = Math.Pow(1 - Math.Min(1, (now - started) / 210d), 4);
            Location = new Point(target.X + (IsCabinet ? (int)(22 * r) : 0), target.Y - (IsCabinet ? 0 : (int)(7 * r)));
            Opacity = 1 - .28 * r;
            opening = r > 0;
        }

        glow = (float)(1 - Math.Pow(1 - Math.Min(1, (now - hovered) / 140d), 3));
        if (!activePress && !opening && now - flash >= 330 && glow >= 1)
            frames.Stop();
        Invalidate();
    }

    static Rectangle Tab(int i)
    {
        int x = 18;
        for (int j = 0; j < i; j++)
            x += widths[j] + 4;
        return new Rectangle(x, 69, widths[i], 32);
    }

    static Rectangle Sort(int i)
    {
        return new Rectangle(sortX[i], 69, sortX[i + 1] - sortX[i] - 4, 32);
    }

    int Hit(Point p)
    {
        if (p.Y < 57 && p.X >= 470)
            return 1;
        if (IsCabinet && p.Y >= Height - 47 && p.X >= 385)
            return 4;
        if (p.Y >= Height - 47 && p.X >= 385 && chosen == null && !IsCabinet)
            return 2;
        if (IsCabinet && folder.Length > 0 && p.Y >= 61 && p.Y < 106 && p.X < 270)
            return 3;
        if (chosen == null)
            for (int i = 0; i < (IsCabinet ? 3 : 8); i++)
                if ((IsCabinet ? Sort(i) : Tab(i)).Contains(p))
                    return 10 + i;
        if (p.Y >= RowTop && p.Y < RowTop + PageSize * RowHeight && p.X > 12 && p.X < 514)
        {
            int i = (p.Y - RowTop) / RowHeight;
            if (i + first < Count)
                return (chosen == null && p.X >= 465 ? 40 : 30) + i;
        }

        return 0;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Dragging)
            return;
        if (pressed != null)
        {
            if ((e.Button & MouseButtons.Left) == 0 || !Capture)
                Disarm();
            else if (!threshold.Contains(PointToScreen(e.Location)))
                StartDrag();
            return;
        }

        int id = Hit(e.Location);
        if (hover == id)
            return;
        hover = id;
        if (id >= 30 && id < 40)
            tip.SetToolTip(this, results[first + id % 10].path);
        else
            tip.RemoveAll();
        Cursor = id > 0 ? Cursors.Hand : Cursors.Default;
        hovered = clock.ElapsedMilliseconds;
        if (effects && !preview)
        {
            glow = 0;
            frames.Start();
        }
        else
            glow = 1;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hover = 0;
        tip.RemoveAll();
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (Dragging || pressed != null)
            return;
        int next = Math.Max(0, Math.Min(Count - PageSize, first - Math.Sign(e.Delta) * 3));
        first = next;
        tip.RemoveAll();
        hover = 0;
        SelectRow(Math.Max(first, Math.Min(selected, first + PageSize - 1)));
        base.OnMouseWheel(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (Dragging)
            return;
        if (pressed != null)
        {
            if ((ModifierKeys & (Keys.Control | Keys.Shift)) == 0 && Current == pressed)
                Mark(selected, Keys.None, false);
            Disarm();
            return;
        }

        int hit = Hit(e.Location);
        if ((e.Button == MouseButtons.Right && hit >= 30 || e.Button == MouseButtons.Left && hit >= 40) && selected == first + hit % 10)
            More(e.Location);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (Dragging)
            return;
        Disarm();
        int id = Hit(e.Location);
        if (id >= 30)
        {
            Mark(first + id % 10, ModifierKeys, true);
            if (Current != null && chosen == null && !marks.Contains(Current.path))
                return;
            if (e.Button == MouseButtons.Left && id < 40 && e.Clicks == 2)
                Launch();
            else if (e.Button == MouseButtons.Left && id < 40 && e.Clicks == 1)
                Arm(Current, e.Location);
            return;
        }

        if (e.Button != MouseButtons.Left)
            return;
        if (id == 1)
        {
            Dismiss();
            return;
        }

        if (id == 2)
        {
            if (group == 6)
            {
                memory.recent.Clear();
                memory.Save();
                Filter();
                Shine();
            }
            else
            {
                Dismiss();
                toggle();
            }

            return;
        }

        if (id == 4)
        {
            ToggleDownloads();
            return;
        }

        if (id == 3)
        {
            Back();
            return;
        }

        if (id >= 10)
        {
            if (IsCabinet)
            {
                descending = sort == id - 10 ? !descending : id != 11;
                sort = id - 10;
                Filter();
                Shine();
            }
            else
                Category(id - 10);
        }

        if (!preview)
            input.Focus();
    }

    void Chip(Graphics g, Rectangle box, int id, string caption, bool active)
    {
        if (active || hover == id)
            Glass.Rect(g, box.X, box.Y, box.Width, box.Height, 12, active ? soft : Glass.W((int)(15 * glow)), active ? 17 : 0);
        Glass.Text(g, caption, Glass.small, active ? violet : hover == id ? Glass.bright : Glass.quiet, box.X, box.Y, box.Width, box.Height, 1);
    }

    void Header(Graphics g)
    {
        Theme.Glass(g);
        Chip(g, new Rectangle(476, 11, 36, 36), 1, "", false);
        Glass.Text(g, "\uE8BB", Glass.glyph, hover == 1 ? violet : Glass.quiet, 476, 11, 36, 36, 1);
        Glass.Line(g, Glass.W(23), 1, 20, 57, 508, 57);
        double f = Math.Min(1, (clock.ElapsedMilliseconds - flash) / 330d);
        int x = 22 + (int)(484 * f);
        if (f < 1 && effects && !preview)
        {
            var st = g.Save();
            g.SetClip(new Rectangle(20, 54, 488, 6));
            var tone = Color.FromArgb((int)(190 * Math.Sin(f * Math.PI)), Glass.mint);
            var edge = Color.FromArgb(0, Glass.mint);
            using (var beam = new LinearGradientBrush(new Point(x - 75, 57), new Point(x + 75, 57), edge, tone))
            {
                beam.InterpolationColors = new ColorBlend
                {
                    Positions = new[]
                    {
                        0f,
                        .5f,
                        1f
                    },
                    Colors = new[]
                    {
                        edge,
                        tone,
                        edge
                    }
                };
                using (var pen = new Pen(beam, 1.5f))
                    g.DrawLine(pen, x - 75, 57, x + 75, 57);
            }

            g.Restore(st);
        }

        if (IsCabinet)
        {
            bool deep = !downloads && folder.Length > 0;
            if (deep)
                Glass.Text(g, "\uE72B", Glass.glyph, Glass.mint, 21, 68, 24, 34, 1);
            else
                Glass.FileSymbol(g, cabinet, 24, 75, Glass.mint, .85f);
            Glass.Text(g, downloads ? "最近下载" : deep ? Path.GetFileName(folder) : "文件柜   /   " + Catalog.Labels[cabinet], Glass.bold, hover == 3 ? violet : Glass.bright, 53, 68, 214, 34);
            for (int i = 0; i < 3; i++)
                Chip(g, Sort(i), 10 + i, order[i] + (sort == i ? (descending ? " ↓" : " ↑") : ""), i == sort);
        }
        else if (chosen != null)
            Glass.Text(g, "常用应用   /   位置 " + (slot + 1), Glass.bold, violet, 22, 68, 410, 34);
        else
            for (int i = 0; i < tabs.Length; i++)
                Chip(g, Tab(i), 10 + i, tabs[i], group == i);
    }

    void Row(Graphics g, int n)
    {
        var item = results[first + n];
        int y = RowTop + n * RowHeight;
        bool active = marks.Count > 0 ? marks.Contains(item.path) : first + n == selected, over = hover == 30 + n || hover == 40 + n, pin = memory.favorites.Contains(item.path);
        GraphicsState prior = null;
        if (active && first + n == selected && pressure > 0)
        {
            prior = g.Save();
            g.TranslateTransform(264, y + 26);
            g.ScaleTransform(1 - .012f * pressure, 1 - .024f * pressure);
            g.TranslateTransform(-264, -y - 26);
        }

        if (active || over)
            Glass.Rect(g, 14, y + 1, 495, 51, 14, active ? Color.FromArgb(46, 39, 54) : Glass.W((int)(15 * glow)), active ? 17 : 0);
        if (prior != null)
            DrawPress(g, y);
        if (active)
            Glass.Rect(g, 15, y + 18, 3, 17, 2, Glass.mint);
        int shift = over ? (int)(2 * glow) : 0;
        if (opening)
            shift += (int)(9 * Math.Pow(1 - Math.Min(1, Math.Max(0, clock.ElapsedMilliseconds - started - 9 * n) / 150d), 3));
        if (item.icon != null)
            g.DrawImage(item.icon, 30 + shift, y + 12, 29, 29);
        else
        {
            Glass.Rect(g, 29 + shift, y + 10, 33, 33, 9, Glass.W(15));
            Glass.FileSymbol(g, item.Cabinet, 36 + shift, y + 17, item.group == 2 ? violet : Glass.quiet, .85f);
        }

        if (pin)
            Glass.Text(g, "\uE735", Glass.glyph, violet, 71, y + 4, 21, 24);
        int left = (pin ? 95 : 71) + shift;
        Glass.Text(g, item.name, Glass.text, Glass.bright, left, y + 4, 365 - left, 24);
        string type = item.group == 1 ? "快捷方式" : Catalog.Labels[item.Cabinet];
        string place = downloads ? "下载" : item.Top ? "桌面" : item.relative;
        string sub = type + "    ·    " + place;
        Glass.Text(g, sub, Glass.small, Glass.dim, 71 + shift, y + 26, 288, 21);
        string date = item.stamp == 0 ? "" : new DateTime(item.stamp, DateTimeKind.Utc).ToLocalTime().ToString("yyyy.MM.dd");
        Glass.Text(g, date, Glass.num, Glass.quiet, 366, y + 5, 91, 22, 2);
        Glass.Text(g, item.group == 2 && IsCabinet ? (item.link ? "外部打开" : "进入文件夹") : item.SizeText, Glass.small, Glass.dim, 362, y + 26, 95, 21, 2);
        if (chosen == null)
        {
            if (hover == 40 + n)
                Glass.Rect(g, 467, y + 11, 32, 32, 10, Glass.W(19));
            Glass.Text(g, "\uE712", Glass.glyph, hover == 40 + n ? Glass.mint : Glass.quiet, 466, y + 10, 34, 33, 1);
        }

        if (prior != null)
            g.Restore(prior);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using (var pen = new Pen(Color.FromArgb(80, 73, 89)))
        using (var border = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), 40))
            g.DrawPath(pen, border);
        Header(g);
        for (int i = 0; i < PageSize && first + i < Count; i++)
            Row(g, i);
        if (Count > PageSize)
        {
            int h = Math.Max(23, RowHeight * PageSize * PageSize / Count);
            Glass.Rect(g, 516, RowTop + first * (RowHeight * PageSize - h) / (Count - PageSize), 3, h, 2, Glass.W(76));
        }

        if (Count == 0)
        {
            Glass.Rect(g, 238, 244, 52, 52, 18, soft);
            Glass.Text(g, group == 7 ? "\uE734" : "\uE8B7", Glass.glyph, violet, 238, 244, 52, 52, 1);
            string empty = input.TextLength > 0 ? "没有找到匹配项" : group == 7 ? "点文件右边的 ··· 即可收藏" : group == 6 ? "在这里打开的项目会显示在最近列表中" : "这里暂时是空的";
            Glass.Text(g, empty, Glass.text, Glass.quiet, 24, 307, 480, 35, 1);
        }

        Glass.Line(g, Glass.W(23), 1, 20, 496, 508, 496);
        string help = chosen != null ? "回车替换    ·    Esc 取消" : IsCabinet ? (folder.Length > 0 ? "退格返回    ·    拖出复制    ·    右键更多" : "双击打开    ·    拖出复制    ·    右键更多") : "回车打开    ·    拖出复制    ·    Esc 收起";
        if (Count == 0 && input.TextLength > 0)
            help = "试试缩短关键词或切换分类";
        if (pressed != null || Dragging)
            help = "拖至目标窗口复制    ·    Esc 取消";
        if (partialScan)
            help = "部分目录未能索引";
        if (IsCabinet)
            Chip(g, new Rectangle(389, 503, 118, 29), 4, downloads ? "返回文件柜" : "最近下载", downloads);
        if (marks.Count > 1)
            help = "拖出复制    ·    Ctrl+C 复制所选";
        else if (IsCabinet && pressed == null)
            help = Picture(Current) ? "空格预览    ·    Ctrl / Shift 多选" : "双击打开    ·    Ctrl / Shift 多选";
        Glass.Text(g, marks.Count > 1 ? "已选 " + marks.Count : Count + " 项", Glass.small, violet, 23, 498, 69, 39);
        Glass.Text(g, notice == "" ? help : notice, Glass.small, Glass.dim, 93, 498, 288, 39);
        if (chosen == null && !IsCabinet)
            Chip(g, new Rectangle(389, 503, 118, 29), 2, group == 6 ? "清空最近记录" : desktopVisible ? "隐藏桌面图标" : "显示桌面图标", false);
    }
}
