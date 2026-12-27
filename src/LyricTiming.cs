using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

// Apple Music on Windows exposes whole-second positions. Each timestamp
// constrains the phase of the playback clock to a one-second interval.
// Intersect those constraints instead of following their sawtooth error.
sealed class LyricClock
{
    bool locked;
    double lower, upper, previous, last;
    public double Observe(double supplied, double sampleTime, bool coarse, bool continuous)
    {
        if (!coarse)
        {
            locked = false;
            return supplied;
        }

        double elapsed = sampleTime - last;
        last = sampleTime;
        double lo = supplied, hi = supplied + 1;
        if (locked && continuous && elapsed >= 0 && elapsed < 6)
        {
            // Allow modest clock skew and timestamp jitter between samples.
            double margin = elapsed * .002;
            double a = Math.Max(lo - .018, lower + elapsed - margin);
            double b = Math.Min(hi + .018, upper + elapsed + margin);
            if (a <= b)
            {
                lower = a;
                upper = b;
                double expect = previous + elapsed;
                double adjustment = (a + b) * .5 - expect;
                double limit = elapsed * .15;
                previous = expect + Math.Max(-limit, Math.Min(limit, adjustment));
                return previous;
            }
        }

        locked = true;
        lower = lo;
        upper = hi;
        previous = supplied + (supplied < 1 ? 0 : .5);
        return previous;
    }
}

static class LyricTiming
{
    // Roll into the next line before its first syllable. Colour remains tied
    // to its own timestamp, independent of the visual scroll.
    public static double Cursor(List<Verse> lines, int index, double seconds, bool smooth)
    {
        if (index < 0 || !smooth || index + 1 >= lines.Count)
            return index;
        Verse here = lines[index], next = lines[index + 1];
        if (here.text.Length == 0 || next.text.Length == 0)
            return index;
        double window = Math.Min(.245, (next.at - here.at) * .4);
        if (window <= 0 || seconds <= next.at - window)
            return index;
        double t = Math.Max(0, Math.Min(1, 1 - (next.at - seconds) / window));
        return index + t * t * (3 - 2 * t);
    }

    public static int Index(List<Verse> lines, double seconds)
    {
        int lo = 0, hi = lines.Count;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (lines[mid].at <= seconds)
                lo = mid + 1;
            else
                hi = mid;
        }

        return lo - 1;
    }

    static string FileName(string root, string key)
    {
        using (var hash = SHA256.Create())
        {
            var id = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(key))).Replace("-", "");
            return Path.Combine(root, "LyricOffsets", id + ".txt");
        }
    }

    public static int Load(string root, string key)
    {
        try
        {
            int ms;
            var file = FileName(root, key);
            if (File.Exists(file) && int.TryParse(File.ReadAllText(file), out ms) && Math.Abs((long)ms) <= 5000)
                return ms;
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        return 0;
    }

    public static void Save(string root, string key, int ms)
    {
        if (String.IsNullOrEmpty(key))
            return;
        var file = FileName(root, key);
        if (ms == 0)
        {
            if (File.Exists(file))
                File.Delete(file);
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, ms.ToString());
    }
}
