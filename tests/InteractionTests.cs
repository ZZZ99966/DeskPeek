using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

static class InteractionTests
{
    static void Until(Func<bool> condition, string label)
    {
        var timer = Stopwatch.StartNew();
        do
        {
            Application.DoEvents();
            System.Threading.Thread.Sleep(12);
        }
        while (!condition() && timer.ElapsedMilliseconds < 2400);
        if (!condition())
            throw new Exception(label);
        Console.WriteLine("OK " + label);
    }

    public static void Check(string root, List<Entry> entries)
    {
        using (var p = new SearchPanel(() =>
        {
        }, Path.Combine(root, "selection.txt"))
        {
            preview = true
        }

        )
        {
            p.SetEntries(entries);
            p.Cabinet(new Point(0, 0), 0);
            p.Mark(0, Keys.None, false);
            p.Mark(3, Keys.Shift, false);
            p.Mark(2, Keys.Control, false);
            p.Mark(1, Keys.None, true);
            if (p.Selection(null).Count != 3)
                throw new Exception("selection");
            p.Mark(1, Keys.None, false);
            if (p.Selection(null).Count != 1)
                throw new Exception("collapse selection");
            p.Dismiss();
            Console.WriteLine("OK ctrl / shift / drag selection");
        }

        using (var host = new Form())
        using (var music = new Music(host, () =>
        {
        }))
        using (var lyrics = new LyricView(host, music, root))
        {
            Directory.CreateDirectory(lyrics.Folder);
            File.WriteAllText(Path.Combine(lyrics.Folder, "Test - Midnight.lrc"), "[00:00]First\n[00:05]Second");
            music.HasSession = true;
            music.Title = "Midnight";
            music.Singer = "Test";
            music.Source = "AppleMusic.exe";
            music.Length = 180;
            music.ReadAt = DateTime.UtcNow;
            music.Position = 2;
            lyrics.Place(host.Handle, true);
            Until(() => !lyrics.Showing, "idle leaves no lyric window");
            music.Playing = true;
            lyrics.Update();
            Until(() => lyrics.Showing, "local playback shows transparent lyrics");
            music.Playing = false;
            lyrics.Update();
            Until(() => !lyrics.Showing, "pause fades out");
            music.Playing = true;
            music.Position = 12;
            lyrics.Update();
            Until(() => lyrics.Showing, "seek and resume");
            music.Title = "Missing";
            music.Source = "QQMusic.exe";
            lyrics.Update();
            Until(() => !lyrics.Showing, "switch player without lyrics");
        }
    }
}
