using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Web.Script.Serialization;

sealed class LaunchItem
{
    public string Name { get; set; }
    public string Target { get; set; }
    public string ProcessName { get; set; }
    public int Delay { get; set; }
    public int Wait { get; set; }
    public bool Main { get; set; }
    public bool Minimize { get; set; }

    public LaunchItem()
    {
        Delay = 1;
        ProcessName = "";
    }

    public static LaunchItem FileItem(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        var e = new LaunchItem
        {
            Name = name,
            Target = path
        };
        if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            e.ProcessName = name;
        if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                string target = shell.CreateShortcut(path).TargetPath;
                if (!String.IsNullOrEmpty(target))
                    e.ProcessName = Path.GetFileNameWithoutExtension(target);
            }
            catch (Exception)
            {
            }
        }

        if (path.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                if (new FileInfo(path).Length <= 32768 && Array.Exists(File.ReadAllLines(path), line => System.Text.RegularExpressions.Regex.IsMatch(line.Trim(), @"(?i)^URL=steam://(?:rungameid|run)/730(?:/|$)")))
                    e.ProcessName = "cs2";
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return e;
    }

    public bool MatchesProcess(string actual)
    {
        if (String.IsNullOrWhiteSpace(actual) || String.IsNullOrEmpty(ProcessName))
            return false;
        foreach (var raw in ProcessName.Split('|'))
        {
            var n = raw.Trim();
            if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                n = n.Substring(0, n.Length - 4);
            if (String.Equals(n, actual, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    public bool Alive()
    {
        if (String.IsNullOrWhiteSpace(ProcessName))
            return false;
        foreach (string raw in ProcessName.Split('|'))
        {
            string name = raw.Trim();
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - 4);
            if (name.Length == 0)
                continue;
            try
            {
                var processes = Process.GetProcessesByName(name);
                foreach (var proc in processes)
                    proc.Dispose();
                if (processes.Length > 0)
                    return true;
            }
            catch (Exception)
            {
            }
        }

        return false;
    }

    public void Start()
    {
        ProcessStartInfo pi;
        if (Target.StartsWith("app:", StringComparison.Ordinal))
        {
            string id = Target.Substring(4);
            if (!System.Text.RegularExpressions.Regex.IsMatch(id, @"^[a-zA-Z0-9_.-]+![a-zA-Z0-9_.-]+$"))
                throw new IOException("应用 ID 不正确");
            pi = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), @"shell:AppsFolder\" + id);
        }
        else
        {
            if (!File.Exists(Target))
                throw new FileNotFoundException("找不到程序，请右键编辑启动项。", Target);
            pi = new ProcessStartInfo(Target)
            {
                WorkingDirectory = Path.GetDirectoryName(Target)
            };
        }

        pi.UseShellExecute = true;
        if (Minimize)
            pi.WindowStyle = ProcessWindowStyle.Minimized;
        using (var proc = Process.Start(pi))
        {
        }
    }
}

sealed class LaunchPlan
{
    public string Name { get; set; }
    public string Icon { get; set; }
    public bool Skip { get; set; }
    public bool Return { get; set; }
    public List<LaunchItem> Steps { get; set; }

    public LaunchPlan()
    {
        Steps = new List<LaunchItem>();
        Skip = true;
        Icon = "◈";
    }

    public LaunchPlan Copy()
    {
        var js = new JavaScriptSerializer();
        return js.Deserialize<LaunchPlan>(js.Serialize(this));
    }
}

sealed class Studio
{
    public bool Gaming { get; set; }
    public string[] Leisure { get; set; }
    public string[] Games { get; set; }
    public LaunchPlan[] Plans { get; set; }

    public Studio()
    {
        Leisure = new string[8];
        Games = new[]
        {
            "Steam",
            "UU加速器",
            "TeamSpeak 3 Client",
            "Ubisoft Connect",
            "KOOK",
            "Epic Games Launcher",
            "Riot Client",
            "WeGame"
        };
        Plans = new[]
        {
            new LaunchPlan
            {
                Name = "干活",
                Icon = "✧"
            },
            new LaunchPlan
            {
                Name = "游戏方案 1"
            },
            new LaunchPlan
            {
                Name = "游戏方案 2"
            }
        };
    }

    public static Studio Load(string file)
    {
        try
        {
            var data = new JavaScriptSerializer().Deserialize<Studio>(File.ReadAllText(file));
            if (data.Plans.Length == 3 && data.Games.Length == 8 && Array.TrueForAll(data.Plans, x => x != null && x.Steps != null))
                return data;
        }
        catch (Exception)
        {
        }

        return new Studio();
    }

    public void Save(string file)
    {
        string temp = file + "." + Guid.NewGuid().ToString("N");
        File.WriteAllText(temp, new JavaScriptSerializer().Serialize(this));
        if (File.Exists(file))
            File.Replace(temp, file, null);
        else
            File.Move(temp, file);
    }
}

// The runner is driven by the UI timer so a wait never blocks desktop controls.
sealed class Runner
{
    public LaunchPlan plan;
    public int index, failed;
    public string status = "";
    public bool Running
    {
        get
        {
            return plan != null;
        }
    }

    public Action<LaunchItem> launch = x => x.Start();
    public Func<LaunchItem, bool> alive = x => x.Alive();
    public Func<string, bool> confirm = name => MessageBox.Show("继续启动后续项目？", name, MessageBoxButtons.OKCancel) == DialogResult.OK;
    long next, deadline;
    LaunchItem waiting;
    bool confirming;
    public void Begin(LaunchPlan p)
    {
        if (Running)
            return;
        plan = p;
        index = failed = 0;
        next = 0;
        waiting = null;
        status = "准备启动 · " + p.Name;
    }

    public void Cancel()
    {
        plan = null;
        status = "已取消后续启动";
    }

    public void Tick(long now)
    {
        if (!Running || confirming || now < next)
            return;
        if (waiting != null)
        {
            if (waiting.Wait == 1 && !alive(waiting))
            {
                if (now < deadline)
                {
                    status = "等待进程 · " + waiting.Name;
                    next = now + 350;
                    return;
                }

                status = "等待超时 · " + waiting.Name;
                plan = null;
                return;
            }

            if (waiting.Wait == 2)
            {
                confirming = true;
                bool ok = false;
                try
                {
                    ok = confirm(waiting.Name);
                }
                finally
                {
                    confirming = false;
                }

                if (!ok)
                {
                    Cancel();
                    return;
                }
            }

            waiting = null;
        }

        if (index >= plan.Steps.Count)
        {
            status = failed == 0 ? "已完成 · " + plan.Name : "有 " + failed + " 项未启动，右键检查配置";
            plan = null;
            return;
        }

        var e = plan.Steps[index++];
        try
        {
            if (plan.Skip && alive(e))
            {
                status = "已在运行 · " + e.Name;
                next = now + 320;
                return;
            }

            launch(e);
            status = "正在启动 · " + e.Name;
            next = now + Math.Max(350, Math.Min(120, e.Delay) * 1000);
            if (e.Wait != 0)
            {
                waiting = e;
                deadline = next + 60000;
            }
        }
        catch (Exception)
        {
            status = "无法启动 · " + e.Name;
            failed++;
            next = now + 1350;
        }
    }
}
