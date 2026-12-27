using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

// Shapes are built once per visible verse, not once per frame. Keep the current
// line as an outline so the moving colour boundary remains subpixel accurate.
sealed class LyricArt : IDisposable
{
    sealed class Glyph : IDisposable
    {
        public readonly GraphicsPath path = new GraphicsPath();
        public readonly RectangleF bounds;
        public Bitmap pixels;
        public Glyph(string text, bool bold)
        {
            using (var fmt = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                fmt.FormatFlags |= StringFormatFlags.NoWrap;
                path.AddString(text, Glass.text.FontFamily, bold ? 1 : 0, 36, Point.Empty, fmt);
            }

            bounds = path.GetBounds();
            if (!bold && bounds.Width > 0 && bounds.Height > 0)
            {
                float k = Math.Min(.88f, 720 / bounds.Width);
                pixels = Glass.Canvas(4 + (int)Math.Ceiling(k * bounds.Width), 4 + (int)Math.Ceiling(k * bounds.Height));
                using (var g = Glass.G(pixels))
                using (var b = new SolidBrush(Color.FromArgb(218, 207, 233)))
                {
                    g.TranslateTransform(2, 2);
                    g.ScaleTransform(k, k);
                    g.TranslateTransform(-bounds.X, -bounds.Y);
                    g.FillPath(b, path);
                }
            }
        }

        public void Dispose()
        {
            path.Dispose();
            if (pixels != null)
                pixels.Dispose();
        }
    }

    readonly Dictionary<string, Glyph> cache = new Dictionary<string, Glyph>();
    readonly ImageAttributes attr = new ImageAttributes();
    readonly ColorMatrix matrix = new ColorMatrix();
    Bitmap still;
    int stillIndex = -1;
    bool sharp;
    List<Verse> last;
    public bool NeedsFinal;
    public void Clear()
    {
        foreach (var x in cache.Values)
            x.Dispose();
        cache.Clear();
        last = null;
        stillIndex = -1;
        if (still != null)
        {
            still.Dispose();
            still = null;
        }
    }

    Glyph Get(string text, bool bold)
    {
        string key = (bold ? "B" : "R") + text;
        Glyph shape;
        if (!cache.TryGetValue(key, out shape))
        {
            if (cache.Count >= 80)
            {
                foreach (var x in cache.Values)
                    x.Dispose();
                cache.Clear();
            }

            cache.Add(key, shape = new Glyph(text, bold));
        }

        return shape;
    }

    void Text(Graphics g, string value, float x, float y, float size, float width, int alpha, bool bold, double progress)
    {
        if (alpha <= 0 || String.IsNullOrWhiteSpace(value))
            return;
        var a = Get(value, bold);
        var bounds = a.bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;
        float scale = Math.Min(size / 36, width / bounds.Width);
        if (!bold && sharp)
        {
            var baseState = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(scale, scale);
            g.TranslateTransform(-bounds.Left - bounds.Width / 2, -bounds.Top - bounds.Height / 2);
            using (var brush = new SolidBrush(Color.FromArgb(alpha, 218, 207, 233)))
                g.FillPath(brush, a.path);
            g.Restore(baseState);
            return;
        }

        if (!bold)
        {
            var img = a.pixels;
            if (img == null)
                return;
            float w = bounds.Width * scale + 2, h = bounds.Height * scale + 2;
            matrix.Matrix33 = alpha / 255f;
            attr.SetColorMatrix(matrix);
            var pos = g.Save();
            g.TranslateTransform(x - w / 2, y - h / 2);
            g.ScaleTransform(w / img.Width, h / img.Height);
            g.DrawImage(img, new Rectangle(0, 0, img.Width, img.Height), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, attr);
            g.Restore(pos);
            return;
        }

        var state = g.Save();
        g.TranslateTransform(x, y);
        g.ScaleTransform(scale, scale);
        g.TranslateTransform(-bounds.Left - bounds.Width / 2, -bounds.Top - bounds.Height / 2);
        Color violet = Color.FromArgb(alpha, 215, 145, 255), white = Color.FromArgb(alpha, 250, 249, 255);
        if (progress <= 0 || progress >= 1)
        {
            using (var paint = new SolidBrush(progress >= 1 ? violet : white))
                g.FillPath(paint, a.path);
        }
        else
        {
            float soft = Math.Min(10 / scale, bounds.Width * .2f);
            float pos = bounds.Left + (bounds.Width + soft) * (float)progress - soft;
            using (var paint = new LinearGradientBrush(new PointF(bounds.Left - 3, 0), new PointF(bounds.Right + 3, 0), violet, white))
            {
                float left = (Math.Max(bounds.Left - 1, pos) - bounds.Left + 3) / (bounds.Width + 6);
                float right = (Math.Min(bounds.Right + 1, pos + soft) - bounds.Left + 3) / (bounds.Width + 6);
                paint.InterpolationColors = new ColorBlend
                {
                    Colors = new[]
                    {
                        violet,
                        violet,
                        white,
                        white
                    },
                    Positions = new[]
                    {
                        0f,
                        left,
                        right,
                        1f
                    }
                };
                g.FillPath(paint, a.path);
            }
        }

        g.Restore(state);
    }

