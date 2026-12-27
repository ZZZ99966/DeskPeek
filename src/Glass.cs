using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;

static class Glass
{
    public static readonly Color bright = Color.FromArgb(247, 249, 252), quiet = Color.FromArgb(198, 203, 213), dim = Color.FromArgb(165, 171, 184), mint = Color.FromArgb(213, 124, 250);
    static readonly Dictionary<int, Bitmap> surfaces = new Dictionary<int, Bitmap>();
    public static readonly Font text = new Font("Microsoft YaHei UI", 14, FontStyle.Regular, GraphicsUnit.Pixel), small = new Font("Microsoft YaHei UI", 12, FontStyle.Regular, GraphicsUnit.Pixel), bold = new Font("Microsoft YaHei UI", 15, FontStyle.Bold, GraphicsUnit.Pixel), clock = new Font("Segoe UI Semilight", 42, GraphicsUnit.Pixel), num = new Font("Segoe UI", 13, FontStyle.Regular, GraphicsUnit.Pixel), tiny = new Font("Segoe UI", 11, FontStyle.Regular, GraphicsUnit.Pixel), glyph = new Font("Segoe MDL2 Assets", 17, GraphicsUnit.Pixel);
    public static Color W(int a)
    {
        return Color.FromArgb(a, 255, 255, 255);
    }

    public static void Text(Graphics g, string s, Font font, Color color, int x, int y, int width, int height, int center = 0)
    {
        using (var b = new SolidBrush(color))
        using (var fmt = new StringFormat())
        {
            fmt.Alignment = center == 0 ? StringAlignment.Near : center == 1 ? StringAlignment.Center : StringAlignment.Far;
            fmt.LineAlignment = StringAlignment.Center;
            fmt.Trimming = StringTrimming.EllipsisCharacter;
            fmt.FormatFlags = StringFormatFlags.NoWrap;
            g.DrawString(s, font, b, new RectangleF(x, y, width, height), fmt);
        }
    }

    public static Bitmap Canvas(int width, int height)
    {
        return new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
    }

    public static Graphics G(Bitmap b)
    {
        var g = Graphics.FromImage(b);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        return g;
    }

    public static void Rect(Graphics g, int x, int y, int w, int h, int radius, Color fill, int line = 0)
    {
        if (w <= 0 || h <= 0)
            return;
        using (var p = Theme.Round(new Rectangle(x, y, w, h), Math.Min(Math.Min(w, h), radius * 2)))
        using (var b = new SolidBrush(fill))
        {
            g.FillPath(b, p);
            if (line > 0)
                using (var pen = new Pen(W(line)))
                    g.DrawPath(pen, p);
        }
    }

    public static void FileSymbol(Graphics g, int category, int x, int y, Color color, float scale = 1)
    {
        var state = g.Save();
        g.TranslateTransform(x, y);
        g.ScaleTransform(scale, scale);
        using (var pen = new Pen(color, 1.45f))
        {
            pen.LineJoin = LineJoin.Round;
            pen.StartCap = pen.EndCap = LineCap.Round;
            if (category == 0)
            {
                g.DrawPolygon(pen, new[] { new Point(3, 1), new Point(13, 1), new Point(19, 7), new Point(19, 21), new Point(3, 21) });
                g.DrawLines(pen, new[] { new Point(13, 2), new Point(13, 7), new Point(18, 7) });
                g.DrawLine(pen, 7, 11, 15, 11);
                g.DrawLine(pen, 7, 15, 12, 15);
            }
            else if (category == 1)
            {
                g.DrawPolygon(pen, new[] { new Point(1, 4), new Point(8, 4), new Point(11, 7), new Point(21, 7), new Point(21, 19), new Point(1, 19) });
                g.DrawLine(pen, 2, 10, 20, 10);
            }
            else if (category == 2)
            {
                using (var box = Theme.Round(new Rectangle(2, 2, 18, 18), 6))
                    g.DrawPath(pen, box);
                for (int i = 0; i < 4; i++)
                    g.DrawLine(pen, 9 + (i % 2) * 2, 4 + i * 2, 11 + (i % 2) * 2, 4 + i * 2);
                g.DrawRectangle(pen, 9, 13, 4, 4);
            }
            else
            {
                for (int i = 0; i < 4; i++)
                    using (var tile = Theme.Round(new Rectangle(2 + (i % 2) * 11, 2 + (i / 2) * 11, 7, 7), 4))
                        g.DrawPath(pen, tile);
            }
        }

        g.Restore(state);
    }

    public static void Dot(Graphics g, int x, int y, int d, Color fill)
    {
        using (var b = new SolidBrush(fill))
            g.FillEllipse(b, x, y, d, d);
    }

    public static void Line(Graphics g, Color color, float thickness, float x, float y, float x2, float y2)
    {
        using (var p = new Pen(color, thickness))
        {
            p.StartCap = p.EndCap = LineCap.Round;
            g.DrawLine(p, x, y, x2, y2);
        }
    }

