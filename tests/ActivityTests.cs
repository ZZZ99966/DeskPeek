using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

// Compiled only by test.cmd. Provide visibility inputs without taking focus
// or starting an actual game. Keep all user settings out of these fixtures.
sealed partial class DesktopWidgets
{
    static void AssertActivity(bool ok, string message)
    {
        if (!ok)
            throw new Exception(message);
        Console.WriteLine("OK " + message);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern int GetWindowLong(IntPtr hwnd, int index);

    internal void CheckActivity(string root)
    {
        var point = new Point(696, 16);
        AssertActivity(SearchZone(point, 0, false).Contains(960, 0) && !SearchZone(point, 0, false).Contains(960, 100), "top edge target without catching other areas");
        var fade = new SearchReveal();
        fade.Step(0, true, false, true);
        fade.Step(22, false, false, true);
        AssertActivity(fade.Amount == 0, "ignore transient crossing");
        for (int t=30; t<400; t+=10) fade.Step(t, true, false, true);
        AssertActivity(fade.Amount == 1 && !fade.Moving, "reveal settles");
        for (int t=400; t<550; t+=10) fade.Step(t, false, false, true);
        AssertActivity(fade.Amount == 1, "leave grace period");
        for (int t=550; t<680; t+=10) fade.Step(t, false, false, true);
        var middle = fade.Amount;
        fade.Step(680, true, false, true);
        AssertActivity(middle > 0 && middle < 1 && fade.Amount > middle && fade.Amount - middle < .06, "smooth mid-fade reversal");
        for (int t=690; t<1350; t+=10) fade.Step(t, false, false, true);
        AssertActivity(fade.Amount == 0 && !fade.Moving, "fully invisible and settled");
        fade.Step(1350, false, true, false);
        AssertActivity(fade.Amount == 1, "instant pinned state with effects disabled");
#if WIN11
        CheckWindows11();
#endif
        var display = new Rectangle(0, 0, 1920, 1080);
        AssertActivity(Covers(display, display) && Covers(display, new Rectangle(-8, -8, 1936, 1096)), "fullscreen and borderless bounds");
        AssertActivity(!Covers(display, new Rectangle(0, 0, 1920, 1050)) && !Covers(display, new Rectangle(1920, 0, 1920, 1080)), "other display and maximized window");
        AssertActivity(Hardware.LocalGateway(System.Net.IPAddress.Parse("192.168.1.1")) && !Hardware.LocalGateway(System.Net.IPAddress.Parse("203.0.113.1")) && !Hardware.LocalGateway(System.Net.IPAddress.IPv6Loopback), "only probe local IPv4 gateways");
        var url = Path.Combine(root, "game.url");
        File.WriteAllText(url, "[InternetShortcut]\r\nURL=steam://rungameid/730\r\n");
        var game = LaunchItem.FileItem(url);
        AssertActivity(game.MatchesProcess("CS2") && !game.MatchesProcess("steam"), "recognize CS2 by Steam ID");
        File.WriteAllText(url, "[InternetShortcut]\r\nURL=steam://rungameid/7301");
        AssertActivity(LaunchItem.FileItem(url).ProcessName == "", "ignore lookalike app ID");
        var other = new LaunchItem
        {
            ProcessName = "R6.exe|RainbowSix_DX11"
        };
        AssertActivity(other.MatchesProcess("r6") && other.MatchesProcess("rainbowsix_dx11"), "process aliases");
        center.sample = true;
        center.game = false;
        center.expanded = true;
        DrawSide();
        ApplyVisibility(host.Handle, false, false, false);
        AssertActivity(resting && !animation.Enabled && !drift.Enabled && !ticker.Enabled && center.media.Suspended && !center.game, "rest from leisure, preserve layout");
        asleepAt -= 5000;
        ApplyVisibility(host.Handle, false, false, false);
        AssertActivity(trimmed && controls == null, "drop hidden render caches");
        // Use a hidden local form, without attaching to the real desktop.
        parent = host.Handle;
        ApplyVisibility(IntPtr.Zero, true, true, false);
        AssertActivity(!resting && controls != null && !center.media.Suspended && ticker.Enabled && drift.Enabled == effectsOn, "recreate render caches on wake");
        bar.Place(parent, new Point(16, 0));
        AssertActivity((GetWindowLong(bar.Handle, -16) & 0x10000000) == 0, "search starts hidden at HWND level");
        reveal.Step(0, false, true, false);
        DrawBar();
        AssertActivity((GetWindowLong(bar.Handle, -16) & 0x10000000) != 0 && bar.Opacity == 255, "layered search is visible on demand");
        reveal.Step(20, false, false, false);
        reveal.Step(300, false, false, false);
        DrawBar();
        bar.Place(parent, new Point(16, 0));
        AssertActivity((GetWindowLong(bar.Handle, -16) & 0x10000000) == 0 && bar.Opacity == 0, "invisible bar remains click-through after placement");
        center.game = true;
        center.mix = 1;
        ApplyVisibility(IntPtr.Zero, false, false, false);
        AssertActivity(resting && center.game && !drift.Enabled, "covered game dashboard sleeps without recognized game");
        ApplyVisibility(IntPtr.Zero, true, false, false);
        AssertActivity(!resting && center.game && nextHardware == 0, "partial visibility wakes without polling hidden GPU panel");
        ApplyVisibility(host.Handle, false, false, false);
        AssertActivity(resting && center.game, "fullscreen preserves game layout");
    }
}
