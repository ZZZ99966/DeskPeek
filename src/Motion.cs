using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;

// All motion parameters are normalized. No animated transport clock or random data.
sealed class Motion
{
    public readonly double[] lines = new double[12];
    readonly double[] read = new double[12];
    public readonly float[] hover = new float[40], pressure = new float[40];
    public float search, click;
    public int target = -1, hold = -1;
    public bool over, press;
    public double bend;
    public static float Ease(float value, float goal, float pace)
    {
        float v = value + (goal - value) * pace;
        return Math.Abs(goal - v) < .012f ? goal : v;
    }

    public bool feedbackChanged;
    public bool Step(Spectrum spectrum, bool active, bool smooth, double dt, out bool searchChanged)
    {
        bool changed = false;
        float rise = smooth ? (float)(1 - Math.Exp(-dt / 50)) : 1;
        float fall = smooth ? (float)(1 - Math.Exp(-dt / 75)) : 1;
        float old = search, down = click;
        search = Ease(search, over ? 1 : 0, over ? rise : fall);
        click = Ease(click, press ? 1 : 0, rise);
        searchChanged = old != search || down != click;
        for (int i = 1; i < hover.Length; i++)
        {
            float h = hover[i], d = pressure[i];
            hover[i] = Ease(h, i == target ? 1 : 0, i == target ? rise : fall);
            pressure[i] = Ease(d, i == hold ? 1 : 0, rise);
            if (hover[i] != h || pressure[i] != d)
                changed = true;
        }

        feedbackChanged = changed;
        if (active)
            spectrum.CopyTo(read);
        double peak = 0;
        for (int i = 0; i < 12; i++)
        {
            double was = lines[i], v = active ? read[i] : 0;
            double next = was + (v - was) * (1 - Math.Exp(-dt / (v > was ? 35 : 105)));
            if (next < .004)
                next = 0;
            if (Math.Abs(was - next) > .001 || next == 0 && was != 0)
                changed = true;
            lines[i] = next;
            peak = Math.Max(peak, next);
        }

        if (peak > .012)
        {
            bend += dt * (.00115 + .0038 * peak);
            changed = true;
        }

        return changed;
    }

    public bool Settled
    {
        get
        {
            if ((search != 0 && search != 1) || click != 0)
                return false;
            for (int i = 0; i < 12; i++)
                if (lines[i] != 0)
                    return false;
            for (int i = 1; i < hover.Length; i++)
                if (pressure[i] != 0 || (hover[i] != 0 && hover[i] != 1))
                    return false;
            return true;
        }
    }

