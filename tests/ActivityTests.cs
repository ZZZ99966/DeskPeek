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

    internal void CheckActivity(string root)
    {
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
