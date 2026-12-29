using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;

// Default multimedia output. Query and modify only on an explicit volume gesture.
static partial class Endpoint
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class Devices
    {
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Enumerator
    {
#if WIN11
        void ListOutputs(int direction, uint mask, out Collection devices);
#else
        void Skip();
#endif
        void GetDefaultAudioEndpoint(int direction, int role, out Device device);
#if WIN11
        void ById([MarshalAs(UnmanagedType.LPWStr)] string id, out Device device);
#endif
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Device
    {
#if WIN11
        void Activate(ref Guid iid, int context, IntPtr args, [MarshalAs(UnmanagedType.IUnknown)] out object api);
        void Properties(uint access, out PropertyStore properties);
        void Id([MarshalAs(UnmanagedType.LPWStr)] out string id);
#else
        void Activate(ref Guid iid, int context, IntPtr args, [MarshalAs(UnmanagedType.Interface)] out Volume volume);
#endif
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Volume
    {
        void Register();
        void Unregister();
        void Channels();
        void SetDB();
        void SetScalar(float value, ref Guid context);
        void GetDB();
        void GetScalar(out float value);
        void ChannelDB();
        void ChannelScalar();
        void GetChannelDB();
        void GetChannelScalar();
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    public static int Level = -1;
    public static bool Muted;
#if !WIN11
    public static void Update(int change)
    {
        Enumerator services = null;
        Device device = null;
        Volume v = null;
        try
        {
            var id = typeof(Volume).GUID;
            var source = Guid.Empty;
            services = (Enumerator)new Devices();
            services.GetDefaultAudioEndpoint(0, 1, out device);
            device.Activate(ref id, 23, IntPtr.Zero, out v);
            bool m;
            v.GetMute(out m);
            if (change == -2)
                v.SetMute(!m, ref source);
            if (change >= 0)
            {
                v.SetScalar(change / 100f, ref source);
                if (change > 0 && m)
                    v.SetMute(false, ref source);
            }

            float value;
            v.GetScalar(out value);
            v.GetMute(out Muted);
            Level = (int)Math.Round(value * 100);
        }
        catch
        {
            Level = -1;
        }
        finally
        {
            if (v != null)
                Marshal.ReleaseComObject(v);
            if (device != null)
                Marshal.ReleaseComObject(device);
            if (services != null)
                Marshal.ReleaseComObject(services);
        }
    }
#endif
}

sealed class Music : IDisposable
{
    public string Title = "暂无播放", Artist = "打开播放器，开始聆听";
    public bool Playing, HasSession;
    public string Source = "", Singer = "";
    string cachedSinger = "";
    string prevSource = "", savedTitle = "", savedBy = "", savedKey = "";
    DateTime nextInfo;
    volatile bool metadataNeeded = true;
    Windows.Media.Control.GlobalSystemMediaTransportControlsSession watched;
    void OnTrack(Windows.Media.Control.GlobalSystemMediaTransportControlsSession sender, Windows.Media.Control.MediaPropertiesChangedEventArgs args)
    {
        metadataNeeded = true;
        OnPlayback(sender, null);
    }

    void OnPlayback(Windows.Media.Control.GlobalSystemMediaTransportControlsSession sender, Windows.Media.Control.PlaybackInfoChangedEventArgs args)
    {
        try
        {
            if (!disposed && !Suspended)
                host.BeginInvoke((Action)(() =>
                {
                    if (!disposed)
                        Refresh();
                }));
        }
        catch (InvalidOperationException)
        {
        }
    }

    long lastTimeline;
    void OnTimeline(Windows.Media.Control.GlobalSystemMediaTransportControlsSession sender, Windows.Media.Control.TimelinePropertiesChangedEventArgs args)
    {
        long stamp = Stopwatch.GetTimestamp();
        if (stamp - System.Threading.Interlocked.Read(ref lastTimeline) < Stopwatch.Frequency / 8)
            return;
        System.Threading.Interlocked.Exchange(ref lastTimeline, stamp);
        OnPlayback(sender, null);
    }

    void Watch(Windows.Media.Control.GlobalSystemMediaTransportControlsSession session)
    {
        if (watched != null)
            try
            {
                watched.MediaPropertiesChanged -= OnTrack;
                watched.PlaybackInfoChanged -= OnPlayback;
                watched.TimelinePropertiesChanged -= OnTimeline;
            }
            catch
            {
            }

        watched = session;
        if (session != null)
            try
            {
                session.MediaPropertiesChanged += OnTrack;
                session.PlaybackInfoChanged += OnPlayback;
                session.TimelinePropertiesChanged += OnTimeline;
            }
            catch
            {
            }

        metadataNeeded = true;
    }

    public double Position, Length;
    public Bitmap Cover;
    public DateTime ReadAt;
    long sampled;
    volatile bool busy, disposed;
    public volatile bool Suspended;
    string lastKey = "";
    readonly Control host;
    readonly Action changed;
    Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager manager;
    public Music(Control c, Action onChange)
    {
        host = c;
        changed = onChange;
    }

    static T Wait<T>(Windows.Foundation.IAsyncOperation<T> op)
    {
        for (int n = 0; n < 180 && op.Status == Windows.Foundation.AsyncStatus.Started; n++)
            System.Threading.Thread.Sleep(10);
        if (op.Status != Windows.Foundation.AsyncStatus.Completed)
            throw new TimeoutException();
        return op.GetResults();
    }

    [DllImport("user32.dll")]
    static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    public void Press(int key)
    {
        var target = watched;
        if (target != null)
        {
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    if (Wait(key == 0 ? target.TrySkipPreviousAsync() : key == 1 ? target.TryTogglePlayPauseAsync() : target.TrySkipNextAsync()))
                        return;
                }
                catch (TimeoutException)
                {
                    return;
                }
                catch (Exception)
                {
                }

                if (!disposed && watched == target)
                    MediaKey(key);
            });
            return;
        }

        MediaKey(key);
    }

    static void MediaKey(int key)
    {
        byte code = (byte)(key == 0 ? 177 : key == 1 ? 179 : 176);
        keybd_event(code, 0, 1, UIntPtr.Zero);
        keybd_event(code, 0, 3, UIntPtr.Zero);
    }

    static Bitmap Picture(Windows.Storage.Streams.IRandomAccessStreamReference thumbnail)
    {
        if (thumbnail == null)
            return null;
        using (var stream = Wait(thumbnail.OpenReadAsync()))
        {
            if (stream.Size == 0 || stream.Size > 8000000)
                return null;
            using (var reader = new Windows.Storage.Streams.DataReader(stream.GetInputStreamAt(0)))
            {
                var size = reader.LoadAsync((uint)stream.Size);
                for (int n = 0; n < 100 && size.Status == Windows.Foundation.AsyncStatus.Started; n++)
                    System.Threading.Thread.Sleep(10);
                if (size.Status != Windows.Foundation.AsyncStatus.Completed)
                    return null;
                var bytes = new byte[size.GetResults()];
                reader.ReadBytes(bytes);
                using (var ms = new MemoryStream(bytes))
                using (var img = Image.FromStream(ms))
                {
                    return new Bitmap(img, 144, 144);
                }
            }
        }
    }

#if WIN11
    public bool Estimated { get; private set; }
    internal static double Advance(double position, double elapsed, bool wasPlaying, bool same)
    {
        return same ? position + (wasPlaying ? Math.Max(0, elapsed) : 0) : 0;
    }
    public void RestartEstimate()
    {
        if (!Estimated) return;
        sampled = Stopwatch.GetTimestamp();
        Position = 0;
        changed();
    }
#endif
    readonly LyricClock lyricClock = new LyricClock();
    double lyricCorrection;
    public double LyricTime
    {
        get
        {
#if WIN11
            if (Estimated) return Now;
#endif
            return Math.Max(0, Math.Min(Length, Now + lyricCorrection));
        }
    }

    public double Now
    {
        get
        {
            double elapsed = sampled == 0 ? (DateTime.UtcNow - ReadAt).TotalSeconds : (Stopwatch.GetTimestamp() - sampled) / (double)Stopwatch.Frequency;
#if WIN11
            if (Estimated) return Advance(Position, elapsed, Playing, true);
#endif
            return Math.Min(Length, Math.Max(0, Position + (Playing ? elapsed : 0)));
        }
    }

    public void Refresh()
    {
        if (busy || disposed || Suspended)
            return;
        busy = true;
        System.Threading.ThreadPool.QueueUserWorkItem(_ =>
        {
            string title = "暂无播放", by = "轻点打开播放器", key = "", source = "";
            string singer = "";
            bool play = false, has = false, coarse = false;
            long stamp = Stopwatch.GetTimestamp();
            DateTime when = DateTime.UtcNow;
            double pos = 0, len = 0;
            Bitmap art = null;
            try
            {
                if (manager == null)
                    manager = Wait(Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
                var session = manager.GetCurrentSession();
#if WIN11
                session = PlayerChoice.Select(manager, session);
#else
                if (session == null || session.GetPlaybackInfo().PlaybackStatus != Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                {
                    foreach (var candidate in manager.GetSessions())
                        if (Lyrics.Supported(candidate.SourceAppUserModelId) && candidate.GetPlaybackInfo().PlaybackStatus == Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                        {
                            session = candidate;
                            break;
                        }
                }

#endif
                if (session != null)
                {
                    has = true;
                    play = session.GetPlaybackInfo().PlaybackStatus == Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                    source = session.SourceAppUserModelId ?? "";
                    if (source != prevSource || watched == null)
                    {
#if WIN11
                        metadataNeeded = true;
#endif
                        Watch(session);
                        prevSource = source;
                    }

                    if (metadataNeeded || DateTime.UtcNow >= nextInfo)
                    {
                        metadataNeeded = false;
                        var info = Wait(session.TryGetMediaPropertiesAsync());
                        title = String.IsNullOrWhiteSpace(info.Title) ? (play ? "正在播放" : "已暂停") : info.Title;
                        cachedSinger = singer = String.IsNullOrWhiteSpace(info.Title) ? "" : info.Artist;
                        by = String.IsNullOrWhiteSpace(info.Artist) ? (String.IsNullOrWhiteSpace(info.AlbumTitle) ? "系统媒体" : info.AlbumTitle) : info.Artist;
                        key = title + "|" + by + "|" + (info.Thumbnail != null);
                        if (key != lastKey)
                            try
                            {
                                art = Picture(info.Thumbnail);
                            }
                            catch
                            {
                            }

                        nextInfo = DateTime.UtcNow.AddSeconds(10);
                        savedKey = key;
                        savedTitle = title;
                        savedBy = by;
                    }
                    else
                    {
                        key = savedKey;
                        title = savedTitle;
                        by = savedBy;
                        singer = cachedSinger;
                    }

#if WIN11
                    Windows.Media.Control.GlobalSystemMediaTransportControlsSessionTimelineProperties time = null;
                    try { time = session.GetTimelineProperties(); } catch (Exception) { }
#else
                    var time = session.GetTimelineProperties();
#endif
                    stamp = Stopwatch.GetTimestamp();
                    when = DateTime.UtcNow;
                    if (time != null)
                    {
                        len = Math.Max(0, (time.EndTime - time.StartTime).TotalSeconds);
                        pos = (time.Position - time.StartTime).TotalSeconds;
                        coarse = play && len > 0 && source.IndexOf("AppleMusic", StringComparison.OrdinalIgnoreCase) >= 0 && Math.Abs(pos - Math.Round(pos)) < .00001;
                        if (play)
                        {
                            double lag = (DateTimeOffset.UtcNow - time.LastUpdatedTime).TotalSeconds;
                            if (lag >= 0 && lag < len)
                                pos += lag;
                        }
                    }
                }
                else if (watched != null)
                {
                    Watch(null);
                    prevSource = "";
                }
            }
            catch
            {
                manager = null;
                metadataNeeded = true;
            }

            if (disposed)
            {
                if (art != null)
                    art.Dispose();
                return;
            }

            try
            {
                host.BeginInvoke((Action)(() =>
                {
                    if (!disposed)
                    {
                        if (key != lastKey)
                        {
                            if (Cover != null)
                                Cover.Dispose();
                            Cover = art;
                            lastKey = key;
                        }

#if WIN11
                        bool missing = has && len <= 0 && Lyrics.Supported(source) &&
                            title != "正在播放" && title != "已暂停" && title != "暂无播放";
                        if (missing)
                            pos = Advance(Position, (stamp - sampled) / (double)Stopwatch.Frequency, Playing,
                                sampled != 0 && Source == source && Title == title && Singer == singer);
                        Estimated = missing;
                        if (play && has) PlayerChoice.Remember(source);
#endif
                        bool continuous = play && Playing && Source == source && Title == title && Singer == singer && Math.Abs(Length - len) < .01 && sampled != 0;
                        double estimate = lyricClock.Observe(pos, stamp / (double)Stopwatch.Frequency, coarse, continuous);
                        if (continuous)
                        {
                            double expected = Position + (stamp - sampled) / (double)Stopwatch.Frequency;
                            if (Math.Abs(expected - pos) < .095)
                                pos = expected + (pos - expected) * .14;
                        }

                        lyricCorrection = coarse ? estimate - pos : 0;
                        sampled = stamp;
                        Source = source;
                        Singer = singer;
                        Playing = play;
                        HasSession = has;
                        Title = title;
                        Artist = by;
                        Position = pos;
                        Length = len;
                        ReadAt = when;
                        changed();
                    }
                    else if (art != null)
                        art.Dispose();
                    busy = false;
                }));
            }
            catch
            {
                if (art != null)
                    art.Dispose();
                busy = false;
            }
        });
    }

    public void Dispose()
    {
        disposed = true;
        Watch(null);
        if (Cover != null)
            Cover.Dispose();
    }
}
