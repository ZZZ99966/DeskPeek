#if WIN11
using System;
using System.Collections.Generic;

sealed partial class DesktopWidgets
{
    static void CheckWindows11()
    {
        AssertActivity(Jump.PlayerLabel("") != "Apple Music" || PlayerChoice.Idle == "Apple Music", "no hard-coded fallback");
        AssertActivity(PlayerChoice.Match("网易云音乐") == "cloudmusic" && PlayerChoice.Match("网易云音乐卸载程序") == "" && PlayerChoice.Match("Spotify") == "Spotify", "only exact installed player labels");
        AssertActivity(PlayerChoice.Known("CloudMusic.exe") == "cloudmusic" && PlayerChoice.Known("msedge.exe") == "", "auto detect music app, exclude browser from history");
        AssertActivity(Lyrics.Supported("cloudmusic.exe") && Lyrics.Supported("NetEaseMusic"), "cloud music metadata without duration");
        AssertActivity(Music.Advance(7, 2, true, true) == 9 && Music.Advance(7, 2, false, true) == 7 && Music.Advance(7, 2, true, false) == 0, "play, pause, new track on estimated clock");
        var r1 = new Lyrics.Record { trackName = "Example live", artistName = "sample", syncedLyrics = "[00:02]test" };
        var r2 = new Lyrics.Record { trackName = "Example", artistName = "Sample", syncedLyrics = "[00:01]test" };
        var rows = new[] { r1, r2 };
        AssertActivity(Lyrics.ChooseTimed(rows, "example", "sample") == r2 && Lyrics.ChooseTimed(rows, "example", "another") == null, "durationless strict synced metadata matching");
        var d = new Endpoint.Output { id = "first", level = 0, primary = true, media = true };
        var a = new Endpoint.Output { id = "second", level = 55, signal = .3f };
        var outputs = new List<Endpoint.Output> { d, a };
        AssertActivity(Endpoint.Pick(outputs, null, null) == a, "route past silent default to audible endpoint");
        AssertActivity(Endpoint.Pick(outputs, "first", null) == d, "manual zero remains zero");
        a.signal = 0;
        AssertActivity(Endpoint.Pick(outputs, null, "second") == a && Endpoint.Pick(outputs, null, null) == d, "brief gaps and return to default");
        outputs.Remove(a);
        AssertActivity(Endpoint.Pick(outputs, "second", "second") == d, "device disconnected");
        outputs.Clear();
        AssertActivity(Endpoint.Pick(outputs, null, null) == null, "no endpoints means unavailable");
    }
}
#endif