    public static void Surface(Graphics g, int w, int h, int r, int opacity)
    {
        int id = h * 1000 + opacity;
        Bitmap b;
        if (!surfaces.TryGetValue(id, out b))
        {
            b = Canvas(w, h);
            using (var graphics = G(b))
                BuildSurface(graphics, w, h, r, opacity);
            surfaces.Add(id, b);
        }

        g.DrawImageUnscaled(b, 0, 0);
    }

    static void BuildSurface(Graphics g, int w, int h, int r, int opacity)
    {
        var box = new Rectangle(1, 1, w - 3, h - 3);
        using (var p = Theme.Round(box, r * 2))
        {
            using (var brush = new LinearGradientBrush(box, Color.FromArgb(opacity + 22, 55, 59, 67), Color.FromArgb(opacity, 22, 24, 30), 69f))
            {
                brush.InterpolationColors = new ColorBlend
                {
                    Positions = new float[]
                    {
                        0,
                        .35f,
                        1
                    },
                    Colors = new[]
                    {
                        Color.FromArgb(opacity + 22, 49, 49, 57),
                        Color.FromArgb(opacity, 33, 33, 40),
                        Color.FromArgb(opacity + 12, 24, 24, 31)
                    }
                };
                g.FillPath(brush, p);
            }

            var st = g.Save();
            g.SetClip(p);
            using (var glow = new GraphicsPath())
            {
                glow.AddEllipse(-w / 3, -95, w, 190);
                using (var b = new PathGradientBrush(glow))
                {
                    b.CenterColor = Color.FromArgb(16, 231, 236, 255);
                    b.SurroundColors = new[]
                    {
                        W(0)
                    };
                    g.FillPath(b, glow);
                }
            }

            var rand = new Random(647);
            using (var grain = new SolidBrush(W(6)))
            {
                g.SmoothingMode = SmoothingMode.None;
                for (int i = 0; i < w * h / 32; i++)
                    g.FillRectangle(grain, rand.Next(w), rand.Next(h), 1, 1);
            }

            g.Restore(st);
            using (var rim = new LinearGradientBrush(box, W(114), W(28), 72f))
            using (var pen = new Pen(rim, 1.05f))
                g.DrawPath(pen, p);
        }
    }

    public static void Chevron(Graphics g, int x, int y, bool expanded)
    {
        int offset = expanded ? -3 : 3;
        Line(g, quiet, 1.65f, x - 6, y - offset / 2, x, y + offset);
        Line(g, quiet, 1.65f, x, y + offset, x + 6, y - offset / 2);
    }

    public static Bitmap Search(int alpha, float glow = 0, float press = 0)
    {
        var b = Canvas(Theme.W, Theme.H);
        using (var g = G(b))
        {
            Surface(g, b.Width, b.Height, 28, alpha);
            if (glow > 0 || press > 0)
            {
                using (var path = Theme.Round(new Rectangle(2, 2, b.Width - 5, b.Height - 5), 54))
                using (var rim = new Pen(Color.FromArgb((int)(100 * glow + 60 * press), mint), 1.05f))
                    g.DrawPath(rim, path);
                int radius = 12 + (int)(glow * 7 - press * 4);
                Dot(g, 31 - radius, 28 - radius, 2 * radius, Color.FromArgb((int)(22 * glow + 22 * press), mint));
            }

            var beforeIcon = g.Save();
            g.TranslateTransform(31, 28);
            float factor = 1 + .08f * glow - .13f * press;
            g.ScaleTransform(factor, factor);
            g.TranslateTransform(-31, -28);
            using (var p = new Pen(mint, 1.9f))
            {
                p.EndCap = LineCap.Round;
                g.DrawEllipse(p, 23, 19, 15, 15);
                g.DrawLine(p, 36, 32, 42, 38);
            }

            g.Restore(beforeIcon);
            Text(g, "搜索应用、文件和文件夹", text, bright, 56 + (int)(4 * glow), 0, 260, 58);
            int x = 399;
            foreach (string key in new[]
            {
                "Ctrl",
                "Alt",
                "O"
            }

            )
            {
                int w = key == "Ctrl" ? 36 : key == "Alt" ? 31 : 24;
                Rect(g, x, 17, w, 24, 7, W(13), 35);
                Text(g, key, num, quiet, x, 16, w, 25, 1);
                x += w + 5;
            }

            int reach = 87 + (int)(117 * glow + 24 * press);
            using (var wave = new LinearGradientBrush(new Point(264 - reach, 54), new Point(264 + reach, 54), Color.Transparent, mint))
            {
                wave.InterpolationColors = new ColorBlend
                {
                    Positions = new float[]
                    {
                        0,
                        .5f,
                        1
                    },
                    Colors = new[]
                    {
                        Color.FromArgb(0, mint),
                        Color.FromArgb(165, mint),
                        Color.FromArgb(0, mint)
                    }
                };
                using (var pen = new Pen(wave, 1.6f))
                    g.DrawLine(pen, 264 - reach, 55, 264 + reach, 55);
            }
        }

        return b;
    }
}
