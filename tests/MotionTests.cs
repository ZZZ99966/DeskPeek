using System;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;

static class MotionTests
{
    static void Check(bool ok, string text)
    {
        if (!ok)
            throw new Exception(text);
        Console.WriteLine("OK " + text);
    }

    static int Tinted(Bitmap image,int min=-17,int max=17)
    {
        int count = 0;
        for (int y = image.Height / 2 + min; y < image.Height / 2 + max; y++)
            for (int x = 0; x < image.Width; x++)
            {
                Color p = image.GetPixel(x, y);
                if (p.A > 230 && p.G < 200 && p.B > 240)
                    count++;
            }

        return count;
    }

    public static void Run()
    {
        var lines = Lyrics.Parse("[00:01]第一行\n[00:05]留给午夜的玫瑰\n[00:09]第三行");
        Check(lines[1].Progress(5, 9) == 0 && lines[1].Progress(6, 9) == .25 && lines[1].Progress(7, 9) == .5 && lines[1].Progress(9, 9) == 1, "line timing");
        Check(Verse.Finish(lines, 2, 15) == 15 && lines[2].Progress(12, 15) == .5, "last line uses duration");
        var words = Lyrics.Parse("[00:01]<00:01>时<00:02>光\n[00:06]月");
        Check(words[0].Progress(2, 6) == .5 && words[0].Progress(4, 6) == .75, "last timed word advances");
        var wrapped = Lyrics.Parse("[00:01]第一段文字显示在上方第二段文字显示在下方\n[00:05]下一句");
        using (var a = LyricView.Render(wrapped, 0, 2, 682, 1))
        using (var b = LyricView.Render(wrapped, 0, 4, 682, 1))
            Check(Tinted(a,-27,-2) > 80 && Tinted(a,2,27) == 0 && Tinted(b,2,27) > 80, "two-line sweep order");
        using (var b = Glass.Canvas(1008, 210))
        using (var g = Glass.G(b))
        using (var first = LyricView.Render(lines, 1, 5, 682, 1))
        using (var mid = LyricView.Render(lines, 1, 7, 682, 1))
        using (var last = LyricView.Render(lines, 1, 9, 682, 1))
        {
            g.Clear(Color.FromArgb(8, 6, 13));
            g.DrawImageUnscaled(first, 0, -236);
            g.DrawImageUnscaled(mid, 336, -236);
            g.DrawImageUnscaled(last, 672, -236);
            b.Save("sweep.png", System.Drawing.Imaging.ImageFormat.Png);
            int v = Tinted(mid);
            Check(Tinted(first) == 0 && v > 150 && Tinted(last) > v * 1.45, "white to purple luminance sweep");
            Check(first.GetPixel(46, 341).A > 0, "violet glow retained");
        }

        using (var art = new LyricArt())
        using (var pane = new Pane("test", true))
        {
            art.Draw(pane, lines, 1, 1, 8.8, 15, 682, 1, false);
            int before = Tinted(pane.Surface(336, 682));
            art.Draw(pane, lines, 1, 1, 5.2, 15, 682, 1, false);
            Check(before > Tinted(pane.Surface(336, 682)), "backward seek clears tint");
            art.Draw(pane, lines, 1, 1, 8.8, 15, 480, .5, true);
            Check(pane.Surface(336, 480).Height == 480, "resize backing store");
        }

        using (var image = Glass.Canvas(336, 1030))
        {
            var light = new LightField();
            light.Paint(image, 149, 0);
            int a = image.GetPixel(168, 97).ToArgb();
            light.Paint(image, 149, 2);
            Check(image.GetPixel(168, 97).ToArgb() != a && image.GetPixel(0, 500).A == 0, "motion field and transparent edge");
        }

        using (var a = new FrameTimer())
        using (var b = new FrameTimer())
        {
            int x = 0, y = 0;
            a.Tick += (s, e) => x++;
            b.Tick += (s, e) => y++;
            a.Start();
            b.Start();
            var timer = Stopwatch.StartNew();
            while (x < 10 && timer.ElapsedMilliseconds < 1000)
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(1);
            }

            a.Stop();
            b.Stop();
            Check(x >= 10 && x == y, "animation clock dispatch");
        }
    }
}
