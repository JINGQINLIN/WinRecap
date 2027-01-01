using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace WinRecap
{
    class DiskDay { public string Date; public SortedDictionary<string, double[]> Volumes = new SortedDictionary<string, double[]>(); public SortedDictionary<string, double> Folders = new SortedDictionary<string, double>(), Items = new SortedDictionary<string, double>(); public SortedDictionary<string, double[]> Kinds = new SortedDictionary<string, double[]>(); } // 盘符：总量、剩余；Items：文件夹第一层有几样东西；Kinds：自己的文件按类型的字节和数量

    // 每天记一次各硬盘的剩余空间和几个常用文件夹的大小。由单独的低优先级进程完成，只累加大小，不记录文件名
    static class DiskLog
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)] struct FOUND { public uint Attributes; public long Created, Used, Written; public uint High, Low, r0, r1; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string Short; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindFirstFileEx(string path, int level, out FOUND f, int search, IntPtr filter, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool FindNextFile(IntPtr h, out FOUND f);
        [DllImport("kernel32.dll")] static extern bool FindClose(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool SetPriorityClass(IntPtr p, uint kind);
        [StructLayout(LayoutKind.Sequential)] struct BIN { public int Size; public long Bytes, Items; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string root, ref BIN b);
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        static readonly string[] Mine = { "documents", "desktop", "downloads", "pictures", "videos", "music" }; // 自己的文件才分年份
        static string FileOf(Store s) { return Path.Combine(s.DataDir, "disk.tsv"); }
        public static SortedDictionary<string, DiskDay> Load(Store s)
        {
            var r = new SortedDictionary<string, DiskDay>(StringComparer.Ordinal); if (!File.Exists(FileOf(s))) return r;
            foreach (string l in File.ReadAllLines(FileOf(s), Encoding.UTF8))
            {
                string[] f = l.Split('\t'); DateTime t; if (f.Length < 4 || !DateTime.TryParseExact(f[1], "yyyy-MM-dd", Inv, DateTimeStyles.None, out t)) continue; DiskDay d; if (!r.TryGetValue(f[1], out d)) r[f[1]] = d = new DiskDay { Date = f[1] }; double a, b = 0;
                if (!double.TryParse(f[3], NumberStyles.Float, Inv, out a) || a < 0 || f.Length > 4 && !double.TryParse(f[4], NumberStyles.Float, Inv, out b)) continue; if (f[0] == "V" && f.Length == 5 && b >= 0 && b <= a && a > 0) d.Volumes[f[2]] = new[] { a, b }; else if (f[0] == "F" && f.Length == 4) d.Folders[f[2]] = a; else if (f[0] == "I" && f.Length == 4) d.Items[f[2]] = a; else if (f[0] == "K" && f.Length == 5) d.Kinds[f[2]] = new[] { a, b };
            }
            return r;
        }
        public static void Save(Store s, IEnumerable<DiskDay> days)
        {
            var sb = new StringBuilder("# V 日期 盘符 总字节 剩余字节\n# F 日期 文件夹 字节\n# I 日期 文件夹 第一层的文件和文件夹个数\n# K 日期 类型 字节 文件数\n"); foreach (var d in days) { foreach (var v in d.Volumes) sb.Append("V\t" + d.Date + "\t" + v.Key + "\t" + v.Value[0].ToString("0", Inv) + "\t" + v.Value[1].ToString("0", Inv) + "\n"); foreach (var v in d.Folders) sb.Append("F\t" + d.Date + "\t" + v.Key + "\t" + v.Value.ToString("0", Inv) + "\n"); foreach (var v in d.Items) sb.Append("I\t" + d.Date + "\t" + v.Key + "\t" + v.Value.ToString("0", Inv) + "\n"); foreach (var v in d.Kinds) sb.Append("K\t" + d.Date + "\t" + v.Key + "\t" + v.Value[0].ToString("0", Inv) + "\t" + v.Value[1].ToString("0", Inv) + "\n"); }
            string tmp = FileOf(s) + ".tmp"; Store.WriteThrough(tmp, sb.ToString()); Store.Swap(tmp, FileOf(s));
        }
        public static List<DiskDay> Range(Store s, DateTime from, DateTime to) { return Load(s).Values.Where(d => string.CompareOrdinal(d.Date, from.ToString("yyyy-MM-dd")) >= 0 && string.CompareOrdinal(d.Date, to.ToString("yyyy-MM-dd")) < 0).ToList(); }
        // 恢复备份时只补缺的日子
        public static void Restore(Store from, Store to) { var a = Load(to); bool any = false; foreach (var d in Load(from)) if (!a.ContainsKey(d.Key)) { a[d.Key] = d.Value; any = true; } if (any) Save(to, a.Values); foreach (string f in Directory.GetFiles(from.DataDir, "strata*.tsv")) { string t = Path.Combine(to.DataDir, Path.GetFileName(f)); if (!File.Exists(t)) File.Copy(f, t); } }

        // 不进入链接，也不算只在云端的文件；没有权限的文件夹跳过。each 收到每个文件的大小、最后修改的年份和名称，名称只用来看类型
        public static double Size(string root, Action<double, int, string> each = null)
        {
            double t = 0; var q = new Stack<string>(); q.Push(root.TrimEnd('\\'));
            while (q.Count > 0)
            {
                string d = q.Pop(); FOUND f; IntPtr h = FindFirstFileEx((d.StartsWith("\\\\") ? "" : "\\\\?\\") + d + "\\*", 1, out f, 0, IntPtr.Zero, 2); if (h == new IntPtr(-1)) continue;
                try { do { if (f.Name == "." || f.Name == ".." || (f.Attributes & 0x400) != 0) continue; if ((f.Attributes & 0x10) != 0) q.Push(d + "\\" + f.Name); else if ((f.Attributes & 0x401000) == 0) { double b = ((double)f.High * 4294967296.0) + f.Low; t += b; if (each != null && f.Written > 0) each(b, DateTime.FromFileTimeUtc(Math.Min(f.Written, 2650467743999999999)).Year, f.Name); } } while (FindNextFile(h, out f)); } finally { FindClose(h); }
            }
            return t;
        }

        public static void Background() { SetPriorityClass(GetCurrentProcess(), 0x100000); } // 后台模式，处理器和磁盘都让着别人
        static readonly Dictionary<string, string> Ext = new[] { "image jpg jpeg png gif webp bmp svg heic psd avif raw cr2 nef arw dng tif tiff ai ico", "video mp4 mkv mov avi webm flv wmv m4v rmvb", "audio mp3 flac wav m4a aac ogg ape wma", "document pdf doc docx xls xlsx ppt pptx txt md csv epub wps et dps rtf mobi azw3", "archive zip rar 7z tar gz xz bz2 iso", "installer exe msi msix apk appx msixbundle dmg", "code c h cpp cs java py js ts tsx jsx html css json xml yml yaml go rs php rb sh ps1 sql ipynb vue", "model safetensors gguf ckpt pt pth onnx stl obj fbx blend 3mf step" }.SelectMany(l => { var p = l.Split(' '); return p.Skip(1).Select(e => new[] { e, p[0] }); }).GroupBy(x => x[0]).ToDictionary(g => g.Key, g => g.First()[1]);
        public static string Kind(string name) { int i = name.LastIndexOf('.'); string k; return i >= 0 && Ext.TryGetValue(name.Substring(i + 1).ToLowerInvariant(), out k) ? k : "other"; }
        // 第一层有几样东西，就是桌面上看得到几个图标
        public static double Count(string dir) { FOUND f; double n = 0; IntPtr h = FindFirstFileEx("\\\\?\\" + dir.TrimEnd('\\') + "\\*", 1, out f, 0, IntPtr.Zero, 2); if (h == new IntPtr(-1)) return -1; try { do if (f.Name != "." && f.Name != ".." && (f.Attributes & 6) == 0) n++; while (FindNextFile(h, out f)); } finally { FindClose(h); } return n; } // 隐藏的不算

        public static void Scan(Store s, DateTime now)
        {
            Background();
            var all = Load(s); string day = now.ToString("yyyy-MM-dd"); DiskDay d; if (!all.TryGetValue(day, out d)) all[day] = d = new DiskDay { Date = day }; d.Volumes.Clear();
            foreach (var v in DriveInfo.GetDrives()) try { if (v.DriveType == DriveType.Fixed && v.IsReady) d.Volumes[v.Name.Substring(0, 2)] = new[] { (double)v.TotalSize, (double)v.TotalFreeSpace }; } catch (IOException) { } catch (UnauthorizedAccessException) { }
            foreach (var x in new Dictionary<string, string> { { "desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) }, { "downloads", Native.KnownFolder("374DE290-123F-4565-9164-39C4925E467B") } }) { double n = string.IsNullOrEmpty(x.Value) ? -1 : Count(x.Value); if (n >= 0) d.Items[x.Key] = n; }
            Save(s, all.Values); if (d.Folders.Count > 0 && File.Exists(Strata.FileOf(s))) return; // 文件夹一天只扫一次
            Func<Environment.SpecialFolder, string> at = Environment.GetFolderPath; string user = at(Environment.SpecialFolder.UserProfile); var list = new List<KeyValuePair<string, string>>(); Action<string, string> add = (k, p) => { if (!string.IsNullOrEmpty(p) && Directory.Exists(p) && !list.Any(x => (p + "\\").StartsWith(x.Value + "\\", StringComparison.OrdinalIgnoreCase))) list.Add(new KeyValuePair<string, string>(k, p.TrimEnd('\\'))); };
            add("documents", at(Environment.SpecialFolder.MyDocuments)); add("desktop", at(Environment.SpecialFolder.DesktopDirectory)); add("downloads", Native.KnownFolder("374DE290-123F-4565-9164-39C4925E467B")); add("pictures", at(Environment.SpecialFolder.MyPictures)); add("videos", at(Environment.SpecialFolder.MyVideos)); add("music", at(Environment.SpecialFolder.MyMusic)); add("appdata", Path.Combine(user, "AppData")); add("programs", Environment.GetEnvironmentVariable("ProgramW6432")); add("programs", at(Environment.SpecialFolder.ProgramFilesX86));
            var size = new Dictionary<string, double>(); var rock = new Strata { Date = day }; var kinds = new Dictionary<string, double[]>(); foreach (var x in list) { string key = x.Key; double n; size.TryGetValue(x.Key, out n); size[x.Key] = n + Size(x.Value, Mine.Contains(x.Key) ? (b, y, f) => { if (y >= 1990 && y <= now.Year) rock.Add(key, y, b); string kind = Kind(f); double[] v; if (!kinds.TryGetValue(kind, out v)) kinds[kind] = v = new double[2]; v[0] += b; v[1]++; } : (Action<double, int, string>)null); } var bin = new BIN { Size = Marshal.SizeOf(typeof(BIN)) }; if (SHQueryRecycleBin(null, ref bin) == 0) size["recycle"] = bin.Bytes;
            all = Load(s); if (!all.TryGetValue(day, out d)) return; foreach (var x in size) d.Folders[x.Key] = x.Value; foreach (var x in kinds) d.Kinds[x.Key] = x.Value; Save(s, all.Values); rock.Save(s); // 扫描期间用户可能删除了全部记录
        }
    }
}
