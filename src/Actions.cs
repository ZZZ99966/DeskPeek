using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;

static class Jump
{
    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr w);
    [DllImport("user32.dll")]
    static extern bool ShowWindowAsync(IntPtr w, int action);
    [DllImport("user32.dll")]
    static extern void keybd_event(byte k, byte sc, int f, UIntPtr ext);
    public const string Apple = "AppleInc.AppleMusicWin_nzyj5cx40ttqa!App";
    public const string Clock = "Microsoft.WindowsAlarms_8wekyb3d8bbwe!App";
    static string Normal(string source)
    {
#if WIN11
        string known = PlayerChoice.Known(source);
        if (known != "") return known;
#endif
        string key = (source ?? "").ToLowerInvariant();
        if (key.Contains("applemusic"))
            return "AppleMusic";
        if (key.Contains("msedge"))
            return "msedge";
        if (key.Contains("chrome"))
            return "chrome";
        if (key.Contains("qqmusic"))
            return "QQMusic";
        if (key.Contains("spotify"))
            return "Spotify";
        if (key.Contains("bilibili"))
            return "bilibili";
        if (key.Contains("zunemusic"))
            return "Microsoft.Media.Player";
        if (key.Contains("cloudmusic"))
            return "cloudmusic";
        if (key.Contains("firefox"))
            return "firefox";
        return Path.GetFileNameWithoutExtension(key);
    }

    public static string PlayerLabel(string source)
    {
#if WIN11
        if (String.IsNullOrEmpty(source)) return PlayerChoice.Idle;
        if (PlayerChoice.Known(source) != "") return PlayerChoice.Name(PlayerChoice.Known(source));
#endif
        string s = Normal(source);
        switch (s)
        {
            case "AppleMusic":
                return "Apple Music";
            case "msedge":
                return "Microsoft Edge";
            case "chrome":
                return "Chrome";
            case "QQMusic":
                return "QQ 音乐";
            case "cloudmusic":
                return "网易云音乐";
            case "Spotify":
                return "Spotify";
            case "bilibili":
                return "哔哩哔哩";
            case "firefox":
                return "Firefox";
            case "":
                return "Apple Music";
            default:
                return "系统媒体";
        }
    }

    static void Run(string path, string arg = "")
    {
        Process.Start(new ProcessStartInfo(path, arg) { UseShellExecute = true });
    }

    static string Exe(string app)
    {
        return Path.Combine(Environment.SystemDirectory, app + ".exe");
    }

    static void App(string id)
    {
        Run(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), @"shell:AppsFolder\" + id);
    }

    public static IntPtr PlayerHandle(string source)
    {
        if (String.IsNullOrWhiteSpace(source))
            return IntPtr.Zero;
        foreach (var p in Process.GetProcessesByName(Normal(source)))
        {
            try
            {
                using (p)
                {
                    var h = p.MainWindowHandle;
                    if (h != IntPtr.Zero)
                        return h;
                }
            }
            catch (InvalidOperationException)
            {
            }
        }

        return IntPtr.Zero;
    }

    public static void Player(string source, List<Entry> entries)
    {
        var handle = PlayerHandle(source);
        if (handle != IntPtr.Zero)
        {
            if (IsIconic(handle))
                ShowWindowAsync(handle, 9);
            if (Native.SetForegroundWindow(handle) || Native.GetForegroundWindow() == handle)
                return;
        }

        string n = Normal(source);
#if WIN11
        if (n == "" || PlayerChoice.Known(source) != "")
        {
            PlayerChoice.Open(source ?? "", entries);
            return;
        }
#else
        if (n == "" || n == "AppleMusic")
        {
            App(Apple);
            return;
        }

#endif
        string title = n == "QQMusic" ? "QQ音乐" : n == "msedge" ? "Microsoft Edge" : n == "chrome" ? "Google Chrome" : n == "cloudmusic" ? "网易云音乐" : n == "bilibili" ? "哔哩哔哩" : n;
        var entry = entries.Find(e => e.group == 1 && String.Equals(e.name, title, StringComparison.OrdinalIgnoreCase));
        if (entry != null)
        {
            Run(entry.path);
            return;
        }

        if (n == "Microsoft.Media.Player")
        {
            App("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic");
            return;
        }

#if !WIN11
        if (System.Text.RegularExpressions.Regex.IsMatch(source ?? "", @"^[A-Za-z0-9_.-]+_[A-Za-z0-9]+![A-Za-z0-9_.-]+$"))
        {
            App(source);
            return;
        }

#endif
        if (handle == IntPtr.Zero)
            MessageBox.Show("此播放器未提供可切换的窗口。请从任务栏打开。", "桌面速览");
    }

    public static void Go(int id, Music m, List<Entry> entries)
    {
        try
        {
            switch (id)
            {
                case 18:
                    App(Clock);
                    break;
                case 19:
                    keybd_event(0x5B, 0, 1, UIntPtr.Zero);
                    keybd_event(0x12, 0, 0, UIntPtr.Zero);
                    keybd_event(0x44, 0, 0, UIntPtr.Zero);
                    keybd_event(0x44, 0, 2, UIntPtr.Zero);
                    keybd_event(0x12, 0, 2, UIntPtr.Zero);
                    keybd_event(0x5B, 0, 3, UIntPtr.Zero);
                    break;
                case 20:
                    Run("ms-settings:network-status");
                    break;
                case 21:
                    Run("ms-settings:batterysaver");
                    break;
                case 22:
                    Player(m.Source, entries);
                    break;
                case 23:
                    Run("ms-settings:sound");
                    break;
                case 24:
                    Run(Exe("Taskmgr"));
                    break;
                case 25:
                    Run(Exe("resmon"));
                    break;
                case 26:
                    Run("ms-settings:storagesense");
                    break;
                case 27:
                    Run(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "shell:Downloads");
                    break;
                case 28:
                    Run(Exe("calc"));
                    break;
                case 29:
                    Run(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "shell:RecycleBinFolder");
                    break;
                case 30:
                    Run("ms-settings:");
                    break;
                case 31:
                    Run("ms-settings:dateandtime");
                    break;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "无法打开");
        }
    }
}
