using System;
using System.Collections.Generic;
using System.IO;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

sealed class Entry
{
    public string path, name, relative = "", phonetic = "", initials = "";
    public int group;
    public long stamp, size;
    public Bitmap icon;
    public bool link;
    public bool Top
    {
        get
        {
            return relative.Length == 0;
        }
    }

    public string Parent
    {
        get
        {
            return Path.GetDirectoryName(path);
        }
    }

    public override string ToString()
    {
        return name;
    }

    static readonly HashSet<string> docs = new HashSet<string>(".doc .docx .docm .wps .wpt .pdf .xls .xlsx .xlsm .et .csv .ppt .pptx .pptm .dps .txt .md .markdown .rtf .odt .ods .odp .epub .pages .one .xps .tex .caj .log".Split(' '));
    static readonly HashSet<string> archives = new HashSet<string>(".zip .zipx .rar .7z .tar .gz .tgz .bz2 .xz .zst .cab .iso .lz .tbz .txz .001".Split(' '));
    public int Cabinet
    {
        get
        {
            if (group == 1)
                return -1;
            if (group == 2)
                return 1;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return docs.Contains(ext) ? 0 : archives.Contains(ext) ? 2 : 3;
        }
    }

    public bool Matches(string[] terms)
    {
        foreach (var word in terms)
            if (name.IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0 && !phonetic.Contains(word) && !initials.Contains(word))
                return false;
        return true;
    }

    public string SizeText
    {
        get
        {
            if (group == 2 || group == 1)
                return "";
            double v = size;
            string[] units =
            {
                " B",
                " KB",
                " MB",
                " GB",
                " TB"
            };
            int i = 0;
            while (v >= 1024 && i < 4)
            {
                v /= 1024;
                i++;
            }

            return v.ToString("0.#") + units[i];
        }
    }
}

// ICU ships with recent Windows versions. A missing transliterator only disables phonetic matching.
sealed class Pinyin : IDisposable
{
    [DllImport("icu.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern IntPtr utrans_openU(string name, int len, int direction, IntPtr rules, int ruleslen, IntPtr e, ref int s);
    [DllImport("icu.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern void utrans_transUChars(IntPtr tr, StringBuilder text, ref int len, int capacity, int start, ref int limit, ref int status);
    [DllImport("icu.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern void utrans_close(IntPtr tr);
    IntPtr handle;
    static readonly Regex han = new Regex(@"[\u3400-\u9fff]+|[a-zA-Z0-9]+");
    public Pinyin()
    {
        try
        {
            int error = 0;
            const string transform = "Han-Latin; Latin-ASCII";
            handle = utrans_openU(transform, transform.Length, 0, IntPtr.Zero, 0, IntPtr.Zero, ref error);
        }
        catch (DllNotFoundException)
        {
        }
        catch (EntryPointNotFoundException)
        {
        }
    }

    public void Add(Entry e)
    {
        if (handle == IntPtr.Zero)
            return;
        var full = new StringBuilder();
        var first = new StringBuilder();
        string stem = e.group == 3 ? Path.GetFileNameWithoutExtension(e.name) : e.name;
        foreach (Match m in han.Matches(stem))
        {
            string part = m.Value.ToLowerInvariant();
            if (part[0] >= 0x3400)
            {
                var text = new StringBuilder(part, part.Length * 10 + 32);
                int n = part.Length, limit = n, error = 0;
                utrans_transUChars(handle, text, ref n, text.Capacity, 0, ref limit, ref error);
                if (error > 0)
                    continue;
                part = text.ToString().ToLowerInvariant();
            }

            foreach (string word in part.Split(' '))
            {
                if (word.Length == 0)
                    continue;
                full.Append(word);
                first.Append(word[0]);
            }
        }

        e.phonetic = full.ToString();
        e.initials = first.ToString();
    }

    public void Dispose()
    {
        if (handle != IntPtr.Zero)
            utrans_close(handle);
        handle = IntPtr.Zero;
    }
}

sealed class Catalog
{
    public readonly List<Entry> items = new List<Entry>();
    public bool partialScan;
    public static readonly string[] Labels =
    {
        "文档",
        "文件夹",
        "压缩包",
        "其他"
    };
    public static bool Same(string a, string b)
    {
        return String.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    public static bool Under(string path, string folder)
    {
        return path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    public void Scan(string[] roots, List<Entry> previous, Func<bool> stop)
    {
        var old = new Dictionary<string, Entry>(StringComparer.Ordinal);
        foreach (var item in previous)
            old[item.path] = item;
        var pending = new Queue<Tuple<string, string>>();
        foreach (string root in roots)
            if (!String.IsNullOrEmpty(root) && Directory.Exists(root))
                pending.Enqueue(Tuple.Create(root, ""));
        using (var py = new Pinyin())
        {
            while (pending.Count > 0 && !stop())
            {
                var dir = pending.Dequeue();
                try
                {
                    foreach (var info in new DirectoryInfo(dir.Item1).EnumerateFileSystemInfos())
                    {
                        if (stop())
                            return;
                        if (items.Count >= 50000)
                        {
                            partialScan = true;
                            return;
                        }

                        if ((info.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 || info.Name.StartsWith("~$"))
                            continue;
                        bool folder = info is DirectoryInfo;
                        string ext = info.Extension.ToLowerInvariant();
                        int type = folder ? 2 : (ext == ".lnk" || ext == ".url") ? 1 : 3;
                        long stamp = info.LastWriteTimeUtc.Ticks;
                        long length = folder ? 0 : ((FileInfo)info).Length;
                        bool link = (info.Attributes & FileAttributes.ReparsePoint) != 0;
                        Entry e;
                        if (!old.TryGetValue(info.FullName, out e) || e.stamp != stamp || e.group != type || e.size != length || e.link != link)
                        {
                            e = new Entry
                            {
                                path = info.FullName,
                                relative = dir.Item2,
                                name = type == 1 ? Path.GetFileNameWithoutExtension(info.Name) : info.Name,
                                group = type,
                                stamp = stamp,
                                size = length,
                                link = link
                            };
                            py.Add(e);
                        }

                        items.Add(e);
                        if (folder && !link)
                            pending.Enqueue(Tuple.Create(info.FullName, Path.Combine(dir.Item2, info.Name)));
                    }
                }
                catch (IOException)
                {
                    partialScan = true;
                }
                catch (UnauthorizedAccessException)
                {
                    partialScan = true;
                }
                catch (System.Security.SecurityException)
                {
                    partialScan = true;
                }
            }
        }
    }
}
