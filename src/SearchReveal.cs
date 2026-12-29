using System;
using System.Drawing;
using System.Windows.Forms;

// One reversible playhead keeps both the glow and the label continuous on re-entry.
sealed class SearchReveal
{
    double phase;
    long previous = -1, entered = -1, departed = -1;
    bool showing;
    public bool Moving { get { return showing ? phase < 1 : phase > 0; } }
    public double Amount { get { return phase * phase * (3 - 2 * phase); } }

    public void Step(long now, bool hot, bool pinned, bool motion)
    {
        double elapsed = previous < 0 ? 0 : Math.Max(0, now - previous);
        previous = now;
        if (hot || pinned)
        {
            departed = -1;
            if (entered < 0) entered = now;
            if (pinned || phase > 0 || now - entered >= 36) showing = true;
        }
        else
        {
            entered = -1;
            if (departed < 0) departed = now;
            if (now - departed >= 150) showing = false;
        }
        if (!motion) phase = showing ? 1 : 0;
        else phase = Math.Min(1, Math.Max(0, phase + Math.Min(42, elapsed) / (showing ? 300 : -325)));
    }
}

sealed partial class DesktopWidgets
{
    readonly Timer edgeWatch = new Timer { Interval = 28 };
    readonly FrameTimer edgeFrames = new FrameTimer();
    SearchReveal reveal = new SearchReveal();
    bool menuOpen;
    static Rectangle SearchZone(Point location, int top, bool expanded)
    {
        int extra = expanded ? 13 : 0;
        return Rectangle.FromLTRB(location.X - extra, top, location.X + Theme.W + extra, location.Y + Theme.H + extra);
    }

    bool AtEdge()
    {
        var point = Cursor.Position;
        if (!SearchZone(location, location.Y - Aurora.Pad, reveal.Amount > 0).Contains(point)) return false;
        // Only a desktop hit may trigger a reveal, never another app's title bar.
        IntPtr hit = WindowFromPoint(point);
        return hit != IntPtr.Zero && (hit == bar.Handle || Shell(GetAncestor(hit, 2), GetAncestor(parent, 2)));
    }

    void PollSearch()
    {
        if (ending || resting || parent == IntPtr.Zero) return;
        double old = reveal.Amount;
        reveal.Step(animationClock.ElapsedMilliseconds, AtEdge(), bar.held || menuOpen || progress.Enabled ||
            (picker.Visible && !picker.IsCabinet), effectsOn);
        edgeFrames.Enabled = reveal.Moving;
        if (old != reveal.Amount) DrawBar();
    }

    void SleepSearch()
    {
        edgeWatch.Stop();
        edgeFrames.Stop();
        reveal = new SearchReveal();
        center.fx.over = false;
        bar.Opacity = 0;
    }
}
