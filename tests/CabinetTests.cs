using System;
using System.IO;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

class CabinetTests
{
    static void Expect(bool ok, string label)
    {
        if (!ok)
            throw new Exception(label);
        Console.WriteLine("OK " + label);
    }

    static void Shot(SearchPanel p, string name)
    {
        Application.DoEvents();
        using (var img = new Bitmap(p.Width, p.Height))
        {
            p.DrawToBitmap(img, p.ClientRectangle);
            img.Save(name + ".png");
        }
    }

    static void Pump()
    {
        var time = System.Diagnostics.Stopwatch.StartNew();
        while (time.ElapsedMilliseconds < 360)
        {
            Application.DoEvents();
            System.Threading.Thread.Sleep(10);
        }
    }

    static void CheckPaging(SearchPanel p, string root)
    {
        using (var host = new Form())
        using (var widgets = new DesktopWidgets(host, () =>
        {
        }, () =>
        {
        }, p))
        {
            var c = widgets.center;
            c.expanded = true;
            c.sample = true;
            var side = (Pane)typeof(DesktopWidgets).GetField("side", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(widgets);
            var pos = widgets.Corner;
            pos.Offset(50, c.Height * 970 / Center.Full);
            side.wheel(pos, -120);
            Pump();
            Expect(c.toolsPage == 1, "wheel opens tools");
            var dot = new Point(156, c.Height * 1013 / Center.Full);
            side.down(dot);
            side.up(dot);
            Pump();
            Expect(c.toolsPage == 0, "page dot returns to cabinet");
            side.down(new Point(258, c.Height * 960 / Center.Full));
            side.up(new Point(91, c.Height * 960 / Center.Full));
            Pump();
            Expect(c.toolsPage == 1, "horizontal gesture opens tools");
            widgets.CheckActivity(root);
        }
    }

    [STAThread]
    static void Main(string[] args)
    {
        Native.SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string root = Path.Combine(Path.GetTempPath(), "DeskPeek-Test-" + Guid.NewGuid().ToString("N"));
        string desk = Path.Combine(root, "desktop");
        string sub = Path.Combine(desk, "旅行计划");
        string deep = Path.Combine(sub, "日记");
        Directory.CreateDirectory(deep);
        try
        {
            string state = Path.Combine(root, "prefs.txt");
            string[] names =
            {
                "设计参考.pdf",
                "周末计划.docx",
                "读书笔记.md",
                "演示草稿.pptx",
                "项目日程.xlsx",
                "我的年度总结与下一年的学习计划.docx",
                "灵感.txt",
                "照片.zip",
                "封面.png",
                "播放器.lnk",
                "~$临时.docx"
            };
            var mem = new FileMemory(state);
            int i = 0;
            foreach (string n in names)
            {
                string path = Path.Combine(desk, n);
                File.WriteAllBytes(path, new byte[1024 * (17 + 17 * i)]);
                File.SetLastWriteTime(path, new DateTime(2026, 12, 26).AddDays(-i++));
            }

            string day = Path.Combine(deep, "日记整理.docx");
            File.WriteAllText(day, "fixture");
            var catalog = new Catalog();
            catalog.Scan(new[] { desk }, new List<Entry>(), () => false);
            var items = catalog.items;
            Expect(items.Count == 13 && !catalog.partialScan, "scan, ignore office lock files");
            var note = items.Find(a => a.path == day);
            var folder = items.Find(a => a.path == sub);
            Expect(note.Cabinet == 0 && !note.Top && folder.Top && folder.Cabinet == 1, "nested and top classification");
            mem.favorites.Add(Path.Combine(desk, names[1]));
            mem.Record(day);
            mem.Record(day);
            Expect(new FileMemory(state).recent.Count == 1, "recent dedup and save");
            foreach (Entry a in items)
                if (a.Top && a.group != 1)
                    a.icon = Native.ReadIcon(a.path);
            var doc = items.Find(e => e.name == names[1]);
            DragTests.Payloads(note, folder, items.Find(e => e.group == 1), doc);
            if (Array.IndexOf(args, "--ole") >= 0)
            {
                using (var real = new SearchPanel(() =>
                {
                }, state))
                {
                    real.SetEntries(items);
                    DragTests.RoundTrip(real, doc, true, false, Path.Combine(root, "out1.docx"));
                    DragTests.RoundTrip(real, note, false, false, Path.Combine(root, "out2.docx"));
                    DragTests.RoundTrip(real, note, false, true, Path.Combine(root, "cancel.docx"));
                }
            }

            using (var p = new SearchPanel(() =>
            {
            }, state))
            {
                p.preview = true;
                p.Opacity = 0;
                p.SetEntries(items);
                Point pos = new Point(250, 90);
                p.Cabinet(pos, 0);
                Expect(p.Count == 7, "top documents");
                Shot(p, "cabinet");
                p.Cabinet(pos, 2);
                Expect(p.Count == 1, "archives");
                p.Cabinet(pos, 3);
                Expect(p.Count == 1, "other");
                p.Cabinet(pos, 1);
                Expect(p.Count == 1, "folders");
                p.CommitTest();
                p.CommitTest();
                p.Query("日记整理");
                Expect(p.Count == 1, "folder navigation");
                p.Back();
                p.Back();
                Expect(p.Count == 1, "return two levels");
                p.Pop(pos, false);
                p.Query("日记");
                Expect(p.Count == 2, "deep chinese name");
                if (note.phonetic.Length > 0)
                {
                    p.Query("riji");
                    Expect(p.Count == 2, "pinyin");
                    p.Query("rjzl");
                    Expect(p.Count == 1, "initials");
                }

                p.Query("日记 docx");
                Expect(p.Count == 1, "terms and extension");
                p.Query("");
                p.Category(6);
                Expect(p.Count == 1, "recent");
                p.Category(7);
                Expect(p.Count == 1, "favorites");
                p.Category(0);
                p.Query("计划");
                Shot(p, "search");
                p.Dismiss();
                CheckPaging(p, root);
                StudioTests.Run(root, items);
                InteractionTests.Check(root, items);
                MotionTests.Run();
                SyncTests.Run(root);
            }

            foreach (var a in items)
                if (a.icon != null)
                    a.icon.Dispose();
            var center = new Center
            {
                sample = true,
                expanded = true,
                counts = new[]
                {
                    7,
                    7,
                    1,
                    3
                }
            };
            for (int page = 0; page < 2; page++)
            {
                center.toolsPage = page;
                using (var img = center.Draw(149))
                using (var strip = img.Clone(new Rectangle(0, img.Height - 109, img.Width, 109), img.PixelFormat))
                    strip.Save("page" + page + ".png");
            }

            bool rejected = false;
            try
            {
                FileActions.Rename(note, @"..\outside", mem);
            }
            catch (ArgumentException)
            {
                rejected = true;
            }

            Expect(rejected, "reject path traversal");
            FileActions.Rename(note, "新日记", mem);
            string dest = Path.Combine(deep, "新日记.docx");
            Expect(File.ReadAllText(dest) == "fixture" && mem.recent[0] == dest, "explicit rename preserves directory and extension");
            File.WriteAllText(day, "unchanged");
            rejected = false;
            try
            {
                FileActions.Rename(note, "新日记", mem);
            }
            catch (IOException)
            {
                rejected = true;
            }

            Expect(rejected && File.ReadAllText(day) == "unchanged", "no overwrites");
            FileActions.Rename(folder, "计划", mem);
            Expect(File.Exists(mem.recent[0]), "favorites and recent track renamed parent");
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