    public void Waves(Graphics g)
    {
        // Frequency maps left to right. Interpolate neighboring FFT bands and use
        // their energy to drive a continuous travelling ribbon, not a timer loop.
        const int count = 112;
        double peak = 0, bass = (lines[0] + lines[1] + lines[2]) / 3;
        for (int i = 0; i < 12; i++)
            peak = Math.Max(peak, lines[i]);
        double energy = Math.Sqrt(peak);
        double t = bend;
        var state = g.Save();
        g.InterpolationMode = InterpolationMode.Bilinear;
        if (energy > .01)
        {
            Aurora.Pulse(g, 150 + 48 * Math.Sin(t), 290, 110, 15 + energy * 14, false);
            Aurora.Pulse(g, 213 + 26 * Math.Cos(t), 290, 79, 11 + energy * 14, true);
        }

        var pts = new PointF[count + 1];
        var a = new double[count + 1];
        var b = new double[count + 1];
        var rest = new double[count + 1];
        for (int j = 0; j <= count; j++)
        {
            double u = j / (double)count;
            double index = u * 11;
            int k = Math.Min(10, (int)index);
            double f = index - k;
            f = f * f * (3 - 2 * f);
            double v = Math.Sqrt(lines[k] * (1 - f) + lines[k + 1] * f);
            double mask = Math.Sin(Math.PI * u);
            double amp = mask * (3.2 + v * 14 + energy * 3.2 + bass * 2);
            double angle = u * 10.7;
            rest[j] = 2.4 * Math.Sin(angle - .6) * mask;
            a[j] = amp * (.73 * Math.Sin(angle - t) + .25 * Math.Sin(19 * u - t * 1.53 + .8));
            b[j] = amp * (.73 * Math.Sin(angle - t + 2.35) + .26 * Math.Sin(22 * u - t * .84));
        }

        for (int i = 0; i < 12; i++)
        {
            double layer = i / 11d;
            for (int j = 0; j <= count; j++)
            {
                double u = j / (double)count;
                double y = rest[j] + a[j] * (1 - layer) + b[j] * layer + Math.Sin(Math.PI * u) * Math.Sin(layer * Math.PI) * (2 + energy * 3) * Math.Cos(u * 14 + layer * 3 - t);
                pts[j] = new PointF(31 + j * 274f / count, 290 + (float)y);
            }

            int alpha = (int)((i == 0 || i == 11 ? 120 : 37) + energy * (i == 0 || i == 11 ? 114 : 64) + hover[22] * 14);
            using (var brush = new LinearGradientBrush(new Point(30, 0), new Point(306, 0), Glass.mint, Glass.bright))
            {
                brush.InterpolationColors = new ColorBlend
                {
                    Positions = new[]
                    {
                        0f,
                        .19f,
                        .46f,
                        .76f,
                        1f
                    },
                    Colors = new[]
                    {
                        Color.FromArgb(0, 132, 107, 255),
                        Color.FromArgb(alpha, 154, 119, 255),
                        Color.FromArgb(alpha, 232, 192, 255),
                        Color.FromArgb(alpha, 218, 104, 255),
                        Color.FromArgb(0, 174, 99, 255)
                    }
                };
                using (var pen = new Pen(brush, i == 0 || i == 11 ? 1.32f : .83f))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, pts);
                }

                // A narrow travelling highlight, advancing only with band energy.
                if ((i == 0 || i == 11) && energy > .03)
                {
                    double pos = (.132 * t + (i == 0 ? 0 : .55)) % 1;
                    int spot = (int)(pos * count);
                    double fade = Math.Sin(Math.PI * pos) * energy;
                    Aurora.Pulse(g, pts[spot].X, pts[spot].Y, 26 * fade + 1, 6 * fade + 1, true);
                    using (var beam = new LinearGradientBrush(new PointF(pts[spot].X - 32, 0), new PointF(pts[spot].X + 32, 0), Color.Transparent, Color.Transparent))
                    {
                        var white = Color.FromArgb((int)(198 * fade), 250, 231, 255);
                        beam.InterpolationColors = new ColorBlend
                        {
                            Positions = new[]
                            {
                                0f,
                                .5f,
                                1f
                            },
                            Colors = new[]
                            {
                                Color.FromArgb(0, white),
                                white,
                                Color.FromArgb(0, white)
                            }
                        };
                        using (var trace = new Pen(beam, 1.15f))
                        {
                            int start = Math.Max(0, spot - 12), end = Math.Min(count, spot + 12);
                            var portion = new PointF[end - start + 1];
                            Array.Copy(pts, start, portion, 0, portion.Length);
                            g.DrawLines(trace, portion);
                        }
                    }
                }
            }
        }

        g.Restore(state);
    }

    public void Feedback(Graphics g, bool expanded)
    {
        for (int id = 1; id < 31; id++)
        {
            if (expanded && (id >= 2 && id <= 6 || id >= 20 && id <= 26))
                continue;
            float h = hover[id], down = pressure[id];
            if (h + down < .01f)
                continue;
            Rectangle r;
            int rad = 15;
            if (!expanded)
            {
                if (id != 1)
                    continue;
                r = new Rectangle(3, 3, 329, 57);
                rad = 26;
            }
            else if (id >= 10 && id < 18)
            {
                int k = id - 10;
                r = new Rectangle(26 + k % 4 * 76, 509 + k / 4 * 82, 56, 54);
                rad = 17;
            }
            else if (id >= 27)
                r = new Rectangle(22 + (id - 27) * 76, 937, 64, 71);
            else
                switch (id)
                {
                    case 1:
                        r = new Rectangle(134, 6, 68, 15);
                        rad = 7;
                        break;
                    case 18:
                        r = new Rectangle(13, 22, 181, 74);
                        break;
                    case 19:
                        r = new Rectangle(202, 22, 120, 74);
                        break;
                    case 20:
                    case 21:
                        r = new Rectangle(17 + (id - 20) * 156, 106, 146, 62);
                        rad = 19;
                        break;
                    case 22:
                        r = new Rectangle(25, 193, 286, 120);
                        rad = 18;
                        break;
                    case 2:
                    case 3:
                    case 4:
                        r = new Rectangle(74 + 69 * (id - 2), 341, 50, 50);
                        rad = 25;
                        break;
                    case 5:
                        r = new Rectangle(25, 399, 36, 36);
                        rad = 18;
                        break;
                    case 6:
                        r = new Rectangle(61, 399, 200, 36);
                        rad = 18;
                        break;
                    case 23:
                        r = new Rectangle(262, 399, 48, 36);
                        break;
                    case 7:
                        r = new Rectangle(264, 469, 56, 30);
                        break;
                    case 24:
                    case 25:
                        r = new Rectangle(17 + 156 * (id - 24), 726, 146, 102);
                        rad = 18;
                        break;
                    case 26:
                        r = new Rectangle(17, 840, 302, 77);
                        rad = 18;
                        break;
                    default:
                        continue;
                }

            int inset = (int)Math.Round(3 * (1 - h) + 2 * down);
            r.Inflate(-inset, -inset);
            using (var path = Theme.Round(r, Math.Min(Math.Min(r.Height, r.Width), 2 * rad)))
            using (var brush = new SolidBrush(Color.FromArgb((int)(10 * h + 27 * down), Glass.mint)))
            using (var pen = new Pen(Color.FromArgb((int)(86 * h + 60 * down), Glass.mint), 1.05f))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
        }
    }
}
