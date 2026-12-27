using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// One deadline clock per UI thread. The worker never touches controls and never
// queues a second frame while the first one is waiting to be dispatched.
sealed class FrameTimer : IDisposable
{
    [ThreadStatic]
    static Pump clock;
    static int preference = 120;
    public static int Preference
    {
        get
        {
            return preference;
        }

        set
        {
            preference = value == 60 || value == 120 ? value : 0;
            if (clock != null)
                clock.ChangeRate(preference == 0 ? Rate() : preference);
        }
    }

    public static int Automatic
    {
        get
        {
            return Rate();
        }
    }

    public static int Target
    {
        get
        {
            return clock == null ? (preference == 0 ? Rate() : preference) : clock.rate;
        }
    }

    public static bool InFrame
    {
        get
        {
            return clock != null && clock.dispatch;
        }
    }

    public static event Action Present;
    public event EventHandler Tick;
    bool enabled, disposed;
    int interval;
    long next;
    public int Interval
    {
        get
        {
            return interval;
        }

        set
        {
            if (interval == value)
                return;
            interval = value;
            next = 0;
            if (enabled && !InFrame)
                clock.Schedule();
        }
    }

    public bool Enabled
    {
        get
        {
            return enabled;
        }

        set
        {
            if (value)
                Start();
            else
                Stop();
        }
    }

    public void Start()
    {
        if (disposed || enabled)
            return;
        if (clock == null)
            clock = new Pump();
        enabled = true;
        next = 0;
        clock.list.Add(this);
        if (!clock.dispatch)
            clock.Schedule();
    }

    public void Stop()
    {
        if (!enabled)
            return;
        enabled = false;
        clock.list.Remove(this);
        if (!clock.dispatch)
            clock.Schedule();
    }

    public void Dispose()
    {
        Stop();
        disposed = true;
        Tick = null;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool EnumDisplaySettingsW(string device, int mode, IntPtr data);
    static int Rate()
    {
        IntPtr mem = Marshal.AllocHGlobal(220);
        try
        {
            Marshal.Copy(new byte[220], 0, mem, 220);
            Marshal.WriteInt16(mem, 68, 220);
            int hz = EnumDisplaySettingsW(null, -1, mem) ? Marshal.ReadInt32(mem, 184) : 0;
            if (hz >= 180 && hz <= 240)
                return hz / 2;
            return hz < 58 ? 60 : Math.Min(120, hz);
        }
        finally
        {
            Marshal.FreeHGlobal(mem);
        }
    }

    static void Complete()
    {
        var h = Present;
        if (h != null)
            h();
    }

    void Fire(long now)
    {
        if (!enabled || next > now)
            return;
        next = interval <= 10 ? 0 : now + (long)(interval - 2) * Stopwatch.Frequency / 1000;
        if (Tick != null)
            Tick(this, EventArgs.Empty);
    }

    sealed class Pump : NativeWindow
    {
        const int Frame = 0x8000 + 298;
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr CreateWaitableTimerEx(IntPtr a, string n, int flags, int access);
        [DllImport("kernel32.dll")]
        static extern bool SetWaitableTimer(IntPtr timer, ref long time, int period, IntPtr cb, IntPtr arg, bool resume);
        [DllImport("user32.dll")]
        static extern bool PostMessage(IntPtr w, int msg, IntPtr a, IntPtr b);
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly IntPtr window;
        readonly Thread worker;
        volatile bool exit;
        volatile int delay = -1;
        int pending;
        public volatile int rate = preference == 0 ? Rate() : preference;
        public void ChangeRate(int value)
        {
            rate = value;
            wake.Set();
        }

        public bool dispatch;
        public readonly List<FrameTimer> list = new List<FrameTimer>();
        readonly List<FrameTimer> batch = new List<FrameTimer>();
        public Pump()
        {
            CreateHandle(new CreateParams { Parent = new IntPtr(-3), Caption = "DeskPeek.FrameClock" });
            window = Handle;
            Application.ThreadExit += Close;
            worker = new Thread(Loop)
            {
                IsBackground = true,
                Name = "DeskPeek FrameClock"
            };
            worker.Start();
        }

        void Close(object s, EventArgs e)
        {
            Application.ThreadExit -= Close;
            exit = true;
            wake.Set();
            worker.Join();
            foreach (var f in list)
                f.enabled = false;
            list.Clear();
            DestroyHandle();
            wake.Dispose();
            clock = null;
        }

        public void Schedule()
        {
            int ms = -1;
            foreach (var f in list)
                if (ms < 0 || f.interval < ms)
                    ms = f.interval;
            if (ms != delay)
            {
                delay = ms;
                wake.Set();
            }
        }

        void Loop()
        {
            var timer = CreateWaitableTimerEx(IntPtr.Zero, null, 2, 0x100002);
            using (var ready = new AutoResetEvent(false))
            {
                if (timer != IntPtr.Zero)
                    ready.SafeWaitHandle = new Microsoft.Win32.SafeHandles.SafeWaitHandle(timer, true);
                var handles = new WaitHandle[]
                {
                    wake,
                    ready
                };
                long due = 0;
                while (!exit)
                {
                    int ms = delay;
                    if (ms < 0)
                    {
                        wake.WaitOne();
                        due = 0;
                        continue;
                    }

                    long period = ms <= 10 ? Stopwatch.Frequency / rate : Stopwatch.Frequency * ms / 1000;
                    long now = Stopwatch.GetTimestamp();
                    if (due == 0 || due < now - period)
                        due = now;
                    if (due > now)
                    {
                        long delta = -(due - now) * 10000000L / Stopwatch.Frequency;
                        if (timer != IntPtr.Zero && SetWaitableTimer(timer, ref delta, 0, IntPtr.Zero, IntPtr.Zero, false))
                        {
                            if (WaitHandle.WaitAny(handles) == 0)
                            {
                                due = 0;
                                continue;
                            }
                        }
                        else if (wake.WaitOne(Math.Max(1, (int)(-delta / 10000))))
                        {
                            due = 0;
                            continue;
                        }
                    }

                    due += period;
                    if (!exit && Interlocked.CompareExchange(ref pending, 1, 0) == 0)
                        if (!PostMessage(window, Frame, IntPtr.Zero, IntPtr.Zero))
                            Interlocked.Exchange(ref pending, 0);
                }
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg != Frame)
            {
                base.WndProc(ref m);
                return;
            }

            if (dispatch)
            {
                Interlocked.Exchange(ref pending, 0);
                return;
            }

            dispatch = true;
            Interlocked.Exchange(ref pending, 0);
            try
            {
                long now = Stopwatch.GetTimestamp();
                batch.Clear();
                batch.AddRange(list);
                foreach (var f in batch)
                    f.Fire(now);
            }
            finally
            {
                batch.Clear();
                dispatch = false;
                Schedule();
                Complete();
            }
        }
    }
}
