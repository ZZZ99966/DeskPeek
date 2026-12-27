using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Precompute transparent light falloff once. Only position and scale vary per frame.
static class Aurora
{
    static readonly Bitmap iris = Bloom(136, 77, 255, 86);
    static readonly Bitmap orchid = Bloom(211, 92, 250, 63);
    static readonly Bitmap lilac = Bloom(197, 141, 255, 112);
    static Bitmap Bloom(int r, int g, int b, int a)
    {
        const int n = 144;
        var img = Glass.Canvas(n, n);
        byte[] data = new byte[n * n * 4];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                double u = (x + .5) * 2 / n - 1, v = (y + .5) * 2 / n - 1;
                double s = Math.Max(0, 1 - u * u - v * v);
                int alpha = (int)(s * s * s * a + .5);
                int i = (y * n + x) * 4;
                data[i] = (byte)(b * alpha / 255);
                data[i + 1] = (byte)(g * alpha / 255);
                data[i + 2] = (byte)(r * alpha / 255);
                data[i + 3] = (byte)alpha;
            }

        var bits = img.LockBits(new Rectangle(0, 0, n, n), ImageLockMode.WriteOnly, img.PixelFormat);
        try
        {
            Marshal.Copy(data, 0, bits.Scan0, data.Length);
        }
        finally
        {
            img.UnlockBits(bits);
        }

        return img;
    }

    static void Light(Graphics g, Bitmap sprite, double x, double y, double rx, double ry)
    {
        var old = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.DrawImage(sprite, new RectangleF((float)(x - rx), (float)(y - ry), (float)(2 * rx), (float)(2 * ry)));
        g.InterpolationMode = old;
    }

    public static void Background(Graphics g, int height, int intensity, double t)
    {
        var state = g.Save();
        g.InterpolationMode = InterpolationMode.Bilinear;
        // One alpha step preserves hit testing in the gaps between controls.
        Glass.Rect(g, 12, 4, 312, height - 8, 19, Color.FromArgb(1, 0, 0, 0));
        double k = .44 + intensity / 270d;
        if (height == Center.Mini)
        {
            Light(g, iris, 168 + 36 * Math.Sin(t), 32, 106 * k, 32);
        }
        else
        {
            g.ScaleTransform(1, height / (float)Center.Full);
            for (int i = 0; i < 6; i++)
            {
                double angle = t * (.78 + i * .044) + 2.24 * i;
                double x = 168 + 48 * Math.Sin(angle);
                double y = 97 + i * 165 + Math.Sin(angle * 1.31) * 31;
                double rx = Math.Min(Math.Min(x, 336 - x) - 2, 148 * k);
                double ry = Math.Min(224 * k, Math.Min(y, 1030 - y) - 2);
                Light(g, (i & 1) == 0 ? iris : orchid, x, y, rx, ry);
                double other = 168 - 55 * Math.Cos(angle * .83);
                Light(g, (i & 1) == 0 ? orchid : iris, other, y + 22, 92 * k, Math.Min(144 * k, Math.Min(y + 21, 1007 - y)));
            }
        }

        g.Restore(state);
    }

    public const int Pad = 16;
    public static void SearchRim(Graphics g, int alpha, double t, float hover, float press)
    {
        const int w = Theme.W, h = Theme.H;
        var box = new Rectangle(1, 1, w - 3, h - 3);
        double x = 264 + 174 * Math.Sin(t * .88);
        int strength = (int)(alpha * .6 + hover * 48 + press * 25);
        using (var pill = Theme.Round(box, 54))
        {
            using (var hit = new SolidBrush(Color.FromArgb(1, 0, 0, 0)))
                g.FillPath(hit, pill);
            for (int i = 6; i >= 1; i--)
            {
                using (var pen = new Pen(Color.FromArgb((int)((7 - i) * strength / 85f), Glass.mint), i * i * .67f + 1))
                    g.DrawPath(pen, pill);
            }

            var st = g.Save();
            g.SetClip(pill);
            Light(g, iris, 64 + Math.Sin(t) * 25, 56, 110, 39);
            Light(g, orchid, x, 63, 150, 33);
            Light(g, iris, 528 - x, -3, 150, 30);
            g.Restore(st);
            using (var grad = new LinearGradientBrush(new Point(0, 0), new Point(w, 0), Glass.mint, Glass.quiet))
            {
                float p = (float)(x / w);
                grad.InterpolationColors = new ColorBlend
                {
                    Positions = new[]
                    {
                        0f,
                        p - .15f,
                        p,
                        p + .15f,
                        1f
                    },
                    Colors = new[]
                    {
                        Color.FromArgb(128, 177, 134, 244),
                        Color.FromArgb(100, 193, 165, 246),
                        Color.FromArgb(221, 246, 198, 255),
                        Color.FromArgb(146, 210, 120, 255),
                        Color.FromArgb(116, 164, 146, 255)
                    }
                };
                using (var edge = new Pen(grad, 1.12f + hover * .4f))
                    g.DrawPath(edge, pill);
            }
        }

        Light(g, lilac, x, 56, 85, 6 + hover * 4);
        Light(g, orchid, 528 - x, 1, 120, 10);
    }

    public static void Pulse(Graphics g, double x, double y, double w, double h, bool warm)
    {
        Light(g, warm ? orchid : iris, x, y, w, h);
    }
}
