using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Sample only the slowly varying bloom on a coarse mesh. All text and strokes
// are composed later at full physical resolution. Premultiplied BGRA throughout.
sealed class LightField
{
    const int step = 8, cols = Center.Width / step + 1;
    int[] pixels, mesh;
    int rows;
    public void Trim()
    {
        pixels = mesh = null;
        rows = 0;
    }

    void Spot(double cx, double cy, double rx, double ry, bool warm)
    {
        if (rx <= 0 || ry <= 0)
            return;
        int x0 = Math.Max(0, (int)((cx - rx) / step)), x1 = Math.Min(cols - 1, (int)((cx + rx) / step) + 1);
        int y0 = Math.Max(0, (int)((cy - ry) / step)), y1 = Math.Min(rows - 1, (int)((cy + ry) / step) + 1);
        int r = warm ? 211 : 136, g = warm ? 92 : 77, b = warm ? 250 : 255;
        double max = warm ? 63 : 86;
        for (int y = y0; y <= y1; y++)
        {
            double v = (y * step - cy) / ry;
            for (int x = x0; x <= x1; x++)
            {
                double u = (x * step - cx) / rx;
                double w = 1 - u * u - v * v;
                if (w <= 0)
                    continue;
                int a = (int)(w * w * w * max + .5), p = mesh[y * cols + x], inv = 255 - a;
                int A = a + ((int)((uint)p >> 24) * inv + 127) / 255;
                int R = (r * a + ((p >> 16) & 255) * inv + 127) / 255;
                int G = (g * a + ((p >> 8) & 255) * inv + 127) / 255;
                int B = (b * a + (p & 255) * inv + 127) / 255;
                mesh[y * cols + x] = (A << 24) | (R << 16) | (G << 8) | B;
            }
        }
    }

    public void Paint(Bitmap image, int intensity, double t)
    {
        int h = image.Height, w = image.Width;
        if (w != Center.Width || h == Center.Mini)
        {
            using (var g = Glass.G(image))
            {
                g.Clear(Color.Transparent);
                Aurora.Background(g, h, intensity, t);
            }

            return;
        }

        if (pixels == null || pixels.Length != w * h)
        {
            rows = (h + step - 1) / step + 1;
            pixels = new int[w * h];
            mesh = new int[rows * cols];
        }
        else
            Array.Clear(mesh, 0, mesh.Length);
        double k = .44 + intensity / 270d, scale = h / (double)Center.Full;
        for (int i = 0; i < 6; i++)
        {
            double a = t * (.78 + i * .044) + 2.24 * i, x = 168 + 48 * Math.Sin(a), y = 97 + 165 * i + Math.Sin(a * 1.31) * 31;
            double rx = Math.Min(Math.Min(x, 336 - x) - 2, 148 * k), ry = Math.Min(224 * k, Math.Min(y, 1030 - y) - 2);
            Spot(x, y * scale, rx, ry * scale, (i & 1) != 0);
            Spot(168 - 55 * Math.Cos(a * .83), (y + 22) * scale, 92 * k, Math.Min(144 * k, Math.Min(y + 21, 1007 - y)) * scale, (i & 1) == 0);
        }

        const int mask = 0x00ff00ff;
        for (int y = 0; y < h; y++)
        {
            int v = y & 7, row = (y >> 3) * cols, dest = y * w;
            int rb = 0, ag = 0;
            for (int x = 0; x < cols; x++)
            {
                int a = mesh[row + x], b = mesh[row + cols + x];
                int nextRB = (a & mask) * (8 - v) + (b & mask) * v;
                int nextAG = ((a >> 8) & mask) * (8 - v) + ((b >> 8) & mask) * v;
                if (x > 0)
                {
                    int dr = nextRB - rb, da = nextAG - ag;
                    int r = rb * 8 + 0x200020, l = ag * 8 + 0x200020;
                    for (int j = 0; j < 8; j++)
                    {
                        int c = ((r >> 6) & mask) | (((l >> 6) & mask) << 8);
                        if (c == 0 && x >= 3 && x <= 40 && y >= 4 && y < h - 4)
                            c = 0x01000000;
                        pixels[dest++] = c;
                        r += dr;
                        l += da;
                    }
                }

                rb = nextRB;
                ag = nextAG;
            }
        }

        var data = image.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, image.PixelFormat);
        try
        {
            Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        }
        finally
        {
            image.UnlockBits(data);
        }
    }
}
