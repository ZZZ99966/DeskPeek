#if WIN11
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static partial class Endpoint
{
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Collection
    {
        void Count(out uint count);
        void Item(uint index, out Device device);
    }
    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Meter { void Peak(out float value); }

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey { public Guid format; public uint id; }
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    struct Value { [FieldOffset(0)] public ushort type; [FieldOffset(8)] public IntPtr text; }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface PropertyStore
    {
        void Count();
        void Key();
        void Get(ref PropertyKey key, out Value value);
    }
    [DllImport("ole32.dll")]
    static extern int PropVariantClear(ref Value value);

    internal sealed class Output
    {
        public string id, label;
        public bool primary, media, muted;
        public int level;
        public float signal;
    }
    static void Release(object obj)
    {
        if (obj != null && Marshal.IsComObject(obj)) Marshal.ReleaseComObject(obj);
    }
    static string Label(Device d)
    {
        PropertyStore props = null;
        Value value = new Value();
        try
        {
            var key = new PropertyKey { format = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), id = 14 };
            d.Properties(0, out props);
            props.Get(ref key, out value);
            if (value.type == 31) return Marshal.PtrToStringUni(value.text);
        }
        catch (Exception) { }
        finally { PropVariantClear(ref value); Release(props); }
        return "音频输出";
    }
    static string Default(Enumerator services, int role)
    {
        Device d = null;
        try
        {
            services.GetDefaultAudioEndpoint(0, role, out d);
            string id;
            d.Id(out id);
            return id;
        }
        catch (Exception) { return null; }
        finally { Release(d); }
    }
    static void Read(Device d, Output row, int change)
    {
        object api = null;
        try
        {
            var id = typeof(Volume).GUID;
            d.Activate(ref id, 23, IntPtr.Zero, out api);
            var vol = (Volume)api;
            Guid context = Guid.Empty;
            vol.GetMute(out row.muted);
            if (change == -2) vol.SetMute(!row.muted, ref context);
            if (change >= 0)
            {
                vol.SetScalar(Math.Min(100, change) / 100f, ref context);
                if (change > 0 && row.muted) vol.SetMute(false, ref context);
            }
            float scalar;
            vol.GetScalar(out scalar);
            vol.GetMute(out row.muted);
            if (!(scalar >= 0 && scalar <= 1)) throw new InvalidOperationException();
            row.level = (int)Math.Round(scalar * 100);
        }
        finally { Release(api); }
    }

    internal static List<Output> Scan()
    {
        var result = new List<Output>();
        Enumerator services = null;
        Collection devices = null;
        try
        {
            services = (Enumerator)new Devices();
            string main = Default(services, 0), music = Default(services, 1);
            services.ListOutputs(0, 1, out devices);
            uint count;
            devices.Count(out count);
            for (uint i = 0; i < count; i++)
            {
                Device d = null;
                object meter = null;
                try
                {
                    devices.Item(i, out d);
                    string id;
                    d.Id(out id);
                    var row = new Output { id = id, label = Label(d) ?? "音频输出", primary = id == main, media = id == music };
                    Read(d, row, -1);
                    result.Add(row);
                    if (count > 1)
                    {
                        Guid iid = typeof(Meter).GUID;
                        d.Activate(ref iid, 23, IntPtr.Zero, out meter);
                        ((Meter)meter).Peak(out row.signal);
                    }
                }
                catch (Exception) { }
                finally { Release(meter); Release(d); }
            }
        }
        catch (Exception) { }
        finally { Release(devices); Release(services); }
        return result;
    }

    // An active audio stream wins over a silent default. With no signal, keep the
    // last live route briefly across quiet passages. Never write while probing.
    internal static Output Pick(List<Output> list, string preferred, string previous)
    {
        var pinned = list.Find(x => x.id == preferred);
        if (pinned != null) return pinned;
        var normal = list.Find(x => x.primary) ?? list.Find(x => x.media);
        var old = list.Find(x => x.id == previous);
        Predicate<Output> audible = x => x != null && !x.muted && x.level > 0 && x.signal > .00001f;
        if (audible(normal)) return normal;
        if (audible(old)) return old;
        var playing = list.Find(audible);
        return playing ?? old ?? normal ?? (list.Count == 1 ? list[0] : null);
    }

    public static volatile string Current;
    static string preferred, priorDefault;
    static int hold, revision;
    static bool busy;
    static List<Output> latest = new List<Output>();

    public static void Poll(Control host, Action changed)
    {
        if (busy) return;
        busy = true;
        int serial = revision;
        System.Threading.ThreadPool.QueueUserWorkItem(_ =>
        {
            var rows = Scan();
            try
            {
                host.BeginInvoke((Action)(() =>
                {
                    busy = false;
                    if (serial != revision) return;
                    latest = rows;
                    var main = rows.Find(x => x.primary);
                    string key = main == null ? null : main.id;
                    if (priorDefault != key) hold = 0;
                    priorDefault = key;
                    var next = Pick(rows, preferred, hold > 0 ? Current : null);
                    hold = next != null && next.signal > .00001f && next.level > 0 && !next.muted ? 5 : Math.Max(0, hold - 1);
                    Current = next == null ? null : next.id;
                    Level = next == null ? -1 : next.level;
                    Muted = next != null && next.muted;
                    changed();
                }));
            }
            catch (InvalidOperationException) { busy = false; }
        });
    }

    // Keep gestures bound to the endpoint shown, even if a new one appears.
    public static void Update(int change)
    {
        string id = Current;
        if (id == null || change == -1) return;
        revision++;
        Enumerator services = null;
        Device device = null;
        try
        {
            services = (Enumerator)new Devices();
            services.ById(id, out device);
            var item = new Output();
            Read(device, item, change);
            Level = item.level;
            Muted = item.muted;
            hold = 5;
        }
        catch (Exception) { Level = -1; Current = null; Muted = false; }
        finally { Release(device); Release(services); }
    }
    static void Set(string id, Action refresh)
    {
        preferred = id;
        hold = 0;
        revision++;
        Current = null;
        Level = -1;
        refresh();
    }
    public static void Menu(ContextMenuStrip strip, Action refresh)
    {
        var list = new ToolStripMenuItem("音量控制设备");
        list.DropDownItems.Add("自动识别");
        list.DropDownOpening += (s,e) =>
        {
            while (list.DropDownItems.Count != 0)
            {
                var child = list.DropDownItems[0];
                list.DropDownItems.RemoveAt(0);
                child.Dispose();
            }
            list.DropDownItems.Add(new ToolStripMenuItem("自动识别", null, (a,b) => Set(null, refresh)) { Checked = preferred == null });
            foreach (var output in latest)
            {
                var row = output;
                string text = row.label.Replace("&", "&&") + (Current == row.id ? "  ·  当前" : "");
                list.DropDownItems.Add(new ToolStripMenuItem(text, null, (a,b) => Set(row.id, refresh)) { Checked = row.id == preferred });
            }
        };
        strip.Items.Add(list);
    }
}
#endif
