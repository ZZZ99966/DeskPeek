using System.Collections.Generic;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using System.Runtime.InteropServices;

// Offer verified filesystem paths. No clipboard, move, link, or source cleanup.
static class FileDrag
{
    public const DragDropEffects Allowed = DragDropEffects.Copy;
    public static DataObject Payload(Entry item)
    {
        return Payload(new List<Entry> { item });
    }

    public static DataObject Payload(List<Entry> items)
    {
        if (items.Count == 0)
            return null;
        foreach (var item in items)
            if (!Path.IsPathRooted(item.path) || !(item.group == 2 ? Directory.Exists(item.path) : File.Exists(item.path)))
                return null;
        var data = new DataObject();
        data.SetData(DataFormats.FileDrop, false, items.ConvertAll(i => i.path).ToArray());
        data.SetData("Preferred DropEffect", false, new MemoryStream(BitConverter.GetBytes((int)Allowed)));
        return data;
    }

    public static Rectangle Threshold(Point origin)
    {
        Size size = SystemInformation.DragSize;
        return new Rectangle(origin.X - size.Width / 2, origin.Y - size.Height / 2, size.Width, size.Height);
    }

    public static bool AcceptsCopy(DragDropEffects effect)
    {
        return (effect & ~DragDropEffects.Scroll) == Allowed;
    }

    public static bool ShouldCancel(QueryContinueDragEventArgs e, DragDropEffects feedback)
    {
        if (e.EscapePressed || (e.KeyState & 2) != 0)
            return true;
        return e.Action == DragAction.Drop && !AcceptsCopy(feedback);
    }
}

// A mouse-transparent, nonactivating layered window. Rasterize both states up front:
// index refresh can release shell icons while the native OLE loop is pumping messages.
sealed class DragCard : NativeWindow, IDisposable
{
    const int W = 276, H = 78;
    readonly Bitmap idle, ready;
    int lastAlpha = -1;
    bool lastReady;
    Point lastPosition = new Point(int.MinValue, int.MinValue);
    public DragCard(Entry item, int count = 1)
    {
        idle = Render(item, false, count);
        ready = Render(item, true, count);
        CreateHandle(new CreateParams { Caption = "DeskPeek · 拖拽预览", Style = unchecked((int)0x80000000), // WS_POPUP
 ExStyle = 0x080800A8, // NOACTIVATE | LAYERED | TOOLWINDOW | TRANSPARENT | TOPMOST
 Width = W, Height = H });
    }

    public static Bitmap Render(Entry item, bool accepted, int count = 1)
    {
        var b = Glass.Canvas(W, H);
        using (var g = Glass.G(b))
        {
            for (int d = 5; d > 0; d--)
                Glass.Rect(g, 6 - d, 7 - d, W - 12 + 2 * d, 63 + 2 * d, 18 + d, Color.FromArgb(10, 0, 0, 0));
            var rect = new Rectangle(6, 5, W - 12, 63);
            using (var shape = Theme.Round(rect, 36))
            using (var brush = new LinearGradientBrush(rect, Color.FromArgb(247, 50, 44, 60), Color.FromArgb(244, 26, 26, 33), 25f))
            using (var pen = new Pen(accepted ? Color.FromArgb(180, Glass.mint) : Glass.W(56), 1.1f))
            {
                g.FillPath(brush, shape);
                g.DrawPath(pen, shape);
            }

            Glass.Rect(g, 18, 17, 39, 39, 12, Glass.W(15), 20);
            if (item.icon != null)
                g.DrawImage(item.icon, 24, 23, 27, 27);
            else
                Glass.FileSymbol(g, item.Cabinet, 27, 26, Glass.quiet, .92f);
            string name = Path.GetFileName(item.path);
            string ext = item.group == 2 ? "" : Path.GetExtension(name);
            int space = 190;
            if (ext.Length > 0 && ext.Length <= 10 && g.MeasureString(name, Glass.text).Width > space)
            {
                int suffix = (int)Math.Ceiling(g.MeasureString(ext, Glass.text).Width);
                Glass.Text(g, ext, Glass.text, Glass.bright, 68 + space - suffix, 13, suffix, 24);
                space -= suffix;
                name = Path.GetFileNameWithoutExtension(name);
            }

            Glass.Text(g, name, Glass.text, Glass.bright, 68, 13, space, 24);
            Color accent = accepted ? Glass.mint : Glass.quiet;
            Glass.Rect(g, 70, 39, 14, 14, 4, Color.FromArgb(accepted ? 50 : 24, accent));
            Glass.Line(g, accent, 1.3f, 74, 46, 80, 46);
            Glass.Line(g, accent, 1.3f, 77, 43, 77, 49);
            string info = count > 1 ? count + " 项" : item.group == 2 ? "文件夹" : item.group == 1 ? "快捷方式" : item.SizeText;
            Glass.Text(g, (accepted ? "松开复制" : "仅复制") + "   ·   " + info, Glass.small, accent, 88, 35, 165, 22);
        }

        return b;
    }

