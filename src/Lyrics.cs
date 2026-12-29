using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Web.Script.Serialization;

sealed class Verse
{
    public double at;
    public string text, translation;
    public List<double> times;
    public List<int> spans;
    public double Progress(double time, double end = double.NaN)
    {
        if (text.Length == 0 || time < at)
            return 0;
        if (double.IsNaN(end) || end <= at)
            end = at + 4;
        if (time >= end)
            return 1;
        if (times != null && times.Count > 0 && spans != null && spans.Count == times.Count)
        {
            int i = times.FindLastIndex(x => x <= time);
            if (i < 0)
                return 0;
            bool more = i + 1 < times.Count;
            double t0 = times[i], t1 = more ? times[i + 1] : end;
            double a = spans[i], b = more ? spans[i + 1] : text.Length;
            if (t1 > t0 && a >= 0 && a <= b && b <= text.Length)
                return Math.Min(1, (a + (b - a) * Math.Min(1, (time - t0) / (t1 - t0))) / text.Length);
        }

        return Math.Min(1, Math.Max(0, (time - at) / (end - at)));
    }

    public static double Finish(List<Verse> lines, int index, double length)
    {
        var v = lines[index];
        if (index + 1 < lines.Count)
            return lines[index + 1].at;
        if (length > v.at)
            return length;
        return v.at + 4;
    }
}

static class Lyrics
{
    static readonly Regex tags = new Regex(@"\[(\d{1,3}):(\d{2})(?:[.:](\d{1,3}))?\]");
    static readonly Regex words = new Regex(@"<(\d{1,3}):(\d{2})(?:[.:](\d{1,3}))?>");
    static double Stamp(Match m)
    {
        return int.Parse(m.Groups[1].Value) * 60 + int.Parse(m.Groups[2].Value) + int.Parse(m.Groups[3].Value.PadRight(3, '0')) * .001;
    }

    public static List<Verse> Parse(string content)
    {
        var result = new SortedDictionary<int, Verse>();
        if (String.IsNullOrEmpty(content) || content.Length > 1000000)
            return new List<Verse>();
        var offset = Regex.Match(content, @"(?i)\[offset:\s*([-+]?\d{1,7})\s*\]");
        int ms = offset.Success ? int.Parse(offset.Groups[1].Value) : 0;
        foreach (string row in content.Split('\n'))
        {
            if (row.Length > 2048 || result.Count > 4000)
                continue;
            var stamp = tags.Matches(row);
            if (stamp.Count == 0)
                continue;
            string raw = tags.Replace(row, "").Trim();
            string text = words.Replace(raw, "").Trim();
            if (text.Length > 420)
                continue;
            foreach (Match m in stamp)
            {
                int key = (int)Math.Round(Stamp(m) * 1000) - ms;
                Verse old;
                if (result.TryGetValue(key, out old) && old.text.Length > 0)
                {
                    if (old.text != text && text.Length > 0)
                        old.translation = text;
                    continue;
                }

                var line = new Verse
                {
                    at = key * .001,
                    text = text
                };
                int removed = 0;
                foreach (Match word in words.Matches(raw))
                {
                    if (line.times == null)
                    {
                        line.times = new List<double>();
                        line.spans = new List<int>();
                    }

                    line.spans.Add(word.Index - removed);
                    line.times.Add(Stamp(word) - ms * .001);
                    removed += word.Length;
                }

                result[key] = line;
            }
        }

        return new List<Verse>(result.Values);
    }

    static string Normalize(string s)
    {
        return Regex.Replace((s ?? "").ToLowerInvariant(), @"[\s\p{P}\p{S}]", "");
    }

