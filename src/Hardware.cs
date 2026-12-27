using System;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;

sealed class Hardware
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
    void Read()
    {
        int gpu = -1, t = -1;
        string mem = "—";
        try
        {
            if (nvmlInit_v2() == 0)
                try
                {
                    IntPtr d;
                    uint degrees;
                    Usage u;
                    Capacity m;
                    if (nvmlDeviceGetHandleByIndex_v2(0, out d) == 0)
                    {
                        if (nvmlDeviceGetTemperature(d, 0, out degrees) == 0)
                            t = (int)degrees;
                        if (nvmlDeviceGetUtilizationRates(d, out u) == 0)
                            gpu = (int)u.gpu;
                        if (nvmlDeviceGetMemoryInfo(d, out m) == 0)
                            mem = (m.used / 1073741824d).ToString("0.0") + " / " + (m.total / 1073741824d).ToString("0.#") + " GB";
                    }
                }
                finally
                {
                    nvmlShutdown();
                }
        }
        catch (Exception)
        {
        }

        load = gpu;
        temp = t;
        Memory = mem;
    }

    static string Router()
    {
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up || (adapter.NetworkInterfaceType != NetworkInterfaceType.Ethernet && adapter.NetworkInterfaceType != NetworkInterfaceType.Wireless80211))
                continue;
            foreach (var g in adapter.GetIPProperties().GatewayAddresses)
            {
                var a = g.Address;
                if (a.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
                    continue;
                var b = a.GetAddressBytes();
                if (!(b[0] == 10 || b[0] == 100 && b[1] >= 64 && b[1] <= 127 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] >= 16 && b[1] < 32))
                    continue;
                using (var ping = new Ping())
                {
                    var reply = ping.Send(a, 500);
                    if (reply.Status == IPStatus.Success)
                        return reply.RoundtripTime == 0 ? "< 1 ms" : reply.RoundtripTime + " ms";
                }
            }
        }

        return "—";
    }

    public void Sample()
    {
        if (Interlocked.Exchange(ref busy, 1) != 0)
            return;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                Read();
                Route = Router();
            }
            catch (Exception)
            {
                Route = "—";
            }
            finally
            {
                Interlocked.Exchange(ref busy, 0);
            }
        });
    }
}