    public void Follow(Point pt, bool accepted, double progress)
    {
        int alpha = (int)(165 + 90 * progress);
        if (lastAlpha != alpha || accepted != lastReady)
        {
            if (!Pane.Upload(Handle, accepted ? ready : idle, (byte)alpha))
                return;
            lastAlpha = alpha;
            lastReady = accepted;
        }

        Rectangle work = Screen.FromPoint(pt).WorkingArea;
        int x = pt.X + 15, y = pt.Y + 16 + (int)(7 * (1 - progress));
        if (x + W > work.Right)
            x = pt.X - W - 12;
        if (y + H > work.Bottom)
            y = pt.Y - H - 12;
        if (x == lastPosition.X && y == lastPosition.Y)
            return;
        if (Native.SetWindowPos(Handle, new IntPtr(-1), x, y, W, H, 0x51))
            lastPosition = new Point(x, y);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x84)
        {
            m.Result = new IntPtr(-1);
            return;
        }

        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (Handle != IntPtr.Zero)
            DestroyHandle();
        idle.Dispose();
        ready.Dispose();
    }
}

sealed partial class SearchPanel
{
    Entry pressed;
    Rectangle threshold;
    long pressStart, dragStart, leaveStart, restoreStart;
    float pressure;
    double restoreFrom;
    bool restoring, departed;
    DragCard card;
    DragDropEffects feedback;
    public bool Dragging { get; private set; }

    void Arm(Entry item, Point pt)
    {
        if (item == null || busy || chosen != null || preview || Dragging)
            return;
        threshold = FileDrag.Threshold(PointToScreen(pt));
        pressed = item;
        tip.RemoveAll();
        Capture = true;
        pressStart = clock.ElapsedMilliseconds;
        pressure = effects ? 0 : 1;
        frames.Start();
        Invalidate();
    }

    void Disarm()
    {
        if (pressed == null)
            return;
        pressed = null;
        if (Capture)
            Capture = false;
        frames.Start();
        Invalidate();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!IsDisposed && !Disposing && !Capture)
            Disarm();
    }

    static double Ease(long elapsed, double duration)
    {
        return 1 - Math.Pow(1 - Math.Min(1, Math.Max(0, elapsed) / duration), 3);
    }

    bool PressFrame(long now)
    {
        if (pressed != null)
            pressure = effects ? (float)Ease(now - pressStart, 105) : 1;
        else
            pressure = effects ? Math.Max(0, pressure - .18f) : 0;
        if (restoring)
        {
            double f = effects ? Ease(now - restoreStart, 175) : 1;
            Opacity = restoreFrom + (1 - restoreFrom) * f;
            restoring = f < 1;
        }

        return restoring || (pressed != null ? pressure < 1 : pressure > 0);
    }

    void DrawPress(Graphics g, int y)
    {
        var rect = new Rectangle(16, y + 2, 491, 49);
        using (var shape = Theme.Round(rect, 27))
        {
            using (var pen = new Pen(Color.FromArgb((int)(112 * pressure), Glass.mint), 1.1f))
                g.DrawPath(pen, shape);
            using (var brush = new LinearGradientBrush(rect, Color.FromArgb((int)(31 * pressure), Glass.mint), Color.FromArgb(0, Glass.mint), 0f))
                g.FillPath(brush, shape);
        }
    }

    void DragFrame(long now)
    {
        Point pt = Cursor.Position;
        if (card != null)
            card.Follow(pt, FileDrag.AcceptsCopy(feedback), effects ? Ease(now - dragStart, 115) : 1);
        if (!departed && !Bounds.Contains(pt))
        {
            leaveStart = now;
            departed = true;
        }

        if (departed && Opacity > 0)
            Opacity = effects ? 1 - Ease(now - leaveStart, 155) : 0;
    }

    protected override void OnGiveFeedback(GiveFeedbackEventArgs e)
    {
        base.OnGiveFeedback(e);
        if (!Dragging)
            return;
        feedback = e.Effect;
        e.UseDefaultCursors = true;
        DragFrame(clock.ElapsedMilliseconds);
    }

    protected override void OnQueryContinueDrag(QueryContinueDragEventArgs e)
    {
        base.OnQueryContinueDrag(e);
        if (Dragging && (!Visible || FileDrag.ShouldCancel(e, feedback)))
            e.Action = DragAction.Cancel;
    }

    void StartDrag()
    {
        Entry item = pressed;
        Disarm();
        tip.RemoveAll();
        if (item == null || busy || !Visible || chosen != null || Current != item)
            return;
        var batch = Selection(item);
        DataObject data = FileDrag.Payload(batch);
        if (data == null)
        {
            notice = "项目已变更，请重新选择";
            Invalidate();
            return;
        }

        opening = restoring = departed = false;
        Location = target;
        Opacity = 1;
        Dragging = busy = true;
        feedback = DragDropEffects.None;
        dragStart = clock.ElapsedMilliseconds;
        DragDropEffects result = DragDropEffects.None;
        try
        {
            try
            {
                card = new DragCard(item, batch.Count);
            }
            catch (System.ComponentModel.Win32Exception)
            {
            } // Native cursor remains usable.

            frames.Start();
            DragFrame(dragStart);
            result = DoDragDrop(data, FileDrag.Allowed);
        }
        catch (ExternalException)
        {
            notice = "拖拽未完成，可重试或使用 Ctrl+C";
        }
        finally
        {
            if (card != null)
                card.Dispose();
            card = null;
            busy = Dragging = false;
            hover = 0;
            pressure = 0;
            if (Visible)
            {
                if (FileDrag.AcceptsCopy(result))
                    Dismiss();
                else
                {
                    restoreFrom = Opacity;
                    restoreStart = clock.ElapsedMilliseconds;
                    restoring = effects && restoreFrom < 1;
                    if (!restoring)
                        Opacity = 1;
                    Native.SetForegroundWindow(Handle);
                    input.Focus();
                    Shine();
                }
            }
        }
    }
}
