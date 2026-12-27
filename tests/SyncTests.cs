using System;
using System.IO;
using System.Collections.Generic;

static class SyncTests
{
    static void Expect(bool ok, string name)
    {
        if (!ok)
            throw new Exception(name);
        Console.WriteLine("OK " + name);
    }

    public static void Run(string root)
    {
        var c = new LyricClock();
        double previous = 0, maxStep = 0, maxError = 0;
        for (int i = 0; i < 220; i++)
        {
            double t = i * 1.024, actual = 32.87 + t;
            double value = c.Observe(Math.Floor(actual), t, true, i > 0);
            if (i > 0)
                maxStep = Math.Max(maxStep, Math.Abs(value - previous - 1.024));
            if (i > 44)
                maxError = Math.Max(maxError, Math.Abs(value - actual));
            previous = value;
        }

        Expect(maxStep <= .16 && maxError < .06, "whole-second playback, including two-second jumps");
        Expect(Math.Abs(c.Observe(25, 230, true, true) - 25.5) < .001, "seek reanchors without trailing animation");
        Expect(c.Observe(17.234, 231, false, true) == 17.234, "fractional player timestamps unchanged");
        Expect(c.Observe(0, 232, true, false) == 0, "new track resets timing");
        var lines = Lyrics.Parse("[00:01]One\n[00:04]Two\n[00:04.3]Three\n[00:08]\n[00:10]Four");
        double cursor = LyricTiming.Cursor(lines, 0, 3.91, true);
        Expect(cursor > .5 && cursor < 1 && lines[1].Progress(3.91, 4.3) == 0, "preroll without early tint");
        Expect(LyricTiming.Cursor(lines, LyricTiming.Index(lines, 4), 4, true) == 1, "centered on timestamp");
        Expect(LyricTiming.Cursor(lines, 1, 4.15, true) == 1 && LyricTiming.Index(lines, 4.31) == 2, "short phrase boundaries");
        Expect(LyricTiming.Cursor(lines, 2, 7.92, true) == 2 && LyricTiming.Index(lines, .95) == -1, "silence and lead-in");
        Expect(LyricTiming.Cursor(lines, 0, 3.95, false) == 0, "disabled effects");
        LyricTiming.Save(root, "track1", 600);
        Expect(LyricTiming.Load(root, "track1") == 600 && LyricTiming.Load(root, "track2") == 0, "per-track adjustment");
        LyricTiming.Save(root, "track1", 0);
        Expect(LyricTiming.Load(root, "track1") == 0, "restore automatic timing");
    }
}
