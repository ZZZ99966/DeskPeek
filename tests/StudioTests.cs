using System;
using System.Drawing;
using System.IO;
using System.Collections.Generic;
using System.Windows.Forms;

static class StudioTests
{
    static void Check(bool ok, string name)
    {
        if (!ok)
            throw new Exception(name);
        Console.WriteLine("OK " + name);
    }

    public static void Run(string root, List<Entry> files)
    {
        var batch = files.FindAll(i => i.group == 3 && i.Top);
        var data = FileDrag.Payload(batch);
        Check(batch.Count > 1 && ((string[])data.GetData(DataFormats.FileDrop)).Length == batch.Count && ((MemoryStream)data.GetData("Preferred DropEffect")).ReadByte() == 1, "batch drop copy");
        var st = new Studio();
        var work = st.Plans[0];
        foreach (var n in new[]
        {
            "Outlook",
            "WPS Office",
            "ChatGPT",
            "Apple Music",
            "微信"
        }

        )
            work.Steps.Add(new LaunchItem { Name = n, Target = "test", ProcessName = "example" });
        work.Steps[1].Wait = 1;
        work.Steps[2].Wait = 2;
        string config = Path.Combine(root, "studio.json");
        st.Save(config);
        st.Gaming = true;
        st.Save(config);
        var copy = Studio.Load(config);
        Check(copy.Gaming && copy.Plans[0].Steps.Count == 5, "independent profiles and settings");
        var r = new Runner();
        bool waited = false;
        var called = new List<string>();
        r.launch = i => called.Add(i.Name);
        r.alive = i => i.Name == "Outlook" || i == work.Steps[1] && waited;
        r.confirm = n => false;
        r.Begin(work);
        r.Tick(0);
        r.Tick(350);
        r.Tick(1500);
        Check(r.Running && called.Count == 1 && called[0] == "WPS Office", "skip and wait for process");
        waited = true;
        r.Tick(2000);
        r.Tick(3200);
        Check(!r.Running && called.Count == 2 && called[1] == "ChatGPT", "ordered launch and cancel");
        r.Begin(work);
        r.Tick(0);
        r.Tick(500);
        r.Cancel();
        r.Tick(4500);
        Check(!r.Running && called.Count == 2, "cancel prevents remaining launches");
        var l = Lyrics.Parse("[offset:100]\n[00:01.20]<00:01.20>星<00:02.20>光\n[00:01.20]Light\n[00:07][00:10]夜");
        Check(l.Count == 3 && Math.Abs(l[0].at - 1.1) < .001 && l[0].translation == "Light" && Math.Abs(l[0].Progress(1.6) - .25) < .001, "offset, translation, timestamps");
        File.WriteAllText(Path.Combine(root, "Studio - Test.lrc"), "[00:10]test");
        Check(Lyrics.Local(root, "Test", "Studio")[0].text == "test" && Lyrics.Supported("AppleInc.AppleMusicWin") && !Lyrics.Supported("browser"), "local lyrics and player matching");
        var c = new Center
        {
            sample = true,
            expanded = true,
            plans = copy.Plans,
            mains = true,
            power = 100,
            online = true,
            counts = new[]
            {
                7,
                7,
                1,
                3
            }
        };
        c.plans[1].Name = "VALORANT";
        c.plans[2].Name = "彩虹六号";
        c.plans[2].Icon = "◎";
        for (int i = 1; i <= 2; i++)
            c.plans[i].Steps.Add(new LaunchItem { Name = "游戏", Target = "test" });
        c.stats.cpu = 8;
        c.stats.ram = 47;
        c.hardware.temp = 52;
        c.hardware.load = 18;
        c.hardware.Route = "2 ms";
        c.hardware.Memory = "1.2 / 6 GB";
        Check(c.StudioAt(178, 120) == 32 && c.StudioAt(86, 708) == 33, "leisure hit test");
        var lyrics = Lyrics.Parse("[00:01]等街灯安静下来\n[00:02]夜色落在窗沿\n[00:03]远处最后一班车\n[00:04]捎走今天的雨点\n[00:05]把没说完的故事\n[00:06]留给午夜的玫瑰\n[00:07]风轻轻翻过一页\n[00:08]紫色从指尖漫开\n[00:09]等到清晨醒来\n[00:10]再看一次花开\n[00:11]就在窗台");
        using (var b = Glass.Canvas(1080, c.Height + 20))
        using (var g = Glass.G(b))
        {
            g.Clear(Color.FromArgb(9, 7, 13));
            using (var img = LyricView.Render(lyrics, 5, 6, (int)(c.Height * .65), 1))
                g.DrawImageUnscaled(img, 0, (b.Height - img.Height) / 2);
            using (var img = c.Draw(94))
                g.DrawImageUnscaled(img, 371, 10);
            c.game = true;
            c.mix = 1;
            Check(c.StudioAt(86, 350) == 34 && c.StudioAt(87, 413) == 35, "game hit test");
            using (var img = c.Draw(94))
                g.DrawImageUnscaled(img, 737, 10);
            b.Save("demo2.png", System.Drawing.Imaging.ImageFormat.Png);
        }

        using (var dlg = new PlanEditor(work, false, new List<Entry>()))
        using (var img = new Bitmap(dlg.Width, dlg.Height))
        {
            dlg.DrawToBitmap(img, new Rectangle(Point.Empty, img.Size));
            img.Save("editor.png", System.Drawing.Imaging.ImageFormat.Png);
        }
    }
}
