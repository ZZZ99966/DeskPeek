using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Runtime.InteropServices;

sealed partial class SearchPanel
{
    readonly HashSet<string> marks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    int rangeStart = -1;
    bool downloads;
    readonly List<Entry> downloadList = new List<Entry>();
    [DllImport("shell32.dll")]
    static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, [MarshalAs(UnmanagedType.LPWStr)] out string path);
    void ToggleDownloads()
    {
        downloads = !downloads;
        downloadList.Clear();
        if (downloads)
        {
            try
            {
                var id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
                string path;
                if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out path) != 0)
                    throw new IOException();
                foreach (var f in new DirectoryInfo(path).EnumerateFiles())
                {
                    if ((f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 || f.Name.StartsWith("~$") || System.Text.RegularExpressions.Regex.IsMatch(f.Extension, @"^\.(crdownload|part|tmp|download)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                        continue;
                    downloadList.Add(new Entry { path = f.FullName, name = f.Name, group = 3, stamp = f.LastWriteTimeUtc.Ticks, size = f.Length });
                }

                downloadList.Sort((a, b) => b.stamp.CompareTo(a.stamp));
                if (downloadList.Count > 60)
                    downloadList.RemoveRange(60, downloadList.Count - 60);
            }
            catch (Exception)
            {
                downloads = false;
                notice = "下载目录不可用";
                Invalidate();
                return;
            }
        }

        SetText("");
        Cue();
        sort = 0;
        descending = true;
        Filter();
        Shine();
    }

    internal void Mark(int index, Keys keys, bool preserve)
    {
        int anchor = rangeStart < 0 ? selected : rangeStart;
        SelectRow(index);
        if (chosen != null || Current == null)
            return;
        notice = "";
        if ((keys & Keys.Shift) != 0)
        {
            rangeStart = anchor;
            if ((keys & Keys.Control) == 0)
                marks.Clear();
            for (int i = Math.Min(anchor, selected); i <= Math.Max(anchor, selected); i++)
                marks.Add(results[i].path);
        }
        else
        {
            if ((keys & Keys.Control) != 0)
            {
                if (rangeStart < 0 && marks.Count == 0 && anchor != selected)
                    marks.Add(results[anchor].path);
                if (!marks.Add(Current.path))
                    marks.Remove(Current.path);
            }
            else if (!preserve || !marks.Contains(Current.path))
            {
                marks.Clear();
                marks.Add(Current.path);
            }

            rangeStart = selected;
        }
    }

    internal List<Entry> Selection(Entry item)
    {
        if (marks.Count == 0)
            return new List<Entry>
            {
                item
            };
        return results.FindAll(x => marks.Contains(x.path));
    }

    void CopySelection(Entry item)
    {
        var data = FileDrag.Payload(Selection(item));
        if (data == null)
            throw new IOException("项目已变更，请重新选择。");
        Clipboard.SetDataObject(data, true);
    }

    static bool Picture(Entry item)
    {
        return item != null && item.group == 3 && System.Text.RegularExpressions.Regex.IsMatch(item.path, @"\.(jpe?g|png|gif|bmp)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }

    void PreviewImage(Entry item)
    {
        using (var file = new FileStream(item.path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            if (file.Length > 32 * 1024 * 1024)
                throw new IOException("图片超过 32 MB，请直接打开。");
            using (var img = Image.FromStream(file))
            {
                if ((long)img.Width * img.Height > 40000000)
                    throw new IOException("分辨率太高，请直接打开。");
                var area = Screen.FromControl(this).WorkingArea;
                double scale = Math.Min(1, Math.Min(area.Width * .64 / img.Width, area.Height * .7 / img.Height));
                using (var frame = new Form
                {
                    BackColor = Theme.bg,
                    FormBorderStyle = FormBorderStyle.FixedDialog,
                    MaximizeBox = false,
                    MinimizeBox = false,
                    ShowInTaskbar = false,
                    StartPosition = FormStartPosition.CenterScreen,
                    KeyPreview = true,
                    Text = item.name + "    ·    " + img.Width + " × " + img.Height,
                    ClientSize = new Size(Math.Max(300, (int)(img.Width * scale) + 36), Math.Max(140, (int)(img.Height * scale) + 36))
                }

                )
                {
                    frame.Paint += (s, e) =>
                    {
                        int w = (int)(img.Width * scale), h = (int)(img.Height * scale);
                        e.Graphics.DrawImage(img, (frame.ClientSize.Width - w) / 2, (frame.ClientSize.Height - h) / 2, w, h);
                    };
                    frame.KeyDown += (s, e) =>
                    {
                        if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Escape)
                            frame.Close();
                    };
                    frame.Click += (s, e) => frame.Close();
                    frame.ShowDialog(this);
                }
            }
        }
    }
}
