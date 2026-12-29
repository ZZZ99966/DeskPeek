#if WIN11
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

// Store only a known player ID as history. A custom executable requires an explicit pick.
static class PlayerChoice
{
    static readonly string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskPeekLite");
    static string Read(string name)
    {
        try { return File.ReadAllText(Path.Combine(root, name)).Trim(); }
        catch (Exception) { return ""; }
    }
    static void Save(string name, string value)
    {
        try
        {
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, name), value);
        }
        catch (Exception) { }
    }
    static volatile string chosen = Read("player-default.txt");
    static volatile string last = Known(Read("player-last.txt"));
    internal static string Known(string source)
    {
        string s = (source ?? "").ToLowerInvariant().Replace(" ", "");
        if (s.Contains("cloudmusic") || s.Contains("网易云音乐") || s.Contains("neteasemusic")) return "cloudmusic";
        if (s.Contains("qqmusic") || s.Contains("qq音乐")) return "QQMusic";
        if (s.Contains("applemusic")) return "AppleMusic";
        if (s.Contains("spotify")) return "Spotify";
        if (s.Contains("kugou") || s.Contains("酷狗音乐")) return "KuGou";
        if (s.Contains("kwmusic") || s.Contains("kuwo") || s.Contains("酷我音乐")) return "KwMusic";
        return "";
    }
    internal static string Name(string id)
    {
        switch (id)
        {
            case "cloudmusic": return "网易云音乐";
            case "QQMusic": return "QQ 音乐";
            case "AppleMusic": return "Apple Music";
            case "Spotify": return "Spotify";
            case "KuGou": return "酷狗音乐";
            case "KwMusic": return "酷我音乐";
            default: return "音乐播放器";
        }
    }
    static bool Custom(string path)
    {
        return path.Length > 3 && path[1] == ':' && path[2] == '\\' &&
            path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path);
    }
    public static string Idle
    {
        get { return Custom(chosen) ? Path.GetFileNameWithoutExtension(chosen) : Name(chosen == "" ? last : chosen); }
    }
    public static void Remember(string source)
    {
        string id = Known(source);
        if (id == "" || id == last) return;
        last = id;
        Save("player-last.txt", id);
    }
    static bool Active(Session s)
    {
        try { return s != null && s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; }
        catch (Exception) { return false; }
    }
    public static Session Select(GlobalSystemMediaTransportControlsSessionManager manager, Session current)
    {
        if (Active(current) && Lyrics.Supported(current.SourceAppUserModelId)) return current;
        Session paused = null;
        foreach (var s in manager.GetSessions())
        {
            if (!Lyrics.Supported(s.SourceAppUserModelId)) continue;
            if (Active(s)) return s;
            string prefer = chosen == "" ? last : chosen;
            if (paused == null || (prefer != "" && Known(s.SourceAppUserModelId) == prefer)) paused = s;
        }
        if (Active(current)) return current;
        if (chosen != "" && (paused == null || Known(paused.SourceAppUserModelId) != chosen)) return null;
        if (paused == null && last != "" && current != null && Known(current.SourceAppUserModelId) == "") return null;
        return paused ?? current;
    }

    // Enumerate registered launch targets only on menu open or explicit launch.
    // No shell:AppsFolder fallback to an unverified package ID.
    internal static string Match(string label)
    {
        string k = (label ?? "").Replace(" ", "").ToLowerInvariant();
        switch (k)
        {
            case "网易云音乐": case "neteasecloudmusic": case "cloudmusic": return "cloudmusic";
            case "qq音乐": case "qqmusic": return "QQMusic";
            case "applemusic": case "apple音乐": return "AppleMusic";
            case "spotify": case "spotifymusic": return "Spotify";
            case "酷狗音乐": return "KuGou";
            case "酷我音乐": return "KwMusic";
            default: return "";
        }
    }
    static volatile Dictionary<string, string> installed;
    public static void Prepare()
    {
        System.Threading.ThreadPool.QueueUserWorkItem(_ => installed = Installed());
    }
    internal static Dictionary<string, string> Installed()
    {
        var result = new Dictionary<string, string>();
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            dynamic folder = shell.NameSpace("shell:AppsFolder");
            foreach (dynamic item in folder.Items())
            {
                string id = Match((string)item.Name);
                if (id != "" && !result.ContainsKey(id)) result.Add(id, (string)item.Path);
            }
        }
        catch (Exception) { }
        return result;
    }
    static void Set(string id)
    {
        chosen = id;
        Save("player-default.txt", id);
    }
    static string Pick()
    {
        using (var dialog = new OpenFileDialog { Title = "选择音乐播放器", Filter = "播放器程序 (*.exe)|*.exe", RestoreDirectory = true })
        {
            if (dialog.ShowDialog() != DialogResult.OK || !Custom(dialog.FileName)) return "";
            Set(dialog.FileName);
            return chosen;
        }
    }
    public static void Menu(ContextMenuStrip strip)
    {
        var list = new ToolStripMenuItem("默认播放器");
        list.DropDownItems.Add("自动识别");
        list.DropDownOpening += (s,e) =>
        {
            while (list.DropDownItems.Count > 0) { var old = list.DropDownItems[0]; list.DropDownItems.RemoveAt(0); old.Dispose(); }
            list.DropDownItems.Add(new ToolStripMenuItem("自动识别", null, (a,b) => Set("")) { Checked = chosen == "" });
            foreach (var id in (installed ?? Installed()).Keys)
            {
                string key = id;
                list.DropDownItems.Add(new ToolStripMenuItem(Name(key), null, (a,b) => Set(key)) { Checked = chosen == key });
            }
            list.DropDownItems.Add(new ToolStripMenuItem(Custom(chosen) ? Idle + " · 更换…" : "选择程序…", null, (a,b) => Pick()) { Checked = Custom(chosen) });
        };
        strip.Items.Add(list);
    }
    public static void Open(string source, List<Entry> entries)
    {
        string id = Known(source);
        if (Custom(chosen) && (source == "" || id != "" && id == Known(chosen)))
        {
            Process.Start(chosen);
            return;
        }
        var apps = installed ?? Installed();
        var shortcuts = new Dictionary<string, string>();
        foreach (var e in entries)
        {
            string k = Match(e.name);
            if (k != "" && e.group == 1 && e.path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && File.Exists(e.path))
                shortcuts[k] = e.path;
        }
        var order = new List<string> { id, chosen, last };
        order.AddRange(apps.Keys);
        order.AddRange(shortcuts.Keys);
        foreach (var k in order)
        {
            if (k == "" || (id != "" && k != id)) continue;
            if (apps.ContainsKey(k))
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                dynamic item = shell.NameSpace("shell:AppsFolder").ParseName(apps[k]);
                if (item != null && Match((string)item.Name) == k)
                {
                    item.InvokeVerb();
                    return;
                }
            }
            if (shortcuts.ContainsKey(k)) { Process.Start(shortcuts[k]); return; }
        }
        string picked = Pick();
        if (picked != "") Process.Start(picked);
    }
}
#endif
