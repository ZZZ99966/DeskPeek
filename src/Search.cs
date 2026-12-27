using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;

sealed partial class SearchPanel : Form
{
    public const int PanelHeight = 542;
    const int RowTop = 115, RowHeight = 54, PageSize = 7;
    readonly SearchInput input = new SearchInput();
    readonly ImeWatcher ime;
    readonly Action toggle;
    readonly FileMemory memory;
    readonly Timer frames = new Timer
    {
        Interval = 15
    };
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly Stack<Tuple<string, string, string>> trail = new Stack<Tuple<string, string, string>>();
    List<Entry> all = new List<Entry>();
    readonly List<Entry> results = new List<Entry>();
    int group, slot, cabinet = -1, sort, selected, first;
    bool partialScan, composing, suspended, busy, descending = true, desktopVisible;
    string folder = "", notice = "";
    Action<Entry> chosen;
    public bool effects = true, preview;
    public bool IsCabinet
    {
        get
        {
            return cabinet >= 0;
        }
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
            return results.Count;
        }
    }

    Entry Current
    {
        get
        {
            return selected >= 0 && selected < Count ? results[selected] : null;
        }
    }

    public SearchPanel(Action toggle) : this(toggle, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskPeekLite", "cabinet.txt"))
    {
    }

    internal SearchPanel(Action toggle, string storage)
    {
        this.toggle = toggle;
        memory = new FileMemory(storage);
        Font = Glass.text;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        Text = "桌面速览";
        BackColor = Theme.bg;
        ForeColor = Theme.white;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        ClientSize = new Size(Theme.W, PanelHeight);
        using (var p = Theme.Round(ClientRectangle, 40))
            Region = new Region(p);
        input.BorderStyle = BorderStyle.None;
        input.BackColor = Theme.bg;
        input.ForeColor = Theme.white;
        input.Font = new Font("Microsoft YaHei UI", 16, GraphicsUnit.Pixel);
        input.SetBounds(54, 17, 408, 26);
        input.AccessibleName = "搜索桌面项目";
        ime = new ImeWatcher(v => composing = v);
        input.HandleCreated += (s, e) => ime.AssignHandle(input.Handle);
        input.TextChanged += (s, e) =>
        {
            if (!suspended)
            {
                Filter();
                Shine();
            }
        };
        Controls.Add(input);
        frames.Tick += (s, e) => Frame();
        Deactivate += (s, e) =>
        {
            if (!preview && Visible && !busy)
                BeginInvoke((Action)(() =>
                {
                    if (!busy && Visible && Native.GetForegroundWindow() != Handle && !ContainsFocus)
                        Dismiss();
                }));
        };
    }

    protected override bool ShowWithoutActivation
    {
        get
        {
            return preview;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            frames.Dispose();
            tip.Dispose();
            input.Font.Dispose();
        }

        base.Dispose(disposing);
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

    sealed class SearchInput : TextBox
    {
        public string hint;
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if ((m.Msg == 15 || m.Msg == 0x318 && m.WParam != IntPtr.Zero) && TextLength == 0 && !string.IsNullOrEmpty(hint))
            {
                using (var g = m.Msg == 15 ? CreateGraphics() : Graphics.FromHdc(m.WParam))
                {
                    TextRenderer.DrawText(g, hint, Font, new Rectangle(0, 0, Width, Height), Glass.dim, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
                }
            }
        }
    }

    sealed class ImeWatcher : NativeWindow
    {
        readonly Action<bool> f;
        public ImeWatcher(Action<bool> callback)
        {
            f = callback;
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

    public void IconsReady()
    {
        if (Visible)
            Invalidate();
    }

    public void SetEntries(List<Entry> list, bool partial = false)
    {
        all = list;
        partialScan = partial;
        if (!Visible)
            return;
        while (folder.Length > 0 && !all.Exists(e => e.group == 2 && Catalog.Same(e.path, folder)) && trail.Count > 0)
            Back();
        Filter(Current == null ? null : Current.path);
    }

    public void Query(string s)
    {
        input.Text = s;
    }

    public void Category(int i)
    {
        group = i;
        Filter();
        Shine();
    }

    public void CommitTest()
    {
        if (preview && (chosen != null || IsCabinet && Current != null && Current.group == 2 && !Current.link))
            Launch();
    }

    void SetText(string value)
    {
        suspended = true;
        input.Text = value;
        suspended = false;
    }

    void Cue()
    {
        string hint = downloads ? "搜索最近下载的文件" : chosen != null ? "搜索并替换第 " + (slot + 1) + " 个应用" : !IsCabinet ? "搜索桌面与子文件夹，支持拼音和首字母" : folder.Length > 0 ? "搜索此文件夹及子文件夹" : "在" + Catalog.Labels[cabinet] + "中搜索";
        input.hint = hint;
        input.Invalidate();
    }

    public void Pick(Point location, int n, Action<Entry> action)
    {
        Dismiss();
        chosen = action;
        slot = n;
        Present(location);
    }

    public void Pop(Point pos, bool desktop)
    {
        Dismiss();
        desktopVisible = desktop;
        Present(pos);
    }

    public void Cabinet(Point pos, int index)
    {
        Dismiss();
        cabinet = index;
        Present(pos);
    }

    void Present(Point pos)
    {
        Filter();
        target = pos;
        opening = effects && !preview;
        Location = opening ? new Point(pos.X + (IsCabinet ? 22 : 0), pos.Y - (IsCabinet ? 0 : 7)) : pos;
        if (!preview)
            Opacity = opening ? .72 : 1;
        Show();
        Cue();
        if (!preview)
        {
            Native.SetForegroundWindow(Handle);
            input.Focus();
            input.SelectAll();
        }

        started = clock.ElapsedMilliseconds;
        Shine();
        Update();
    }

    public void Dismiss()
    {
        Disarm();
        restoring = false;
        pressure = 0;
        frames.Stop();
        Hide();
        tip.RemoveAll();
        opening = false;
        hover = 0;
        glow = 0;
        chosen = null;
        cabinet = -1;
        downloads = false;
        downloadList.Clear();
        folder = "";
        trail.Clear();
        group = 0;
        SetText("");
        composing = false;
        results.Clear();
    }

    bool InScope(Entry e, bool searching)
    {
        if (chosen != null)
            return e.Top && (e.group == 1 || e.path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
        if (IsCabinet)
        {
            if (downloads)
                return true;
            if (folder.Length == 0)
                return e.Top && e.Cabinet == cabinet;
            return searching ? Catalog.Under(e.path, folder) : Catalog.Same(e.Parent, folder);
        }

        if (group == 6)
            return memory.recent.Exists(p => Catalog.Same(p, e.path));
        if (group == 7)
            return memory.favorites.Contains(e.path);
        if (!searching && !e.Top)
            return false;
        if (group == 1)
            return e.group == 1 || (e.group == 3 && e.path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
        return group == 0 || group == e.group || (group == 4 && e.Cabinet == 0) || (group == 5 && e.Cabinet == 2);
    }

    int Rank(Entry e, string query)
    {
        if (e.name.Equals(query, StringComparison.OrdinalIgnoreCase))
            return 0;
        if (e.name.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            return 1;
        if (e.name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
            return 2;
        if (e.phonetic == query || e.initials == query)
            return 3;
        return 4;
    }

    int Compare(Entry a, Entry b, string query)
    {
        if (!IsCabinet && group == 6)
            return memory.recent.FindIndex(p => Catalog.Same(p, a.path)).CompareTo(memory.recent.FindIndex(p => Catalog.Same(p, b.path)));
        int d = memory.favorites.Contains(b.path).CompareTo(memory.favorites.Contains(a.path));
        if (d != 0)
            return d;
        if (IsCabinet)
        {
            d = sort == 0 ? a.stamp.CompareTo(b.stamp) : sort == 1 ? StringComparer.CurrentCultureIgnoreCase.Compare(a.name, b.name) : a.size.CompareTo(b.size);
            if (d != 0)
                return descending ? -d : d;
        }
        else if (query.Length > 0)
        {
            d = Rank(a, query).CompareTo(Rank(b, query));
            if (d != 0)
                return d;
            if (a.Top != b.Top)
                return a.Top ? -1 : 1;
        }

        d = StringComparer.CurrentCultureIgnoreCase.Compare(a.name, b.name);
        return d == 0 ? StringComparer.OrdinalIgnoreCase.Compare(a.path, b.path) : d;
    }

    void Filter(string keep = null)
    {
        tip.RemoveAll();
        hover = 0;
        notice = "";
        string q = input.Text.Trim().ToLowerInvariant();
        var terms = q.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        results.Clear();
        marks.Clear();
        rangeStart = -1;
        foreach (Entry e in downloads ? downloadList : all)
            if (InScope(e, q.Length > 0) && e.Matches(terms))
                results.Add(e);
        results.Sort((a, b) => Compare(a, b, q));
        selected = keep == null ? 0 : Math.Max(0, results.FindIndex(e => Catalog.Same(e.path, keep)));
        if (keep == null)
            first = 0;
        first = Math.Min(first, Math.Max(0, Count - PageSize));
        SelectRow(selected);
        Invalidate();
    }

    void SelectRow(int index)
    {
        selected = Math.Max(0, Math.Min(Count - 1, index));
        first = Math.Max(0, Math.Min(selected, Math.Max(first, selected - PageSize + 1)));
        Invalidate();
    }

    public void Back()
    {
        if (downloads)
        {
            ToggleDownloads();
            return;
        }

        if (trail.Count == 0)
            return;
        var last = trail.Pop();
        folder = last.Item1;
        SetText(last.Item2);
        Cue();
        Filter(last.Item3);
        Shine();
    }

    void Launch()
    {
        var item = Current;
        if (item == null)
            return;
        if (chosen != null)
        {
            var cb = chosen;
            Dismiss();
            cb(item);
            return;
        }

        if (IsCabinet && item.group == 2 && !item.link)
        {
            trail.Push(Tuple.Create(folder, input.Text, item.path));
            folder = item.path;
            if (!preview)
                memory.Record(item.path);
            SetText("");
            Cue();
            Filter();
            Shine();
            return;
        }

        try
        {
            Dismiss();
            Process.Start(new ProcessStartInfo(item.path) { UseShellExecute = true, WorkingDirectory = item.Parent });
            memory.Record(item.path);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "无法打开");
        }
    }

    void ActionOn(Entry item, Action<Entry> action, string success)
    {
        if (item == null)
            return;
        busy = true;
        try
        {
            action(item);
            notice = success;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "操作未完成");
        }
        finally
        {
            busy = false;
            Invalidate();
        }
    }

    void Favorite(Entry item)
    {
        if (!memory.favorites.Remove(item.path))
            memory.favorites.Add(item.path);
        memory.Save();
        Filter(item.path);
        Shine();
    }

    void More(Point point)
    {
        var item = Current;
        if (item == null || chosen != null)
            return;
        tip.RemoveAll();
        var menu = new ContextMenuStrip
        {
            ShowImageMargin = false,
            Font = Glass.text,
            BackColor = Theme.selected,
            ForeColor = Theme.white,
            Renderer = new DarkMenu()
        };
        menu.Items.Add("打开", null, (s, e) => Launch());
        if (Picture(item))
            menu.Items.Add("预览图片    Space", null, (s, e) => ActionOn(item, PreviewImage, ""));
        if (!downloads)
            menu.Items.Add(memory.favorites.Contains(item.path) ? "取消收藏    Ctrl+D" : "收藏并置顶    Ctrl+D", null, (s, e) => Favorite(item));
        menu.Items.Add("在文件夹中显示", null, (s, e) => ActionOn(item, v =>
        {
            FileActions.Reveal(v);
            Dismiss();
        }, ""));
        menu.Items.Add(marks.Count > 1 ? "复制所选    Ctrl+C" : "复制文件或文件夹    Ctrl+C", null, (s, e) => ActionOn(item, CopySelection, "已复制到剪贴板"));
        menu.Items.Add("复制路径", null, (s, e) => ActionOn(item, v => Clipboard.SetText(v.path), "已复制路径"));
        if (item.group != 1 && !downloads && marks.Count <= 1)
            menu.Items.Add("重命名                     F2", null, (s, e) => Rename(item));
        busy = true;
        menu.Closed += (s, e) =>
        {
            busy = false;
            BeginInvoke((Action)(() =>
            {
                menu.Dispose();
                if (Visible && !busy && !ContainsFocus && Native.GetForegroundWindow() != Handle)
                    Dismiss();
            }));
        };
        menu.Show(this, point);
    }

    sealed class DarkMenu : ToolStripProfessionalRenderer
    {
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            using (var brush = new SolidBrush(e.Item.Selected ? Color.FromArgb(78, 51, 96) : Theme.selected))
                e.Graphics.FillRectangle(brush, new Rectangle(Point.Empty, e.Item.Size));
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
        }
    }

    void Rename(Entry item)
    {
        if (item != null && item.group != 1)
            ActionOn(item, v => FileActions.PromptRename(this, v, memory), "");
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        if (Dragging)
            return base.ProcessCmdKey(ref msg, key);
        if (key == Keys.Escape && pressed != null)
        {
            Disarm();
            return true;
        }

        if (composing)
            return base.ProcessCmdKey(ref msg, key);
        switch (key)
        {
            case Keys.Space:
                if (chosen == null && Picture(Current) && input.TextLength == 0)
                {
                    ActionOn(Current, PreviewImage, "");
                    return true;
                }

                break;
            case Keys.Control | Keys.A:
                if (chosen == null && input.TextLength == 0)
                {
                    foreach (var e in results)
                        marks.Add(e.path);
                    Invalidate();
                    return true;
                }

                break;
            case Keys.Shift | Keys.Up:
            case Keys.Shift | Keys.Down:
                if (chosen == null)
                {
                    Mark(selected + ((key & Keys.KeyCode) == Keys.Up ? -1 : 1), Keys.Shift, false);
                    return true;
                }

                break;
            case Keys.Escape:
                Dismiss();
                return true;
            case Keys.Enter:
                Launch();
                return true;
            case Keys.Up:
                Mark(selected - 1, Keys.None, false);
                return true;
            case Keys.Down:
                Mark(selected + 1, Keys.None, false);
                return true;
            case Keys.PageUp:
                Mark(selected - PageSize, Keys.None, false);
                return true;
            case Keys.PageDown:
                Mark(selected + PageSize, Keys.None, false);
                return true;
            case Keys.Control | Keys.D:
                if (chosen == null && Current != null)
                    Favorite(Current);
                return true;
            case Keys.Control | Keys.F:
                input.Focus();
                input.SelectAll();
                return true;
            case Keys.Alt | Keys.Left:
                Back();
                return true;
            case Keys.Back:
                if (input.TextLength == 0)
                {
                    Back();
                    return true;
                }

                break;
            case Keys.Apps:
                More(new Point(410, RowTop + (selected - first) * RowHeight + 20));
                return true;
            case Keys.F2:
                if (chosen == null && !downloads && marks.Count <= 1)
                    Rename(Current);
                return true;
            case Keys.Control | Keys.C:
                if (chosen == null && input.SelectionLength == 0)
                {
                    ActionOn(Current, CopySelection, "已复制到剪贴板");
                    return true;
                }

                break;
        }

        return base.ProcessCmdKey(ref msg, key);
    }
}