    void Layer(Graphics g, List<Verse> data, double position, int active, double sec, double duration, int height, double alpha, bool focusOnly)
    {
        float step = height / 11.7f, s = Math.Min(1, step / 52);
        g.InterpolationMode = InterpolationMode.Bilinear;
        if (!focusOnly)
        {
            g.Clear(Color.Transparent);
            if (alpha > 0)
            {
                var st = g.Save();
                g.TranslateTransform(0, height * .5f);
                g.ScaleTransform(1, (float)Math.Max(.01, alpha));
                Aurora.Pulse(g, 150, 0, 161, step * 1.32, true);
                Aurora.Pulse(g, 90, 1, 98, step * .75, false);
                g.Restore(st);
            }
        }

        int pivot = (int)Math.Round(position);
        for (int i = Math.Max(0, pivot - 6); i <= Math.Min(data.Count - 1, pivot + 6); i++)
        {
            Verse v = data[i];
            if (String.IsNullOrWhiteSpace(v.text))
                continue;
            double d = i - position, u = Math.Abs(d), weight = Math.Pow(Math.Max(0, 1 - u), 2);
            if (u >= 5.55)
                continue;
            double outer = Math.Min(1, u / 5.53);
            float y = height * .5f + step * (float)(d * .946 + .32 * Math.Tanh(d));
            float x = (float)(169 - 94 * outer * outer);
            float size = s * (float)(23 - 10 * outer + 8 * weight);
            float width = Math.Min(318, 2 * (x - 8));
            int opacity = (int)(alpha * (35 + 211 * Math.Pow(1 - outer, 1.13) + 8 * weight) * Math.Min(1, 2 * (5.55 - u)));
            double f = u >= 1 ? 0 : 1 - u * u * (3 - 2 * u);
            if (i != active && i != active - 1)
                f = 0;
            bool focus = focusOnly;
            opacity = (int)(opacity * (focus ? f : 1 - f));
            if (opacity <= 0)
                continue;
            double progress = focus ? v.Progress(sec, Verse.Finish(data, i, duration)) : 0;
            bool dual = !String.IsNullOrWhiteSpace(v.translation) && u < 2.8;
            bool split = focus && !dual && v.text.Length > 13 && Get(v.text, true).bounds.Width * size / 36 > width * 1.35;
            if (split)
            {
                int mid = v.text.Length / 2, space = v.text.LastIndexOf(' ', mid);
                if (space > mid / 2)
                    mid = space;
                if (char.IsLowSurrogate(v.text[mid]))
                    mid++;
                mid = Math.Max(1, Math.Min(v.text.Length - 1, mid));
                double cut = mid / (double)v.text.Length;
                Text(g, v.text.Substring(0, mid), x, y - step * .23f, size * .8f, width, opacity, true, Math.Min(1, progress / cut));
                Text(g, v.text.Substring(mid).Trim(), x, y + step * .23f, size * .8f, width, opacity, true, Math.Max(0, (progress - cut) / (1 - cut)));
            }
            else
            {
                Text(g, v.text, x, y - (dual ? step * .14f : 0), size, width, opacity, focus, progress);
                if (dual)
                    Text(g, v.translation, x, y + step * .30f, size * .55f, width, opacity * 3 / 4, false, 0);
            }
        }
    }

    void Paint(Bitmap target, List<Verse> data, double position, int active, double sec, double length, double alpha, bool moving)
    {
        int height = target.Height;
        sharp = !moving;
        if (data != last)
        {
            Clear();
            last = data;
        }

        using (var g = Glass.G(target))
        {
            if (!moving && alpha == 1 && Math.Abs(active - position) < .00001)
            {
                if (still == null || still.Height != height)
                {
                    if (still != null)
                        still.Dispose();
                    still = Glass.Canvas(Center.Width, height);
                    stillIndex = -1;
                }

                if (stillIndex != active)
                {
                    using (var back = Glass.G(still))
                        Layer(back, data, position, active, sec, length, height, alpha, false);
                    stillIndex = active;
                }

                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImageUnscaled(still, 0, 0);
                g.CompositingMode = CompositingMode.SourceOver;
            }
            else
                Layer(g, data, position, active, sec, length, height, alpha, false);
            Layer(g, data, position, active, sec, length, height, alpha, true);
        }

        NeedsFinal = moving || (active >= 0 && sec < Verse.Finish(data, active, length));
    }

    public void Draw(Pane view, List<Verse> data, double position, int active, double sec, double duration, int height, double alpha, bool moving)
    {
        Paint(view.Surface(Center.Width, height), data, position, active, sec, duration, alpha, moving);
        view.Present();
    }

    public Bitmap Render(List<Verse> data, double position, double sec, int height, double alpha)
    {
        var bmp = Glass.Canvas(Center.Width, height);
        Paint(bmp, data, position, (int)Math.Round(position), sec, 0, alpha, false);
        return bmp;
    }

    public void Dispose()
    {
        Clear();
        attr.Dispose();
    }
}
