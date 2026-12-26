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
    public readonly float[] hover = new float[32], pressure = new float[32];
    public float search, click;
    public int target = -1, hold = -1;
    public bool over, press;
    public double bend;
    public static float Ease(float value, float goal, float pace)
    {
        float v = value + (goal - value) * pace;
        return Math.Abs(goal - v) < .012f ? goal : v;
    }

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
            bend += dt * .003 * peak;
            changed = true;
        }

        return changed;
    }

    public bool QuietUI
    {
        get
        {
            for (int i = 1; i < hover.Length; i++)
                if (hover[i] != 0 || pressure[i] != 0)
                    return false;
            return true;
        }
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
        for (int i = 0; i < 12; i++)
        {
            double v = lines[i] * .66 + .17 * (lines[Math.Max(i - 1, 0)] + lines[Math.Min(i + 1, 11)]);
            double lo = (lines[0] + lines[1] + lines[2]) / 3;
            float sway = (float)(v * (16 + 10 * Math.Sin(bend + i * .43)) + lo * 6);
            float lift = (float)(v * (15 + 11 * Math.Cos(bend + i * .57)));
            int intensity = Math.Min(120, 15 + i + (int)(v * 97 + hover[22] * 12));
            using (var pen = new Pen(Color.FromArgb(intensity, Glass.mint), .84f + (float)v * .52f))
                g.DrawBezier(pen, 170 + i * 7, 176, 178 + sway, 209 + i * 4 - lift, 321 - i * 2 - sway * .66f, 161 + i * 9 + sway, 330, 228 + i * 6 - lift * .7f);
        }
    }

    public void Feedback(Graphics g, bool expanded)
    {
        for (int id = 1; id < 31; id++)
        {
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
                        r = new Rectangle(25, 193, 286, 124);
                        rad = 18;
                        break;
                    case 2:
                    case 3:
                    case 4:
                        r = new Rectangle(74 + 69 * (id - 2), 335, 50, 50);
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
