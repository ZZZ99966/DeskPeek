using System;
using System.IO;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.Collections.Specialized;

sealed class FileMemory
{
    readonly string file;
    public readonly HashSet<string> favorites = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public readonly List<string> recent = new List<string>();
    public FileMemory(string path)
    {
        file = path;
        try
        {
            if (File.Exists(file))
                foreach (string line in File.ReadAllLines(file))
                {
                    if (line.Length < 2)
                        continue;
                    if (line[0] == '*')
                        favorites.Add(line.Substring(1));
                    if (line[0] == '+' && recent.Count < 30)
                        recent.Add(line.Substring(1));
                }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    public void Save()
    {
        var data = new List<string>();
        foreach (string p in favorites)
            data.Add("*" + p);
        foreach (string p in recent)
            data.Add("+" + p);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string tmp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllLines(tmp, data);
            if (File.Exists(file))
                File.Replace(tmp, file, null);
            else
                File.Move(tmp, file);
        }
        catch (Exception)
        {
            MessageBox.Show("本次更改只在当前会话中生效。", "无法保存收藏和最近记录");
        }
    }

    public void Record(string path)
    {
        recent.RemoveAll(x => Catalog.Same(x, path));
        recent.Insert(0, path);
        if (recent.Count > 30)
            recent.RemoveAt(30);
        Save();
    }

    public void Rename(string old, string dest)
    {
        Func<string, string> replace = p => Catalog.Same(p, old) || Catalog.Under(p, old) ? dest + p.Substring(old.Length) : p;
        var pins = new List<string>(favorites);
        favorites.Clear();
        foreach (string p in pins)
            favorites.Add(replace(p));
        for (int i = 0; i < recent.Count; i++)
            recent[i] = replace(recent[i]);
        Save();
    }
}

static class FileActions
{
    public static void Rename(Entry item, string stem, FileMemory memory)
    {
        if (string.IsNullOrWhiteSpace(stem) || stem != stem.Trim() || stem.EndsWith(".") || stem.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException("名称不能为空，不能包含路径、特殊符号或末尾的点。");
        string ext = item.group == 2 ? "" : Path.GetExtension(item.path);
        string dest = Path.Combine(item.Parent, stem + ext);
        if (dest == item.path)
            return;
        if (!Catalog.Same(Path.GetDirectoryName(Path.GetFullPath(dest)), item.Parent))
            throw new ArgumentException("仅允许在原位置改名。");
        if (File.Exists(dest) || Directory.Exists(dest))
            throw new IOException("该名称已存在，请换一个名字。");
        if (item.group == 2)
            Directory.Move(item.path, dest);
        else
            File.Move(item.path, dest);
        memory.Rename(item.path, dest);
    }

    public static void PromptRename(Form owner, Entry item, FileMemory memory)
    {
        string stem = item.group == 2 ? item.name : Path.GetFileNameWithoutExtension(item.path);
        using (var box = new Form
        {
            Text = "重命名",
            StartPosition = FormStartPosition.CenterParent,
            ShowInTaskbar = false,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MinimizeBox = false,
            MaximizeBox = false,
            ClientSize = new Size(410, 148),
            BackColor = Theme.bg,
            ForeColor = Theme.white,
            Font = Glass.text,
            AutoScaleMode = AutoScaleMode.None
        }

        )
        {
            var caption = new Label
            {
                Text = "只改原名，保留位置" + (item.group == 2 ? "" : "和扩展名 " + Path.GetExtension(item.path)),
                AutoSize = true,
                Location = new Point(20, 17)
            };
            var name = new TextBox
            {
                Text = stem,
                Bounds = new Rectangle(20, 51, 370, 28),
                BackColor = Theme.selected,
                ForeColor = Theme.white,
                BorderStyle = BorderStyle.FixedSingle
            };
            var cancel = new Button
            {
                Text = "取消",
                DialogResult = DialogResult.Cancel,
                Bounds = new Rectangle(200, 95, 88, 34),
                FlatStyle = FlatStyle.Flat
            };
            var apply = new Button
            {
                Text = "确认改名",
                Bounds = new Rectangle(302, 95, 88, 34),
                FlatStyle = FlatStyle.Flat,
                ForeColor = Glass.mint
            };
            box.Controls.AddRange(new Control[] { caption, name, cancel, apply });
            box.CancelButton = cancel;
            box.AcceptButton = apply;
            box.Shown += (s, e) =>
            {
                name.Focus();
                name.SelectAll();
            };
            apply.Click += (s, e) =>
            {
                try
                {
                    Rename(item, name.Text, memory);
                    box.DialogResult = DialogResult.OK;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(box, ex.Message, "无法改名");
                }
            };
            box.ShowDialog(owner);
        }
    }

    public static void Copy(Entry item)
    {
        var paths = new StringCollection();
        paths.Add(item.path);
        Clipboard.SetFileDropList(paths);
    }

    public static void Reveal(Entry item)
    {
        Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "/select,\"" + item.path + "\"");
    }
}
