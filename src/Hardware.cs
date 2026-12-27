using System;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;

sealed class Hardware : IDisposable
{
    public volatile int load = -1, temp = -1;
    public volatile string Memory = "—", Route = "—";
    public string Temp
    {
        get
        {
            return temp < 0 ? "—" : temp + " °C";
        }
    }

    int busy;
    struct Usage
    {
        public uint gpu, mem;
    }

    struct Capacity
    {
        public ulong total, free, used;
    }

    const string lib = "nvml.dll";
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(lib)]
    static extern int nvmlInit_v2();
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(lib)]
    static extern int nvmlShutdown();
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(lib)]
    static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(lib)]
    static extern int nvmlDeviceGetTemperature(IntPtr device, int kind, out uint value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(lib)]
    static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out Usage value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(lib)]
    static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out Capacity value);
    // Native handles belong to a single background worker. A hidden dashboard
    // relinquishes its NVML reference, including when a read is already in flight.
    IntPtr device;
    bool initialized;
    DateTime retry, nextRoute;
    readonly object gate = new object ();
    volatile bool wanted;
    bool closed;
    void Release()
    {
        device = IntPtr.Zero;
        if (!initialized)
            return;
        initialized = false;
        try
        {
            nvmlShutdown();
        }
        catch (Exception)
        {
        }
    }

    void Read()
    {
        if (device == IntPtr.Zero && DateTime.UtcNow < retry)
            return;
        int gpu = -1, t = -1;
        string mem = "—";
        try
        {
            if (device == IntPtr.Zero)
            {
                retry = DateTime.UtcNow.AddSeconds(45);
                initialized = nvmlInit_v2() == 0;
                if (!initialized || nvmlDeviceGetHandleByIndex_v2(0, out device) != 0)
                {
                    Release();
                    return;
                }
            }

            uint degrees;
            Usage u;
            Capacity m;
            if (nvmlDeviceGetTemperature(device, 0, out degrees) == 0)
                t = (int)degrees;
            if (nvmlDeviceGetUtilizationRates(device, out u) == 0)
                gpu = (int)u.gpu;
            if (nvmlDeviceGetMemoryInfo(device, out m) == 0)
                mem = (m.used / 1073741824d).ToString("0.0") + " / " + (m.total / 1073741824d).ToString("0.#") + " GB";
            if (gpu < 0 && t < 0 && mem == "—")
            {
                Release();
                retry = DateTime.UtcNow.AddSeconds(10);
            }
            else
                retry = DateTime.MinValue;
        }
        catch (Exception)
        {
            Release();
            retry = DateTime.UtcNow.AddSeconds(45);
        }

        load = gpu;
        temp = t;
        Memory = mem;
    }

    // MIB_IPFORWARDTABLE contains a DWORD count followed by fixed-size IPv4
    // rows. Query the default routes directly instead of enumerating every
    // interface's addresses and configuration on every sample.
    [StructLayout(LayoutKind.Sequential)]
    struct RouteRow
    {
        public uint destination, mask, policy, hop, index, type, protocol, age, asn, metric, m2, m3, m4, m5;
    }

    [DllImport("iphlpapi.dll")]
    static extern uint GetIpForwardTable(IntPtr rows, ref int bytes, bool sorted);
    internal static bool LocalGateway(System.Net.IPAddress ip)
    {
        var b = ip.GetAddressBytes();
        return b.Length == 4 && (b[0] == 10 || b[0] == 100 && b[1] >= 64 && b[1] <= 127 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] >= 16 && b[1] < 32);
    }

    static System.Net.IPAddress Gateway()
    {
        int bytes = 0;
        if (GetIpForwardTable(IntPtr.Zero, ref bytes, false) != 122 || bytes < 4 || bytes > 4194304)
            return null;
        int capacity = bytes;
        IntPtr table = Marshal.AllocHGlobal(bytes);
        try
        {
            if (GetIpForwardTable(table, ref bytes, false) != 0)
                return null;
            int size = Marshal.SizeOf(typeof(RouteRow)), count = Marshal.ReadInt32(table);
            if (count < 0 || count > (capacity - 4) / size)
                return null;
            System.Net.IPAddress best = null;
            uint metric = uint.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var row = (RouteRow)Marshal.PtrToStructure(IntPtr.Add(table, 4 + size * i), typeof(RouteRow));
                if (row.destination != 0 || row.mask != 0 || row.type != 4 || row.metric >= metric)
                    continue;
                var address = new System.Net.IPAddress(BitConverter.GetBytes(row.hop));
                if (!LocalGateway(address))
                    continue;
                best = address;
                metric = row.metric;
            }

            return best;
        }
        finally
        {
            Marshal.FreeHGlobal(table);
        }
    }

    static string Router()
    {
        var gateway = Gateway();
        if (gateway != null)
            using (var ping = new Ping())
            {
                var reply = ping.Send(gateway, 500);
                if (reply.Status == IPStatus.Success)
                    return reply.RoundtripTime == 0 ? "< 1 ms" : reply.RoundtripTime + " ms";
            }

        return "—";
    }

    public void Sample()
    {
        Request(true, false);
    }

    public void Pause()
    {
        Request(false, false);
    }

    public void Dispose()
    {
        Request(false, true);
    }

    void Request(bool active, bool dispose)
    {
        lock (gate)
        {
            if (closed)
                return;
            closed = dispose;
            if (!active && !wanted)
                return;
            wanted = active;
            if (busy != 0)
                return;
            busy = 1;
            ThreadPool.QueueUserWorkItem(Work);
        }
    }

    void Work(object ignored)
    {
        for (;;)
        {
            bool read = wanted;
            if (read)
            {
                Read();
                if (wanted && DateTime.UtcNow >= nextRoute)
                {
                    nextRoute = DateTime.UtcNow.AddSeconds(2);
                    try
                    {
                        Route = Router();
                    }
                    catch (Exception)
                    {
                        Route = "—";
                    }
                }
            }
            else
                Release();
            lock (gate)
            {
                if (wanted != read)
                    continue;
                busy = 0;
                return;
            }
        }
    }
}
