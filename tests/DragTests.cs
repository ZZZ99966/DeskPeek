using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Only compiled by test.cmd. Exercise the same row handlers as the application.
sealed partial class SearchPanel
{
    public void MouseTest(bool start)
    {
        var down = new MouseEventArgs(MouseButtons.Left, 1, 114, RowTop + 21, 0);
        OnMouseDown(down);
        if (start)
        {
            if (pressed == null)
                throw new Exception("drag not armed");
            OnMouseMove(new MouseEventArgs(MouseButtons.Left, 0, 196, RowTop + 21, 0));
        }
        else
        {
            OnMouseMove(new MouseEventArgs(MouseButtons.Left, 0, 115, RowTop + 21, 0));
            OnMouseUp(down);
        }
    }
}

static class DragTests
{
    [DllImport("user32.dll")]
    static extern IntPtr WindowFromPoint(Point pt);
    static void Expect(bool pass, string label)
    {
        if (!pass)
            throw new InvalidOperationException(label);
        Console.WriteLine("OK " + label);
    }

    public static void Payloads(Entry note, Entry folder, Entry link, Entry doc)
    {
        Expect(FileDrag.Allowed == DragDropEffects.Copy, "only COPY is offered");
        foreach (Entry e in new[]
        {
            note,
            folder,
            link,
            doc
        }

        )
        {
            var data = FileDrag.Payload(e);
            var paths = (string[])data.GetData(DataFormats.FileDrop, false);
            var stream = (MemoryStream)data.GetData("Preferred DropEffect", false);
            Expect(paths.Length == 1 && paths[0] == e.path && BitConverter.ToInt32(stream.ToArray(), 0) == 1, "one original path, preferred COPY: " + e.name);
        }

        Expect(FileDrag.Payload(new Entry { path = note.path + ".missing", group = 3 }) == null, "missing file rejected");
        var box = FileDrag.Threshold(new Point(15, 30));
        Expect(box.Contains(15, 30) && !box.Contains(box.Right + 1, 30), "OS drag threshold");
        Expect(FileDrag.ShouldCancel(new QueryContinueDragEventArgs(1, true, DragAction.Continue), DragDropEffects.Copy), "escape cancels");
        Expect(FileDrag.ShouldCancel(new QueryContinueDragEventArgs(2, false, DragAction.Continue), DragDropEffects.Copy), "right button cancels");
        foreach (var bad in new[]
        {
            DragDropEffects.Move,
            DragDropEffects.Link,
            DragDropEffects.None,
            DragDropEffects.Copy | DragDropEffects.Move
        }

        )
            Expect(FileDrag.ShouldCancel(new QueryContinueDragEventArgs(0, false, DragAction.Drop), bad), "reject " + bad);
        using (var image = DragCard.Render(doc, true))
            image.Save("drag-copy.png");
        using (var image = DragCard.Render(folder, false))
            image.Save("drag-folder.png");
    }

    // Opt-in real OLE round trip. Only drop on our own test form, never move the
    // system pointer, and cancel if the pointer leaves the test target.
    public static void RoundTrip(SearchPanel panel, Entry file, bool cabinet, bool cancel, string dest)
    {
        Point pt = Cursor.Position;
        Rectangle area = Screen.FromPoint(pt).WorkingArea;
        Point pos = new Point(pt.X < area.Left + area.Width / 2 ? area.Right - panel.Width : area.Left, area.Top + 10);
        if (cabinet)
            panel.Cabinet(pos, 0);
        else
            panel.Pop(pos, false);
        panel.Query(file.name);
        Expect(panel.Count == 1, "isolated row");
        panel.MouseTest(false);
        Expect(panel.Visible && !panel.Dragging, "small motion stays a click");
        bool entered = false, dropped = false, sawCard = false, faded = false;
        DateTime stamp = File.GetLastWriteTimeUtc(file.path);
        using (var sink = new Form
        {
            TopMost = true,
            FormBorderStyle = FormBorderStyle.None,
            ShowInTaskbar = false,
            AllowDrop = true,
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(pt.X - 90, pt.Y - 55, 180, 110),
            BackColor = Theme.bg,
            Opacity = .12
        }

        )
        {
            sink.DragEnter += (s, e) =>
            {
                var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                entered = e.AllowedEffect == DragDropEffects.Copy && paths != null && paths.Length == 1 && paths[0] == file.path;
                if (entered)
                    e.Effect = DragDropEffects.Copy;
            };
            sink.DragOver += (s, e) =>
            {
                if (entered)
                    e.Effect = DragDropEffects.Copy;
            };
            sink.DragDrop += (s, e) =>
            {
                if (!entered || e.AllowedEffect != DragDropEffects.Copy)
                    return;
                var paths = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (paths.Length != 1 || paths[0] != file.path)
                    return;
                File.Copy(paths[0], dest);
                e.Effect = DragDropEffects.Copy;
                dropped = true;
            };
            sink.Show(panel);
            panel.Activate();
            Application.DoEvents();
            Expect(WindowFromPoint(Cursor.Position) == sink.Handle, "own receiver under pointer");
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            QueryContinueDragEventHandler handler = (s, e) =>
            {
                if (WindowFromPoint(Cursor.Position) != sink.Handle || e.EscapePressed || elapsed.ElapsedMilliseconds > 1700)
                {
                    e.Action = DragAction.Cancel;
                    return;
                }

                if (Native.FindWindow(null, "DeskPeek · 拖拽预览") != IntPtr.Zero)
                    sawCard = true;
                if (panel.Opacity < .05)
                    faded = true;
                e.Action = !entered || elapsed.ElapsedMilliseconds < 285 ? DragAction.Continue : cancel ? DragAction.Cancel : DragAction.Drop;
            };
            panel.QueryContinueDrag += handler;
            // Synthetic movement is scoped to this test window. OLE expects screen coordinates.
            var source = panel.Handle;
            var at = new IntPtr((pt.X & 65535) | (pt.Y << 16));
            using (var stop = new System.Threading.ManualResetEvent(false))
            {
                var worker = System.Threading.Tasks.Task.Run(() =>
                {
                    while (!stop.WaitOne(30))
                        Native.PostMessage(source, 0x200, (IntPtr)1, at);
                });
                try
                {
                    panel.MouseTest(true);
                }
                finally
                {
                    stop.Set();
                    worker.Wait();
                    panel.QueryContinueDrag -= handler;
                }
            }

            Console.WriteLine("OLE entered={0} dropped={1} card={2} faded={3}", entered, dropped, sawCard, faded);
            Expect(entered && sawCard && faded, "OLE target receives Copy and preview fades");
            Expect(!panel.Dragging && panel.Visible == cancel && dropped != cancel, "drag completion and panel state");
            Expect(File.Exists(file.path) && File.GetLastWriteTimeUtc(file.path) == stamp, "source preserved");
            Expect(cancel ? !File.Exists(dest) : Convert.ToBase64String(File.ReadAllBytes(file.path)) == Convert.ToBase64String(File.ReadAllBytes(dest)), "destination verified");
            if (cancel)
            {
                elapsed.Restart();
                while (elapsed.ElapsedMilliseconds < 260)
                {
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(10);
                }

                Expect(panel.Opacity == 1 && panel.Count == 1 && panel.IsCabinet == cabinet, "cancellation restores same view");
            }

            panel.Dismiss();
        }
    }
}
