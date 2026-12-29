using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;

// WASAPI render loopback. Data stays in memory. No recording or microphone device.
sealed class Spectrum : IDisposable
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class Devices
    {
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Enumerator
    {
        void Skip();
        void GetDefaultAudioEndpoint(int flow, int role, out Device endpoint);
#if WIN11
        void ById([MarshalAs(UnmanagedType.LPWStr)] string id, out Device endpoint);
#endif
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Device
    {
        void Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.Interface)] out Client client);
        void OpenPropertyStore();
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Client
    {
        void Initialize(int mode, int flags, long duration, long periodicity, IntPtr format, IntPtr session);
        void BufferSize();
        void StreamLatency();
        void Padding();
        void FormatSupported();
        void GetMixFormat(out IntPtr format);
        void Period();
        void Start();
        void Stop();
        void Reset();
        void SetEvent();
        void GetService(ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out Capture stream);
    }

    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Capture
    {
        void GetBuffer(out IntPtr data, out uint frames, out uint flags, IntPtr position, IntPtr time);
        void ReleaseBuffer(uint frames);
        void GetNextPacketSize(out uint frames);
    }

    const int N = 2048;
    readonly double[] samples = new double[N], real = new double[N], imag = new double[N], window = new double[N], cos = new double[N / 2], sin = new double[N / 2];
    readonly int[] permutation = new int[N];
    readonly double[] bands = new double[12];
    readonly object gate = new object ();
    volatile bool enabled, finishing;
    public volatile bool Opened;
    public volatile int packets;
    int tail;
    System.Threading.Thread worker;
    readonly System.Threading.AutoResetEvent wake = new System.Threading.AutoResetEvent(false);
    public Spectrum()
    {
        for (int i = 0; i < N; i++)
        {
            window[i] = .5 - .5 * Math.Cos(2 * Math.PI * i / (N - 1));
            int j = 0;
            for (int k = 1; k < N; k *= 2)
                j = (j << 1) + ((i & k) == 0 ? 0 : 1);
            permutation[i] = j;
        }

        for (int i = 0; i < N / 2; i++)
        {
            cos[i] = Math.Cos(2 * Math.PI * i / N);
            sin[i] = -Math.Sin(2 * Math.PI * i / N);
        }
    }

    void Push(double sample)
    {
        samples[tail] = sample;
        tail = (tail + 1) & (N - 1);
    }

    void Transform(int rate)
    {
        for (int i = 0; i < N; i++)
        {
            int j = permutation[i];
            real[j] = samples[(i + tail) & (N - 1)] * window[i];
            imag[j] = 0;
        }

        for (int span = 2; span <= N; span *= 2)
        {
            int step = N / span, half = span / 2;
            for (int offset = 0; offset < N; offset += span)
            {
                for (int k = 0; k < half; k++)
                {
                    int u = offset + k, v = u + half, t = k * step;
                    double r = cos[t] * real[v] - sin[t] * imag[v], b = cos[t] * imag[v] + sin[t] * real[v];
                    real[v] = real[u] - r;
                    imag[v] = imag[u] - b;
                    real[u] += r;
                    imag[u] += b;
                }
            }
        }

        lock (gate)
        {
            int lo = Math.Max(1, (int)Math.Round(42.0 * N / rate));
            for (int i = 0; i < 12; i++)
            {
                int hi = Math.Min(N / 2, Math.Max(lo + 1, (int)Math.Round(42 * Math.Pow(310, (i + 1) / 12.0) * N / rate)));
                double sum = 0;
                for (int k = lo; k < hi; k++)
                    sum += real[k] * real[k] + imag[k] * imag[k];
                double magnitude = Math.Sqrt(sum) * 4 / N;
                // A soft response at low levels and a faster attack than release.
                double level = Math.Min(1, Math.Log(1 + Math.Max(0, magnitude - .0004) * (27 + 4 * i)) / 2.6);
                bands[i] += (level - bands[i]) * (level > bands[i] ? .78 : .27);
                lo = hi;
            }
        }
    }

    public void CopyTo(double[] output)
    {
        lock (gate)
            Array.Copy(bands, output, 12);
    }

    public static int TestTone(double hz)
    {
        using (var s = new Spectrum())
        {
            for (int i = 0; i < N; i++)
                s.Push(.25 * Math.Sin(2 * Math.PI * hz * i / 48000));
            s.Transform(48000);
            int max = -1;
            double value = .0001;
            for (int i = 0; i < 12; i++)
                if (s.bands[i] > value)
                {
                    value = s.bands[i];
                    max = i;
                }

            return max;
        }
    }

    public void Enable(bool value)
    {
        if (finishing || value == enabled)
            return;
        enabled = value;
        if (worker == null && value)
        {
            worker = new System.Threading.Thread(Run)
            {
                IsBackground = true,
                Name = "DeskPeek spectrum"
            };
            worker.SetApartmentState(System.Threading.ApartmentState.MTA);
            worker.Start();
        }

        wake.Set();
    }

    void Run()
    {
        while (!finishing)
        {
            if (!enabled)
            {
                wake.WaitOne(1200);
                continue;
            }

            try
            {
                Stream();
            }
            catch (Exception)
            {
                if (enabled && !finishing)
                    wake.WaitOne(2500);
            }
            finally
            {
                Opened = false;
                lock (gate)
                    Array.Clear(bands, 0, 12);
                Array.Clear(samples, 0, N);
                Array.Clear(real, 0, N);
                Array.Clear(imag, 0, N);
            }
        }
    }

    static void Free(object x)
    {
        if (x != null)
            Marshal.ReleaseComObject(x);
    }

    void Stream()
    {
        Enumerator devices = null;
        Device output = null;
        Client client = null;
        Capture stream = null;
        IntPtr format = IntPtr.Zero;
        bool started = false;
        byte[] bytes = new byte[32768];
        try
        {
            devices = (Enumerator)new Devices();
#if WIN11
            string selectedOutput = Endpoint.Current;
            if (selectedOutput != null) devices.ById(selectedOutput, out output);
            else
#endif
                devices.GetDefaultAudioEndpoint(0, 1, out output);
            string endpoint;
            output.GetId(out endpoint);
            Guid iid = typeof(Client).GUID;
            output.Activate(ref iid, 23, IntPtr.Zero, out client);
            client.GetMixFormat(out format);
            int tag = (ushort)Marshal.ReadInt16(format), channels = Marshal.ReadInt16(format, 2), rate = Marshal.ReadInt32(format, 4);
            int stride = Marshal.ReadInt16(format, 12), bits = Marshal.ReadInt16(format, 14);
            if (tag == 65534 && Marshal.ReadInt16(format, 16) >= 22)
                tag = Marshal.ReadInt32(format, 24);
            if (channels < 1 || rate < 8000 || stride < channels * (bits / 8) || !((tag == 3 && bits == 32) || (tag == 1 && (bits == 16 || bits == 24 || bits == 32))))
                throw new NotSupportedException();
            client.Initialize(0, 0x20000, 1300000, 0, format, IntPtr.Zero);
            Guid iid2 = typeof(Capture).GUID;
            client.GetService(ref iid2, out stream);
            client.Start();
            started = Opened = true;
            var elapsed = Stopwatch.StartNew();
            long next = 0, check = 3000;
            while (enabled && !finishing)
            {
                uint n;
                stream.GetNextPacketSize(out n);
                bool dataSeen = false;
                while (n > 0 && enabled && !finishing)
                {
                    IntPtr data;
                    uint frames, flags;
                    stream.GetBuffer(out data, out frames, out flags, IntPtr.Zero, IntPtr.Zero);
                    try
                    {
                        bool silent = (flags & 2) != 0 || data == IntPtr.Zero;
                        int size = checked((int)frames * stride);
                        if (size > bytes.Length)
                            bytes = new byte[size];
                        if (!silent)
                            Marshal.Copy(data, bytes, 0, size);
                        int used = Math.Min(2, channels);
                        for (int pos = 0; pos < size; pos += stride)
                        {
                            double sum = 0;
                            if (!silent)
                                for (int ch = 0; ch < used; ch++)
                                {
                                    int i = pos + ch * (bits / 8);
                                    if (tag == 3)
                                        sum += BitConverter.ToSingle(bytes, i);
                                    else if (bits == 16)
                                        sum += BitConverter.ToInt16(bytes, i) / 32768.0;
                                    else if (bits == 24)
                                        sum += ((bytes[i] << 8) | (bytes[i + 1] << 16) | (bytes[i + 2] << 24)) / 2147483648.0;
                                    else
                                        sum += BitConverter.ToInt32(bytes, i) / 2147483648.0;
                                }

                            Push(Double.IsNaN(sum) || Double.IsInfinity(sum) ? 0 : sum / used);
                        }

                        dataSeen = true;
                        packets++;
                    }
                    finally
                    {
                        stream.ReleaseBuffer(frames);
                    }

                    stream.GetNextPacketSize(out n);
                }

                long now = elapsed.ElapsedMilliseconds;
                if (now >= next)
                {
                    if (dataSeen)
                        Transform(rate);
                    else
                        lock (gate)
                            for (int i = 0; i < 12; i++)
                                bands[i] *= .72;
                    next = now + 26;
                }

                if (now >= check)
                {
                    Device d = null;
                    try
                    {
#if WIN11
                        string nextOutput = Endpoint.Current;
                        if (nextOutput != null) devices.ById(nextOutput, out d);
                        else
#endif
                        devices.GetDefaultAudioEndpoint(0, 1, out d);
                        string current;
                        d.GetId(out current);
                        if (current != endpoint)
                            break;
                    }
                    finally
                    {
                        Free(d);
                    }

                    check = now + 3000;
                }

                wake.WaitOne(15);
            }
        }
        finally
        {
            Array.Clear(bytes, 0, bytes.Length);
            if (started)
                try
                {
                    client.Stop();
                }
                catch
                {
                }

            if (format != IntPtr.Zero)
                Marshal.FreeCoTaskMem(format);
            Free(stream);
            Free(client);
            Free(output);
            Free(devices);
        }
    }

    public void Dispose()
    {
        finishing = true;
        enabled = false;
        wake.Set();
        if (worker == null || worker.Join(350))
            wake.Dispose();
    }
}