    public static List<Verse> Local(string folder, string title, string artist)
    {
        string t = Normalize(title), a = Normalize(artist);
        if (t.Length == 0)
            return null;
        foreach (string dir in new[]
        {
            folder,
            Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)
        }

        )
        {
            if (!Directory.Exists(dir))
                continue;
            try
            {
                string fallback = null;
                foreach (var p in Directory.EnumerateFiles(dir, "*.lrc"))
                {
                    string k = Normalize(Path.GetFileNameWithoutExtension(p));
                    if (k == t)
                        fallback = p;
                    if (k == a + t || k == t + a)
                    {
                        fallback = p;
                        break;
                    }
                }

                if (fallback == null || new FileInfo(fallback).Length > 1000000)
                    continue;
                string data;
                try
                {
                    data = File.ReadAllText(fallback, new UTF8Encoding(false, true));
                }
                catch (DecoderFallbackException)
                {
                    data = File.ReadAllText(fallback, Encoding.GetEncoding(936));
                }

                var l = Parse(data);
                if (l.Exists(v => v.text.Length > 0))
                    return l;
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return null;
    }

    public static bool Supported(string source)
    {
#if WIN11
        if (PlayerChoice.Known(source) != "") return true;
#endif
        return Regex.IsMatch(source ?? "", @"(?i)(applemusic|spotify|cloudmusic|qqmusic|kugou|kuwo|zunemusic|musicbee|foobar2000|aimp|lx-music|yesplaymusic|potplayer|wmplayer|microsoft\.media\.player)");
    }

    internal sealed class Record
    {
        public string trackName { get; set; }
        public string artistName { get; set; }
        public string syncedLyrics { get; set; }
        public double duration { get; set; }
    }

#if WIN11
    internal static Record ChooseTimed(Record[] rows, string title, string artist)
    {
        string name = Normalize(title), performer = Normalize(artist);
        if (rows == null || name.Length == 0 || performer.Length == 0) return null;
        return Array.Find(rows, x => x != null && !String.IsNullOrWhiteSpace(x.syncedLyrics) &&
            Normalize(x.trackName) == name && Normalize(x.artistName) == performer);
    }
#endif

    public static List<Verse> Online(string title, string by, double duration)
    {
        bool unknown = false;
#if WIN11
        unknown = duration == 0;
#endif
        if (String.IsNullOrWhiteSpace(title) || String.IsNullOrWhiteSpace(by) || (!unknown && duration < 4) || duration > 3600 || title.Length > 160 || by.Length > 160 || by == "系统媒体")
            return null;
        string artist = Regex.Split(by, @"\s+[—–]\s+")[0].Trim();
        string url = "https://lrclib.net/api/get?artist_name=" + Uri.EscapeDataString(artist) + "&track_name=" + Uri.EscapeDataString(title) + "&duration=" + Math.Round(duration).ToString(CultureInfo.InvariantCulture);
#if WIN11
        if (unknown)
            url = "https://lrclib.net/api/search?artist_name=" + Uri.EscapeDataString(artist) + "&track_name=" + Uri.EscapeDataString(title);
#endif
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.UserAgent = "DeskPeek/2.2 (https://github.com/ZZZ99966/DeskPeek)";
        request.Timeout = request.ReadWriteTimeout = 5500;
        request.AllowAutoRedirect = false;
        request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
        using (var response = request.GetResponse())
        using (var reader = new StreamReader(response.GetResponseStream()))
        {
            var bytes = new char[1024 * 1024];
            int length = reader.ReadBlock(bytes, 0, bytes.Length);
            if (length >= bytes.Length)
                return null;
            var json = new string(bytes, 0, length);
            var parser = new JavaScriptSerializer();
#if WIN11
            var r = unknown ? ChooseTimed(parser.Deserialize<Record[]>(json), title, artist) : parser.Deserialize<Record>(json);
#else
            var r = parser.Deserialize<Record>(json);
#endif
            if (r == null || (!unknown && Math.Abs(r.duration - duration) > 3) || String.IsNullOrWhiteSpace(r.syncedLyrics))
                return null;
            var lines = Parse(r.syncedLyrics);
            return lines.Exists(l => l.text.Length > 0) ? lines : null;
        }
    }
}
